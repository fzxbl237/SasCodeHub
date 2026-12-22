using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SasCodeHub.Controls;
using SasCodeHub.Services;
using SasCodeHub.ViewModels;

namespace SasCodeHub.Views;

public partial class UploadView : UserControl
{
    private TopLevel? _topLevel;

    public UploadView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(KeyDownEvent, OnTopLevelKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
        Dispatcher.UIThread.Post(() =>
        {
            if (IsEffectivelyVisible && DataContext is UploadViewModel)
            {
                ImagesPanel.Focus();
            }
        }, DispatcherPriority.Input);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _topLevel?.RemoveHandler(KeyDownEvent, OnTopLevelKeyDown);
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnTopLevelKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.V || e.KeyModifiers != KeyModifiers.Control || IsTextInput(e.Source))
        {
            return;
        }
        if (!IsEffectivelyVisible || DataContext is not UploadViewModel)
        {
            return;
        }
        e.Handled = true;
        _ = PasteImageFromClipboardAsync();
    }

    private void OnImagesPanelPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(ImagesPanel).Properties.IsLeftButtonPressed)
        {
            ImagesPanel.Focus();
        }
    }

    private static bool IsTextInput(object? source)
    {
        for (var visual = source as Visual; visual is not null; visual = visual.GetVisualParent())
        {
            if (visual is TextBox or SasCodeEditor)
            {
                return true;
            }
        }
        return false;
    }

    private async void OnPickImages(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not UploadViewModel vm)
        {
            return;
        }
        try
        {
            var files = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "选择 SAS 输出图片",
                AllowMultiple = true,
                FileTypeFilter =
                [
                    new FilePickerFileType("图片文件")
                    {
                        Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif"],
                        MimeTypes = ["image/png", "image/jpeg", "image/webp", "image/bmp", "image/gif"]
                    }
                ]
            });
            foreach (var file in files)
            {
                await using var stream = await file.OpenReadAsync();
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer);
                vm.AddImage(buffer.ToArray(), file.Name, ContentTypeOf(file.Name));
            }
        }
        catch (Exception ex)
        {
            UiFeedback.Error("无法读取图片", ex.Message);
        }
    }

    private async Task PasteImageFromClipboardAsync()
    {
        if (DataContext is not UploadViewModel vm)
        {
            return;
        }
        try
        {
            var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
            if (clipboard is null)
            {
                UiFeedback.Info("无法粘贴图片", "当前环境不支持访问剪贴板。");
                return;
            }

            var bitmap = await clipboard.TryGetBitmapAsync();
            if (bitmap is not null)
            {
                using (bitmap)
                {
                    using var buffer = new MemoryStream();
                    bitmap.Save(buffer, PngBitmapEncoderOptions.Default);
                    var fileName = $"clipboard_{DateTime.Now:yyyyMMdd_HHmmss}.png";
                    if (vm.AddImage(buffer.ToArray(), fileName, "image/png"))
                    {
                        UiFeedback.Success("已粘贴图片", "已从剪贴板添加一张图片。");
                    }
                }
                return;
            }

            var files = await clipboard.TryGetFilesAsync();
            if (files is not null)
            {
                var added = 0;
                foreach (var file in files)
                {
                    if (file is not IStorageFile storageFile)
                    {
                        continue;
                    }
                    var fileName = storageFile.Name;
                    var extension = Path.GetExtension(fileName).ToLowerInvariant();
                    if (extension is not (".png" or ".jpg" or ".jpeg" or ".webp" or ".bmp" or ".gif"))
                    {
                        continue;
                    }
                    await using var stream = await storageFile.OpenReadAsync();
                    using var buffer = new MemoryStream();
                    await stream.CopyToAsync(buffer);
                    if (vm.AddImage(buffer.ToArray(), fileName, ContentTypeOf(fileName)))
                    {
                        added++;
                    }
                }
                if (added > 0)
                {
                    UiFeedback.Success("已粘贴图片", $"已从剪贴板添加 {added} 张图片。");
                    return;
                }
            }

            UiFeedback.Info("剪贴板中没有图片", "请先复制图片或截图，再在上传页面按 Ctrl+V 粘贴。");
        }
        catch (Exception ex)
        {
            UiFeedback.Error("无法粘贴图片", ex.Message);
        }
    }

    private async void OnImportCode(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not UploadViewModel vm)
        {
            return;
        }
        try
        {
            var files = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "导入 SAS 代码文件",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("SAS 程序") { Patterns = ["*.sas"] },
                    new FilePickerFileType("文本文件") { Patterns = ["*.txt"] }
                ]
            });
            if (files.Count == 0)
            {
                return;
            }
            var file = files[0];
            await using var stream = await file.OpenReadAsync();
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var text = await reader.ReadToEndAsync();
            vm.AddCodeFile(file.Name, text);
        }
        catch (Exception ex)
        {
            UiFeedback.Error("无法导入代码文件", ex.Message);
        }
    }

    private static string ContentTypeOf(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".bmp" => "image/bmp",
        ".gif" => "image/gif",
        _ => "image/png"
    };
}
