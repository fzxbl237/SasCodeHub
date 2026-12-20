namespace SasCodeHub.Models;

/// <summary>Structured metadata of one SAS code post. Stored in the SQLite catalog; the code and images live in the SQLite document store.</summary>
public sealed class CodePost
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Title { get; set; } = string.Empty;

    public string Summary { get; set; } = string.Empty;

    public string Author { get; set; } = string.Empty;

    public string Category { get; set; } = string.Empty;

    public List<string> Tags { get; set; } = [];

    public string FileName { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    public int Views { get; set; }

    public bool IsFavorite { get; set; }

    public int LineCount { get; set; }

    public int ImageCount { get; set; }
}

/// <summary>Full SAS source and analysis notes of one post. Stored as a document in the document store.</summary>
public sealed class CodeDocument
{
    /// <summary>Primary key; the same value as <see cref="CodePost.Id"/>.</summary>
    public string Id { get; set; } = string.Empty;

    public string PostId { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;

    public string Notes { get; set; } = string.Empty;

    public string FileName { get; set; } = string.Empty;

    public string SasVersion { get; set; } = "SAS 9.4";

    public int Revision { get; set; } = 1;

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public DateTime UpdatedAt { get; set; } = DateTime.Now;
}

/// <summary>One output image (PNG/JPEG/WebP) of a post. The binary payload is stored in the document store.</summary>
public sealed class OutputImage
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string PostId { get; set; } = string.Empty;

    public string FileName { get; set; } = string.Empty;

    public string ContentType { get; set; } = "image/png";

    public string Caption { get; set; } = string.Empty;

    public int SortOrder { get; set; }

    public byte[] Data { get; set; } = [];

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
