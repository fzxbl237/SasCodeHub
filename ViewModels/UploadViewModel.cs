using System.Collections.ObjectModel;
using System.Text;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SasCodeHub.Models;
using SasCodeHub.Services;
using SasCodeHub.Settings;

namespace SasCodeHub.ViewModels;

/// <summary>An output image staged in the upload form, with a live caption and cover state.</summary>
public sealed partial class ImageDraftViewModel : ObservableObject, IDisposable
{
    public ImageDraftViewModel(ImageDraft draft, int index)
    {
        Id = draft.Id;
        FileName = draft.FileName;
        ContentType = draft.ContentType;
        Data = draft.Data;
        Bitmap = ImageLoader.TryDecode(draft.Data, maxDecodeWidth: 800);
        _caption = string.IsNullOrWhiteSpace(draft.Caption) ? $"输出图表 {index + 1}" : draft.Caption;
        _index = index;
        _isCover = index == 0;
    }

    public string? Id { get; }

    public string FileName { get; }

    public string ContentType { get; }

    public byte[] Data { get; }

    public Bitmap? Bitmap { get; }

    [ObservableProperty]
    private string _caption;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NumberText))]
    private int _index;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSetCover))]
    private bool _isCover;

    [ObservableProperty]
    private bool _canMoveUp;

    [ObservableProperty]
    private bool _canMoveDown;

    public bool ShowSetCover => !IsCover;

    public string NumberText => $"图 {Index + 1}";

    public string MetaText => $"{FileName} · {ImageLoader.FormatBytes(Data.Length)}";

    public ImageDraft ToDraft() => new()
    {
        Id = Id,
        FileName = FileName,
        ContentType = ContentType,
        Caption = Caption.Trim(),
        Data = Data
    };

    public void Dispose() => Bitmap?.Dispose();
}

/// <summary>The upload/edit form: validates fields, stages images and saves the post through both databases.</summary>
public sealed partial class UploadViewModel : ObservableObject
{
    private readonly IPostService _posts;
    private string _cleanSnapshot = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Heading))]
    [NotifyPropertyChangedFor(nameof(Description))]
    [NotifyPropertyChangedFor(nameof(SubmitLabel))]
    private bool _isEditMode;

    [ObservableProperty]
    private string? _editingPostId;

    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string _summary = string.Empty;

    [ObservableProperty]
    private string _author = "数据分析师";

    [ObservableProperty]
    private string _category = "统计分析";

    [ObservableProperty]
    private string _tagsText = string.Empty;

    [ObservableProperty]
    private string _fileName = "program.sas";

    [ObservableProperty]
    private string _code = string.Empty;

    [ObservableProperty]
    private string _notes = string.Empty;

    [ObservableProperty]
    private string _sasVersion = "SAS 9.4";

    [ObservableProperty]
    private string? _titleError;

    [ObservableProperty]
    private string? _summaryError;

    [ObservableProperty]
    private string? _codeError;

    [ObservableProperty]
    private string? _notesError;

    [ObservableProperty]
    private string? _imagesError;

    [ObservableProperty]
    private string? _generalError;

    [ObservableProperty]
    private bool _hasImages;

    [ObservableProperty]
    private string _imageCountText = "0 / 8";

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WordWrapLabel))]
    private bool _isWordWrap;

    public string WordWrapLabel => IsWordWrap ? "取消换行" : "自动换行";

    public UploadViewModel(IPostService posts)
    {
        _posts = posts;
        Images.CollectionChanged += (_, _) => UpdateImageState();
        UpdateImageState();
        MarkClean();
    }

    public ObservableCollection<ImageDraftViewModel> Images { get; } = [];

    public ObservableCollection<string> CategoryOptions { get; } =
    [
        "统计分析", "生存分析", "回归建模", "临床试验", "统计建模", "数据可视化", "肿瘤分析", "数据清洗", "宏与自动化"
    ];

    public ObservableCollection<string> SasVersionOptions { get; } = ["SAS 9.4", "SAS 9.4 M7", "SAS Viya 4"];

    public bool HasUnsavedChanges => !string.Equals(BuildSnapshot(), _cleanSnapshot, StringComparison.Ordinal);

    public void MarkClean() => _cleanSnapshot = BuildSnapshot();

    public string Heading => IsEditMode ? "编辑 SAS 代码" : "上传 SAS 代码";

    public string Description => IsEditMode
        ? "修改代码、说明或输出图片；保存后会同时更新目录库中的索引与文档库中的文档。"
        : "填写代码信息，粘贴或导入 SAS 程序，并上传运行输出的统计图表。";

    public string SubmitLabel => IsEditMode ? "保存修改" : "发布代码";

    public string CodeStats => $"{PostService.CountLines(Code)} 行 · {Code.Length} 字符";

    public string TagHint => "用逗号分隔，最多 8 个标签，例如：生存分析, PROC LIFETEST, 风险表";

    public bool HasImagesError => !string.IsNullOrEmpty(ImagesError);

    public bool HasGeneralError => !string.IsNullOrEmpty(GeneralError);

    public string ImagesHint => $"选填，支持 PNG、JPG、WebP、BMP 或 GIF，单张不超过 8 MB，最多 {PostService.MaxImages} 张。第一张作为卡片封面，不上传则展示代码风格封面。";

    public event Action<string, bool>? Saved;

    public event Action? Cancelled;

    partial void OnCodeChanged(string value)
    {
        OnPropertyChanged(nameof(CodeStats));
        if (!string.IsNullOrEmpty(CodeError) && !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= PostService.MaxCodeChars)
        {
            CodeError = null;
        }
    }

    partial void OnNotesChanged(string value)
    {
        if (!string.IsNullOrEmpty(NotesError) && value.Trim().Length <= 4000)
        {
            NotesError = null;
        }
    }

    partial void OnTitleChanged(string value)
    {
        if (!string.IsNullOrEmpty(TitleError) && value.Trim().Length >= 2)
        {
            TitleError = null;
        }
    }

    partial void OnSummaryChanged(string value)
    {
        if (!string.IsNullOrEmpty(SummaryError) && value.Trim().Length >= 4)
        {
            SummaryError = null;
        }
    }

    partial void OnImagesErrorChanged(string? value) => OnPropertyChanged(nameof(HasImagesError));

    partial void OnGeneralErrorChanged(string? value) => OnPropertyChanged(nameof(HasGeneralError));

    public void BeginCreate()
    {
        IsEditMode = false;
        EditingPostId = null;
        Title = string.Empty;
        Summary = string.Empty;
        Author = string.IsNullOrWhiteSpace(AppSettings.Current.DefaultAuthor) ? "数据分析师" : AppSettings.Current.DefaultAuthor.Trim();
        Category = "统计分析";
        TagsText = string.Empty;
        FileName = "program.sas";
        Code = string.Empty;
        Notes = string.Empty;
        SasVersion = "SAS 9.4";
        ClearImagesWithDispose();
        ClearErrors();
        UpdateImageState();
        MarkClean();
    }

    public void BeginEdit(PostDetail detail)
    {
        var post = detail.Post;
        var doc = detail.Document;
        IsEditMode = true;
        EditingPostId = post.Id;
        Title = post.Title;
        Summary = post.Summary;
        Author = post.Author;
        EnsureOption(CategoryOptions, post.Category);
        Category = post.Category;
        TagsText = string.Join(", ", post.Tags);
        FileName = string.IsNullOrWhiteSpace(doc.FileName) ? post.FileName : doc.FileName;
        Code = doc.Code;
        Notes = doc.Notes;
        var sasVersion = string.IsNullOrWhiteSpace(doc.SasVersion) ? "SAS 9.4" : doc.SasVersion;
        EnsureOption(SasVersionOptions, sasVersion);
        SasVersion = sasVersion;
        ClearImagesWithDispose();
        var index = 0;
        foreach (var image in detail.Images)
        {
            Images.Add(new ImageDraftViewModel(new ImageDraft
            {
                Id = image.Id,
                FileName = image.FileName,
                ContentType = image.ContentType,
                Caption = image.Caption,
                Data = image.Data
            }, index++));
        }
        ReindexImages();
        ClearErrors();
        MarkClean();
    }

    public bool AddImage(byte[] data, string fileName, string contentType)
    {
        if (Images.Count >= PostService.MaxImages)
        {
            ImagesError = $"最多上传 {PostService.MaxImages} 张输出图片，请先移除一张再添加。";
            return false;
        }
        if (data.Length == 0)
        {
            ImagesError = $"图片“{fileName}”是空文件，请重新选择。";
            return false;
        }
        if (data.Length > PostService.MaxImageBytes)
        {
            ImagesError = $"图片“{fileName}”大小为 {ImageLoader.FormatBytes(data.Length)}，超过 8 MB 限制，请压缩后再上传。";
            return false;
        }
        using var probe = ImageLoader.TryDecode(data);
        if (probe is null)
        {
            ImagesError = $"无法读取图片“{fileName}”，请确认它是有效的 PNG、JPG、WebP、BMP 或 GIF 文件。";
            return false;
        }

        var draft = new ImageDraft
        {
            FileName = Path.GetFileName(fileName),
            ContentType = contentType,
            Caption = $"输出图表 {Images.Count + 1}",
            Data = data
        };
        Images.Add(new ImageDraftViewModel(draft, Images.Count));
        ReindexImages();
        ImagesError = null;
        return true;
    }

    public void AddCodeFile(string fileName, string content, string? encodingName = null)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            CodeError = "导入的文件没有内容，请选择包含 SAS 代码的 .sas 文件。";
            return;
        }
        FileName = PostService.NormalizeFileName(fileName, "program");
        Code = content.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        if (string.IsNullOrWhiteSpace(Title))
        {
            var name = Path.GetFileNameWithoutExtension(fileName).Replace('_', ' ').Replace('-', ' ').Trim();
            if (name.Length >= 2)
            {
                Title = char.ToUpperInvariant(name[0]) + name[1..];
            }
        }
        CodeError = null;
        var encodingSuffix = string.IsNullOrWhiteSpace(encodingName) ? string.Empty : $" · {encodingName}";
        UiFeedback.Info("已导入 SAS 文件", $"{FileName} · {PostService.CountLines(Code)} 行代码{encodingSuffix}");
    }

    [RelayCommand]
    private void ToggleWordWrap() => IsWordWrap = !IsWordWrap;

    [RelayCommand]
    private void MoveImageUp(ImageDraftViewModel? image)
    {
        if (image is null)
        {
            return;
        }
        var index = Images.IndexOf(image);
        if (index <= 0)
        {
            return;
        }
        Images.Move(index, index - 1);
        ReindexImages();
    }

    [RelayCommand]
    private void MoveImageDown(ImageDraftViewModel? image)
    {
        if (image is null)
        {
            return;
        }
        var index = Images.IndexOf(image);
        if (index < 0 || index >= Images.Count - 1)
        {
            return;
        }
        Images.Move(index, index + 1);
        ReindexImages();
    }

    [RelayCommand]
    private void RemoveImage(ImageDraftViewModel? image)
    {
        if (image is null)
        {
            return;
        }
        if (Images.Remove(image))
        {
            DisposeImagesDeferred([image]);
        }
        ReindexImages();
        ImagesError = null;
    }

    [RelayCommand]
    private void SetCover(ImageDraftViewModel? image)
    {
        if (image is null || image.IsCover)
        {
            return;
        }
        var index = Images.IndexOf(image);
        if (index <= 0)
        {
            return;
        }
        Images.Move(index, 0);
        ReindexImages();
    }

    [RelayCommand]
    private void Cancel() => Cancelled?.Invoke();

    [RelayCommand]
    private void Submit()
    {
        if (IsBusy || !Validate())
        {
            return;
        }

        IsBusy = true;
        try
        {
            var draft = new PostDraft
            {
                Id = EditingPostId,
                Title = Title,
                Summary = Summary,
                Author = Author,
                Category = Category,
                Tags = PostService.ParseTags(TagsText),
                FileName = FileName,
                Code = Code,
                Notes = Notes,
                SasVersion = SasVersion,
                Images = Images.Select(i => i.ToDraft()).ToList()
            };

            if (IsEditMode && EditingPostId is { } id)
            {
                _posts.Update(id, draft);
                MarkClean();
                Saved?.Invoke(id, false);
            }
            else
            {
                var created = _posts.Create(draft);
                MarkClean();
                Saved?.Invoke(created.Id, true);
            }
        }
        catch (PostValidationException ex)
        {
            GeneralError = string.Join(" ", ex.Errors);
            UiFeedback.Error("保存失败，请检查表单", ex.Errors.FirstOrDefault());
        }
        catch (Exception ex)
        {
            GeneralError = $"保存失败：{ex.Message}";
            UiFeedback.Error("保存失败", ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool Validate()
    {
        ClearErrors();
        var title = Title.Trim();
        var summary = Summary.Trim();
        if (title.Length is < 2 or > 80)
        {
            TitleError = title.Length == 0 ? "请填写标题，例如“Kaplan-Meier 生存曲线与风险表”。" : "标题需要 2 到 80 个字符。";
        }
        if (summary.Length is < 4 or > 240)
        {
            SummaryError = summary.Length == 0 ? "请用一两句话说明这段代码解决什么问题。" : "摘要需要 4 到 240 个字符。";
        }
        if (string.IsNullOrWhiteSpace(Code))
        {
            CodeError = "请粘贴 SAS 代码，或点击“导入 .sas 文件”。";
        }
        else if (Code.Trim().Length > PostService.MaxCodeChars)
        {
            CodeError = "SAS 代码不能超过 30 万个字符。";
        }
        if (Notes.Trim().Length > 4000)
        {
            NotesError = "分析说明不能超过 4000 个字符。";
        }
        if (Images.Count > PostService.MaxImages)
        {
            ImagesError = $"最多上传 {PostService.MaxImages} 张输出图片。";
        }
        if (PostService.ParseTags(TagsText).Any(t => t.Length > 20))
        {
            GeneralError = "单个标签不能超过 20 个字符。";
        }
        return string.IsNullOrEmpty(TitleError)
               && string.IsNullOrEmpty(SummaryError)
               && string.IsNullOrEmpty(CodeError)
               && string.IsNullOrEmpty(NotesError)
               && string.IsNullOrEmpty(ImagesError)
               && string.IsNullOrEmpty(GeneralError);
    }

    private void ClearErrors()
    {
        TitleError = null;
        SummaryError = null;
        CodeError = null;
        NotesError = null;
        ImagesError = null;
        GeneralError = null;
    }

    private void ClearImagesWithDispose()
    {
        if (Images.Count == 0)
        {
            return;
        }
        var oldImages = Images.ToList();
        Images.Clear();
        DisposeImagesDeferred(oldImages);
    }

    private static void DisposeImagesDeferred(IReadOnlyList<ImageDraftViewModel> images)
    {
        if (images.Count == 0)
        {
            return;
        }
        Dispatcher.UIThread.Post(() =>
        {
            foreach (var image in images)
            {
                image.Dispose();
            }
        }, DispatcherPriority.Background);
    }

    private static void EnsureOption(ObservableCollection<string> options, string value)
    {
        if (!string.IsNullOrWhiteSpace(value) && !options.Contains(value))
        {
            options.Add(value);
        }
    }

    private string BuildSnapshot()
    {
        var sb = new StringBuilder();
        sb.Append(Title).Append('\0')
          .Append(Summary).Append('\0')
          .Append(Author).Append('\0')
          .Append(Category).Append('\0')
          .Append(TagsText).Append('\0')
          .Append(FileName).Append('\0')
          .Append(Code).Append('\0')
          .Append(Notes).Append('\0')
          .Append(SasVersion).Append('\0');
        foreach (var image in Images)
        {
            sb.Append(image.Id ?? string.Empty).Append('|')
              .Append(image.FileName).Append('|')
              .Append(image.Caption).Append('|')
              .Append(image.Data.Length).Append('\0');
        }
        return sb.ToString();
    }

    private void ReindexImages()
    {
        for (var i = 0; i < Images.Count; i++)
        {
            Images[i].Index = i;
            Images[i].IsCover = i == 0;
            Images[i].CanMoveUp = i > 0;
            Images[i].CanMoveDown = i < Images.Count - 1;
        }
        UpdateImageState();
    }

    private void UpdateImageState()
    {
        HasImages = Images.Count > 0;
        ImageCountText = $"{Images.Count} / {PostService.MaxImages}";
    }
}
