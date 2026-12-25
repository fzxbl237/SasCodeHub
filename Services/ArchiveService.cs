using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SasCodeHub.Models;

namespace SasCodeHub.Services;

public sealed record ArchiveImportResult(int ImportedCount, int SkippedCount);

/// <summary>
/// Portable <c>.zip</c> archive export/import for full repository backup or sharing single/multiple SAS posts.
/// Uses source-generated JSON so it stays 100% Native AOT compatible.
/// </summary>
public static class ArchiveService
{
    private const string ManifestFileName = "manifest.json";
    private const int CurrentFormatVersion = 1;

    public static Task<int> ExportAllAsync(
        IPostService posts,
        string zipPath,
        SasExportEncoding sasEncoding = SasExportEncoding.Utf8Bom,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var cards = posts.GetCards(new PostQuery());
            var details = new List<PostDetail>(cards.Count);
            foreach (var card in cards)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var detail = posts.GetDetail(card.Post.Id, countView: false);
                if (detail is not null)
                {
                    details.Add(detail);
                }
            }
            WriteArchive(details, zipPath, sasEncoding, cancellationToken);
            return details.Count;
        }, cancellationToken);
    }

    public static Task ExportPostAsync(
        PostDetail detail,
        string zipPath,
        SasExportEncoding sasEncoding = SasExportEncoding.Utf8Bom,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() => WriteArchive([detail], zipPath, sasEncoding, cancellationToken), cancellationToken);
    }

    public static Task<ArchiveImportResult> ImportAsync(
        IPostService posts,
        string zipPath,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() => ImportCore(posts, zipPath, cancellationToken), cancellationToken);
    }

    private static void WriteArchive(
        IReadOnlyList<PostDetail> details,
        string zipPath,
        SasExportEncoding sasEncoding,
        CancellationToken cancellationToken)
    {
        var dir = Path.GetDirectoryName(zipPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tempPath = zipPath + ".tmp";
        try
        {
            var manifest = new ArchiveManifest
            {
                FormatVersion = CurrentFormatVersion,
                ExportedAt = DateTime.Now,
                Posts = []
            };

            using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: false))
            {
                for (var p = 0; p < details.Count; p++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var detail = details[p];
                    var post = detail.Post;
                    var doc = detail.Document;
                    var folder = $"posts/{p + 1:D3}_{SanitizeSegment(Path.GetFileNameWithoutExtension(doc.FileName))}";
                    var codeFileName = string.IsNullOrWhiteSpace(doc.FileName) ? "program.sas" : doc.FileName;
                    var codeEntryPath = $"{folder}/{SanitizeSegment(codeFileName)}";

                    WriteBytesEntry(zip, codeEntryPath, SasEncodingHelper.Encode(doc.Code, sasEncoding));

                    var imageEntries = new List<ArchiveImageEntry>(detail.Images.Count);
                    for (var i = 0; i < detail.Images.Count; i++)
                    {
                        var img = detail.Images[i];
                        var safeImgName = SanitizeSegment(string.IsNullOrWhiteSpace(img.FileName) ? $"image_{i + 1}.png" : img.FileName);
                        var imgEntryPath = $"{folder}/images/{i + 1:D2}_{safeImgName}";
                        WriteBytesEntry(zip, imgEntryPath, img.Data);
                        imageEntries.Add(new ArchiveImageEntry
                        {
                            EntryPath = imgEntryPath,
                            FileName = img.FileName,
                            ContentType = img.ContentType,
                            Caption = img.Caption
                        });
                    }

                    manifest.Posts.Add(new ArchivePostEntry
                    {
                        Title = post.Title,
                        Summary = post.Summary,
                        Author = post.Author,
                        Category = post.Category,
                        Tags = post.Tags.ToList(),
                        FileName = codeFileName,
                        SasVersion = doc.SasVersion,
                        Notes = doc.Notes,
                        CreatedAt = post.CreatedAt,
                        UpdatedAt = post.UpdatedAt,
                        Views = post.Views,
                        IsFavorite = post.IsFavorite,
                        CodeEntryPath = codeEntryPath,
                        Images = imageEntries
                    });
                }

                var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest, ArchiveJsonContext.Default.ArchiveManifest);
                WriteBytesEntry(zip, ManifestFileName, manifestBytes);
            }

            File.Move(tempPath, zipPath, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            throw;
        }
    }

    private static ArchiveImportResult ImportCore(IPostService posts, string zipPath, CancellationToken cancellationToken)
    {
        using var zip = ZipFile.OpenRead(zipPath);
        var manifestEntry = zip.GetEntry(ManifestFileName)
            ?? throw new InvalidOperationException("所选压缩包不是有效的 SAS Code Hub 代码包（缺少 manifest.json）。");

        ArchiveManifest manifest;
        using (var manifestStream = manifestEntry.Open())
        {
            manifest = JsonSerializer.Deserialize(manifestStream, ArchiveJsonContext.Default.ArchiveManifest)
                ?? throw new InvalidOperationException("无法解析代码包的 manifest.json 清单文件。");
        }

        if (manifest.Posts is null || manifest.Posts.Count == 0)
        {
            return new ArchiveImportResult(0, 0);
        }

        // Build existing signatures (Title + FileName + Code hash) to avoid duplicating identical posts on re-import.
        var existingSignatures = new HashSet<string>(StringComparer.Ordinal);
        foreach (var card in posts.GetCards(new PostQuery()))
        {
            var existingDetail = posts.GetDetail(card.Post.Id, countView: false);
            if (existingDetail is not null)
            {
                existingSignatures.Add(BuildSignature(existingDetail.Post.Title, existingDetail.Document.FileName, existingDetail.Document.Code));
            }
        }

        var imported = 0;
        var skipped = 0;

        foreach (var item in manifest.Posts)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var codeEntry = FindSafeEntry(zip, item.CodeEntryPath);
            if (codeEntry is null)
            {
                skipped++;
                continue;
            }

            var codeBytes = ReadEntryBytes(codeEntry, PostService.MaxCodeChars * 4);
            var codeText = SasEncodingHelper.Decode(codeBytes, out _).Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
            if (string.IsNullOrWhiteSpace(codeText))
            {
                skipped++;
                continue;
            }

            var normalizedFileName = PostService.NormalizeFileName(item.FileName, item.Title);
            var signature = BuildSignature(item.Title, normalizedFileName, codeText);
            if (existingSignatures.Contains(signature))
            {
                skipped++;
                continue;
            }

            var images = new List<ImageDraft>();
            if (item.Images is not null)
            {
                foreach (var imgEntryMeta in item.Images.Take(PostService.MaxImages))
                {
                    var imgEntry = FindSafeEntry(zip, imgEntryMeta.EntryPath);
                    if (imgEntry is null || imgEntry.Length is <= 0 or > PostService.MaxImageBytes)
                    {
                        continue;
                    }
                    var data = ReadEntryBytes(imgEntry, PostService.MaxImageBytes);
                    images.Add(new ImageDraft
                    {
                        FileName = string.IsNullOrWhiteSpace(imgEntryMeta.FileName) ? Path.GetFileName(imgEntryMeta.EntryPath) : imgEntryMeta.FileName,
                        ContentType = string.IsNullOrWhiteSpace(imgEntryMeta.ContentType) ? "image/png" : imgEntryMeta.ContentType,
                        Caption = imgEntryMeta.Caption ?? string.Empty,
                        Data = data
                    });
                }
            }

            posts.Create(new PostDraft
            {
                Title = item.Title,
                Summary = item.Summary,
                Author = item.Author,
                Category = item.Category,
                Tags = item.Tags ?? [],
                FileName = normalizedFileName,
                SasVersion = string.IsNullOrWhiteSpace(item.SasVersion) ? "SAS 9.4" : item.SasVersion,
                Code = codeText,
                Notes = item.Notes ?? string.Empty,
                Images = images,
                CreatedAt = item.CreatedAt,
                UpdatedAt = item.UpdatedAt,
                SeedViews = Math.Max(0, item.Views),
                SeedFavorite = item.IsFavorite
            });

            existingSignatures.Add(signature);
            imported++;
        }

        return new ArchiveImportResult(imported, skipped);
    }

    private static ZipArchiveEntry? FindSafeEntry(ZipArchive zip, string? entryPath)
    {
        if (string.IsNullOrWhiteSpace(entryPath))
        {
            return null;
        }
        var normalized = entryPath.Replace('\\', '/').TrimStart('/');
        if (normalized.Contains("..", StringComparison.Ordinal))
        {
            return null;
        }
        return zip.GetEntry(normalized);
    }

    private static byte[] ReadEntryBytes(ZipArchiveEntry entry, int maxBytes)
    {
        if (entry.Length > maxBytes)
        {
            throw new InvalidOperationException($"归档内的文件“{entry.Name}”超过允许的大小上限。");
        }
        using var source = entry.Open();
        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        int read;
        while ((read = source.Read(chunk, 0, chunk.Length)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                throw new InvalidOperationException($"归档内的文件“{entry.Name}”超过允许的大小上限。");
            }
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    private static void WriteBytesEntry(ZipArchive zip, string entryPath, byte[] bytes)
    {
        var entry = zip.CreateEntry(entryPath, CompressionLevel.Optimal);
        using var target = entry.Open();
        target.Write(bytes, 0, bytes.Length);
    }

    private static string SanitizeSegment(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "item";
        }
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value.Trim())
        {
            if (ch is '/' or '\\' || Array.IndexOf(invalid, ch) >= 0)
            {
                sb.Append('_');
            }
            else
            {
                sb.Append(ch);
            }
        }
        var result = sb.ToString().Trim('.');
        return string.IsNullOrWhiteSpace(result) ? "item" : result;
    }

    private static string BuildSignature(string title, string fileName, string code) =>
        $"{title.Trim()}\0{fileName.Trim().ToLowerInvariant()}\0{code.Trim()}";
}

internal sealed class ArchiveManifest
{
    public int FormatVersion { get; set; } = 1;

    public DateTime ExportedAt { get; set; }

    public List<ArchivePostEntry> Posts { get; set; } = [];
}

internal sealed class ArchivePostEntry
{
    public string Title { get; set; } = string.Empty;

    public string Summary { get; set; } = string.Empty;

    public string Author { get; set; } = string.Empty;

    public string Category { get; set; } = string.Empty;

    public List<string> Tags { get; set; } = [];

    public string FileName { get; set; } = string.Empty;

    public string SasVersion { get; set; } = "SAS 9.4";

    public string Notes { get; set; } = string.Empty;

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public int Views { get; set; }

    public bool IsFavorite { get; set; }

    public string CodeEntryPath { get; set; } = string.Empty;

    public List<ArchiveImageEntry> Images { get; set; } = [];
}

internal sealed class ArchiveImageEntry
{
    public string EntryPath { get; set; } = string.Empty;

    public string FileName { get; set; } = string.Empty;

    public string ContentType { get; set; } = "image/png";

    public string Caption { get; set; } = string.Empty;
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(ArchiveManifest))]
internal sealed partial class ArchiveJsonContext : JsonSerializerContext
{
}
