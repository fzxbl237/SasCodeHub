using System.Globalization;
using Microsoft.Data.Sqlite;
using SasCodeHub.Models;

namespace SasCodeHub.Data;

/// <summary>
/// Document half of the storage: the full SAS source with its notes (<c>CodeDocuments</c>) and the output image
/// binaries (<c>OutputImages</c>), both keyed by post id. It uses SQLite (same engine as the catalog) instead of
/// LiteDB because LiteDB's entity mapping relies on reflection and <c>Expression.Compile</c>, which do not work
/// under Native AOT.
/// </summary>
public sealed class SqliteDocumentStore : IDisposable
{
    private const string IsoFormat = "o";
    private readonly string _connectionString;

    public SqliteDocumentStore(string databasePath)
    {
        var directory = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false
        }.ToString();

        Initialize();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private void Initialize()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode = WAL;
            PRAGMA synchronous = NORMAL;

            CREATE TABLE IF NOT EXISTS CodeDocuments (
                Id TEXT PRIMARY KEY NOT NULL,
                PostId TEXT NOT NULL,
                Code TEXT NOT NULL,
                Notes TEXT NOT NULL,
                FileName TEXT NOT NULL,
                SasVersion TEXT NOT NULL,
                Revision INTEGER NOT NULL,
                CreatedAt TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS OutputImages (
                Id TEXT PRIMARY KEY NOT NULL,
                PostId TEXT NOT NULL,
                FileName TEXT NOT NULL,
                ContentType TEXT NOT NULL,
                Caption TEXT NOT NULL,
                SortOrder INTEGER NOT NULL,
                Data BLOB NOT NULL,
                CreatedAt TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS IX_CodeDocuments_PostId ON CodeDocuments(PostId);
            CREATE INDEX IF NOT EXISTS IX_OutputImages_PostId ON OutputImages(PostId, SortOrder);
            """;
        command.ExecuteNonQuery();
    }

    public void UpsertDocument(CodeDocument document)
    {
        document.Id = document.PostId;
        using var connection = Open();
        UpsertDocument(connection, null, document);
    }

    public CodeDocument? GetDocument(string postId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, PostId, Code, Notes, FileName, SasVersion, Revision, CreatedAt, UpdatedAt
            FROM CodeDocuments
            WHERE PostId = @postId
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("@postId", postId);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        return new CodeDocument
        {
            Id = reader.GetString(0),
            PostId = reader.GetString(1),
            Code = reader.GetString(2),
            Notes = reader.GetString(3),
            FileName = reader.GetString(4),
            SasVersion = reader.GetString(5),
            Revision = reader.GetInt32(6),
            CreatedAt = ParseDate(reader.GetString(7)),
            UpdatedAt = ParseDate(reader.GetString(8))
        };
    }

    /// <summary>Saves a new post's document and images in one transaction.</summary>
    public void SaveNew(CodeDocument document, IReadOnlyList<OutputImage> images)
    {
        document.Id = document.PostId;
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        UpsertDocument(connection, transaction, document);
        foreach (var image in images)
        {
            UpsertImage(connection, transaction, image);
        }
        transaction.Commit();
    }

    /// <summary>Replaces a post's document and images atomically, keeping the old ones if anything fails.</summary>
    public void Replace(CodeDocument document, IReadOnlyList<OutputImage> images)
    {
        document.Id = document.PostId;
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        UpsertDocument(connection, transaction, document);

        using (var delete = connection.CreateCommand())
        {
            delete.Transaction = transaction;
            delete.CommandText = "DELETE FROM OutputImages WHERE PostId = @postId;";
            delete.Parameters.AddWithValue("@postId", document.PostId);
            delete.ExecuteNonQuery();
        }

        foreach (var image in images)
        {
            UpsertImage(connection, transaction, image);
        }
        transaction.Commit();
    }

    public IReadOnlyList<OutputImage> GetImages(string postId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, PostId, FileName, ContentType, Caption, SortOrder, Data, CreatedAt
            FROM OutputImages
            WHERE PostId = @postId
            ORDER BY SortOrder, CreatedAt;
            """;
        command.Parameters.AddWithValue("@postId", postId);
        using var reader = command.ExecuteReader();
        var images = new List<OutputImage>();
        while (reader.Read())
        {
            images.Add(ReadImage(reader));
        }
        return images;
    }

    public OutputImage? GetImage(string imageId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Id, PostId, FileName, ContentType, Caption, SortOrder, Data, CreatedAt
            FROM OutputImages
            WHERE Id = @id
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("@id", imageId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadImage(reader) : null;
    }

    public byte[]? GetCover(string postId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Data
            FROM OutputImages
            WHERE PostId = @postId
            ORDER BY SortOrder, CreatedAt
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("@postId", postId);
        using var reader = command.ExecuteReader();
        return reader.Read() && !reader.IsDBNull(0) ? (byte[])reader.GetValue(0) : null;
    }

    public void DeletePost(string postId)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using (var document = connection.CreateCommand())
        {
            document.Transaction = transaction;
            document.CommandText = "DELETE FROM CodeDocuments WHERE PostId = @postId;";
            document.Parameters.AddWithValue("@postId", postId);
            document.ExecuteNonQuery();
        }
        using (var images = connection.CreateCommand())
        {
            images.Transaction = transaction;
            images.CommandText = "DELETE FROM OutputImages WHERE PostId = @postId;";
            images.Parameters.AddWithValue("@postId", postId);
            images.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    public void DeleteAll()
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "DELETE FROM OutputImages; DELETE FROM CodeDocuments;";
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    public int CountDocuments()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM CodeDocuments;";
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    public int CountImages()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM OutputImages;";
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    public long SumImagePayloadBytes()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COALESCE(SUM(LENGTH(Data)), 0) FROM OutputImages;";
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    /// <summary>Flushes the write-ahead log into the main data file so the reported size reflects real usage.</summary>
    public void Checkpoint()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
        command.ExecuteNonQuery();
    }

    public void Shrink()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "VACUUM;";
        command.ExecuteNonQuery();
    }

    public void Dispose()
    {
    }

    private static void UpsertDocument(SqliteConnection connection, SqliteTransaction? transaction, CodeDocument document)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO CodeDocuments (Id, PostId, Code, Notes, FileName, SasVersion, Revision, CreatedAt, UpdatedAt)
            VALUES (@Id, @PostId, @Code, @Notes, @FileName, @SasVersion, @Revision, @CreatedAt, @UpdatedAt)
            ON CONFLICT(Id) DO UPDATE SET
                PostId = excluded.PostId,
                Code = excluded.Code,
                Notes = excluded.Notes,
                FileName = excluded.FileName,
                SasVersion = excluded.SasVersion,
                Revision = excluded.Revision,
                CreatedAt = excluded.CreatedAt,
                UpdatedAt = excluded.UpdatedAt;
            """;
        command.Parameters.AddWithValue("@Id", document.Id);
        command.Parameters.AddWithValue("@PostId", document.PostId);
        command.Parameters.AddWithValue("@Code", document.Code);
        command.Parameters.AddWithValue("@Notes", document.Notes);
        command.Parameters.AddWithValue("@FileName", document.FileName);
        command.Parameters.AddWithValue("@SasVersion", document.SasVersion);
        command.Parameters.AddWithValue("@Revision", document.Revision);
        command.Parameters.AddWithValue("@CreatedAt", FormatDate(document.CreatedAt));
        command.Parameters.AddWithValue("@UpdatedAt", FormatDate(document.UpdatedAt));
        command.ExecuteNonQuery();
    }

    private static void UpsertImage(SqliteConnection connection, SqliteTransaction? transaction, OutputImage image)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO OutputImages (Id, PostId, FileName, ContentType, Caption, SortOrder, Data, CreatedAt)
            VALUES (@Id, @PostId, @FileName, @ContentType, @Caption, @SortOrder, @Data, @CreatedAt)
            ON CONFLICT(Id) DO UPDATE SET
                PostId = excluded.PostId,
                FileName = excluded.FileName,
                ContentType = excluded.ContentType,
                Caption = excluded.Caption,
                SortOrder = excluded.SortOrder,
                Data = excluded.Data,
                CreatedAt = excluded.CreatedAt;
            """;
        command.Parameters.AddWithValue("@Id", image.Id);
        command.Parameters.AddWithValue("@PostId", image.PostId);
        command.Parameters.AddWithValue("@FileName", image.FileName);
        command.Parameters.AddWithValue("@ContentType", image.ContentType);
        command.Parameters.AddWithValue("@Caption", image.Caption);
        command.Parameters.AddWithValue("@SortOrder", image.SortOrder);
        command.Parameters.Add("@Data", SqliteType.Blob).Value = image.Data;
        command.Parameters.AddWithValue("@CreatedAt", FormatDate(image.CreatedAt));
        command.ExecuteNonQuery();
    }

    private static OutputImage ReadImage(SqliteDataReader reader) => new()
    {
        Id = reader.GetString(0),
        PostId = reader.GetString(1),
        FileName = reader.GetString(2),
        ContentType = reader.GetString(3),
        Caption = reader.GetString(4),
        SortOrder = reader.GetInt32(5),
        Data = reader.IsDBNull(6) ? [] : (byte[])reader.GetValue(6),
        CreatedAt = ParseDate(reader.GetString(7))
    };

    private static string FormatDate(DateTime value) => value.ToString(IsoFormat, CultureInfo.InvariantCulture);

    private static DateTime ParseDate(string value) =>
        DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
