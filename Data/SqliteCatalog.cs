using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;
using SasCodeHub.Models;

namespace SasCodeHub.Data;

/// <summary>
/// SQLite half of the storage: post metadata, normalized tags, favorites, view counts, stats and the search index.
/// The full code and image bytes live in the document store; only the normalized search text is mirrored here so SQL can filter.
/// </summary>
public sealed class SqliteCatalog
{
    private const string IsoFormat = "o";
    private readonly string _connectionString;

    public SqliteCatalog(string databasePath)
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
            ForeignKeys = true
        }.ToString();

        Initialize();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA busy_timeout = 5000;";
        pragma.ExecuteNonQuery();
        return connection;
    }

    private void Initialize()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode = WAL;
            PRAGMA synchronous = NORMAL;

            CREATE TABLE IF NOT EXISTS Posts (
                Id TEXT PRIMARY KEY NOT NULL,
                Title TEXT NOT NULL,
                Summary TEXT NOT NULL,
                Author TEXT NOT NULL,
                Category TEXT NOT NULL,
                FileName TEXT NOT NULL,
                SearchText TEXT NOT NULL,
                CreatedAt TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL,
                Views INTEGER NOT NULL DEFAULT 0,
                IsFavorite INTEGER NOT NULL DEFAULT 0,
                LineCount INTEGER NOT NULL DEFAULT 0,
                ImageCount INTEGER NOT NULL DEFAULT 0
            );

            CREATE TABLE IF NOT EXISTS PostTags (
                PostId TEXT NOT NULL,
                Tag TEXT NOT NULL,
                PRIMARY KEY (PostId, Tag),
                FOREIGN KEY (PostId) REFERENCES Posts(Id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS AppMeta (
                Key TEXT PRIMARY KEY NOT NULL,
                Value TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS IX_Posts_Category ON Posts(Category);
            CREATE INDEX IF NOT EXISTS IX_Posts_UpdatedAt ON Posts(UpdatedAt);
            CREATE INDEX IF NOT EXISTS IX_PostTags_Tag ON PostTags(Tag);
            """;
        command.ExecuteNonQuery();
    }

    public string? GetMeta(string key)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Value FROM AppMeta WHERE Key = @key;";
        command.Parameters.AddWithValue("@key", key);
        return command.ExecuteScalar() as string;
    }

    public void SetMeta(string key, string value)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO AppMeta (Key, Value) VALUES (@key, @value) ON CONFLICT(Key) DO UPDATE SET Value = excluded.Value;";
        command.Parameters.AddWithValue("@key", key);
        command.Parameters.AddWithValue("@value", value);
        command.ExecuteNonQuery();
    }

    public int GetPostCount()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM Posts;";
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    public int GetTagRowCount()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM PostTags;";
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    public CodePost? Get(string id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = SelectColumns + " FROM Posts p WHERE p.Id = @id;";
        command.Parameters.AddWithValue("@id", id);
        using var reader = command.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }

        var post = ReadPost(reader);
        post.Tags = LoadTagsForPost(connection, post.Id);
        return post;
    }

    public IReadOnlyList<CodePost> GetRelated(string id, string? category, int limit = 3)
    {
        if (limit <= 0)
        {
            return [];
        }

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = SelectColumns + """
             FROM Posts p
            WHERE p.Id <> @id
            ORDER BY CASE WHEN @category <> '' AND p.Category = @category THEN 0 ELSE 1 END,
                     p.UpdatedAt DESC
            LIMIT @limit;
            """;
        command.Parameters.AddWithValue("@id", id);
        command.Parameters.AddWithValue("@category", category ?? string.Empty);
        command.Parameters.AddWithValue("@limit", limit);

        var posts = new List<CodePost>();
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                posts.Add(ReadPost(reader));
            }
        }

        if (posts.Count > 0)
        {
            var tags = LoadTagsForPosts(connection, posts.Select(p => p.Id).ToList());
            foreach (var post in posts)
            {
                if (tags.TryGetValue(post.Id, out var list))
                {
                    post.Tags = list;
                }
            }
        }

        return posts;
    }

    /// <summary>Inserts or updates a post and replaces its tag rows inside one transaction.</summary>
    public void Upsert(CodePost post, string code)
    {
        var searchText = BuildSearchText(post, code);
        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO Posts (Id, Title, Summary, Author, Category, FileName, SearchText, CreatedAt, UpdatedAt, Views, IsFavorite, LineCount, ImageCount)
                VALUES (@Id, @Title, @Summary, @Author, @Category, @FileName, @SearchText, @CreatedAt, @UpdatedAt, @Views, @IsFavorite, @LineCount, @ImageCount)
                ON CONFLICT(Id) DO UPDATE SET
                    Title = excluded.Title,
                    Summary = excluded.Summary,
                    Author = excluded.Author,
                    Category = excluded.Category,
                    FileName = excluded.FileName,
                    SearchText = excluded.SearchText,
                    CreatedAt = excluded.CreatedAt,
                    UpdatedAt = excluded.UpdatedAt,
                    Views = excluded.Views,
                    IsFavorite = excluded.IsFavorite,
                    LineCount = excluded.LineCount,
                    ImageCount = excluded.ImageCount;
                """;
            command.Parameters.AddWithValue("@Id", post.Id);
            command.Parameters.AddWithValue("@Title", post.Title);
            command.Parameters.AddWithValue("@Summary", post.Summary);
            command.Parameters.AddWithValue("@Author", post.Author);
            command.Parameters.AddWithValue("@Category", post.Category);
            command.Parameters.AddWithValue("@FileName", post.FileName);
            command.Parameters.AddWithValue("@SearchText", searchText);
            command.Parameters.AddWithValue("@CreatedAt", post.CreatedAt.ToString(IsoFormat, CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("@UpdatedAt", post.UpdatedAt.ToString(IsoFormat, CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("@Views", post.Views);
            command.Parameters.AddWithValue("@IsFavorite", post.IsFavorite ? 1 : 0);
            command.Parameters.AddWithValue("@LineCount", post.LineCount);
            command.Parameters.AddWithValue("@ImageCount", post.ImageCount);
            command.ExecuteNonQuery();
        }

        using (var deleteTags = connection.CreateCommand())
        {
            deleteTags.Transaction = transaction;
            deleteTags.CommandText = "DELETE FROM PostTags WHERE PostId = @id;";
            deleteTags.Parameters.AddWithValue("@id", post.Id);
            deleteTags.ExecuteNonQuery();
        }

        foreach (var tag in post.Tags)
        {
            using var insertTag = connection.CreateCommand();
            insertTag.Transaction = transaction;
            insertTag.CommandText = "INSERT OR IGNORE INTO PostTags (PostId, Tag) VALUES (@id, @tag);";
            insertTag.Parameters.AddWithValue("@id", post.Id);
            insertTag.Parameters.AddWithValue("@tag", tag);
            insertTag.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public bool Delete(string id)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = "DELETE FROM Posts WHERE Id = @id;";
            command.Parameters.AddWithValue("@id", id);
            var affected = command.ExecuteNonQuery();
            transaction.Commit();
            return affected > 0;
        }
    }

    public void Clear()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM PostTags; DELETE FROM Posts;";
        command.ExecuteNonQuery();
    }

    public int IncrementViews(string id)
    {
        using var connection = Open();
        using (var update = connection.CreateCommand())
        {
            update.CommandText = "UPDATE Posts SET Views = Views + 1 WHERE Id = @id;";
            update.Parameters.AddWithValue("@id", id);
            update.ExecuteNonQuery();
        }
        using var select = connection.CreateCommand();
        select.CommandText = "SELECT Views FROM Posts WHERE Id = @id;";
        select.Parameters.AddWithValue("@id", id);
        return Convert.ToInt32(select.ExecuteScalar() ?? 0, CultureInfo.InvariantCulture);
    }

    public bool ToggleFavorite(string id)
    {
        using var connection = Open();
        using (var update = connection.CreateCommand())
        {
            update.CommandText = "UPDATE Posts SET IsFavorite = CASE IsFavorite WHEN 1 THEN 0 ELSE 1 END WHERE Id = @id;";
            update.Parameters.AddWithValue("@id", id);
            update.ExecuteNonQuery();
        }
        using var select = connection.CreateCommand();
        select.CommandText = "SELECT IsFavorite FROM Posts WHERE Id = @id;";
        select.Parameters.AddWithValue("@id", id);
        return Convert.ToInt32(select.ExecuteScalar() ?? 0, CultureInfo.InvariantCulture) == 1;
    }

    /// <summary>Filters by favorites, category and every whitespace-separated search term, then ranks the matches.</summary>
    public IReadOnlyList<CodePost> Query(PostQuery query)
    {
        var terms = Tokenize(query.SearchText);
        using var connection = Open();
        using var command = connection.CreateCommand();
        var sql = new StringBuilder(SelectColumns).Append(" FROM Posts p WHERE 1 = 1");

        if (query.FavoritesOnly)
        {
            sql.Append(" AND p.IsFavorite = 1");
        }
        if (!string.IsNullOrWhiteSpace(query.Category) && query.Category != "全部分类")
        {
            sql.Append(" AND p.Category = @category");
            command.Parameters.AddWithValue("@category", query.Category);
        }
        if (!string.IsNullOrWhiteSpace(query.Tag))
        {
            sql.Append(" AND EXISTS (SELECT 1 FROM PostTags pt WHERE pt.PostId = p.Id AND pt.Tag = @tag)");
            command.Parameters.AddWithValue("@tag", query.Tag.Trim());
        }
        for (var i = 0; i < terms.Count; i++)
        {
            sql.Append($" AND p.SearchText LIKE @term{i} ESCAPE '\\'");
            command.Parameters.AddWithValue($"@term{i}", "%" + EscapeLike(terms[i]) + "%");
        }
        sql.Append(" ORDER BY p.UpdatedAt DESC;");
        command.CommandText = sql.ToString();

        var posts = new List<CodePost>();
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                posts.Add(ReadPost(reader));
            }
        }

        if (posts.Count == 0)
        {
            return posts;
        }

        var tags = LoadTagsForPosts(connection, posts.Select(p => p.Id).ToList());
        foreach (var post in posts)
        {
            if (tags.TryGetValue(post.Id, out var list))
            {
                post.Tags = list;
            }
        }

        if (terms.Count > 0)
        {
            var scored = posts.Select(post => (Post: post, Score: Score(post, terms)));
            IEnumerable<(CodePost Post, int Score)> orderedSearch = query.Sort switch
            {
                PostSortKeys.Updated => scored.OrderByDescending(x => x.Post.UpdatedAt).ThenByDescending(x => x.Score),
                PostSortKeys.Newest => scored.OrderByDescending(x => x.Post.CreatedAt).ThenByDescending(x => x.Score),
                PostSortKeys.Views => scored.OrderByDescending(x => x.Post.Views).ThenByDescending(x => x.Score).ThenByDescending(x => x.Post.UpdatedAt),
                PostSortKeys.Title => scored.OrderBy(x => x.Post.Title, StringComparer.CurrentCultureIgnoreCase).ThenByDescending(x => x.Score),
                _ => scored.OrderByDescending(x => x.Score).ThenByDescending(x => x.Post.UpdatedAt)
            };
            return orderedSearch.Select(x => x.Post).ToList();
        }

        IEnumerable<CodePost> ordered = query.Sort switch
        {
            PostSortKeys.Newest => posts.OrderByDescending(p => p.CreatedAt),
            PostSortKeys.Views => posts.OrderByDescending(p => p.Views).ThenByDescending(p => p.UpdatedAt),
            PostSortKeys.Title => posts.OrderBy(p => p.Title, StringComparer.CurrentCultureIgnoreCase),
            _ => posts.OrderByDescending(p => p.UpdatedAt)
        };
        return ordered.ToList();
    }

    public IReadOnlyList<CategoryCount> GetCategoryCounts(bool favoritesOnly = false)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = favoritesOnly
            ? "SELECT Category, COUNT(*) FROM Posts WHERE IsFavorite = 1 GROUP BY Category ORDER BY COUNT(*) DESC, Category;"
            : "SELECT Category, COUNT(*) FROM Posts GROUP BY Category ORDER BY COUNT(*) DESC, Category;";

        var categories = new List<CategoryCount>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            categories.Add(new CategoryCount(reader.GetString(0), reader.GetInt32(1)));
        }
        return categories;
    }

    public IReadOnlyList<string> GetPopularTags(bool favoritesOnly = false, int limit = 16)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = favoritesOnly
            ? """
              SELECT pt.Tag
              FROM PostTags pt
              INNER JOIN Posts p ON p.Id = pt.PostId
              WHERE p.IsFavorite = 1
              GROUP BY pt.Tag
              ORDER BY COUNT(*) DESC, pt.Tag
              LIMIT @limit;
              """
            : """
              SELECT Tag
              FROM PostTags
              GROUP BY Tag
              ORDER BY COUNT(*) DESC, Tag
              LIMIT @limit;
              """;
        command.Parameters.AddWithValue("@limit", limit);

        var tags = new List<string>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            tags.Add(reader.GetString(0));
        }
        return tags;
    }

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

    public LibraryStats GetStats()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*),
                   COALESCE(SUM(ImageCount), 0),
                   COALESCE(SUM(IsFavorite), 0),
                   COALESCE(SUM(Views), 0),
                   COALESCE(SUM(LineCount), 0),
                   COALESCE(SUM(CASE WHEN UpdatedAt >= @week THEN 1 ELSE 0 END), 0)
            FROM Posts;
            """;
        command.Parameters.AddWithValue("@week", DateTime.Now.AddDays(-7).ToString(IsoFormat, CultureInfo.InvariantCulture));

        int totalPosts, totalImages, totalFavorites, totalViews, totalLines, postsThisWeek;
        using (var reader = command.ExecuteReader())
        {
            reader.Read();
            totalPosts = reader.GetInt32(0);
            totalImages = reader.GetInt32(1);
            totalFavorites = reader.GetInt32(2);
            totalViews = reader.GetInt32(3);
            totalLines = reader.GetInt32(4);
            postsThisWeek = reader.GetInt32(5);
        }

        var categories = new List<CategoryCount>();
        using (var categoryCommand = connection.CreateCommand())
        {
            categoryCommand.CommandText = "SELECT Category, COUNT(*) FROM Posts GROUP BY Category ORDER BY COUNT(*) DESC, Category;";
            using var reader = categoryCommand.ExecuteReader();
            while (reader.Read())
            {
                categories.Add(new CategoryCount(reader.GetString(0), reader.GetInt32(1)));
            }
        }

        var tags = new List<string>();
        using (var tagCommand = connection.CreateCommand())
        {
            tagCommand.CommandText = "SELECT Tag FROM PostTags GROUP BY Tag ORDER BY COUNT(*) DESC, Tag LIMIT 24;";
            using var reader = tagCommand.ExecuteReader();
            while (reader.Read())
            {
                tags.Add(reader.GetString(0));
            }
        }

        return new LibraryStats
        {
            TotalPosts = totalPosts,
            TotalImages = totalImages,
            TotalFavorites = totalFavorites,
            TotalViews = totalViews,
            TotalLines = totalLines,
            PostsThisWeek = postsThisWeek,
            Categories = categories,
            Tags = tags
        };
    }

    private const string SelectColumns = """
        SELECT p.Id, p.Title, p.Summary, p.Author, p.Category, p.FileName,
               p.CreatedAt, p.UpdatedAt, p.Views, p.IsFavorite, p.LineCount, p.ImageCount
        """;

    private static CodePost ReadPost(SqliteDataReader reader) => new()
    {
        Id = reader.GetString(0),
        Title = reader.GetString(1),
        Summary = reader.GetString(2),
        Author = reader.GetString(3),
        Category = reader.GetString(4),
        FileName = reader.GetString(5),
        CreatedAt = ParseDate(reader.GetString(6)),
        UpdatedAt = ParseDate(reader.GetString(7)),
        Views = reader.GetInt32(8),
        IsFavorite = reader.GetInt32(9) == 1,
        LineCount = reader.GetInt32(10),
        ImageCount = reader.GetInt32(11)
    };

    private static List<string> LoadTagsForPost(SqliteConnection connection, string postId)
    {
        var result = new List<string>();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Tag FROM PostTags WHERE PostId = @id ORDER BY Tag;";
        command.Parameters.AddWithValue("@id", postId);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            result.Add(reader.GetString(0));
        }
        return result;
    }

    private static Dictionary<string, List<string>> LoadTagsForPosts(SqliteConnection connection, IReadOnlyList<string> postIds)
    {
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (postIds.Count == 0)
        {
            return result;
        }

        // Batch IN clauses in chunks of 400 to stay well below SQLite's parameter limit.
        const int batchSize = 400;
        for (var offset = 0; offset < postIds.Count; offset += batchSize)
        {
            var count = Math.Min(batchSize, postIds.Count - offset);
            using var command = connection.CreateCommand();
            var sql = new StringBuilder("SELECT PostId, Tag FROM PostTags WHERE PostId IN (");
            for (var i = 0; i < count; i++)
            {
                if (i > 0) sql.Append(',');
                var paramName = $"@p{i}";
                sql.Append(paramName);
                command.Parameters.AddWithValue(paramName, postIds[offset + i]);
            }
            sql.Append(") ORDER BY Tag;");
            command.CommandText = sql.ToString();

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var postId = reader.GetString(0);
                if (!result.TryGetValue(postId, out var list))
                {
                    list = [];
                    result[postId] = list;
                }
                list.Add(reader.GetString(1));
            }
        }
        return result;
    }

    private static DateTime ParseDate(string value) =>
        DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private static List<string> Tokenize(string? searchText)
    {
        if (string.IsNullOrWhiteSpace(searchText))
        {
            return [];
        }
        return searchText
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => Normalize(t))
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .Take(8)
            .ToList();
    }

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
             .Replace("%", "\\%", StringComparison.Ordinal)
             .Replace("_", "\\_", StringComparison.Ordinal);

    private static int Score(CodePost post, IReadOnlyList<string> terms)
    {
        var title = Normalize(post.Title);
        var summary = Normalize(post.Summary);
        var category = Normalize(post.Category);
        var author = Normalize(post.Author);
        var tags = post.Tags.Select(Normalize).ToList();

        var score = 0;
        foreach (var term in terms)
        {
            if (title.Contains(term, StringComparison.Ordinal)) score += 12;
            if (tags.Any(t => t.Contains(term, StringComparison.Ordinal))) score += 8;
            if (category.Contains(term, StringComparison.Ordinal)) score += 5;
            if (summary.Contains(term, StringComparison.Ordinal)) score += 3;
            if (author.Contains(term, StringComparison.Ordinal)) score += 2;
            // Every result already matched the term in the search text (which includes the SAS code).
            score += 1;
        }
        return score;
    }

    private static string BuildSearchText(CodePost post, string code)
    {
        var builder = new StringBuilder();
        builder.Append(post.Title).Append(' ')
               .Append(post.Summary).Append(' ')
               .Append(post.Author).Append(' ')
               .Append(post.Category).Append(' ')
               .Append(post.FileName).Append(' ')
               .Append(string.Join(' ', post.Tags)).Append(' ')
               .Append(code);
        return Normalize(builder.ToString());
    }

    /// <summary>Lowercases, turns every whitespace run into one space, and collapses runs of spaces.</summary>
    public static string Normalize(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }
        var builder = new StringBuilder(value.Length);
        var pendingSpace = false;
        foreach (var ch in value)
        {
            if (char.IsWhiteSpace(ch))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }
            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }
            builder.Append(char.ToLowerInvariant(ch));
        }
        return builder.ToString();
    }
}
