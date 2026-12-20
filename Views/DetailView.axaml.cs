using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using SasCodeHub.Services;
using SasCodeHub.Syntax;
using SasCodeHub.ViewModels;

namespace SasCodeHub.Views;

public partial class DetailView : UserControl
{
    public DetailView()
    {
        InitializeComponent();
        DeleteDialog.Closed += (_, _) =>
        {
            if (DeleteDialog.CloseResult is true && DataContext is DetailViewModel vm)
            {
                vm.ConfirmDeleteCommand.Execute(null);
            }
        };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        SasCodeEditorSyntax.Attach(CodeEditor);
        CodeEditor.Loaded -= OnCodeEditorLoaded;
        CodeEditor.Loaded += OnCodeEditorLoaded;
        if (CodeEditor.IsLoaded)
        {
            OnCodeEditorLoaded(CodeEditor, new RoutedEventArgs());
        }
    }

    /// <summary>
    /// The editor template draws its own rounded, bordered frame (PART_Root). The surrounding code panel already
    /// draws that surface, so flatten the inner frame to avoid a nested rounded corner.
    /// </summary>
    private void OnCodeEditorLoaded(object? sender, RoutedEventArgs e)
    {
        var root = CodeEditor.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Name == "PART_Root");
        if (root is not null)
        {
            root.CornerRadius = new CornerRadius(0);
            root.BorderThickness = new Thickness(0);
        }
    }

    private async void OnCopyCode(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not DetailViewModel vm)
        {
            return;
        }
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            UiFeedback.Error("无法访问剪贴板", "请稍后重试，或使用代码编辑器工具栏的复制按钮。");
            return;
        }
        await clipboard.SetTextAsync(vm.Code);
        UiFeedback.Success("代码已复制", $"{vm.FileName} 已复制到剪贴板。");
    }

    private async void OnExportCode(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not DetailViewModel vm)
        {
            return;
        }
        try
        {
            var file = await TopLevel.GetTopLevel(this)!.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "导出 SAS 代码",
                SuggestedFileName = vm.FileName,
                DefaultExtension = "sas",
                FileTypeChoices =
                [
                    new FilePickerFileType("SAS 程序") { Patterns = ["*.sas"] }
                ]
            });
            if (file is null)
            {
                return;
            }
            await using var stream = await file.OpenWriteAsync();
            stream.SetLength(0);
            await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
            await writer.WriteAsync(vm.Code);
            UiFeedback.Success("已导出 SAS 文件", $"{vm.FileName} 已保存到 {file.Name}。");
        }
        catch (Exception ex)
        {
            UiFeedback.Error("导出失败", ex.Message);
        }
    }

    private void OnThumbnailClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is DetailViewModel vm && sender is Control { DataContext: ImageThumbViewModel image })
        {
            vm.RequestPreview(image.Index);
        }
    }
}
