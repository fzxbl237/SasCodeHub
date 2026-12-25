using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SasCodeHub.Settings;
using SasCodeHub.ViewModels;
using TKCode.Arc;

namespace SasCodeHub.Views;

/// <summary>The desktop window around <see cref="MainView"/>.</summary>
public partial class MainWindow : ArcWindow
{
    private bool _allowClose;

    public MainWindow()
    {
        InitializeComponent();
        // Same logo as the sidebar header, shown before the title in ArcWindow's title bar.
        TitleBar!.Icon = new Image
        {
            Source = new Bitmap(AssetLoader.Open(new Uri("avares://SasCodeHub/Assets/app.png"))),
            Width = 20,
            Height = 20
        };
        // Opens where it was last closed, at the same size, and remembers the placement when it closes.
        AppSettings.Current.TrackWindow(this);
        Closing += OnWindowClosing;
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }
        if (DataContext is MainViewModel vm && vm.TryInterceptWindowClose(() =>
            {
                _allowClose = true;
                Close();
            }))
        {
            e.Cancel = true;
        }
    }
}
