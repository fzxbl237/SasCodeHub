using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using SasCodeHub.Controls;
using SasCodeHub.Services;
using SasCodeHub.ViewModels;

namespace SasCodeHub.Views;

public partial class UploadView : UserControl
{
    private const ulong MaxCodeFileBytes = 5 * 1024 * 1024;
    private TopLevel? _topLevel;

    public UploadView()
    {
        InitializeComponent();
        RootGrid.AddHandler(DragDrop.DragOverEvent, OnDragOver);
        RootGrid.AddHandler(DragDrop.DropEvent, OnDrop);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(KeyDownEvent, OnTopLevelKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _topLevel?.RemoveHandler(KeyDownEvent, OnTopLevelKeyDown);
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnOpenCodeSearch(object? sender, RoutedEventArgs e) => CodeEditor.OpenSearch();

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
        if (_topLevel?.DataContext is MainViewModel { HasAnyModalOpen: true })
        {
            return;
        }
        e.Handled = true;
        _ = PasteImageFromClipboardAsync();
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles();
        if (files is not null && files.Length > 0)
        {
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
        }
        else
        {
            e.DragEffects = DragDropEffects.None;
        }
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (DataContext is not UploadViewModel vm)
        {
            return;
        }
        var items = e.DataTransfer.TryGetFiles();
        if (items is null || items.Length == 0)
        {
            return;
        }
        e.Handled = true;
        await ImportStorageItemsAsync(vm, items, fromDrop: true);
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
            await ImportImageFilesAsync(vm, files);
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
                var added = await ImportImageFilesAsync(vm, files.OfType<IStorageFile>());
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
            await ImportCodeFileAsync(vm, files[0]);
        }
        catch (Exception ex)
        {
            UiFeedback.Error("无法导入代码文件", ex.Message);
        }
    }

    private async Task ImportStorageItemsAsync(UploadViewModel vm, IEnumerable<IStorageItem> items, bool fromDrop)
    {
        var addedImages = 0;
        var importedCode = false;

        foreach (var item in items)
        {
            if (item is not IStorageFile file)
            {
                continue;
            }
            var ext = Path.GetExtension(file.Name).ToLowerInvariant();
            if (ext is ".sas" or ".txt")
            {
                await ImportCodeFileAsync(vm, file);
                importedCode = true;
            }
            else if (IsImageExtension(ext))
            {
                if (await TryAddImageFileAsync(vm, file))
                {
                    addedImages++;
                }
            }
        }

        if (fromDrop)
        {
            if (addedImages > 0)
            {
                UiFeedback.Success("已拖入输出图片", $"已添加 {addedImages} 张输出图片。");
            }
            else if (!importedCode)
            {
                UiFeedback.Info("未识别到支持的文件", "可拖入 .sas / .txt 代码文件或 PNG / JPG / WebP / BMP / GIF 图片。");
            }
        }
    }

    private static async Task<int> ImportImageFilesAsync(UploadViewModel vm, IEnumerable<IStorageFile> files)
    {
        var added = 0;
        foreach (var file in files)
        {
            if (!IsImageExtension(Path.GetExtension(file.Name).ToLowerInvariant()))
            {
                continue;
            }
            if (await TryAddImageFileAsync(vm, file))
            {
                added++;
            }
        }
        return added;
    }

    private static async Task<bool> TryAddImageFileAsync(UploadViewModel vm, IStorageFile file)
    {
        var props = await file.GetBasicPropertiesAsync();
        if (props.Size is > PostService.MaxImageBytes)
        {
            vm.ImagesError = $"图片“{file.Name}”大小为 {ImageLoader.FormatBytes((long)props.Size.Value)}，超过 8 MB 限制，请压缩后再上传。";
            return false;
        }
        await using var stream = await file.OpenReadAsync();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        return vm.AddImage(buffer.ToArray(), file.Name, ContentTypeOf(file.Name));
    }

    private static async Task ImportCodeFileAsync(UploadViewModel vm, IStorageFile file)
    {
        var props = await file.GetBasicPropertiesAsync();
        if (props.Size is > MaxCodeFileBytes)
        {
            vm.CodeError = $"代码文件“{file.Name}”过大，请选择不超过 5 MB 的 .sas 文本文件。";
            return;
        }
        await using var stream = await file.OpenReadAsync();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        var text = SasEncodingHelper.Decode(buffer.ToArray(), out var encodingName);
        vm.AddCodeFile(file.Name, text, encodingName);
    }

    private static bool IsImageExtension(string ext) =>
        ext is ".png" or ".jpg" or ".jpeg" or ".webp" or ".bmp" or ".gif";

    private static string ContentTypeOf(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        ".bmp" => "image/bmp",
        ".gif" => "image/gif",
        _ => "image/png"
    };
}
