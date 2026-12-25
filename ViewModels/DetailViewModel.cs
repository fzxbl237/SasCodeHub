using System.Collections.ObjectModel;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SasCodeHub.Models;
using SasCodeHub.Services;

namespace SasCodeHub.ViewModels;

/// <summary>One output image thumbnail on the detail page.</summary>
public sealed class ImageThumbViewModel : IDisposable
{
    public ImageThumbViewModel(OutputImage image, int index)
    {
        Id = image.Id;
        FileName = image.FileName;
        Caption = string.IsNullOrWhiteSpace(image.Caption) ? $"输出图表 {index + 1}" : image.Caption;
        Data = image.Data;
        Index = index;
        Bitmap = ImageLoader.TryDecode(image.Data, maxDecodeWidth: 1280);
    }

    public string Id { get; }

    public string FileName { get; }

    public string Caption { get; }

    public byte[] Data { get; }

    public int Index { get; }

    public Bitmap? Bitmap { get; }

    public string NumberText => $"图 {Index + 1}";

    public void Dispose() => Bitmap?.Dispose();
}

/// <summary>A related post row at the bottom of the detail page.</summary>
public sealed class RelatedPostViewModel
{
    public RelatedPostViewModel(CodePost post)
    {
        Id = post.Id;
        Title = post.Title;
        Category = post.Category;
        MetaText = $"{post.Category} · {post.ImageCount} 张输出 · {post.Views} 次浏览";
        Cover = null;
    }

    public string Id { get; }

    public string Title { get; }

    public string Category { get; }

    public string MetaText { get; }

    public Bitmap? Cover { get; }
}

/// <summary>The detail page: metadata, SAS source, output gallery and actions for one post.</summary>
public sealed partial class DetailViewModel : ObservableObject, IDisposable
{
    private readonly IPostService _posts;

    [ObservableProperty]
    private bool _isFavorite;

    [ObservableProperty]
    private bool _isDeleteDialogOpen;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WordWrapLabel))]
    private bool _isWordWrap;

    public string WordWrapLabel => IsWordWrap ? "取消换行" : "自动换行";

    public DetailViewModel(IPostService posts, string postId, bool countView = true)
    {
        _posts = posts;
        var detail = posts.GetDetail(postId, countView: countView);
        if (detail is null)
        {
            return;
        }

        Detail = detail;
        Exists = true;
        var post = detail.Post;
        var doc = detail.Document;

        Title = post.Title;
        Summary = post.Summary;
        Author = post.Author;
        Category = post.Category;
        Tags = post.Tags;
        FileName = string.IsNullOrWhiteSpace(doc.FileName) ? post.FileName : doc.FileName;
        Code = doc.Code;
        Notes = doc.Notes;
        SasVersion = string.IsNullOrWhiteSpace(doc.SasVersion) ? "SAS 9.4" : doc.SasVersion;
        Revision = doc.Revision;
        Views = post.Views;
        LineCount = post.LineCount;
        CodeHeight = Math.Clamp(LineCount * 22 + 40, 240, 660);
        IsFavorite = post.IsFavorite;
        UpdatedText = post.UpdatedAt.ToString("yyyy-MM-dd HH:mm");
        CreatedText = post.CreatedAt.ToString("yyyy-MM-dd");
        MetaText = $"{Author} · 更新于 {UpdatedText}";
        RevisionText = $"第 {Math.Max(1, Revision)} 版";

        Images = new ObservableCollection<ImageThumbViewModel>(
            detail.Images.Select((image, index) => new ImageThumbViewModel(image, index)));
        StatsText = $"{Views} 次浏览 · {LineCount} 行代码 · {Images.Count} 张输出";
        CoverImage = Images.FirstOrDefault();
        HasImages = Images.Count > 0;
        HasNotes = !string.IsNullOrWhiteSpace(Notes);
        PreviewLabel = $"预览输出（{Images.Count}）";

        Related = new ObservableCollection<RelatedPostViewModel>(
            posts.GetRelated(postId, 3).Select(p => new RelatedPostViewModel(p)));
        HasRelated = Related.Count > 0;
    }

    public bool Exists { get; }

    public PostDetail Detail { get; } = null!;

    public CodePost Post => Detail.Post;

    public string Title { get; } = string.Empty;

    public string Summary { get; } = string.Empty;

    public string Author { get; } = string.Empty;

    public string Category { get; } = string.Empty;

    public IReadOnlyList<string> Tags { get; } = [];

    public string FileName { get; } = string.Empty;

    public string Code { get; } = string.Empty;

    public string Notes { get; } = string.Empty;

    public string SasVersion { get; } = string.Empty;

    public int Revision { get; }

    public int Views { get; }

    public int LineCount { get; }

    /// <summary>Height for the code editor: grows with the line count and caps so the page stays scrollable.</summary>
    public double CodeHeight { get; }

    public string UpdatedText { get; } = string.Empty;

    public string CreatedText { get; } = string.Empty;

    public string MetaText { get; } = string.Empty;

    public string StatsText { get; } = string.Empty;

    public string RevisionText { get; } = string.Empty;

    public string PreviewLabel { get; } = string.Empty;

    public ObservableCollection<ImageThumbViewModel> Images { get; } = [];

    public ImageThumbViewModel? CoverImage { get; }

    public bool HasImages { get; }

    public bool HasNotes { get; }

    public ObservableCollection<RelatedPostViewModel> Related { get; } = [];

    public bool HasRelated { get; }

    public string FavoriteLabel => IsFavorite ? "已收藏" : "收藏";

    public string CoverCaption => CoverImage?.Caption ?? "暂无输出图片";

    public string CoverMeta => CoverImage is null ? string.Empty : $"{CoverImage.FileName} · {ImageLoader.FormatBytes(CoverImage.Data.Length)}";

    public string NotesText => string.IsNullOrWhiteSpace(Notes) ? "这篇代码还没有补充分析说明。" : Notes;

    public string DeleteDescription => $"《{Title}》的完整 SAS 代码与 {Images.Count} 张输出图片将同时从目录库和文档库中移除，此操作无法撤销。";

    public event Action<PostDetail, int>? PreviewRequested;

    public event Action? BackRequested;

    public event Action<DetailViewModel>? EditRequested;

    public event Action<string>? RelatedRequested;

    public event Action<DetailViewModel>? Deleted;

    public event Action? FavoriteChanged;

    public event Action<string>? TagRequested;

    partial void OnIsFavoriteChanged(bool value)
    {
        OnPropertyChanged(nameof(FavoriteLabel));
    }

    public void RequestPreview(int index = 0)
    {
        if (HasImages)
        {
            PreviewRequested?.Invoke(Detail, Math.Clamp(index, 0, Images.Count - 1));
        }
    }

    [RelayCommand]
    private void PreviewCover() => RequestPreview(0);

    [RelayCommand]
    private void ToggleFavorite()
    {
        var favorite = _posts.ToggleFavorite(Post.Id);
        Post.IsFavorite = favorite;
        IsFavorite = favorite;
        UiFeedback.Success(favorite ? "已加入收藏" : "已取消收藏", favorite ? $"《{Title}》会出现在“我的收藏”中。" : $"《{Title}》已从收藏中移除。");
        FavoriteChanged?.Invoke();
    }

    [RelayCommand]
    private void Edit() => EditRequested?.Invoke(this);

    [RelayCommand]
    private void Back() => BackRequested?.Invoke();

    [RelayCommand]
    private void OpenRelated(RelatedPostViewModel? related)
    {
        if (related is not null)
        {
            RelatedRequested?.Invoke(related.Id);
        }
    }

    [RelayCommand]
    private void ToggleWordWrap() => IsWordWrap = !IsWordWrap;

    [RelayCommand]
    private void SelectTag(string? tag)
    {
        if (!string.IsNullOrWhiteSpace(tag))
        {
            TagRequested?.Invoke(tag);
        }
    }

    [RelayCommand]
    private void OpenDeleteDialog() => IsDeleteDialogOpen = true;

    [RelayCommand]
    private void ConfirmDelete()
    {
        if (!_posts.Delete(Post.Id))
        {
            UiFeedback.Warning("记录已不存在", "这篇代码可能已经被删除。");
        }
        else
        {
            UiFeedback.Success("代码已删除", $"《{Title}》的代码与输出图片已从目录库和文档库中移除。");
        }
        Deleted?.Invoke(this);
    }

    public void Dispose()
    {
        foreach (var image in Images)
        {
            image.Dispose();
        }
    }
}
