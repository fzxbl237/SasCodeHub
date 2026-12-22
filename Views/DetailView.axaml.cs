using System.Text;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SasCodeHub.Services;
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
