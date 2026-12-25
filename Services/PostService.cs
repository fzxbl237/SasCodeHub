using SasCodeHub.Data;
using SasCodeHub.Models;

namespace SasCodeHub.Services;

/// <summary>
/// Coordinates the two SQLite databases so one post is one logical record: the catalog owns metadata, tags, search
/// and stats; the document store owns the code document and output images. Writes keep both sides consistent.
/// </summary>
public sealed class PostService : IPostService
{
    public const int MaxImages = 8;
    public const int MaxImageBytes = 8 * 1024 * 1024;
    public const int MaxCodeChars = 300_000;
    private const string SeededKey = "seeded";

    private readonly object _gate = new();
    private readonly SqliteCatalog _catalog;
    private readonly SqliteDocumentStore _store;
    private readonly string _dataDirectory;
    private readonly string _sqlitePath;
    private readonly string _documentDbPath;

    public PostService(string dataDirectory, bool seedDemoData = true)
    {
        _dataDirectory = Path.GetFullPath(dataDirectory);
        Directory.CreateDirectory(_dataDirectory);
        _sqlitePath = Path.Combine(_dataDirectory, "sas_code_hub.db");
        _documentDbPath = Path.Combine(_dataDirectory, "sas_documents.db");
        _catalog = new SqliteCatalog(_sqlitePath);
        _store = new SqliteDocumentStore(_documentDbPath);

        if (seedDemoData)
        {
            EnsureSeeded();
        }
    }

    private void EnsureSeeded()
    {
        lock (_gate)
        {
            if (_catalog.GetMeta(SeededKey) == "1")
            {
                RepairCatalogWithoutDocuments();
                return;
            }
            if (_catalog.GetPostCount() == 0)
            {
                foreach (var draft in SampleData.BuildDrafts())
                {
                    CreateCore(draft);
                }
            }
            _catalog.SetMeta(SeededKey, "1");
        }
    }

    /// <summary>
    /// Older builds kept code and images in LiteDB, which Native AOT cannot read. When the catalog still holds only
    /// demo posts but the document store is empty, rebuild the demo set so the two stores match again.
    /// </summary>
    private void RepairCatalogWithoutDocuments()
    {
        if (_store.CountDocuments() > 0 || _store.CountImages() > 0)
        {
            return;
        }

        var posts = _catalog.Query(new PostQuery());
        if (posts.Count == 0)
        {
            return;
        }

        var sampleTitles = SampleData.BuildDrafts().Select(d => d.Title).ToHashSet(StringComparer.Ordinal);
        if (!posts.All(p => sampleTitles.Contains(p.Title)))
        {
            return;
        }

        _catalog.Clear();
        foreach (var draft in SampleData.BuildDrafts())
        {
            CreateCore(draft);
        }
        _catalog.SetMeta(SeededKey, "1");
    }

    public IReadOnlyList<PostCard> GetCards(PostQuery query)
    {
        var posts = _catalog.Query(query);
        if (posts.Count == 0)
        {
            return [];
        }

        var postIds = posts.Select(p => p.Id).ToList();
        var covers = _store.GetCovers(postIds);
        var cards = new List<PostCard>(posts.Count);
        foreach (var post in posts)
        {
            covers.TryGetValue(post.Id, out var cover);
            cards.Add(new PostCard { Post = post, CoverImage = cover });
        }
        return cards;
    }

    public PostDetail? GetDetail(string id, bool countView = true)
    {
        lock (_gate)
        {
            var post = _catalog.Get(id);
            if (post is null)
            {
                return null;
            }

            var document = _store.GetDocument(id) ?? new CodeDocument
            {
                Id = id,
                PostId = id,
                FileName = post.FileName,
                CreatedAt = post.CreatedAt,
                UpdatedAt = post.UpdatedAt
            };
            var images = _store.GetImages(id);
            if (countView)
            {
                post.Views = _catalog.IncrementViews(id);
            }
            return new PostDetail { Post = post, Document = document, Images = images };
        }
    }

    public IReadOnlyList<CodePost> GetRelated(string id, int limit = 3)
    {
        var current = _catalog.Get(id);
        return _catalog.GetRelated(id, current?.Category, limit);
    }

    public LibraryStats GetStats() => _catalog.GetStats();

    public IReadOnlyList<CategoryCount> GetCategoryCounts(bool favoritesOnly = false) =>
        _catalog.GetCategoryCounts(favoritesOnly);

    public IReadOnlyList<string> GetPopularTags(bool favoritesOnly = false, int limit = 16) =>
        _catalog.GetPopularTags(favoritesOnly, limit);

    public CodePost Create(PostDraft draft)
    {
        lock (_gate)
        {
            return CreateCore(draft);
        }
    }

    private CodePost CreateCore(PostDraft draft)
    {
        var normalized = NormalizeDraft(draft);
        var now = DateTime.Now;
        var id = Guid.NewGuid().ToString("N");
        var createdAt = draft.CreatedAt ?? now;
        var updatedAt = draft.UpdatedAt ?? createdAt;

        var post = new CodePost
        {
            Id = id,
            Title = normalized.Title,
            Summary = normalized.Summary,
            Author = normalized.Author,
            Category = normalized.Category,
            Tags = normalized.Tags.ToList(),
            FileName = normalized.FileName,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt,
            Views = draft.SeedViews,
            IsFavorite = draft.SeedFavorite,
            LineCount = CountLines(normalized.Code),
            ImageCount = normalized.Images.Count
        };
        var document = new CodeDocument
        {
            Id = id,
            PostId = id,
            Code = normalized.Code,
            Notes = normalized.Notes,
            FileName = normalized.FileName,
            SasVersion = normalized.SasVersion,
            Revision = 1,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };
        var images = BuildImages(id, normalized.Images, now);

        _store.SaveNew(document, images);
        try
        {
            _catalog.Upsert(post, normalized.Code);
        }
        catch
        {
            _store.DeletePost(id);
            throw;
        }
        return post;
    }

    public CodePost Update(string id, PostDraft draft)
    {
        lock (_gate)
        {
            var existing = _catalog.Get(id) ?? throw new KeyNotFoundException($"找不到代码记录 {id}。");
            var normalized = NormalizeDraft(draft);
            var oldDocument = _store.GetDocument(id);
            var oldImages = _store.GetImages(id);
            var now = DateTime.Now;

            var post = new CodePost
            {
                Id = id,
                Title = normalized.Title,
                Summary = normalized.Summary,
                Author = normalized.Author,
                Category = normalized.Category,
                Tags = normalized.Tags.ToList(),
                FileName = normalized.FileName,
                CreatedAt = existing.CreatedAt,
                UpdatedAt = draft.UpdatedAt ?? now,
                Views = existing.Views,
                IsFavorite = existing.IsFavorite,
                LineCount = CountLines(normalized.Code),
                ImageCount = normalized.Images.Count
            };
            var document = new CodeDocument
            {
                Id = id,
                PostId = id,
                Code = normalized.Code,
                Notes = normalized.Notes,
                FileName = normalized.FileName,
                SasVersion = normalized.SasVersion,
                Revision = (oldDocument?.Revision ?? 0) + 1,
                CreatedAt = existing.CreatedAt,
                UpdatedAt = post.UpdatedAt
            };
            var images = BuildImages(id, normalized.Images, now, oldImages);

            _store.Replace(document, images);
            try
            {
                _catalog.Upsert(post, normalized.Code);
            }
            catch
            {
                // Keep the two stores consistent if SQLite rejects the metadata after the document store changed.
                if (oldDocument is not null)
                {
                    _store.Replace(oldDocument, oldImages);
                }
                else
                {
                    _store.DeletePost(id);
                }
                throw;
            }
            return post;
        }
    }

    public bool Delete(string id)
    {
        lock (_gate)
        {
            var oldDocument = _store.GetDocument(id);
            var oldImages = _store.GetImages(id);

            _store.DeletePost(id);
            try
            {
                return _catalog.Delete(id);
            }
            catch
            {
                if (oldDocument is not null)
                {
                    _store.Replace(oldDocument, oldImages);
                }
                throw;
            }
        }
    }

    public bool ToggleFavorite(string id)
    {
        lock (_gate)
        {
            return _catalog.ToggleFavorite(id);
        }
    }

    public DatabaseInfo GetDatabaseInfo()
    {
        lock (_gate)
        {
            _catalog.Checkpoint();
            _store.Checkpoint();
            return new DatabaseInfo
            {
                DataDirectory = _dataDirectory,
                SqlitePath = _sqlitePath,
                DocumentDbPath = _documentDbPath,
                SqliteBytes = FileLength(_sqlitePath) + FileLength(_sqlitePath + "-wal") + FileLength(_sqlitePath + "-shm"),
                DocumentDbBytes = FileLength(_documentDbPath) + FileLength(_documentDbPath + "-wal") + FileLength(_documentDbPath + "-shm"),
                SqlitePosts = _catalog.GetPostCount(),
                SqliteTagRows = _catalog.GetTagRowCount(),
                DocumentCount = _store.CountDocuments(),
                ImageCount = _store.CountImages(),
                ImagePayloadBytes = _store.SumImagePayloadBytes()
            };
        }
    }

    public void ResetDemoData()
    {
        lock (_gate)
        {
            _catalog.Clear();
            _store.DeleteAll();
            _catalog.Shrink();
            _store.Shrink();
            foreach (var draft in SampleData.BuildDrafts())
            {
                CreateCore(draft);
            }
            _catalog.SetMeta(SeededKey, "1");
        }
    }

    public void ClearAll()
    {
        lock (_gate)
        {
            _catalog.Clear();
            _store.DeleteAll();
            _catalog.Shrink();
            _store.Shrink();
            _catalog.SetMeta(SeededKey, "1");
        }
    }

    private static List<OutputImage> BuildImages(
        string postId,
        IReadOnlyList<ImageDraft> drafts,
        DateTime now,
        IReadOnlyList<OutputImage>? existing = null)
    {
        var existingIds = existing?.Select(x => x.Id).ToHashSet(StringComparer.Ordinal) ?? [];
        var existingCreated = existing?.ToDictionary(x => x.Id, x => x.CreatedAt, StringComparer.Ordinal) ?? [];
        var images = new List<OutputImage>(drafts.Count);
        for (var i = 0; i < drafts.Count; i++)
        {
            var draft = drafts[i];
            var reuseId = draft.Id is not null && existingIds.Contains(draft.Id) ? draft.Id : Guid.NewGuid().ToString("N");
            images.Add(new OutputImage
            {
                Id = reuseId,
                PostId = postId,
                FileName = draft.FileName,
                ContentType = draft.ContentType,
                Caption = draft.Caption,
                SortOrder = i,
                Data = draft.Data,
                CreatedAt = existingCreated.TryGetValue(reuseId, out var created) ? created : now
            });
        }
        return images;
    }

    private static PostDraft NormalizeDraft(PostDraft draft)
    {
        var errors = new List<string>();
        var title = (draft.Title ?? string.Empty).Trim();
        var summary = (draft.Summary ?? string.Empty).Trim();
        var author = string.IsNullOrWhiteSpace(draft.Author) ? "匿名分析师" : draft.Author.Trim();
        var category = string.IsNullOrWhiteSpace(draft.Category) ? "统计分析" : draft.Category.Trim();
        var code = (draft.Code ?? string.Empty).Trim();
        var notes = (draft.Notes ?? string.Empty).Trim();
        var tags = draft.Tags
            .Select(t => t.Trim())
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .ToList();

        if (title.Length is < 2 or > 80) errors.Add("标题需要 2 到 80 个字符。");
        if (summary.Length is < 4 or > 240) errors.Add("摘要需要 4 到 240 个字符。");
        if (author.Length > 30) errors.Add("作者名不能超过 30 个字符。");
        if (category.Length > 20) errors.Add("分类名不能超过 20 个字符。");
        if (code.Length == 0) errors.Add("请填写或导入 SAS 代码。");
        if (code.Length > MaxCodeChars) errors.Add("SAS 代码不能超过 30 万个字符。");
        if (notes.Length > 4000) errors.Add("分析说明不能超过 4000 个字符。");
        if (tags.Any(t => t.Length > 20)) errors.Add("单个标签不能超过 20 个字符。");
        if (draft.Images.Count > MaxImages) errors.Add($"最多上传 {MaxImages} 张输出图片。");
        foreach (var image in draft.Images)
        {
            if (image.Data.Length == 0) errors.Add($"图片“{image.FileName}”没有内容。");
            if (image.Data.Length > MaxImageBytes) errors.Add($"图片“{image.FileName}”超过 8 MB。");
        }

        if (errors.Count > 0)
        {
            throw new PostValidationException(errors);
        }

        var fileName = NormalizeFileName(draft.FileName, title);
        return new PostDraft
        {
            Id = draft.Id,
            Title = title,
            Summary = summary,
            Author = author,
            Category = category,
            Tags = tags,
            FileName = fileName,
            Code = code,
            Notes = notes,
            SasVersion = string.IsNullOrWhiteSpace(draft.SasVersion) ? "SAS 9.4" : draft.SasVersion.Trim(),
            Images = draft.Images,
            CreatedAt = draft.CreatedAt,
            UpdatedAt = draft.UpdatedAt
        };
    }

    public static string NormalizeFileName(string? fileName, string fallbackTitle)
    {
        var name = Path.GetFileName((fileName ?? string.Empty).Trim());
        if (string.IsNullOrWhiteSpace(name))
        {
            name = "program";
        }
        if (string.IsNullOrWhiteSpace(Path.GetFileNameWithoutExtension(name)))
        {
            name = "program";
        }
        return Path.ChangeExtension(name, ".sas");
    }

    public static int CountLines(string code)
    {
        if (string.IsNullOrEmpty(code))
        {
            return 0;
        }
        var lines = 1;
        for (var i = 0; i < code.Length; i++)
        {
            if (code[i] == '\n')
            {
                lines++;
            }
        }
        return lines;
    }

    public static IReadOnlyList<string> ParseTags(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }
        return text.Split([',', '，', ';', '；', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                   .Select(t => t.Trim().TrimStart('#'))
                   .Where(t => t.Length > 0)
                   .Distinct(StringComparer.OrdinalIgnoreCase)
                   .Take(8)
                   .ToList();
    }

    private static long FileLength(string path)
    {
        try
        {
            return File.Exists(path) ? new FileInfo(path).Length : 0;
        }
        catch (IOException)
        {
            return 0;
        }
    }
}
