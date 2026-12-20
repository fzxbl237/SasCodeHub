using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SasCodeHub.Services;
using SasCodeHub.Syntax;
using SasCodeHub.ViewModels;

namespace SasCodeHub.Views;

public partial class UploadView : UserControl
{
    public UploadView()
    {
        InitializeComponent();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // Gives the code editor SAS syntax highlighting (same as the detail page).
        SasCodeEditorSyntax.Attach(CodeEditor);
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
