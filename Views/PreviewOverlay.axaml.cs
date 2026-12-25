using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using SasCodeHub.Services;
using SasCodeHub.ViewModels;

namespace SasCodeHub.Views;

public partial class PreviewOverlay : UserControl
{
    private readonly ScaleTransform _scaleTransform = new(1, 1);
    private readonly TranslateTransform _translateTransform = new(0, 0);
    private PreviewViewModel? _boundVm;
    private bool _isPanning;
    private Point _lastPointerPos;

    public PreviewOverlay()
    {
        InitializeComponent();
        var group = new TransformGroup();
        group.Children.Add(_scaleTransform);
        group.Children.Add(_translateTransform);
        PreviewImage.RenderTransform = group;
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_boundVm is not null)
        {
            _boundVm.PropertyChanged -= OnViewModelPropertyChanged;
        }
        _boundVm = DataContext as PreviewViewModel;
        if (_boundVm is not null)
        {
            _boundVm.PropertyChanged += OnViewModelPropertyChanged;
            SyncTransform();
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PreviewViewModel.Zoom) or nameof(PreviewViewModel.PanX) or nameof(PreviewViewModel.PanY))
        {
            SyncTransform();
        }
    }

    private void SyncTransform()
    {
        if (_boundVm is null)
        {
            return;
        }
        _scaleTransform.ScaleX = _boundVm.Zoom;
        _scaleTransform.ScaleY = _boundVm.Zoom;
        _translateTransform.X = _boundVm.PanX;
        _translateTransform.Y = _boundVm.PanY;
    }

    private void OnScrimPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (ReferenceEquals(e.Source, ScrimBorder) && DataContext is PreviewViewModel vm)
        {
            vm.CloseCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void OnImageWheel(object? sender, PointerWheelEventArgs e)
    {
        if (DataContext is not PreviewViewModel vm)
        {
            return;
        }
        var factor = e.Delta.Y > 0 ? 1.15 : 1.0 / 1.15;
        vm.SetZoom(vm.Zoom * factor);
        e.Handled = true;
    }

    private void OnImagePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not PreviewViewModel vm || vm.Zoom <= 1.01)
        {
            return;
        }
        var point = e.GetCurrentPoint(ImageViewport);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }
        _isPanning = true;
        _lastPointerPos = point.Position;
        e.Pointer.Capture(ImageViewport);
        e.Handled = true;
    }

    private void OnImagePointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isPanning || DataContext is not PreviewViewModel vm)
        {
            return;
        }
        var pos = e.GetPosition(ImageViewport);
        var dx = pos.X - _lastPointerPos.X;
        var dy = pos.Y - _lastPointerPos.Y;
        _lastPointerPos = pos;
        vm.PanBy(dx, dy);
        e.Handled = true;
    }

    private void OnImagePointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isPanning)
        {
            return;
        }
        _isPanning = false;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void OnImageDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is not PreviewViewModel vm)
        {
            return;
        }
        if (vm.IsZoomed)
        {
            vm.ResetZoomCommand.Execute(null);
        }
        else
        {
            vm.SetZoom(2.0);
        }
        e.Handled = true;
    }

    private async void OnCopyImage(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not PreviewViewModel { Current: { Bitmap: { } bitmap } current })
        {
            return;
        }
        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is null)
            {
                UiFeedback.Error("无法访问剪贴板", "当前环境不支持复制图片。");
                return;
            }
            await clipboard.SetBitmapAsync(bitmap);
            UiFeedback.Success("图片已复制", $"{current.FileName} 已复制到剪贴板。");
        }
        catch (Exception ex)
        {
            UiFeedback.Error("复制图片失败", ex.Message);
        }
    }

    private async void OnSaveImage(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not PreviewViewModel { Current: { } current })
        {
            return;
        }
        try
        {
            var ext = Path.GetExtension(current.FileName).TrimStart('.');
            if (string.IsNullOrWhiteSpace(ext))
            {
                ext = "png";
            }
            var file = await TopLevel.GetTopLevel(this)!.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "保存输出图片",
                SuggestedFileName = current.FileName,
                DefaultExtension = ext,
                FileTypeChoices =
                [
                    new FilePickerFileType("图片文件") { Patterns = [$"*.{ext}", "*.png", "*.jpg", "*.webp"] }
                ]
            });
            if (file is null)
            {
                return;
            }
            await using var stream = await file.OpenWriteAsync();
            stream.SetLength(0);
            await stream.WriteAsync(current.Data);
            UiFeedback.Success("图片已保存", $"{current.FileName} 已保存到 {file.Name}。");
        }
        catch (Exception ex)
        {
            UiFeedback.Error("保存图片失败", ex.Message);
        }
    }

    private void OnThumbnailClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PreviewViewModel vm && sender is Control { DataContext: PreviewImageViewModel image })
        {
            vm.SelectCommand.Execute(image);
        }
    }
}
