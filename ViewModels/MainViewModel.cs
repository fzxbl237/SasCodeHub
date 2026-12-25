using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SasCodeHub.Data;
using SasCodeHub.Models;
using SasCodeHub.Services;
using SasCodeHub.Settings;

namespace SasCodeHub.ViewModels;

/// <summary>The shell: sidebar navigation, the page shown, the image preview overlay and toast feedback.</summary>
public sealed partial class MainViewModel : ObservableObject
{
    public const string LibraryKey = "library";
    public const string FavoritesKey = "favorites";
    public const string UploadKey = "upload";
    public const string SettingsKey = "settings";

    private readonly IPostService _posts;
    private string _returnSection = LibraryKey;
    private string? _editingPostId;
    private bool _syncingSelection;
    private Action? _pendingDiscardAction;

    [ObservableProperty]
    private string _selectedKey = LibraryKey;

    [ObservableProperty]
    private ObservableObject? _currentPage;

    [ObservableProperty]
    private string _pageTitle = "代码仓库";

    [ObservableProperty]
    private string _pageSubtitle = "搜索、浏览并预览 SAS 代码与输出图表";

    [ObservableProperty]
    private string _libraryBadge = string.Empty;

    [ObservableProperty]
    private string _favoritesBadge = string.Empty;

    [ObservableProperty]
    private string _settingsBadge = string.Empty;

    [ObservableProperty]
    private PreviewViewModel? _preview;

    [ObservableProperty]
    private bool _isUnsavedDialogOpen;

    partial void OnIsUnsavedDialogOpenChanged(bool value)
    {
        if (!value)
        {
            _pendingDiscardAction = null;
        }
    }

    public string UnsavedDialogDescription => Upload.IsEditMode
        ? $"你正在编辑《{Upload.Title}》，离开后当前未保存的修改将会丢失。"
        : "当前表单中有尚未发布的代码、说明或图片，离开后这些内容将会丢失。";

    public MainViewModel(IPostService posts, IUpdateService updates)
    {
        _posts = posts;
        Update = new UpdateViewModel(updates);
        Library = new LibraryViewModel(posts, favoritesOnly: false);
        Favorites = new LibraryViewModel(posts, favoritesOnly: true);
        Upload = new UploadViewModel(posts);
        Settings = new SettingsViewModel(posts, Update);

        Library.PostRequested += OnPostRequested;
        Favorites.PostRequested += OnPostRequested;
        Library.FavoriteChanged += RefreshBadges;
        Favorites.FavoriteChanged += RefreshBadges;
        Library.CreateRequested += () => Navigate(UploadKey);
        Favorites.CreateRequested += () => Navigate(UploadKey);
        Upload.Saved += OnUploadSaved;
        Upload.Cancelled += OnUploadCancelled;
        Settings.DataChanged += OnDataChanged;
        Settings.WorkspaceChanged += RefreshWorkspaceBranding;
        Update.IndicatorChanged += RefreshUpdateBadge;

        CurrentPage = Library;
        RefreshBadges();
        RefreshUpdateBadge();
    }

    public UpdateViewModel Update { get; }

    public LibraryViewModel Library { get; }

    public LibraryViewModel Favorites { get; }

    public UploadViewModel Upload { get; }

    public SettingsViewModel Settings { get; }

    public bool IsPreviewOpen => Preview is not null;

    public bool HasUnsavedUploadChanges => ReferenceEquals(CurrentPage, Upload) && Upload.HasUnsavedChanges;

    public bool HasAnyModalOpen => IsPreviewOpen || Update.IsDialogOpen || IsUnsavedDialogOpen;

    public string DataFolder => AppPaths.DataDirectory;

    public string WorkspaceName => string.IsNullOrWhiteSpace(AppSettings.Current.WorkspaceName)
        ? "数据分析团队"
        : AppSettings.Current.WorkspaceName.Trim();

    public void RefreshWorkspaceBranding() => OnPropertyChanged(nameof(WorkspaceName));

    partial void OnPreviewChanged(PreviewViewModel? oldValue, PreviewViewModel? newValue)
    {
        OnPropertyChanged(nameof(IsPreviewOpen));
        DisposeDeferred(oldValue);
    }

    partial void OnCurrentPageChanged(ObservableObject? oldValue, ObservableObject? newValue)
    {
        if (oldValue is IDisposable disposable && !ReferenceEquals(oldValue, newValue))
        {
            DisposeDeferred(disposable);
        }
    }

    partial void OnSelectedKeyChanged(string value)
    {
        if (_syncingSelection || value is null)
        {
            return;
        }
        Navigate(value);
    }

    [RelayCommand]
    public void Navigate(string? key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return;
        }
        if (HasUnsavedUploadChanges)
        {
            SyncSelection(UploadKey);
            PromptDiscardChanges(() => NavigateCore(key));
            return;
        }
        NavigateCore(key);
    }

    private void NavigateCore(string? key)
    {
        switch (key)
        {
            case LibraryKey:
                _returnSection = LibraryKey;
                _editingPostId = null;
                Library.Refresh();
                ShowPage(Library, LibraryKey, "代码仓库", "搜索、浏览并预览 SAS 代码与输出图表");
                break;
            case FavoritesKey:
                _returnSection = FavoritesKey;
                _editingPostId = null;
                Favorites.Refresh();
                ShowPage(Favorites, FavoritesKey, "我的收藏", "常用 SAS 程序与图表，集中放在这里");
                break;
            case UploadKey:
                Upload.BeginCreate();
                _editingPostId = null;
                ShowPage(Upload, UploadKey, "上传代码", "发布 SAS 代码、分析说明与输出图表");
                break;
            case SettingsKey:
                _editingPostId = null;
                Settings.Refresh();
                ShowPage(Settings, SettingsKey, "设置", "外观、数据库文件与示例数据");
                break;
        }
    }

    public bool TryInterceptWindowClose(Action continueClose)
    {
        if (!HasUnsavedUploadChanges || Update.IsInstalling)
        {
            return false;
        }
        PromptDiscardChanges(continueClose);
        return true;
    }

    private void PromptDiscardChanges(Action action)
    {
        if (IsUnsavedDialogOpen)
        {
            return;
        }
        _pendingDiscardAction = action;
        OnPropertyChanged(nameof(UnsavedDialogDescription));
        IsUnsavedDialogOpen = true;
    }

    [RelayCommand]
    private void ConfirmDiscardChanges()
    {
        var action = _pendingDiscardAction;
        _pendingDiscardAction = null;
        IsUnsavedDialogOpen = false;
        Upload.MarkClean();
        action?.Invoke();
    }

    [RelayCommand]
    private void CancelDiscardChanges()
    {
        _pendingDiscardAction = null;
        IsUnsavedDialogOpen = false;
    }

    private void ShowPage(ObservableObject page, string key, string title, string subtitle)
    {
        Preview = null;
        CurrentPage = page;
        PageTitle = title;
        PageSubtitle = subtitle;
        if (SelectedKey != key)
        {
            _syncingSelection = true;
            SelectedKey = key;
            _syncingSelection = false;
        }
    }

    private void OnPostRequested(string postId, bool openPreview)
    {
        OpenDetail(postId, openPreview);
    }

    public void OpenDetail(string postId, bool openPreview = false, bool countView = true)
    {
        var detail = new DetailViewModel(_posts, postId, countView);
        if (!detail.Exists)
        {
            detail.Dispose();
            UiFeedback.Error("找不到这篇代码", "它可能已被删除。");
            OnDataChanged();
            NavigateCore(_returnSection);
            return;
        }

        detail.PreviewRequested += OnPreviewRequested;
        detail.BackRequested += () => NavigateCore(_returnSection);
        detail.EditRequested += OnEditRequested;
        detail.RelatedRequested += id => OpenDetail(id);
        detail.Deleted += OnDetailDeleted;
        detail.FavoriteChanged += OnFavoriteChanged;
        detail.TagRequested += OnTagRequested;

        if (SelectedKey is LibraryKey or FavoritesKey)
        {
            _returnSection = SelectedKey;
        }
        Preview = null;
        CurrentPage = detail;
        PageTitle = "代码详情";
        PageSubtitle = detail.Title;
        if (openPreview && detail.Images.Count > 0)
        {
            OnPreviewRequested(detail.Detail, 0);
        }
    }

    private void OnPreviewRequested(PostDetail detail, int startIndex)
    {
        var preview = new PreviewViewModel(detail, startIndex);
        preview.CloseRequested += () => Preview = null;
        Preview = preview;
    }

    private void OnEditRequested(DetailViewModel detail)
    {
        _editingPostId = detail.Post.Id;
        Upload.BeginEdit(detail.Detail);
        ShowPage(Upload, UploadKey, "编辑代码", $"修改《{detail.Title}》的代码、信息与输出图片");
    }

    private void OnUploadSaved(string postId, bool isNew)
    {
        _editingPostId = null;
        OnDataChanged();
        if (isNew)
        {
            _returnSection = LibraryKey;
        }
        OpenDetail(postId, openPreview: false, countView: false);
        SyncSelection(_returnSection);
        if (isNew)
        {
            PageSubtitle = CurrentPage is DetailViewModel detail ? detail.Title : PageSubtitle;
            UiFeedback.Success("代码已发布", "SAS 代码与输出图片已写入目录库和文档库。");
        }
        else
        {
            UiFeedback.Success("修改已保存", "代码、说明与输出图片已同步更新。");
        }
    }

    private void OnUploadCancelled()
    {
        if (HasUnsavedUploadChanges)
        {
            PromptDiscardChanges(ExecuteUploadCancel);
            return;
        }
        ExecuteUploadCancel();
    }

    private void ExecuteUploadCancel()
    {
        if (_editingPostId is { } id)
        {
            _editingPostId = null;
            OpenDetail(id, openPreview: false, countView: false);
            SyncSelection(_returnSection);
        }
        else
        {
            NavigateCore(_returnSection);
        }
    }

    private void SyncSelection(string key)
    {
        if (SelectedKey == key)
        {
            return;
        }
        _syncingSelection = true;
        SelectedKey = key;
        _syncingSelection = false;
    }

    private void OnDetailDeleted(DetailViewModel detail)
    {
        var wasFavorite = detail.IsFavorite;
        OnDataChanged();
        Navigate(SelectedKey is FavoritesKey && wasFavorite ? FavoritesKey : _returnSection);
    }

    private void OnFavoriteChanged()
    {
        RefreshBadges();
        Favorites.Refresh();
    }

    private void OnTagRequested(string tag)
    {
        var targetSection = _returnSection is FavoritesKey ? FavoritesKey : LibraryKey;
        NavigateCore(targetSection);
        if (targetSection == FavoritesKey)
        {
            Favorites.FilterByTag(tag);
        }
        else
        {
            Library.FilterByTag(tag);
        }
    }

    private void OnDataChanged()
    {
        Library.Refresh();
        Favorites.Refresh();
        RefreshBadges();
        Settings.Refresh();
    }

    private void RefreshBadges()
    {
        var stats = _posts.GetStats();
        LibraryBadge = stats.TotalPosts > 0 ? stats.TotalPosts.ToString() : string.Empty;
        FavoritesBadge = stats.TotalFavorites > 0 ? stats.TotalFavorites.ToString() : string.Empty;
    }

    private void RefreshUpdateBadge()
    {
        SettingsBadge = Update.ShowUpdateIndicator ? "新" : string.Empty;
    }

    public void StartAutoUpdateCheck()
    {
        _ = Update.StartUpAsync();
    }

    private static void DisposeDeferred(IDisposable? resource)
    {
        if (resource is null)
        {
            return;
        }
        Dispatcher.UIThread.Post(resource.Dispose, DispatcherPriority.Background);
    }
}
