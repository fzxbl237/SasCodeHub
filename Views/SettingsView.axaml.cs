using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SasCodeHub.Services;
using SasCodeHub.ViewModels;

namespace SasCodeHub.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
        ResetDialog.Closed += (_, _) =>
        {
            if (ResetDialog.CloseResult is true && DataContext is SettingsViewModel vm)
            {
                vm.ResetDemoDataCommand.Execute(null);
            }
        };
        ClearDialog.Closed += (_, _) =>
        {
            if (ClearDialog.CloseResult is true && DataContext is SettingsViewModel vm)
            {
                vm.ClearAllDataCommand.Execute(null);
            }
        };
    }

    private async void OnExportBackup(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel vm)
        {
            return;
        }
        try
        {
            var file = await TopLevel.GetTopLevel(this)!.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "导出仓库备份代码包",
                SuggestedFileName = $"SasCodeHub-backup-{DateTime.Now:yyyyMMdd}.zip",
                DefaultExtension = "zip",
                FileTypeChoices =
                [
                    new FilePickerFileType("SAS Code Hub 代码包") { Patterns = ["*.zip"] }
                ]
            });
            var localPath = file?.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(localPath))
            {
                return;
            }
            await vm.ExportBackupAsync(localPath);
        }
        catch (Exception ex)
        {
            UiFeedback.Error("导出备份失败", ex.Message);
        }
    }

    private async void OnImportBackup(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel vm)
        {
            return;
        }
        try
        {
            var files = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "导入 SAS Code Hub 代码包（自动合并去重）",
                AllowMultiple = false,
                FileTypeFilter =
                [
                    new FilePickerFileType("SAS Code Hub 代码包") { Patterns = ["*.zip"] }
                ]
            });
            if (files.Count == 0)
            {
                return;
            }
            var localPath = files[0].TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(localPath))
            {
                UiFeedback.Error("导入失败", "无法访问所选代码包的本地路径。");
                return;
            }
            await vm.ImportBackupAsync(localPath);
        }
        catch (Exception ex)
        {
            UiFeedback.Error("导入代码包失败", ex.Message);
        }
    }

    private void OnOpenDataFolder(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel vm)
        {
            return;
        }
        try
        {
            var start = OperatingSystem.IsWindows()
                ? new ProcessStartInfo("explorer.exe", $"\"{vm.DataDirectory}\"") { UseShellExecute = true }
                : new ProcessStartInfo(vm.DataDirectory) { UseShellExecute = true };
            Process.Start(start);
        }
        catch (Exception ex)
        {
            UiFeedback.Error("无法打开数据文件夹", ex.Message);
        }
    }
}
