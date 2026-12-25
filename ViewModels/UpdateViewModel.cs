using System.Diagnostics;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SasCodeHub.Data;
using SasCodeHub.Models;
using SasCodeHub.Services;
using SasCodeHub.Settings;

namespace SasCodeHub.ViewModels;

/// <summary>
/// Manages Gitee Release update checks, download progress, release notes and applying updates.
/// Shared between the top bar, update dialog and the Settings page.
/// </summary>
public sealed partial class UpdateViewModel : ObservableObject
{
    private readonly IUpdateService _updates;
    private CancellationTokenSource? _downloadCts;
    private bool _syncingSettings;
    private bool _startupCheckStarted;

    [ObservableProperty]
    private bool _autoCheckUpdates;

    [ObservableProperty]
    private bool _isChecking;

    [ObservableProperty]
    private bool _isDownloading;

    [ObservableProperty]
    private bool _isInstalling;

    [ObservableProperty]
    private bool _hasUpdate;

    [ObservableProperty]
    private bool _showUpdateIndicator;

    [ObservableProperty]
    private bool _isDialogOpen;

    [ObservableProperty]
    private string _statusText = "尚未检查更新";

    [ObservableProperty]
    private string _lastCheckedText = string.Empty;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private UpdateRelease? _availableRelease;

    [ObservableProperty]
    private double _downloadProgress;

    [ObservableProperty]
    private string _downloadLabel = "正在下载更新包...";

    [ObservableProperty]
    private string _downloadDetailText = string.Empty;

    [ObservableProperty]
    private string? _downloadedFilePath;

    public UpdateViewModel(IUpdateService updates)
    {
        _updates = updates;
        _syncingSettings = true;
        AutoCheckUpdates = AppSettings.Current.AutoCheckUpdates;
        _syncingSettings = false;
    }

    public event Action? IndicatorChanged;

    public string CurrentVersionText => _updates.CurrentVersion.DisplayTag;

    public string RepositoryDisplay => $"Gitee Release · {_updates.RepositoryOwner}/{_updates.RepositoryName}";

    public string LatestVersionText => AvailableRelease?.Version.DisplayTag ?? string.Empty;

    public string ReleaseTitle => AvailableRelease?.Title ?? string.Empty;

    public string ReleaseNotes =>
        string.IsNullOrWhiteSpace(AvailableRelease?.Body)
            ? "该版本未填写更新说明，可前往 Gitee Release 页面查看提交记录。"
            : AvailableRelease.Body;

    public string PublishedAtText =>
        AvailableRelease?.PublishedAt is { } dt
            ? $"发布于 {dt.ToLocalTime():yyyy-MM-dd HH:mm}"
            : string.Empty;

    public string AssetSummary
    {
        get
        {
            if (AvailableRelease?.Asset is not { } asset)
            {
                return "未检测到可自动安装的附件，请点击「在 Gitee 查看」手动下载。";
            }
            var sizeText = asset.Size is > 0 ? $" · {ImageLoader.FormatBytes(asset.Size.Value)}" : string.Empty;
            return $"更新包：{asset.Name}{sizeText}";
        }
    }

    public bool CanDownloadAsset => AvailableRelease?.Asset is not null;

    public bool IsBusy => IsChecking || IsDownloading || IsInstalling;

    public bool IsProgressVisible => IsDownloading || IsInstalling;

    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

    public bool HasLastChecked => !string.IsNullOrWhiteSpace(LastCheckedText);

    public bool HasDownloadedFile => !string.IsNullOrWhiteSpace(DownloadedFilePath) && File.Exists(DownloadedFilePath);

    public string TopBarButtonText =>
        IsDownloading
            ? $"更新中 {DownloadProgress:0}%"
            : IsInstalling
                ? "正在安装..."
                : $"发现新版本 {LatestVersionText}";

    public string DialogTitle =>
        HasUpdate
            ? $"发现新版本 {LatestVersionText}"
            : "软件更新";

    public string DialogDescription =>
        HasUpdate
            ? $"当前版本 {CurrentVersionText}，可从 Gitee Release 更新至 {LatestVersionText}。更新仅替换程序文件，本地数据库和设置会完整保留。"
            : $"当前版本 {CurrentVersionText}。";

    partial void OnAutoCheckUpdatesChanged(bool value)
    {
        if (_syncingSettings)
        {
            return;
        }
        AppSettings.Current.AutoCheckUpdates = value;
        AppSettings.Current.Save();
    }

    partial void OnIsCheckingChanged(bool value) => NotifyBusyState();

    partial void OnIsDownloadingChanged(bool value)
    {
        NotifyBusyState();
        OnPropertyChanged(nameof(TopBarButtonText));
    }

    partial void OnIsInstallingChanged(bool value)
    {
        NotifyBusyState();
        OnPropertyChanged(nameof(TopBarButtonText));
    }

    partial void OnDownloadProgressChanged(double value) => OnPropertyChanged(nameof(TopBarButtonText));

    partial void OnErrorMessageChanged(string? value) => OnPropertyChanged(nameof(HasError));

    partial void OnLastCheckedTextChanged(string value) => OnPropertyChanged(nameof(HasLastChecked));

    partial void OnDownloadedFilePathChanged(string? value) => OnPropertyChanged(nameof(HasDownloadedFile));

    partial void OnAvailableReleaseChanged(UpdateRelease? value)
    {
        OnPropertyChanged(nameof(LatestVersionText));
        OnPropertyChanged(nameof(ReleaseTitle));
        OnPropertyChanged(nameof(ReleaseNotes));
        OnPropertyChanged(nameof(PublishedAtText));
        OnPropertyChanged(nameof(AssetSummary));
        OnPropertyChanged(nameof(CanDownloadAsset));
        OnPropertyChanged(nameof(TopBarButtonText));
        OnPropertyChanged(nameof(DialogTitle));
        OnPropertyChanged(nameof(DialogDescription));
    }

    partial void OnHasUpdateChanged(bool value)
    {
        OnPropertyChanged(nameof(DialogTitle));
        OnPropertyChanged(nameof(DialogDescription));
    }

    partial void OnShowUpdateIndicatorChanged(bool value) => IndicatorChanged?.Invoke();

    partial void OnIsDialogOpenChanged(bool value)
    {
        if (value)
        {
            return;
        }
        if (IsInstalling)
        {
            // Keep progress visible while preparing the updater and shutting down.
            Dispatcher.UIThread.Post(() => IsDialogOpen = true, DispatcherPriority.Input);
        }
        else if (IsDownloading)
        {
            UiFeedback.Info("更新正在后台下载", "可随时点击顶栏的更新进度按钮重新打开弹窗。");
        }
    }

    /// <summary>Cleans old staging files and triggers a non-blocking check if auto-check is enabled.</summary>
    public async Task StartUpAsync()
    {
        if (_startupCheckStarted)
        {
            return;
        }
        _startupCheckStarted = true;

        await Task.Run(_updates.CleanupOldUpdateFiles);

        if (!AutoCheckUpdates)
        {
            return;
        }

        // Let the first frame settle before hitting the network.
        await Task.Delay(TimeSpan.FromSeconds(2));
        await CheckInternalAsync(silent: true);
    }

    [RelayCommand]
    private Task CheckForUpdatesAsync() => CheckInternalAsync(silent: false);

    [RelayCommand]
    private void OpenDialog()
    {
        ErrorMessage = null;
        IsDialogOpen = true;
    }

    [RelayCommand]
    private void CloseDialog()
    {
        if (IsInstalling)
        {
            return;
        }
        IsDialogOpen = false;
    }

    [RelayCommand]
    private async Task DownloadAndInstallAsync()
    {
        if (AvailableRelease is not { } release || IsBusy)
        {
            return;
        }
        if (release.Asset is null)
        {
            OpenReleasePage();
            return;
        }

        ErrorMessage = null;
        DownloadProgress = 0;
        DownloadLabel = $"正在下载 {release.Asset.Name}...";
        DownloadDetailText = "正在连接 Gitee Release...";
        IsDownloading = true;

        _downloadCts?.Dispose();
        _downloadCts = new CancellationTokenSource();
        var ct = _downloadCts.Token;

        var progress = new Progress<UpdateDownloadProgress>(p =>
        {
            DownloadProgress = p.Percentage;
            var downloadedText = ImageLoader.FormatBytes(p.BytesDownloaded);
            var totalText = p.TotalBytes is > 0 ? $" / {ImageLoader.FormatBytes(p.TotalBytes.Value)}" : string.Empty;
            var speedText = p.BytesPerSecond >= 1024 ? $" · {ImageLoader.FormatBytes((long)p.BytesPerSecond)}/s" : string.Empty;
            DownloadDetailText = $"{downloadedText}{totalText}{speedText}";
        });

        try
        {
            var filePath = await _updates.DownloadUpdateAsync(release, progress, ct);
            DownloadedFilePath = filePath;

            IsDownloading = false;
            IsInstalling = true;
            DownloadProgress = 100;
            DownloadLabel = "正在解压并准备重启安装...";
            DownloadDetailText = "即将自动退出当前程序，完成文件替换后重新启动。";

            await _updates.PrepareAndLaunchUpdaterAsync(release, filePath, CancellationToken.None);

            // Cleanly close the desktop app so the updater script can replace locked binaries.
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.Shutdown();
            }
            else
            {
                Environment.Exit(0);
            }
        }
        catch (OperationCanceledException)
        {
            IsDownloading = false;
            IsInstalling = false;
            DownloadDetailText = string.Empty;
            UiFeedback.Info("已取消下载", "稍后可随时重新开始更新。");
        }
        catch (Exception ex)
        {
            IsDownloading = false;
            IsInstalling = false;
            ErrorMessage = ex.Message;
            UiFeedback.Error("自动更新失败", ex.Message);
        }
        finally
        {
            _downloadCts?.Dispose();
            _downloadCts = null;
        }
    }

    [RelayCommand]
    private void CancelDownload()
    {
        _downloadCts?.Cancel();
    }

    [RelayCommand]
    private void SkipVersion()
    {
        if (AvailableRelease is null)
        {
            return;
        }
        AppSettings.Current.SkippedUpdateVersion = AvailableRelease.Version.ToString();
        AppSettings.Current.Save();
        ShowUpdateIndicator = false;
        IsDialogOpen = false;
        UiFeedback.Info("已跳过此版本", $"启动时将不再提醒 {LatestVersionText}，你仍可在设置页手动更新。");
    }

    [RelayCommand]
    private void OpenReleasePage()
    {
        var url = AvailableRelease?.HtmlUrl ?? _updates.ReleasesPageUrl;
        OpenShellTarget(url, "无法打开 Gitee Release 页面");
    }

    [RelayCommand]
    private void OpenUpdatesFolder()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.UpdatesDirectory);
            var start = OperatingSystem.IsWindows()
                ? new ProcessStartInfo("explorer.exe", $"\"{AppPaths.UpdatesDirectory}\"") { UseShellExecute = true }
                : new ProcessStartInfo(AppPaths.UpdatesDirectory) { UseShellExecute = true };
            Process.Start(start);
        }
        catch (Exception ex)
        {
            UiFeedback.Error("无法打开更新目录", ex.Message);
        }
    }

    private async Task CheckInternalAsync(bool silent)
    {
        if (IsBusy)
        {
            return;
        }

        IsChecking = true;
        if (!silent)
        {
            ErrorMessage = null;
        }

        try
        {
            var result = await _updates.CheckForUpdatesAsync();
            LastCheckedText = $"上次检查：{result.CheckedAt:HH:mm:ss}";

            if (result.HasUpdate && result.LatestRelease is { } release)
            {
                AvailableRelease = release;
                HasUpdate = true;
                StatusText = $"发现新版本 {release.Version.DisplayTag}（当前 {result.CurrentVersion.DisplayTag}）";

                var isSkipped = string.Equals(
                    AppSettings.Current.SkippedUpdateVersion,
                    release.Version.ToString(),
                    StringComparison.OrdinalIgnoreCase);

                if (silent && isSkipped)
                {
                    ShowUpdateIndicator = false;
                }
                else
                {
                    ShowUpdateIndicator = true;
                    if (silent)
                    {
                        UiFeedback.Info(
                            $"发现新版本 {release.Version.DisplayTag}",
                            "点击顶栏更新按钮或前往「设置」查看更新内容并升级。");
                    }
                    else
                    {
                        IsDialogOpen = true;
                    }
                }
            }
            else
            {
                AvailableRelease = result.LatestRelease;
                HasUpdate = false;
                ShowUpdateIndicator = false;
                StatusText = result.LatestRelease is null
                    ? "Gitee 仓库暂未发布 Release"
                    : $"当前已是最新版本（{result.CurrentVersion.DisplayTag}）";

                if (!silent)
                {
                    UiFeedback.Success("已是最新版本", $"当前版本 {result.CurrentVersion.DisplayTag} 无需更新。");
                }
            }
        }
        catch (Exception ex)
        {
            if (!silent)
            {
                ErrorMessage = ex.Message;
                StatusText = "检查更新失败";
                UiFeedback.Error("检查更新失败", ex.Message);
            }
        }
        finally
        {
            IsChecking = false;
        }
    }

    private void NotifyBusyState()
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(IsProgressVisible));
    }

    private static void OpenShellTarget(string target, string errorTitle)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            UiFeedback.Error(errorTitle, ex.Message);
        }
    }
}
