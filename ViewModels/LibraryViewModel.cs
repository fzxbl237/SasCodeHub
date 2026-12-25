using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SasCodeHub.Models;
using SasCodeHub.Services;
using TKCode.Arc;

namespace SasCodeHub.ViewModels;

/// <summary>One clickable popular tag chip in the library filter bar.</summary>
public sealed partial class TagFilterViewModel : ObservableObject
{
    public TagFilterViewModel(string name, bool isSelected)
    {
        Name = name;
        _isSelected = isSelected;
    }

    public string Name { get; }

    public string DisplayLabel => $"# {Name}";

    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>The library page. The same view model powers "代码仓库" and "我的收藏" with different filters.</summary>
public sealed partial class LibraryViewModel : ObservableObject
{
    private const string AllCategories = "全部分类";
    private static readonly TimeSpan SearchDebounceDelay = TimeSpan.FromMilliseconds(180);

    private readonly IPostService _posts;
    private readonly bool _favoritesOnly;
    private bool _syncing;
    private int _refreshVersion;
    private CancellationTokenSource? _refreshCts;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _selectedCategory = AllCategories;

    [ObservableProperty]
    private string? _selectedTag;

    [ObservableProperty]
    private string _sortKey = PostSortKeys.Updated;

    [ObservableProperty]
    private bool _hasPopularTags;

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
        RefreshSync();
    }

    public ObservableCollection<PostCardViewModel> Cards { get; } = [];

    public ObservableCollection<SelectOption> CategoryOptions { get; } = [];

    public ObservableCollection<TagFilterViewModel> PopularTags { get; } = [];

    public IReadOnlyList<SelectOption> SortOptions { get; } =
    [
        new(PostSortKeys.Updated, "最近更新"),
        new(PostSortKeys.Newest, "最新发布"),
        new(PostSortKeys.Views, "浏览最多"),
        new(PostSortKeys.Title, "标题 A–Z"),
        new(PostSortKeys.Relevance, "匹配度优先")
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
        !string.IsNullOrWhiteSpace(SearchText)
        || SelectedCategory != AllCategories
        || !string.IsNullOrWhiteSpace(SelectedTag)
        || SortKey != PostSortKeys.Updated;

    public string SearchPlaceholder => "搜索标题、标签、作者或 SAS 代码，例如：PROC LIFETEST、生存分析、森林图";

    public event Action<string, bool>? PostRequested;

    public event Action? CreateRequested;

    public event Action? FavoriteChanged;

    partial void OnSearchTextChanged(string value)
    {
        if (!_syncing)
        {
            var hasTerm = !string.IsNullOrWhiteSpace(value);
            if (hasTerm && SortKey == PostSortKeys.Updated)
            {
                _syncing = true;
                SortKey = PostSortKeys.Relevance;
                _syncing = false;
            }
            else if (!hasTerm && SortKey == PostSortKeys.Relevance)
            {
                _syncing = true;
                SortKey = PostSortKeys.Updated;
                _syncing = false;
            }
        }

        OnPropertyChanged(nameof(HasActiveFilters));
        if (!_syncing) ScheduleRefresh(debounce: true);
    }

    partial void OnSelectedCategoryChanged(string value)
    {
        OnPropertyChanged(nameof(HasActiveFilters));
        OnPropertyChanged(nameof(SelectedCategoryOption));
        if (!_syncing) ScheduleRefresh(debounce: false);
    }

    partial void OnSelectedTagChanged(string? value)
    {
        OnPropertyChanged(nameof(HasActiveFilters));
        foreach (var chip in PopularTags)
        {
            chip.IsSelected = string.Equals(chip.Name, value, StringComparison.OrdinalIgnoreCase);
        }
        if (!_syncing) ScheduleRefresh(debounce: false);
    }

    partial void OnSortKeyChanged(string value)
    {
        OnPropertyChanged(nameof(HasActiveFilters));
        OnPropertyChanged(nameof(SelectedSortOption));
        if (!_syncing) ScheduleRefresh(debounce: false);
    }

    public void Refresh() => ScheduleRefresh(debounce: false);

    public void FilterByTag(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
        {
            return;
        }
        _syncing = true;
        SearchText = string.Empty;
        SelectedCategory = AllCategories;
        SelectedTag = tag.Trim();
        if (SortKey == PostSortKeys.Relevance)
        {
            SortKey = PostSortKeys.Updated;
        }
        _syncing = false;
        OnPropertyChanged(nameof(HasActiveFilters));
        OnPropertyChanged(nameof(SelectedCategoryOption));
        OnPropertyChanged(nameof(SelectedSortOption));
        Refresh();
    }

    private void RefreshSync()
    {
        var snapshot = LoadSnapshot(SearchText, SelectedCategory, SelectedTag, SortKey);
        ApplySnapshot(snapshot);
    }

    private void ScheduleRefresh(bool debounce)
    {
        var version = Interlocked.Increment(ref _refreshVersion);
        _refreshCts?.Cancel();
        _refreshCts?.Dispose();
        var cts = new CancellationTokenSource();
        _refreshCts = cts;

        var searchText = SearchText;
        var selectedCategory = SelectedCategory;
        var selectedTag = SelectedTag;
        var sortKey = SortKey;

        _ = RefreshAsync(version, searchText, selectedCategory, selectedTag, sortKey, debounce, cts.Token);
    }

    private async Task RefreshAsync(
        int version,
        string searchText,
        string selectedCategory,
        string? selectedTag,
        string sortKey,
        bool debounce,
        CancellationToken cancellationToken)
    {
        try
        {
            if (debounce)
            {
                await Task.Delay(SearchDebounceDelay, cancellationToken);
            }

            var snapshot = await Task.Run(() => LoadSnapshot(searchText, selectedCategory, selectedTag, sortKey), cancellationToken);
            if (cancellationToken.IsCancellationRequested || version != Volatile.Read(ref _refreshVersion))
            {
                DisposeCardsDeferred(snapshot.Cards);
                return;
            }

            ApplySnapshot(snapshot);
        }
        catch (OperationCanceledException)
        {
            // A newer refresh superseded this one.
        }
        catch (Exception ex)
        {
            UiFeedback.Error("加载代码列表失败", ex.Message);
        }
    }

    private sealed record LibrarySnapshot(
        LibraryStats Stats,
        IReadOnlyList<CategoryCount> Categories,
        IReadOnlyList<string> PopularTags,
        string EffectiveCategory,
        string? EffectiveTag,
        List<PostCardViewModel> Cards);

    private LibrarySnapshot LoadSnapshot(string searchText, string selectedCategory, string? selectedTag, string sortKey)
    {
        var stats = _posts.GetStats();
        var categories = _posts.GetCategoryCounts(_favoritesOnly);
        var popularTags = _posts.GetPopularTags(_favoritesOnly, 14);
        var effectiveCategory = selectedCategory == AllCategories || categories.Any(c => c.Name == selectedCategory)
            ? selectedCategory
            : AllCategories;

        var rawCards = _posts.GetCards(new PostQuery(searchText, effectiveCategory, sortKey, _favoritesOnly, selectedTag));
        var now = DateTime.Now;
        var cardViewModels = new List<PostCardViewModel>(rawCards.Count);
        foreach (var card in rawCards)
        {
            cardViewModels.Add(new PostCardViewModel(card, now));
        }

        return new LibrarySnapshot(stats, categories, popularTags, effectiveCategory, selectedTag, cardViewModels);
    }

    private void ApplySnapshot(LibrarySnapshot snapshot)
    {
        var stats = snapshot.Stats;
        TotalPosts = stats.TotalPosts;
        TotalImages = stats.TotalImages;
        TotalFavorites = stats.TotalFavorites;
        TotalViews = stats.TotalViews;
        PostsContext = $"已发布代码 · 本周新增 {stats.PostsThisWeek} 篇";
        ImagesContext = "张输出图表（文档库）";
        FavoritesContext = "篇已收藏";
        ViewsContext = "累计浏览次数";

        RefreshCategories(snapshot.Categories, snapshot.EffectiveCategory);
        RefreshPopularTags(snapshot.PopularTags, snapshot.EffectiveTag);

        var oldCards = Cards.Count > 0 ? Cards.ToList() : null;
        Cards.Clear();
        foreach (var card in snapshot.Cards)
        {
            Cards.Add(card);
        }
        if (oldCards is not null)
        {
            DisposeCardsDeferred(oldCards);
        }

        HasCards = Cards.Count > 0;
        IsEmpty = Cards.Count == 0;
        var term = SearchText.Trim();
        var tagSuffix = string.IsNullOrWhiteSpace(SelectedTag) ? string.Empty : $" · 标签 #{SelectedTag}";
        if (term.Length > 0)
        {
            ResultSummary = _favoritesOnly
                ? $"在收藏中找到 {Cards.Count} 篇与“{term}”相关的代码{tagSuffix} · 按{SortLabel}排序"
                : $"找到 {Cards.Count} 篇与“{term}”相关的代码{tagSuffix} · 按{SortLabel}排序";
            EmptyTitle = "没有匹配的 SAS 代码";
            EmptyDescription = "试试更短的关键词，例如“生存分析”“PROC SQL”“森林图”，或清除分类与标签筛选后再搜索。";
        }
        else if (!string.IsNullOrWhiteSpace(SelectedTag))
        {
            ResultSummary = _favoritesOnly
                ? $"收藏中标签 #{SelectedTag} 共 {Cards.Count} 篇代码 · 按{SortLabel}排序"
                : $"标签 #{SelectedTag} 共 {Cards.Count} 篇代码 · 按{SortLabel}排序";
            EmptyTitle = $"没有带标签 #{SelectedTag} 的代码";
            EmptyDescription = "点击标签可取消筛选，或清除所有筛选条件查看全部代码。";
        }
        else if (_favoritesOnly)
        {
            ResultSummary = $"已收藏 {Cards.Count} 篇代码 · 按{SortLabel}排序";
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

    private void RefreshPopularTags(IReadOnlyList<string> tags, string? activeTag)
    {
        var list = tags.ToList();
        if (!string.IsNullOrWhiteSpace(activeTag) && !list.Any(t => string.Equals(t, activeTag, StringComparison.OrdinalIgnoreCase)))
        {
            list.Insert(0, activeTag);
        }

        var needsRebuild = PopularTags.Count != list.Count;
        if (!needsRebuild)
        {
            for (var i = 0; i < list.Count; i++)
            {
                if (!string.Equals(PopularTags[i].Name, list[i], StringComparison.Ordinal))
                {
                    needsRebuild = true;
                    break;
                }
            }
        }

        if (needsRebuild)
        {
            PopularTags.Clear();
            foreach (var name in list)
            {
                PopularTags.Add(new TagFilterViewModel(name, string.Equals(name, activeTag, StringComparison.OrdinalIgnoreCase)));
            }
        }
        else
        {
            foreach (var chip in PopularTags)
            {
                chip.IsSelected = string.Equals(chip.Name, activeTag, StringComparison.OrdinalIgnoreCase);
            }
        }

        HasPopularTags = PopularTags.Count > 0;
    }

    private void RefreshCategories(IReadOnlyList<CategoryCount> categories, string effectiveCategory)
    {
        var entries = new List<(string Name, string Label)>(categories.Count + 1)
        {
            (AllCategories, AllCategories)
        };
        foreach (var category in categories)
        {
            entries.Add((category.Name, $"{category.Name}（{category.Count}）"));
        }

        _syncing = true;
        var needsRebuild = CategoryOptions.Count != entries.Count;
        if (!needsRebuild)
        {
            for (var i = 0; i < entries.Count; i++)
            {
                if ((CategoryOptions[i].Value as string) != entries[i].Name ||
                    !string.Equals(CategoryOptions[i].Label, entries[i].Label, StringComparison.Ordinal))
                {
                    needsRebuild = true;
                    break;
                }
            }
        }

        if (needsRebuild)
        {
            CategoryOptions.Clear();
            foreach (var (name, label) in entries)
            {
                CategoryOptions.Add(new SelectOption(name, label));
            }
        }

        if (SelectedCategory != effectiveCategory)
        {
            SelectedCategory = effectiveCategory;
        }
        _syncing = false;
        OnPropertyChanged(nameof(SelectedCategoryOption));
    }

    private static void DisposeCardsDeferred(IEnumerable<PostCardViewModel> cards)
    {
        var list = cards as IReadOnlyList<PostCardViewModel> ?? cards.ToList();
        if (list.Count == 0)
        {
            return;
        }
        Dispatcher.UIThread.Post(() =>
        {
            foreach (var card in list)
            {
                card.Dispose();
            }
        }, DispatcherPriority.Background);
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
    private void ToggleTag(TagFilterViewModel? tag)
    {
        if (tag is null)
        {
            return;
        }
        SelectedTag = string.Equals(SelectedTag, tag.Name, StringComparison.OrdinalIgnoreCase)
            ? null
            : tag.Name;
    }

    [RelayCommand]
    private void ClearFilters()
    {
        _syncing = true;
        SearchText = string.Empty;
        SelectedCategory = AllCategories;
        SelectedTag = null;
        SortKey = PostSortKeys.Updated;
        _syncing = false;
        OnPropertyChanged(nameof(HasActiveFilters));
        OnPropertyChanged(nameof(SelectedCategoryOption));
        OnPropertyChanged(nameof(SelectedSortOption));
        Refresh();
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = string.Empty;
    }
}
