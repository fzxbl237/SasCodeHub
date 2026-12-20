using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using SasCodeHub.Services;
using SasCodeHub.Settings;
using SasCodeHub.ViewModels;
using TKCode.Arc;

namespace SasCodeHub.Views;

public partial class MainView : UserControl
{
    public MainView()
    {
        InitializeComponent();
        Nav.IsCollapsed = AppSettings.Current.IsSidebarCollapsed;
        Nav.PropertyChanged += OnNavPropertyChanged;
        // ItemInvoked fires on every choice, including choosing the current section while reading a detail page.
        Nav.ItemInvoked += (_, e) => (DataContext as MainViewModel)?.Navigate(e.Item.Key);
        UiFeedback.Requested += OnToastRequested;
        AttachedToVisualTree += (_, _) => KeyDown += OnKeyDown;
        DetachedFromVisualTree += (_, _) =>
        {
            KeyDown -= OnKeyDown;
            UiFeedback.Requested -= OnToastRequested;
        };
    }

    private void OnNavPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Sidebar.IsCollapsedProperty && AppSettings.Current.IsSidebarCollapsed != Nav.IsCollapsed)
        {
            AppSettings.Current.IsSidebarCollapsed = Nav.IsCollapsed;
            AppSettings.Current.Save();
        }
    }

    private void OnToggleSidebar(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Nav.ToggleCollapsed();

    private void OnToastRequested(string title, string? description, ToastKind kind)
    {
        Toast.Show(this, title, kind, description);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainViewModel { Preview: { } preview })
        {
            return;
        }
        switch (e.Key)
        {
            case Key.Escape:
                preview.CloseCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Left:
                preview.PreviousCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Right:
                preview.NextCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }
}
