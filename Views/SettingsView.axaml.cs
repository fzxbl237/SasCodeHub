using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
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
