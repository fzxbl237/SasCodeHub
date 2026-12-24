using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SasCodeHub.Models;
using SasCodeHub.Services;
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

    public SettingsViewModel(IPostService posts, UpdateViewModel update)
    {
        _posts = posts;
        Update = update;
        ShowTheme(ArcTheme.State);
        ArcTheme.Manager.StateChanged += (_, e) => ShowTheme(e.NewState);
        Refresh();
    }

    public UpdateViewModel Update { get; }

    public event Action? DataChanged;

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
