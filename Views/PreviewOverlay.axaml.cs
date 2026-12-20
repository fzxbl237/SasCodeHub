using Avalonia.Controls;
using Avalonia.Interactivity;
using SasCodeHub.ViewModels;

namespace SasCodeHub.Views;

public partial class PreviewOverlay : UserControl
{
    public PreviewOverlay()
    {
        InitializeComponent();
    }

    private void OnThumbnailClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PreviewViewModel vm && sender is Control { DataContext: PreviewImageViewModel image })
        {
            vm.SelectCommand.Execute(image);
        }
    }
}
