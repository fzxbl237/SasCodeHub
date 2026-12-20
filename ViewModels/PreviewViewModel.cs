using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SasCodeHub.Models;
using SasCodeHub.Services;

namespace SasCodeHub.ViewModels;

/// <summary>One image shown in the full-window preview overlay.</summary>
public sealed partial class PreviewImageViewModel : ObservableObject
{
    public PreviewImageViewModel(OutputImage image, int index)
    {
        Index = index;
        FileName = image.FileName;
        Caption = string.IsNullOrWhiteSpace(image.Caption) ? $"输出图表 {index + 1}" : image.Caption;
        Data = image.Data;
        Bitmap = ImageLoader.TryDecode(image.Data);
    }

    public int Index { get; }

    public string FileName { get; }

    public string Caption { get; }

    public byte[] Data { get; }

    public Bitmap? Bitmap { get; }

    public string NumberText => (Index + 1).ToString();

    public string SizeText => ImageLoader.FormatBytes(Data.Length);

    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>The output image lightbox: large preview, caption, thumbnails, previous/next and keyboard shortcuts.</summary>
public sealed partial class PreviewViewModel : ObservableObject
{
    [ObservableProperty]
    private int _selectedIndex;

    [ObservableProperty]
    private PreviewImageViewModel? _current;

    public PreviewViewModel(PostDetail detail, int startIndex)
    {
        Title = detail.Post.Title;
        FileName = detail.Post.FileName;
        Images = detail.Images.Select((image, index) => new PreviewImageViewModel(image, index)).ToList();
        if (Images.Count > 0)
        {
            SelectedIndex = Math.Clamp(startIndex, 0, Images.Count - 1);
            Current = Images[SelectedIndex];
            Images[SelectedIndex].IsSelected = true;
        }
    }

    public string Title { get; }

    public string FileName { get; }

    public IReadOnlyList<PreviewImageViewModel> Images { get; }

    public int Count => Images.Count;

    public bool HasMultiple => Images.Count > 1;

    public string CounterText => Images.Count == 0 ? "0 / 0" : $"{SelectedIndex + 1} / {Images.Count}";

    public string CaptionText => Current?.Caption ?? string.Empty;

    public string FileMeta => Current is null ? string.Empty : $"{Current.FileName} · {ImageLoader.FormatBytes(Current.Data.Length)}";

    public event Action? CloseRequested;

    partial void OnSelectedIndexChanged(int value)
    {
        if (value < 0 || value >= Images.Count)
        {
            return;
        }
        foreach (var image in Images)
        {
            image.IsSelected = image.Index == value;
        }
        Current = Images[value];
        OnPropertyChanged(nameof(CounterText));
        OnPropertyChanged(nameof(CaptionText));
        OnPropertyChanged(nameof(FileMeta));
    }

    [RelayCommand]
    private void Next()
    {
        if (Images.Count > 0)
        {
            SelectedIndex = (SelectedIndex + 1) % Images.Count;
        }
    }

    [RelayCommand]
    private void Previous()
    {
        if (Images.Count > 0)
        {
            SelectedIndex = (SelectedIndex - 1 + Images.Count) % Images.Count;
        }
    }

    [RelayCommand]
    private void Select(PreviewImageViewModel? image)
    {
        if (image is not null)
        {
            SelectedIndex = image.Index;
        }
    }

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke();
}
