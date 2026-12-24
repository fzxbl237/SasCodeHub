using System.Globalization;
using System.Text.Json.Serialization;

namespace SasCodeHub.Models;

/// <summary>
/// Semantic version parsed from assembly metadata or a Gitee Release tag (e.g. <c>0.0.2</c>, <c>v1.2.0-beta.1</c>).
/// </summary>
public readonly record struct AppVersion : IComparable<AppVersion>
{
    public AppVersion(int major, int minor, int patch, int revision = 0, string? prerelease = null)
    {
        Major = major;
        Minor = minor;
        Patch = patch;
        Revision = revision;
        Prerelease = string.IsNullOrWhiteSpace(prerelease) ? null : prerelease.Trim();
    }

    public int Major { get; }

    public int Minor { get; }

    public int Patch { get; }

    public int Revision { get; }

    public string? Prerelease { get; }

    public bool IsPrerelease => !string.IsNullOrEmpty(Prerelease);

    public string DisplayTag => $"v{this}";

    public static bool TryParse(string? raw, out AppVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        var text = raw.Trim();
        if (text.StartsWith('v') || text.StartsWith('V'))
        {
            text = text[1..];
        }

        // Strip build metadata (+commit-hash).
        var plusIndex = text.IndexOf('+');
        if (plusIndex >= 0)
        {
            text = text[..plusIndex];
        }

        string? prerelease = null;
        var dashIndex = text.IndexOf('-');
        if (dashIndex >= 0)
        {
            prerelease = text[(dashIndex + 1)..];
            text = text[..dashIndex];
        }

        var parts = text.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is < 2 or > 4)
        {
            return false;
        }

        if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major) ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minor))
        {
            return false;
        }

        var patch = 0;
        var revision = 0;
        if (parts.Length >= 3 && !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out patch))
        {
            return false;
        }
        if (parts.Length >= 4 && !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out revision))
        {
            return false;
        }

        version = new AppVersion(major, minor, patch, revision, prerelease);
        return true;
    }

    public int CompareTo(AppVersion other)
    {
        var cmp = Major.CompareTo(other.Major);
        if (cmp != 0) return cmp;
        cmp = Minor.CompareTo(other.Minor);
        if (cmp != 0) return cmp;
        cmp = Patch.CompareTo(other.Patch);
        if (cmp != 0) return cmp;
        cmp = Revision.CompareTo(other.Revision);
        if (cmp != 0) return cmp;

        // Stable release outranks prerelease with the same numeric version.
        if (!IsPrerelease && !other.IsPrerelease) return 0;
        if (!IsPrerelease) return 1;
        if (!other.IsPrerelease) return -1;

        var leftParts = Prerelease!.Split('.');
        var rightParts = other.Prerelease!.Split('.');
        var max = Math.Max(leftParts.Length, rightParts.Length);
        for (var i = 0; i < max; i++)
        {
            if (i >= leftParts.Length) return -1;
            if (i >= rightParts.Length) return 1;

            var leftIsNum = int.TryParse(leftParts[i], NumberStyles.None, CultureInfo.InvariantCulture, out var leftNum);
            var rightIsNum = int.TryParse(rightParts[i], NumberStyles.None, CultureInfo.InvariantCulture, out var rightNum);
            if (leftIsNum && rightIsNum)
            {
                cmp = leftNum.CompareTo(rightNum);
            }
            else if (leftIsNum)
            {
                cmp = -1;
            }
            else if (rightIsNum)
            {
                cmp = 1;
            }
            else
            {
                cmp = StringComparer.OrdinalIgnoreCase.Compare(leftParts[i], rightParts[i]);
            }

            if (cmp != 0) return cmp;
        }
        return 0;
    }

    public static bool operator >(AppVersion left, AppVersion right) => left.CompareTo(right) > 0;
    public static bool operator <(AppVersion left, AppVersion right) => left.CompareTo(right) < 0;
    public static bool operator >=(AppVersion left, AppVersion right) => left.CompareTo(right) >= 0;
    public static bool operator <=(AppVersion left, AppVersion right) => left.CompareTo(right) <= 0;

    public override string ToString()
    {
        var core = Revision > 0
            ? $"{Major}.{Minor}.{Patch}.{Revision}"
            : $"{Major}.{Minor}.{Patch}";
        return IsPrerelease ? $"{core}-{Prerelease}" : core;
    }
}

public enum UpdateAssetFormat
{
    Unknown,
    Zip,
    SevenZip,
    StandaloneExecutable,
    Installer
}

public sealed record UpdateAsset(
    string Name,
    string DownloadUrl,
    long? Size,
    UpdateAssetFormat Format);

public sealed record UpdateRelease(
    string TagName,
    AppVersion Version,
    string Title,
    string Body,
    DateTimeOffset? PublishedAt,
    string HtmlUrl,
    bool IsPrerelease,
    UpdateAsset? Asset);

public sealed record UpdateCheckResult(
    AppVersion CurrentVersion,
    UpdateRelease? LatestRelease,
    bool HasUpdate,
    DateTimeOffset CheckedAt);

public readonly record struct UpdateDownloadProgress(
    long BytesDownloaded,
    long? TotalBytes,
    double Percentage,
    double BytesPerSecond);

/// <summary>Gitee API v5 release payload (AOT-serialized via <see cref="GiteeReleaseJsonContext"/>).</summary>
internal sealed class GiteeReleaseDto
{
    [JsonPropertyName("id")]
    public long Id { get; set; }

    [JsonPropertyName("tag_name")]
    public string? TagName { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("body")]
    public string? Body { get; set; }

    [JsonPropertyName("prerelease")]
    public bool Prerelease { get; set; }

    [JsonPropertyName("created_at")]
    public DateTimeOffset? CreatedAt { get; set; }

    [JsonPropertyName("assets")]
    public List<GiteeReleaseAssetDto>? Assets { get; set; }
}

internal sealed class GiteeReleaseAssetDto
{
    [JsonPropertyName("browser_download_url")]
    public string? BrowserDownloadUrl { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("size")]
    public long? Size { get; set; }
}

/// <summary>Source-generated JSON serializer context for Gitee Release API responses (Native AOT safe).</summary>
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(GiteeReleaseDto))]
[JsonSerializable(typeof(List<GiteeReleaseDto>))]
internal sealed partial class GiteeReleaseJsonContext : JsonSerializerContext
{
}
