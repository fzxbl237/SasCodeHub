using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SasCodeHub.Models;
using SasCodeHub.Services;
using TKCode.Arc;

namespace SasCodeHub.ViewModels;

/// <summary>The library page. The same view model powers "代码仓库" and "我的收藏" with different filters.</summary>
public sealed partial class LibraryViewModel : ObservableObject
{
    private const string AllCategories = "全部分类";
    private readonly IPostService _posts;
    private readonly bool _favoritesOnly;
    private bool _syncing;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _selectedCategory = AllCategories;

    [ObservableProperty]
    private string _sortKey = PostSortKeys.Updated;

    [ObservableProperty]
    private bool _isEmpty;

    [ObservableProperty]
    private bool _hasCards;

    [ObservableProperty]
    private string _resultSummary = string.Empty;

    [ObservableProperty]
    private string _emptyTitle = "还没有 SAS 代码";

    [ObservableProperty]
    private string _emptyDescription = "上传第一份 SAS 程序与输出图表，开始建立团队代码库。";

    [ObservableProperty]
    private double _totalPosts;

    [ObservableProperty]
    private double _totalImages;

    [ObservableProperty]
    private double _totalFavorites;

    [ObservableProperty]
    private double _totalViews;

    [ObservableProperty]
    private string _postsContext = "已发布代码";

    [ObservableProperty]
    private string _imagesContext = "张输出图表";

    [ObservableProperty]
    private string _favoritesContext = "篇已收藏";

    [ObservableProperty]
    private string _viewsContext = "累计浏览次数";

    public LibraryViewModel(IPostService posts, bool favoritesOnly)
    {
        _posts = posts;
        _favoritesOnly = favoritesOnly;
        Refresh();
    }

    public ObservableCollection<PostCardViewModel> Cards { get; } = [];

    public ObservableCollection<SelectOption> CategoryOptions { get; } = [];

    public IReadOnlyList<SelectOption> SortOptions { get; } =
    [
        new(PostSortKeys.Updated, "最近更新"),
        new(PostSortKeys.Newest, "最新发布"),
        new(PostSortKeys.Views, "浏览最多"),
        new(PostSortKeys.Title, "标题 A–Z")
    ];

    public string Eyebrow => _favoritesOnly ? "FAVORITES" : "SAS CODE LIBRARY";

    public string Heading => _favoritesOnly ? "我的收藏" : "SAS 代码仓库";

    public string Subheading => _favoritesOnly
        ? "把常用的 SAS 程序收进来，随时查看代码与输出图表。"
        : "像博客一样管理 SAS 程序：上传代码与输出图表，按关键词搜索，一键预览统计结果。";

    public bool IsFavoritesOnly => _favoritesOnly;

    public bool ShowMetrics => !_favoritesOnly;

    public string EmptyActionText => _favoritesOnly ? "上传新代码" : "上传第一份代码";

    public string SortLabel => SortOptions.FirstOrDefault(o => o.Value as string == SortKey)?.Label ?? "最近更新";

    /// <summary>Bound to the sort <c>Select</c>'s SelectedItem so the initial choice survives the control being built.</summary>
    public SelectOption SelectedSortOption
    {
        get => SortOptions.FirstOrDefault(o => o.Value as string == SortKey) ?? SortOptions[0];
        set
        {
            if (value?.Value is string key && key != SortKey)
            {
                SortKey = key;
            }
        }
    }

    /// <summary>Bound to the category <c>Select</c>'s SelectedItem; the instance comes from <see cref="CategoryOptions"/>.</summary>
    public SelectOption? SelectedCategoryOption
    {
        get => CategoryOptions.FirstOrDefault(o => o.Value as string == SelectedCategory);
        set
        {
            if (value?.Value is string name && name != SelectedCategory)
            {
                SelectedCategory = name;
            }
        }
    }

    public bool HasActiveFilters =>
        !string.IsNullOrWhiteSpace(SearchText) || SelectedCategory != AllCategories || SortKey != PostSortKeys.Updated;

    public string SearchPlaceholder => "搜索标题、标签、作者或 SAS 代码，例如：PROC LIFETEST、生存分析、森林图";

    public event Action<string, bool>? PostRequested;

    public event Action? CreateRequested;

    public event Action? FavoriteChanged;

    partial void OnSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasActiveFilters));
        if (!_syncing) Refresh();
    }

    partial void OnSelectedCategoryChanged(string value)
    {
        OnPropertyChanged(nameof(HasActiveFilters));
        OnPropertyChanged(nameof(SelectedCategoryOption));
        if (!_syncing) Refresh();
    }

    partial void OnSortKeyChanged(string value)
    {
        OnPropertyChanged(nameof(HasActiveFilters));
        OnPropertyChanged(nameof(SelectedSortOption));
        if (!_syncing) Refresh();
    }

    public void Refresh()
    {
        var stats = _posts.GetStats();
        TotalPosts = stats.TotalPosts;
        TotalImages = stats.TotalImages;
        TotalFavorites = stats.TotalFavorites;
        TotalViews = stats.TotalViews;
        PostsContext = $"已发布代码 · 本周新增 {stats.PostsThisWeek} 篇";
        ImagesContext = "张输出图表（文档库）";
        FavoritesContext = "篇已收藏";
        ViewsContext = "累计浏览次数";

        RefreshCategories(stats);

        var cards = _posts.GetCards(new PostQuery(SearchText, SelectedCategory, SortKey, _favoritesOnly));
        var now = DateTime.Now;
        Cards.Clear();
        foreach (var card in cards)
        {
            Cards.Add(new PostCardViewModel(card, now));
        }

        HasCards = Cards.Count > 0;
        IsEmpty = Cards.Count == 0;
        var term = SearchText.Trim();
        if (term.Length > 0)
        {
            ResultSummary = _favoritesOnly
                ? $"在收藏中找到 {Cards.Count} 篇与“{term}”相关的代码"
                : $"找到 {Cards.Count} 篇与“{term}”相关的代码，结果同时匹配标题、标签、摘要与 SAS 代码";
            EmptyTitle = "没有匹配的 SAS 代码";
            EmptyDescription = "试试更短的关键词，例如“生存分析”“PROC SQL”“森林图”，或清除分类筛选后再搜索。";
        }
        else if (_favoritesOnly)
        {
            ResultSummary = $"已收藏 {Cards.Count} 篇代码";
            EmptyTitle = "还没有收藏代码";
            EmptyDescription = "在代码仓库点击卡片右上角的星标，或在代码详情页点击“收藏”，常用程序就会出现在这里，方便随时查阅。";
        }
        else
        {
            ResultSummary = $"共 {Cards.Count} 篇代码 · 按{SortLabel}排序";
            EmptyTitle = "还没有 SAS 代码";
            EmptyDescription = "上传第一份 SAS 程序与输出图表，开始建立团队代码库。";
        }
    }

    private void RefreshCategories(LibraryStats stats)
    {
        var names = new List<string> { AllCategories };
        names.AddRange(stats.Categories.Select(c => c.Name));

        _syncing = true;
        if (CategoryOptions.Count != names.Count || CategoryOptions.Where((o, i) => (o.Value as string) != names[i]).Any())
        {
            CategoryOptions.Clear();
            foreach (var name in names)
            {
                CategoryOptions.Add(new SelectOption(name, name == AllCategories ? AllCategories : $"{name}（{stats.Categories.First(c => c.Name == name).Count}）"));
            }
        }
        if (!names.Contains(SelectedCategory))
        {
            SelectedCategory = AllCategories;
        }
        _syncing = false;
        OnPropertyChanged(nameof(SelectedCategoryOption));
    }

    [RelayCommand]
    private void OpenPost(PostCardViewModel? card)
    {
        if (card is not null)
        {
            PostRequested?.Invoke(card.Id, false);
        }
    }

    [RelayCommand]
    private void PreviewPost(PostCardViewModel? card)
    {
        if (card is not null)
        {
            PostRequested?.Invoke(card.Id, true);
        }
    }

    [RelayCommand]
    private void ToggleFavorite(PostCardViewModel? card)
    {
        if (card is null)
        {
            return;
        }

        var favorite = _posts.ToggleFavorite(card.Id);
        card.IsFavorite = favorite;
        TotalFavorites = _posts.GetStats().TotalFavorites;
        if (_favoritesOnly && !favorite)
        {
            Refresh();
        }

        UiFeedback.Success(favorite ? "已加入收藏" : "已取消收藏", favorite ? $"《{card.Title}》会出现在“我的收藏”中。" : $"《{card.Title}》已从收藏中移除。");
        FavoriteChanged?.Invoke();
    }

    [RelayCommand]
    private void Create()
    {
        CreateRequested?.Invoke();
    }

    [RelayCommand]
    private void ClearFilters()
    {
        _syncing = true;
        SearchText = string.Empty;
        SelectedCategory = AllCategories;
        SortKey = PostSortKeys.Updated;
        _syncing = false;
        Refresh();
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = string.Empty;
    }
}
