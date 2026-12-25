using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SasCodeHub.Services;
using SasCodeHub.Settings;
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

    private void OnOpenCodeSearch(object? sender, RoutedEventArgs e) => CodeEditor.OpenSearch();

    private async void OnCopyCode(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not DetailViewModel vm)
        {
            return;
        }
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is null)
        {
            UiFeedback.Error("无法访问剪贴板", "请稍后重试，或在代码框中按 Ctrl+A / Ctrl+C 复制。");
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
            var encoding = SasEncodingHelper.ParseSetting(AppSettings.Current.ExportEncoding);
            var bytes = SasEncodingHelper.Encode(vm.Code, encoding);
            await using var stream = await file.OpenWriteAsync();
            stream.SetLength(0);
            await stream.WriteAsync(bytes);
            UiFeedback.Success("已导出 SAS 文件", $"{file.Name} · 编码：{SasEncodingHelper.DisplayName(encoding)}");
        }
        catch (Exception ex)
        {
            UiFeedback.Error("导出失败", ex.Message);
        }
    }

    private async void OnExportPackage(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not DetailViewModel vm)
        {
            return;
        }
        try
        {
            var suggested = Path.ChangeExtension(vm.FileName, ".zip");
            var file = await TopLevel.GetTopLevel(this)!.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "导出代码包（含源码、说明与输出图片）",
                SuggestedFileName = suggested,
                DefaultExtension = "zip",
                FileTypeChoices =
                [
                    new FilePickerFileType("SAS Code Hub 代码包") { Patterns = ["*.zip"] }
                ]
            });
            if (file is null)
            {
                return;
            }
            var localPath = file.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(localPath))
            {
                UiFeedback.Error("导出失败", "无法获取保存路径。");
                return;
            }
            var encoding = SasEncodingHelper.ParseSetting(AppSettings.Current.ExportEncoding);
            await ArchiveService.ExportPostAsync(vm.Detail, localPath, encoding);
            UiFeedback.Success("已导出代码包", $"{file.Name} 包含完整代码、元数据与 {vm.Images.Count} 张输出图片。");
        }
        catch (Exception ex)
        {
            UiFeedback.Error("导出代码包失败", ex.Message);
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
