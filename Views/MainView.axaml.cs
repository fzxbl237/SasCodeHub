using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SasCodeHub.Services;
using SasCodeHub.Settings;
using SasCodeHub.ViewModels;
using TKCode.Arc;

namespace SasCodeHub.Views;

public partial class MainView : UserControl
{
    private TopLevel? _topLevel;

    public MainView()
    {
        InitializeComponent();
        Nav.IsCollapsed = AppSettings.Current.IsSidebarCollapsed;
        Nav.PropertyChanged += OnNavPropertyChanged;
        // ItemInvoked fires on every choice, including choosing the current section while reading a detail page.
        Nav.ItemInvoked += (_, e) => (DataContext as MainViewModel)?.Navigate(e.Item.Key);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        UiFeedback.Requested += OnToastRequested;
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(KeyDownEvent, OnTopLevelKeyDown, RoutingStrategies.Tunnel);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _topLevel?.RemoveHandler(KeyDownEvent, OnTopLevelKeyDown);
        _topLevel = null;
        UiFeedback.Requested -= OnToastRequested;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnNavPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Sidebar.IsCollapsedProperty && AppSettings.Current.IsSidebarCollapsed != Nav.IsCollapsed)
        {
            AppSettings.Current.IsSidebarCollapsed = Nav.IsCollapsed;
            AppSettings.Current.Save();
        }
    }

    private void OnToggleSidebar(object? sender, RoutedEventArgs e) => Nav.ToggleCollapsed();

    private void OnToastRequested(string title, string? description, ToastKind kind)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            Toast.Show(this, title, kind, description);
        }
        else
        {
            Dispatcher.UIThread.Post(() => Toast.Show(this, title, kind, description));
        }
    }

    private void OnTopLevelKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainViewModel vm)
        {
            return;
        }

        if (vm.Preview is { } preview)
        {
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
            return;
        }

        if (vm.HasAnyModalOpen)
        {
            return;
        }

        if (e.KeyModifiers == KeyModifiers.Control)
        {
            switch (e.Key)
            {
                case Key.K:
                    if (vm.CurrentPage is not LibraryViewModel)
                    {
                        vm.Navigate(MainViewModel.LibraryKey);
                    }
                    Dispatcher.UIThread.Post(() =>
                    {
                        this.FindDescendantOfType<LibraryView>()?.FocusSearch();
                    }, DispatcherPriority.Input);
                    e.Handled = true;
                    return;

                case Key.N:
                    vm.Navigate(MainViewModel.UploadKey);
                    e.Handled = true;
                    return;

                case Key.S when vm.CurrentPage is UploadViewModel upload:
                    upload.SubmitCommand.Execute(null);
                    e.Handled = true;
                    return;
            }
        }
        else if (e.KeyModifiers == KeyModifiers.None && e.Key == Key.Escape)
        {
            if (vm.CurrentPage is DetailViewModel { IsDeleteDialogOpen: false } detail && !IsInsideTextBox(e.Source))
            {
                detail.BackCommand.Execute(null);
                e.Handled = true;
            }
        }
    }

    private static bool IsInsideTextBox(object? source)
    {
        for (var visual = source as Visual; visual is not null; visual = visual.GetVisualParent())
        {
            if (visual is TextBox)
            {
                return true;
            }
        }
        return false;
    }
}
