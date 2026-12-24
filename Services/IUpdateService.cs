using SasCodeHub.Models;

namespace SasCodeHub.Services;

/// <summary>Checks Gitee Releases, downloads update packages and applies them cleanly on exit.</summary>
public interface IUpdateService
{
    AppVersion CurrentVersion { get; }

    string RepositoryOwner { get; }

    string RepositoryName { get; }

    string ReleasesPageUrl { get; }

    Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default);

    Task<string> DownloadUpdateAsync(
        UpdateRelease release,
        IProgress<UpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default);

    Task PrepareAndLaunchUpdaterAsync(
        UpdateRelease release,
        string downloadedFilePath,
        CancellationToken cancellationToken = default);

    void CleanupOldUpdateFiles();
}
