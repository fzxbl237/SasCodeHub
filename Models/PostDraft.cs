namespace SasCodeHub.Models;

/// <summary>An image waiting to be saved with a post.</summary>
public sealed class ImageDraft
{
    public string? Id { get; set; }

    public string FileName { get; set; } = string.Empty;

    public string ContentType { get; set; } = "image/png";

    public string Caption { get; set; } = string.Empty;

    public byte[] Data { get; set; } = [];
}

/// <summary>The editable fields of a post, used for both creating and updating.</summary>
public sealed class PostDraft
{
    public string? Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public string Summary { get; set; } = string.Empty;

    public string Author { get; set; } = "数据分析师";

    public string Category { get; set; } = "统计分析";

    public IReadOnlyList<string> Tags { get; set; } = [];

    public string FileName { get; set; } = "program.sas";

    public string Code { get; set; } = string.Empty;

    public string Notes { get; set; } = string.Empty;

    public string SasVersion { get; set; } = "SAS 9.4";

    public IReadOnlyList<ImageDraft> Images { get; set; } = [];

    /// <summary>Set by the demo seeder so sample posts keep sensible dates.</summary>
    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    /// <summary>Starting counters for demo posts; real uploads always start at zero views and not favorited.</summary>
    public int SeedViews { get; set; }

    public bool SeedFavorite { get; set; }
}

/// <summary>Filters and ordering applied by the library search.</summary>
public sealed record PostQuery(
    string? SearchText = null,
    string? Category = null,
    string Sort = PostSortKeys.Updated,
    bool FavoritesOnly = false,
    string? Tag = null);

public static class PostSortKeys
{
    public const string Relevance = "relevance";
    public const string Updated = "updated";
    public const string Newest = "newest";
    public const string Views = "views";
    public const string Title = "title";
}

/// <summary>A post ready to be shown in a card: metadata plus its cover image bytes (if any).</summary>
public sealed class PostCard
{
    public required CodePost Post { get; init; }

    public byte[]? CoverImage { get; init; }
}

/// <summary>A full post read from both databases: metadata from the catalog, code and images from the document store.</summary>
public sealed class PostDetail
{
    public required CodePost Post { get; init; }

    public required CodeDocument Document { get; init; }

    public required IReadOnlyList<OutputImage> Images { get; init; }
}

/// <summary>Counts and sizes for the dashboard and the database panel in Settings.</summary>
public sealed class LibraryStats
{
    public int TotalPosts { get; init; }

    public int TotalImages { get; init; }

    public int TotalFavorites { get; init; }

    public int TotalViews { get; init; }

    public int TotalLines { get; init; }

    public int PostsThisWeek { get; init; }

    public IReadOnlyList<CategoryCount> Categories { get; init; } = [];

    public IReadOnlyList<string> Tags { get; init; } = [];
}

public sealed record CategoryCount(string Name, int Count);

/// <summary>Where the two databases live and how much they hold.</summary>
public sealed class DatabaseInfo
{
    public string DataDirectory { get; init; } = string.Empty;

    public string SqlitePath { get; init; } = string.Empty;

    public string DocumentDbPath { get; init; } = string.Empty;

    public long SqliteBytes { get; init; }

    public long DocumentDbBytes { get; init; }

    public int SqlitePosts { get; init; }

    public int SqliteTagRows { get; init; }

    public int DocumentCount { get; init; }

    public int ImageCount { get; init; }

    public long ImagePayloadBytes { get; init; }
}
