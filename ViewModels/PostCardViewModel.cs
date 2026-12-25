using Avalonia;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using SasCodeHub.Models;
using SasCodeHub.Services;

namespace SasCodeHub.ViewModels;

/// <summary>One card in the library grid, with its cover image already decoded for the UI.</summary>
public sealed partial class PostCardViewModel : ObservableObject, IDisposable
{
    /// <summary>
    /// The built-in report charts are drawn on a 1200x760 canvas with a 20px page frame around the rounded paper.
    /// Cropping that frame lets the paper fill the card cover edge to edge, so the card's own corner is the only
    /// rounded corner at the top-left instead of a second, offset one showing inside it.
    /// </summary>
    private static readonly RelativeRect ReportCoverCrop = new(
        20d / 1200, 20d / 760, 1160d / 1200, 720d / 760, RelativeUnit.Relative);

    private static readonly RelativeRect FullCover = new(0, 0, 1, 1, RelativeUnit.Relative);

    public PostCardViewModel(PostCard card, DateTime now)
    {
        var post = card.Post;
        Id = post.Id;
        Title = post.Title;
        Summary = post.Summary;
        Author = post.Author;
        Category = post.Category;
        FileName = post.FileName;
        Tags = post.Tags;
        VisibleTags = post.Tags.Take(3).ToList();
        Views = post.Views;
        ImageCount = post.ImageCount;
        LineCount = post.LineCount;
        IsFavorite = post.IsFavorite;
        UpdatedText = ImageLoader.RelativeTime(post.UpdatedAt, now);
        CreatedText = post.CreatedAt.ToString("yyyy-MM-dd");
        Cover = ImageLoader.TryDecode(card.CoverImage, maxDecodeWidth: 1280);
        CoverSourceRect = Cover is { PixelSize.Width: 1200, PixelSize.Height: 760 } ? ReportCoverCrop : FullCover;
    }

    public string Id { get; }

    public string Title { get; }

    public string Summary { get; }

    public string ShortSummary => Summary.Length <= 46 ? Summary : Summary[..45].TrimEnd('，', '。', '、', ' ') + "…";

    public string Author { get; }

    public string Category { get; }

    /// <summary>Category and author shown on the card's byline.</summary>
    public string MetaLine => $"{Category} · {Author}";

    public string FileName { get; }

    public IReadOnlyList<string> Tags { get; }

    public IReadOnlyList<string> VisibleTags { get; }

    public int Views { get; }

    public int ImageCount { get; }

    public int LineCount { get; }

    [ObservableProperty]
    private bool _isFavorite;

    public string FavoriteActionLabel => IsFavorite ? "取消收藏" : "收藏";

    public string UpdatedText { get; }

    public string CreatedText { get; }

    public Bitmap? Cover { get; }

    /// <summary>Source rectangle of <see cref="Cover"/> drawn on the card, cropping the built-in charts' page frame.</summary>
    public RelativeRect CoverSourceRect { get; }

    public bool HasCover => Cover is not null;

    public bool HasVisibleTags => VisibleTags.Count > 0;

    public string PreviewLabel => $"预览输出（{ImageCount}）";

    public string MetaText => $"{Author} · {UpdatedText}";

    public string CompactStatsText => $"{Views} 次浏览 · {LineCount} 行";

    public string StatsText => $"{Views} 次浏览 · {ImageCount} 张输出 · {LineCount} 行";

    public string CoverBadge => ImageCount > 0 ? $"{ImageCount} 张输出" : "纯代码";

    partial void OnIsFavoriteChanged(bool value)
    {
        OnPropertyChanged(nameof(FavoriteActionLabel));
    }

    public void Dispose() => Cover?.Dispose();
}
