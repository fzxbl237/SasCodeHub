using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SasCodeHub.Models;
using SasCodeHub.Services;
using SasCodeHub.Settings;
using TKCode.Arc;

namespace SasCodeHub.ViewModels;

/// <summary>Settings: appearance, accent, database file locations and demo-data maintenance.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IPostService _posts;
    private bool _syncing;

    [ObservableProperty]
    private string? _appearance;

    [ObservableProperty]
    private string? _accent;

    [ObservableProperty]
    private string _dataDirectory = string.Empty;

    [ObservableProperty]
    private string _sqlitePath = string.Empty;

    [ObservableProperty]
    private string _documentDbPath = string.Empty;

    [ObservableProperty]
    private string _sqliteSize = string.Empty;

    [ObservableProperty]
    private string _documentDbSize = string.Empty;

    [ObservableProperty]
    private string _sqliteSummary = string.Empty;

    [ObservableProperty]
    private string _documentSummary = string.Empty;

    [ObservableProperty]
    private string _totalSummary = string.Empty;

    [ObservableProperty]
    private bool _isResetDialogOpen;

    [ObservableProperty]
    private bool _isClearDialogOpen;

    [ObservableProperty]
    private string _defaultAuthor = string.Empty;

    [ObservableProperty]
    private string _workspaceName = string.Empty;

    [ObservableProperty]
    private string _exportEncoding = nameof(SasExportEncoding.Utf8Bom);

    [ObservableProperty]
    private bool _isArchiveBusy;

    public SettingsViewModel(IPostService posts, UpdateViewModel update)
    {
        _posts = posts;
        Update = update;
        _syncing = true;
        DefaultAuthor = AppSettings.Current.DefaultAuthor;
        WorkspaceName = AppSettings.Current.WorkspaceName;
        ExportEncoding = SasEncodingHelper.ParseSetting(AppSettings.Current.ExportEncoding).ToString();
        _syncing = false;
        ShowTheme(ArcTheme.State);
        ArcTheme.Manager.StateChanged += (_, e) => ShowTheme(e.NewState);
        Refresh();
    }

    public UpdateViewModel Update { get; }

    public event Action? DataChanged;

    public event Action? WorkspaceChanged;

    public IReadOnlyList<SelectOption> ExportEncodingOptions { get; } =
    [
        new(nameof(SasExportEncoding.Utf8Bom), "UTF-8（含 BOM，推荐）"),
        new(nameof(SasExportEncoding.Utf8), "UTF-8（无 BOM）"),
        new(nameof(SasExportEncoding.Gbk), "GBK / CP936（兼容旧版 SAS 9.4）")
    ];

    public IReadOnlyList<SelectOption> AccentOptions { get; } =
    [
        new(ArcAccentPreset.Neutral.ToString(), "中性灰"),
        new(ArcAccentPreset.Violet.ToString(), "紫罗兰"),
        new(ArcAccentPreset.Blue.ToString(), "蓝色"),
        new(ArcAccentPreset.Green.ToString(), "绿色"),
        new(ArcAccentPreset.Amber.ToString(), "琥珀色"),
        new(ArcAccentPreset.Orange.ToString(), "橙色"),
        new(ArcAccentPreset.Coral.ToString(), "珊瑚色"),
        new(ArcAccentPreset.Rose.ToString(), "玫瑰色")
    ];

    public string ResetDialogDescription => "当前所有代码与图片会被清空，并重新写入 6 篇示例 SAS 代码和 11 张输出图表。此操作无法撤销。";

    public string ClearDialogDescription => "目录库中的全部元数据、标签与文档库中的代码文档和输出图片都会被删除，且无法恢复。";

    public void Refresh()
    {
        var info = _posts.GetDatabaseInfo();
        DataDirectory = info.DataDirectory;
        SqlitePath = info.SqlitePath;
        DocumentDbPath = info.DocumentDbPath;
        SqliteSize = ImageLoader.FormatBytes(info.SqliteBytes);
        DocumentDbSize = ImageLoader.FormatBytes(info.DocumentDbBytes);
        SqliteSummary = $"{info.SqlitePosts} 条代码记录 · {info.SqliteTagRows} 行标签 · 搜索索引与统计";
        DocumentSummary = $"{info.DocumentCount} 份代码文档 · {info.ImageCount} 张图片 · 图片数据 {ImageLoader.FormatBytes(info.ImagePayloadBytes)}";
        TotalSummary = $"两个数据库合计占用 {ImageLoader.FormatBytes(info.SqliteBytes + info.DocumentDbBytes)}";
    }

    partial void OnAppearanceChanged(string? value)
    {
        if (_syncing || !Enum.TryParse<ArcAppearance>(value, out var appearance) || appearance == ArcTheme.State.Appearance)
        {
            return;
        }
        ArcTheme.Apply(t => t.Appearance(appearance));
    }

    partial void OnAccentChanged(string? value)
    {
        if (_syncing || !Enum.TryParse<ArcAccentPreset>(value, out var accent))
        {
            return;
        }
        ArcTheme.Apply(t => t.Accent(accent));
    }

    partial void OnDefaultAuthorChanged(string value)
    {
        if (_syncing)
        {
            return;
        }
        AppSettings.Current.DefaultAuthor = string.IsNullOrWhiteSpace(value) ? "数据分析师" : value.Trim();
        AppSettings.Current.Save();
    }

    partial void OnWorkspaceNameChanged(string value)
    {
        if (_syncing)
        {
            return;
        }
        AppSettings.Current.WorkspaceName = string.IsNullOrWhiteSpace(value) ? "数据分析团队" : value.Trim();
        AppSettings.Current.Save();
        WorkspaceChanged?.Invoke();
    }

    partial void OnExportEncodingChanged(string value)
    {
        if (_syncing || string.IsNullOrWhiteSpace(value))
        {
            return;
        }
        AppSettings.Current.ExportEncoding = SasEncodingHelper.ParseSetting(value).ToString();
        AppSettings.Current.Save();
    }

    public async Task ExportBackupAsync(string zipPath)
    {
        if (IsArchiveBusy)
        {
            return;
        }
        IsArchiveBusy = true;
        try
        {
            var encoding = SasEncodingHelper.ParseSetting(ExportEncoding);
            var count = await ArchiveService.ExportAllAsync(_posts, zipPath, encoding);
            UiFeedback.Success("仓库备份已导出", $"已导出 {count} 篇代码与全部输出图表到 {Path.GetFileName(zipPath)}。");
        }
        catch (Exception ex)
        {
            UiFeedback.Error("导出备份失败", ex.Message);
        }
        finally
        {
            IsArchiveBusy = false;
        }
    }

    public async Task ImportBackupAsync(string zipPath)
    {
        if (IsArchiveBusy)
        {
            return;
        }
        IsArchiveBusy = true;
        try
        {
            var result = await ArchiveService.ImportAsync(_posts, zipPath);
            Refresh();
            DataChanged?.Invoke();
            if (result.ImportedCount > 0)
            {
                var skippedText = result.SkippedCount > 0 ? $"，跳过 {result.SkippedCount} 篇重复或无效记录" : string.Empty;
                UiFeedback.Success("代码包导入完成", $"成功导入 {result.ImportedCount} 篇代码{skippedText}。");
            }
            else
            {
                UiFeedback.Info("没有新增代码", result.SkippedCount > 0 ? $"跳过 {result.SkippedCount} 篇已存在的重复代码。" : "代码包中未包含可导入的记录。");
            }
        }
        catch (Exception ex)
        {
            UiFeedback.Error("导入代码包失败", ex.Message);
        }
        finally
        {
            IsArchiveBusy = false;
        }
    }

    [RelayCommand]
    private void OpenResetDialog() => IsResetDialogOpen = true;

    [RelayCommand]
    private void OpenClearDialog() => IsClearDialogOpen = true;

    [RelayCommand]
    private void ResetDemoData()
    {
        try
        {
            _posts.ResetDemoData();
            Refresh();
            DataChanged?.Invoke();
            UiFeedback.Success("示例数据已恢复", "已重新载入 6 篇示例 SAS 代码与 11 张输出图表。");
        }
        catch (Exception ex)
        {
            UiFeedback.Error("恢复示例数据失败", ex.Message);
        }
    }

    [RelayCommand]
    private void ClearAllData()
    {
        try
        {
            _posts.ClearAll();
            Refresh();
            DataChanged?.Invoke();
            UiFeedback.Success("数据已清空", "目录库与文档库中的代码、标签和图片已全部移除。");
        }
        catch (Exception ex)
        {
            UiFeedback.Error("清空数据失败", ex.Message);
        }
    }

    private void ShowTheme(ArcThemeState state)
    {
        _syncing = true;
        Appearance = state.Appearance.ToString();
        Accent = AccentName(state.Accent);
        _syncing = false;
    }

    private static string? AccentName(Color? seed)
    {
        foreach (var preset in Enum.GetValues<ArcAccentPreset>())
        {
            if (seed == ArcPalette.GetSeed(preset))
            {
                return preset.ToString();
            }
        }
        return null;
    }
}
