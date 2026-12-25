using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;
using SasCodeHub.Data;
using SasCodeHub.Models;

namespace SasCodeHub.Services;

/// <summary>
/// Auto-updater backed by Gitee Releases API v5 (<c>https://gitee.com/api/v5/repos/{owner}/{repo}/releases</c>).
/// Supports <c>.zip</c>, <c>.7z</c> (via 7-Zip or Windows 11 built-in <c>tar.exe</c>), standalone <c>.exe</c>
/// and installer packages, and uses a UTF-8 PowerShell script to swap locked binaries safely after exit.
/// </summary>
public sealed class GiteeUpdateService : IUpdateService, IDisposable
{
    public const string DefaultOwner = "zhi_xu";
    public const string DefaultRepo = "SasCodeHub";
    public const string RepoOverrideVariable = "SASCODEHUB_GITEE_REPO";

    private static readonly TimeSpan ApiTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(15);

    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly string _updatesRoot;

    public GiteeUpdateService(
        string? owner = null,
        string? repo = null,
        string? updatesRoot = null,
        HttpClient? httpClient = null)
    {
        (RepositoryOwner, RepositoryName) = ResolveRepository(owner, repo);
        CurrentVersion = ReadCurrentVersion();
        _updatesRoot = string.IsNullOrWhiteSpace(updatesRoot) ? AppPaths.UpdatesDirectory : Path.GetFullPath(updatesRoot);

        if (httpClient is not null)
        {
            _http = httpClient;
            _ownsHttp = false;
        }
        else
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
                AllowAutoRedirect = true
            };
            _http = new HttpClient(handler)
            {
                Timeout = Timeout.InfiniteTimeSpan
            };
            _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("SasCodeHub", CurrentVersion.ToString()));
            _http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            _ownsHttp = true;
        }
    }

    public AppVersion CurrentVersion { get; }

    public string RepositoryOwner { get; }

    public string RepositoryName { get; }

    public string ReleasesPageUrl => $"https://gitee.com/{RepositoryOwner}/{RepositoryName}/releases";

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(ApiTimeout);
        var ct = timeoutCts.Token;

        try
        {
            var release = await FetchLatestReleaseAsync(ct).ConfigureAwait(false);
            var hasUpdate = release is not null && release.Version > CurrentVersion;
            return new UpdateCheckResult(CurrentVersion, release, hasUpdate, DateTimeOffset.Now);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new InvalidOperationException("连接 Gitee 检查更新超时，请检查网络或代理设置后重试。");
        }
        catch (HttpRequestException ex)
        {
            throw new InvalidOperationException($"无法连接到 Gitee Release 服务：{ex.Message}", ex);
        }
    }

    public async Task<string> DownloadUpdateAsync(
        UpdateRelease release,
        IProgress<UpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (release.Asset is not { DownloadUrl.Length: > 0 } asset)
        {
            throw new InvalidOperationException("该版本未附带可下载的 Windows 程序包，请前往 Gitee Release 页面手动下载。");
        }
        if (!Uri.TryCreate(asset.DownloadUrl, UriKind.Absolute, out var downloadUri) ||
            !string.Equals(downloadUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("更新包下载地址不是有效的 HTTPS 链接，已中止下载。");
        }

        var safeTag = SanitizePathSegment(release.TagName);
        var safeFileName = SanitizeFileName(asset.Name);
        var targetDir = Path.Combine(_updatesRoot, safeTag);
        Directory.CreateDirectory(targetDir);

        var finalPath = Path.Combine(targetDir, safeFileName);
        var partPath = finalPath + ".part";
        var expectedSha256 = TryExtractExpectedSha256(release.Body, asset.Name);

        if (File.Exists(finalPath))
        {
            var existingLength = new FileInfo(finalPath).Length;
            var sizeMatches = existingLength > 0 && (asset.Size is null or <= 0 || existingLength == asset.Size.Value);
            if (sizeMatches && (expectedSha256 is null || await VerifyFileSha256Async(finalPath, expectedSha256, cancellationToken).ConfigureAwait(false)))
            {
                progress?.Report(new UpdateDownloadProgress(existingLength, existingLength, 100d, 0));
                return finalPath;
            }
            TryDeleteFile(finalPath);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(DownloadTimeout);
        var ct = timeoutCts.Token;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, asset.DownloadUrl);
            request.Headers.Accept.Clear();
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));

            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"下载更新包失败（HTTP {(int)response.StatusCode}）。");
            }

            var totalBytes = response.Content.Headers.ContentLength ?? asset.Size;
            await using var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using (var destination = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[65536];
                long downloaded = 0;
                var watch = Stopwatch.StartNew();
                var lastReportMs = -200L;

                while (true)
                {
                    var read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false);
                    if (read <= 0)
                    {
                        break;
                    }
                    await destination.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    downloaded += read;

                    var elapsedMs = watch.ElapsedMilliseconds;
                    if (elapsedMs - lastReportMs >= 120)
                    {
                        lastReportMs = elapsedMs;
                        progress?.Report(CreateProgress(downloaded, totalBytes, watch.Elapsed.TotalSeconds));
                    }
                }

                await destination.FlushAsync(ct).ConfigureAwait(false);

                if (downloaded == 0)
                {
                    throw new InvalidOperationException("下载到的更新包为空，请重试或前往 Gitee 手动下载。");
                }
                if (totalBytes is > 0 && downloaded < totalBytes.Value)
                {
                    throw new InvalidOperationException("更新包下载不完整，请检查网络连接后重试。");
                }

                progress?.Report(CreateProgress(downloaded, totalBytes ?? downloaded, watch.Elapsed.TotalSeconds));
            }

            if (expectedSha256 is not null && !await VerifyFileSha256Async(partPath, expectedSha256, ct).ConfigureAwait(false))
            {
                throw new InvalidOperationException("更新包 SHA-256 校验未通过，文件可能已损坏或被篡改，已中止安装。");
            }

            File.Move(partPath, finalPath, overwrite: true);
            return finalPath;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            TryDeleteFile(partPath);
            throw;
        }
        catch (OperationCanceledException)
        {
            TryDeleteFile(partPath);
            throw new InvalidOperationException("下载更新包超时，请稍后重试或前往 Gitee 手动下载。");
        }
        catch
        {
            TryDeleteFile(partPath);
            throw;
        }
    }

    public async Task PrepareAndLaunchUpdaterAsync(
        UpdateRelease release,
        string downloadedFilePath,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(downloadedFilePath))
        {
            throw new FileNotFoundException("找不到已下载的更新文件。", downloadedFilePath);
        }

        var format = release.Asset?.Format ?? ClassifyAssetFormat(Path.GetFileName(downloadedFilePath));

        // Installers (.msi or *setup*.exe) run directly and handle their own file replacement.
        if (format == UpdateAssetFormat.Installer)
        {
            SqliteConnection.ClearAllPools();
            Process.Start(new ProcessStartInfo(downloadedFilePath) { UseShellExecute = true });
            return;
        }

        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("当前仅支持在 Windows 上自动替换并重启，请前往下载目录手动解压更新。");
        }

        var currentExePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExePath) || !File.Exists(currentExePath))
        {
            throw new InvalidOperationException("无法定位当前程序路径，请前往更新目录手动替换。");
        }

        var exeName = Path.GetFileName(currentExePath);
        if (exeName.Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("当前正通过 dotnet CLI 调试运行，无法自动覆盖主程序；请使用已发布的 SasCodeHub.exe 或手动解压更新包。");
        }

        var targetDir = Path.GetDirectoryName(currentExePath) ?? AppContext.BaseDirectory;
        var stagingRoot = Path.Combine(_updatesRoot, $"stage-{SanitizePathSegment(release.TagName)}-{DateTime.Now:yyyyMMddHHmmss}");
        Directory.CreateDirectory(stagingRoot);

        string payloadDir;
        if (format == UpdateAssetFormat.StandaloneExecutable)
        {
            payloadDir = Path.Combine(stagingRoot, "payload");
            Directory.CreateDirectory(payloadDir);
            File.Copy(downloadedFilePath, Path.Combine(payloadDir, exeName), overwrite: true);
        }
        else
        {
            var extractDir = Path.Combine(stagingRoot, "extracted");
            Directory.CreateDirectory(extractDir);
            await ExtractArchiveAsync(downloadedFilePath, extractDir, format, cancellationToken).ConfigureAwait(false);
            payloadDir = ResolvePayloadDirectory(extractDir, exeName)
                ?? throw new InvalidOperationException($"更新包中未找到 {exeName}，已取消安装以保护当前程序。");
        }

        var scriptPath = Path.Combine(_updatesRoot, "apply-update.ps1");
        var backupDir = Path.Combine(stagingRoot, "backup");
        var logPath = Path.Combine(_updatesRoot, "update.log");
        await WriteUpdaterScriptAsync(scriptPath, cancellationToken).ConfigureAwait(false);

        SqliteConnection.ClearAllPools();
        LaunchUpdaterScript(
            scriptPath,
            Environment.ProcessId,
            payloadDir,
            targetDir,
            currentExePath,
            backupDir,
            stagingRoot,
            logPath,
            needsElevation: !CanWriteToDirectory(targetDir));
    }

    public void CleanupOldUpdateFiles()
    {
        try
        {
            if (!Directory.Exists(_updatesRoot))
            {
                return;
            }

            foreach (var dir in Directory.EnumerateDirectories(_updatesRoot))
            {
                var name = Path.GetFileName(dir);
                if (name.StartsWith("stage-", StringComparison.OrdinalIgnoreCase))
                {
                    TryDeleteDirectory(dir);
                    continue;
                }

                // Remove cached download folders for releases already installed (version <= CurrentVersion).
                if (AppVersion.TryParse(name, out var dirVersion) && dirVersion <= CurrentVersion)
                {
                    TryDeleteDirectory(dir);
                }
            }
        }
        catch
        {
            // Cleanup is best-effort and must never interfere with startup.
        }
    }

    public void Dispose()
    {
        if (_ownsHttp)
        {
            _http.Dispose();
        }
    }

    internal static UpdateRelease? MapRelease(GiteeReleaseDto? dto, string owner, string repo)
    {
        if (dto is null || string.IsNullOrWhiteSpace(dto.TagName))
        {
            return null;
        }
        if (!AppVersion.TryParse(dto.TagName, out var version))
        {
            return null;
        }

        var tag = dto.TagName.Trim();
        var title = string.IsNullOrWhiteSpace(dto.Name) ? version.DisplayTag : dto.Name.Trim();
        var body = dto.Body?.Trim() ?? string.Empty;
        var htmlUrl = $"https://gitee.com/{owner}/{repo}/releases/tag/{Uri.EscapeDataString(tag)}";
        var asset = SelectBestAsset(dto.Assets);

        return new UpdateRelease(
            TagName: tag,
            Version: version,
            Title: title,
            Body: body,
            PublishedAt: dto.CreatedAt,
            HtmlUrl: htmlUrl,
            IsPrerelease: dto.Prerelease || version.IsPrerelease,
            Asset: asset);
    }

    internal static UpdateAsset? SelectBestAsset(IReadOnlyList<GiteeReleaseAssetDto>? assets)
    {
        if (assets is null || assets.Count == 0)
        {
            return null;
        }

        UpdateAsset? best = null;
        var bestScore = int.MinValue;

        foreach (var item in assets)
        {
            if (string.IsNullOrWhiteSpace(item.BrowserDownloadUrl))
            {
                continue;
            }

            var url = item.BrowserDownloadUrl.Trim();
            // Skip Gitee's auto-generated repository source archives.
            if (url.Contains("/repository/archive/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var name = ResolveAssetFileName(item.Name, url);
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var format = ClassifyAssetFormat(name);
            var score = ScoreAsset(name, format);
            if (score > bestScore)
            {
                bestScore = score;
                best = new UpdateAsset(name, url, item.Size, format);
            }
        }

        return best;
    }

    internal static UpdateAssetFormat ClassifyAssetFormat(string fileName)
    {
        var ext = Path.GetExtension(fileName);
        if (ext.Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            return UpdateAssetFormat.Zip;
        }
        if (ext.Equals(".7z", StringComparison.OrdinalIgnoreCase))
        {
            return UpdateAssetFormat.SevenZip;
        }
        if (ext.Equals(".msi", StringComparison.OrdinalIgnoreCase))
        {
            return UpdateAssetFormat.Installer;
        }
        if (ext.Equals(".exe", StringComparison.OrdinalIgnoreCase))
        {
            if (fileName.Contains("setup", StringComparison.OrdinalIgnoreCase) ||
                fileName.Contains("install", StringComparison.OrdinalIgnoreCase))
            {
                return UpdateAssetFormat.Installer;
            }
            return UpdateAssetFormat.StandaloneExecutable;
        }
        return UpdateAssetFormat.Unknown;
    }

    internal static string? ResolvePayloadDirectory(string extractDir, string expectedExeName)
    {
        var direct = Path.Combine(extractDir, expectedExeName);
        if (File.Exists(direct))
        {
            return extractDir;
        }

        foreach (var match in Directory.EnumerateFiles(extractDir, expectedExeName, SearchOption.AllDirectories))
        {
            return Path.GetDirectoryName(match);
        }

        return null;
    }

    internal static async Task ExtractArchiveAsync(
        string archivePath,
        string extractDir,
        UpdateAssetFormat format,
        CancellationToken cancellationToken)
    {
        switch (format)
        {
            case UpdateAssetFormat.Zip:
                await Task.Run(() => ExtractZipSafely(archivePath, extractDir), cancellationToken).ConfigureAwait(false);
                return;

            case UpdateAssetFormat.SevenZip:
                await ExtractSevenZipAsync(archivePath, extractDir, cancellationToken).ConfigureAwait(false);
                return;

            default:
                throw new InvalidOperationException($"不支持自动解压此更新包格式（{Path.GetExtension(archivePath)}），请打开更新目录手动安装。");
        }
    }

    private async Task<UpdateRelease?> FetchLatestReleaseAsync(CancellationToken cancellationToken)
    {
        var latestUrl = $"https://gitee.com/api/v5/repos/{RepositoryOwner}/{RepositoryName}/releases/latest";
        using var latestResponse = await _http.GetAsync(latestUrl, cancellationToken).ConfigureAwait(false);

        if (latestResponse.IsSuccessStatusCode)
        {
            await using var stream = await latestResponse.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            var dto = await JsonSerializer.DeserializeAsync(stream, GiteeReleaseJsonContext.Default.GiteeReleaseDto, cancellationToken)
                .ConfigureAwait(false);
            var mapped = MapRelease(dto, RepositoryOwner, RepositoryName);
            if (mapped is not null && !mapped.IsPrerelease)
            {
                return mapped;
            }
        }
        else if (latestResponse.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
        {
            throw new InvalidOperationException("Gitee API 请求受限，请稍后再试。");
        }
        else if (latestResponse.StatusCode != HttpStatusCode.NotFound)
        {
            throw new InvalidOperationException($"检查更新失败（Gitee 返回 HTTP {(int)latestResponse.StatusCode}）。");
        }

        // Fallback to the releases list in case /releases/latest returns 404.
        var listUrl = $"https://gitee.com/api/v5/repos/{RepositoryOwner}/{RepositoryName}/releases?page=1&per_page=10&direction=desc";
        using var listResponse = await _http.GetAsync(listUrl, cancellationToken).ConfigureAwait(false);
        if (listResponse.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
        if (!listResponse.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"获取 Gitee Release 列表失败（HTTP {(int)listResponse.StatusCode}）。");
        }

        await using var listStream = await listResponse.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var list = await JsonSerializer.DeserializeAsync(listStream, GiteeReleaseJsonContext.Default.ListGiteeReleaseDto, cancellationToken)
            .ConfigureAwait(false);
        if (list is null || list.Count == 0)
        {
            return null;
        }

        UpdateRelease? newest = null;
        foreach (var item in list)
        {
            var mapped = MapRelease(item, RepositoryOwner, RepositoryName);
            if (mapped is null || mapped.IsPrerelease)
            {
                continue;
            }
            if (newest is null || mapped.Version > newest.Version)
            {
                newest = mapped;
            }
        }
        return newest;
    }

    private static void ExtractZipSafely(string archivePath, string extractDir)
    {
        var fullRoot = Path.GetFullPath(extractDir);
        if (!fullRoot.EndsWith(Path.DirectorySeparatorChar))
        {
            fullRoot += Path.DirectorySeparatorChar;
        }

        using var archive = ZipFile.OpenRead(archivePath);
        foreach (var entry in archive.Entries)
        {
            var destination = Path.GetFullPath(Path.Combine(fullRoot, entry.FullName));
            if (!destination.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("更新压缩包包含非法路径，已中止解压。");
            }

            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(destination);
                continue;
            }

            var parent = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }
            entry.ExtractToFile(destination, overwrite: true);
        }
    }

    private static async Task ExtractSevenZipAsync(string archivePath, string extractDir, CancellationToken cancellationToken)
    {
        // Prefer 7-Zip if installed; otherwise use Windows 11's built-in libarchive tar.exe.
        var sevenZipExe = FindSevenZipExecutable();
        if (sevenZipExe is not null)
        {
            var (code, stderr) = await RunToolAsync(
                sevenZipExe,
                ["x", archivePath, $"-o{extractDir}", "-y"],
                cancellationToken).ConfigureAwait(false);
            if (code == 0 && HasExtractedFiles(extractDir))
            {
                return;
            }
            if (!string.IsNullOrWhiteSpace(stderr))
            {
                throw new InvalidOperationException($"使用 7-Zip 解压更新包失败：{stderr.Trim()}");
            }
        }

        var tarExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "tar.exe");
        if (File.Exists(tarExe))
        {
            var (code, stderr) = await RunToolAsync(
                tarExe,
                ["-xf", archivePath, "-C", extractDir],
                cancellationToken).ConfigureAwait(false);
            if (code == 0 && HasExtractedFiles(extractDir))
            {
                return;
            }
            throw new InvalidOperationException(
                $"无法自动解压 .7z 更新包（当前系统 tar 不支持 7z 或压缩包损坏）。" +
                $"你可以安装 7-Zip，或在更新目录中手动解压覆盖安装。{(string.IsNullOrWhiteSpace(stderr) ? string.Empty : $"\n详情：{stderr.Trim()}")}");
        }

        throw new InvalidOperationException("当前系统缺少 .7z 解压组件，请安装 7-Zip 或在更新目录中手动解压安装。");
    }

    private static string? FindSevenZipExecutable()
    {
        string[] candidates =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip", "7z.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "7-Zip", "7z.exe")
        ];
        foreach (var path in candidates)
        {
            if (File.Exists(path))
            {
                return path;
            }
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(pathEnv))
        {
            foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                var candidate = Path.Combine(dir.Trim(), "7z.exe");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }
        return null;
    }

    private static async Task<(int ExitCode, string StdErr)> RunToolAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var arg in arguments)
        {
            startInfo.ArgumentList.Add(arg);
        }

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"无法启动解压工具 {Path.GetFileName(fileName)}。");
        var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
        var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        _ = await stdoutTask.ConfigureAwait(false);
        var stderr = await stderrTask.ConfigureAwait(false);
        return (process.ExitCode, stderr);
    }

    private static bool HasExtractedFiles(string dir) =>
        Directory.Exists(dir) && Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Any();

    private static async Task WriteUpdaterScriptAsync(string scriptPath, CancellationToken cancellationToken)
    {
        const string script = """
            param(
                [int]$ProcessId,
                [string]$SourceDir,
                [string]$TargetDir,
                [string]$ExePath,
                [string]$BackupDir,
                [string]$StageDir,
                [string]$LogPath
            )

            $ErrorActionPreference = 'Stop'

            function Write-Log([string]$Message) {
                $line = "[{0}] {1}" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Message
                Add-Content -Path $LogPath -Value $line -Encoding UTF8 -ErrorAction SilentlyContinue
            }

            try {
                Write-Log "Updater started for PID=$ProcessId"
                Write-Log "SourceDir=$SourceDir"
                Write-Log "TargetDir=$TargetDir"

                # Wait for the running app process to exit and release file handles.
                $deadline = (Get-Date).AddSeconds(30)
                while ((Get-Date) -lt $deadline) {
                    if (-not (Get-Process -Id $ProcessId -ErrorAction SilentlyContinue)) {
                        break
                    }
                    Start-Sleep -Milliseconds 250
                }
                Start-Sleep -Milliseconds 500

                New-Item -ItemType Directory -Path $BackupDir -Force | Out-Null
                $sourceRoot = (Resolve-Path -LiteralPath $SourceDir).Path.TrimEnd('\')
                $files = Get-ChildItem -LiteralPath $sourceRoot -Recurse -File
                $backedUp = New-Object System.Collections.Generic.List[string]

                try {
                    foreach ($file in $files) {
                        $relative = $file.FullName.Substring($sourceRoot.Length).TrimStart('\')
                        $destPath = Join-Path $TargetDir $relative
                        $destDir = Split-Path -Path $destPath -Parent
                        if (-not (Test-Path -LiteralPath $destDir)) {
                            New-Item -ItemType Directory -Path $destDir -Force | Out-Null
                        }

                        if (Test-Path -LiteralPath $destPath) {
                            $backupPath = Join-Path $BackupDir $relative
                            $backupParent = Split-Path -Path $backupPath -Parent
                            if (-not (Test-Path -LiteralPath $backupParent)) {
                                New-Item -ItemType Directory -Path $backupParent -Force | Out-Null
                            }
                            Copy-Item -LiteralPath $destPath -Destination $backupPath -Force
                            $backedUp.Add($relative)
                        }

                        $copied = $false
                        for ($attempt = 1; $attempt -le 15; $attempt++) {
                            try {
                                Copy-Item -LiteralPath $file.FullName -Destination $destPath -Force
                                $copied = $true
                                break
                            } catch {
                                if ($attempt -eq 15) {
                                    throw
                                }
                                Start-Sleep -Milliseconds 400
                            }
                        }
                        if (-not $copied) {
                            throw "Failed to copy $relative"
                        }
                    }
                    Write-Log "Copied $($files.Count) files successfully."
                } catch {
                    Write-Log "Copy failed: $($_.Exception.Message). Rolling back..."
                    foreach ($relative in $backedUp) {
                        $backupPath = Join-Path $BackupDir $relative
                        $destPath = Join-Path $TargetDir $relative
                        if (Test-Path -LiteralPath $backupPath) {
                            Copy-Item -LiteralPath $backupPath -Destination $destPath -Force -ErrorAction SilentlyContinue
                        }
                    }
                    throw
                }

                Write-Log "Relaunching $ExePath"
                Start-Process -FilePath $ExePath -WorkingDirectory $TargetDir

                Start-Sleep -Milliseconds 500
                if (Test-Path -LiteralPath $StageDir) {
                    Remove-Item -LiteralPath $StageDir -Recurse -Force -ErrorAction SilentlyContinue
                }
                Write-Log "Update completed."
            } catch {
                Write-Log "Update failed: $($_.Exception.Message)"
                if (Test-Path -LiteralPath $ExePath) {
                    Start-Process -FilePath $ExePath -WorkingDirectory $TargetDir -ErrorAction SilentlyContinue
                }
                exit 1
            }
            """;

        var dir = Path.GetDirectoryName(scriptPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
        // UTF-8 BOM ensures Windows PowerShell 5.1 decodes non-ASCII paths properly.
        await File.WriteAllTextAsync(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), cancellationToken)
            .ConfigureAwait(false);
    }

    private static void LaunchUpdaterScript(
        string scriptPath,
        int processId,
        string sourceDir,
        string targetDir,
        string exePath,
        string backupDir,
        string stageDir,
        string logPath,
        bool needsElevation)
    {
        string[] argTokens =
        [
            "-NoProfile",
            "-ExecutionPolicy", "Bypass",
            "-WindowStyle", "Hidden",
            "-File", scriptPath,
            "-ProcessId", processId.ToString(),
            "-SourceDir", sourceDir,
            "-TargetDir", targetDir,
            "-ExePath", exePath,
            "-BackupDir", backupDir,
            "-StageDir", stageDir,
            "-LogPath", logPath
        ];

        ProcessStartInfo startInfo;
        if (needsElevation)
        {
            var args = string.Join(' ', argTokens.Select(QuoteArg));
            startInfo = new ProcessStartInfo("powershell.exe", args)
            {
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                Verb = "runas"
            };
        }
        else
        {
            startInfo = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            foreach (var token in argTokens)
            {
                startInfo.ArgumentList.Add(token);
            }
        }

        Process.Start(startInfo);
    }

    private static bool CanWriteToDirectory(string directory)
    {
        try
        {
            var probe = Path.Combine(directory, $".update-write-test-{Guid.NewGuid():N}.tmp");
            using (File.Create(probe))
            {
            }
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string QuoteArg(string value)
    {
        if (value.Length == 0)
        {
            return "\"\"";
        }
        if (!value.Contains(' ') && !value.Contains('\t') && !value.Contains('"') && !value.EndsWith('\\'))
        {
            return value;
        }

        var sb = new StringBuilder(value.Length + 4);
        sb.Append('"');
        var backslashes = 0;
        foreach (var ch in value)
        {
            if (ch == '\\')
            {
                backslashes++;
            }
            else if (ch == '"')
            {
                sb.Append('\\', backslashes * 2 + 1);
                sb.Append('"');
                backslashes = 0;
            }
            else
            {
                if (backslashes > 0)
                {
                    sb.Append('\\', backslashes);
                    backslashes = 0;
                }
                sb.Append(ch);
            }
        }
        if (backslashes > 0)
        {
            sb.Append('\\', backslashes * 2);
        }
        sb.Append('"');
        return sb.ToString();
    }

    private static UpdateDownloadProgress CreateProgress(long downloaded, long? totalBytes, double elapsedSeconds)
    {
        var speed = elapsedSeconds > 0.05 ? downloaded / elapsedSeconds : 0;
        var percentage = totalBytes is > 0
            ? Math.Clamp(downloaded * 100d / totalBytes.Value, 0d, 100d)
            : 0d;
        return new UpdateDownloadProgress(downloaded, totalBytes, percentage, speed);
    }

    private static int ScoreAsset(string name, UpdateAssetFormat format)
    {
        var score = format switch
        {
            UpdateAssetFormat.Zip => 100,
            UpdateAssetFormat.SevenZip => 90,
            UpdateAssetFormat.Installer => 70,
            UpdateAssetFormat.StandaloneExecutable => 60,
            _ => 10
        };

        if (name.Contains("SasCodeHub", StringComparison.OrdinalIgnoreCase))
        {
            score += 10;
        }
        if (name.Contains("win", StringComparison.OrdinalIgnoreCase) || name.Contains("x64", StringComparison.OrdinalIgnoreCase))
        {
            score += 5;
        }
        if (name.Contains("linux", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("macos", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("osx", StringComparison.OrdinalIgnoreCase))
        {
            score -= 80;
        }
        return score;
    }

    private static string? ResolveAssetFileName(string? declaredName, string url)
    {
        if (!string.IsNullOrWhiteSpace(declaredName))
        {
            return declaredName.Trim();
        }
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            var segment = Path.GetFileName(uri.AbsolutePath);
            if (!string.IsNullOrWhiteSpace(segment))
            {
                return Uri.UnescapeDataString(segment);
            }
        }
        return null;
    }

    private static AppVersion ReadCurrentVersion()
    {
        var assembly = typeof(GiteeUpdateService).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (AppVersion.TryParse(informational, out var parsed))
        {
            return parsed;
        }
        var asmVersion = assembly.GetName().Version;
        if (asmVersion is not null)
        {
            return new AppVersion(asmVersion.Major, asmVersion.Minor, Math.Max(0, asmVersion.Build), Math.Max(0, asmVersion.Revision));
        }
        return new AppVersion(0, 0, 3);
    }

    internal static string? TryExtractExpectedSha256(string? releaseBody, string assetFileName)
    {
        if (string.IsNullOrWhiteSpace(releaseBody))
        {
            return null;
        }

        var escapedName = Regex.Escape(assetFileName);
        var namedMatch = Regex.Match(
            releaseBody,
            $@"(?:sha-?256[^\r\n]*?{escapedName}|{escapedName})[^\r\n]*?([0-9a-fA-F]{{64}})|([0-9a-fA-F]{{64}})\s+\*?{escapedName}",
            RegexOptions.IgnoreCase);
        if (namedMatch.Success)
        {
            return (namedMatch.Groups[1].Success ? namedMatch.Groups[1].Value : namedMatch.Groups[2].Value).ToLowerInvariant();
        }

        var genericMatch = Regex.Match(
            releaseBody,
            @"sha-?256\s*[:=]\s*`?([0-9a-fA-F]{64})`?",
            RegexOptions.IgnoreCase);
        return genericMatch.Success ? genericMatch.Groups[1].Value.ToLowerInvariant() : null;
    }

    private static async Task<bool> VerifyFileSha256Async(string filePath, string expectedHex, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        var actualHex = Convert.ToHexString(hash);
        return string.Equals(actualHex, expectedHex, StringComparison.OrdinalIgnoreCase);
    }

    private static (string Owner, string Repo) ResolveRepository(string? owner, string? repo)
    {
        if (!string.IsNullOrWhiteSpace(owner) && !string.IsNullOrWhiteSpace(repo))
        {
            return (owner.Trim(), repo.Trim());
        }

        var overrideValue = Environment.GetEnvironmentVariable(RepoOverrideVariable);
        if (!string.IsNullOrWhiteSpace(overrideValue))
        {
            var parts = overrideValue.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 2)
            {
                return (parts[0], parts[1]);
            }
        }

        return (DefaultOwner, DefaultRepo);
    }

    private static string SanitizePathSegment(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            sb.Append(Array.IndexOf(invalid, ch) >= 0 ? '_' : ch);
        }
        var result = sb.ToString().Trim();
        return string.IsNullOrEmpty(result) ? "release" : result;
    }

    private static string SanitizeFileName(string value)
    {
        var name = Path.GetFileName(value);
        return SanitizePathSegment(name);
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch
        {
        }
    }
}
