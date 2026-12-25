using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Microsoft.Extensions.DependencyInjection;
using SasCodeHub.Services;
using SasCodeHub.Settings;
using SasCodeHub.ViewModels;
using SasCodeHub.Views;

namespace SasCodeHub;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        // AvaloniaEdit's Fluent theme expects these FluentTheme tokens; Arc's theme does not define them.
        Resources["ControlContentThemeFontSize"] = 14d;
        Resources["ContentControlThemeFontFamily"] = new FontFamily("Inter");
        Resources["SasMonoFontFamily"] = new FontFamily(AppFonts.MonoFamily);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        Services = AppServices.Build();
        AppSettings.Current.TrackTheme();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var mainViewModel = Services.GetRequiredService<MainViewModel>();
            var window = new MainWindow { DataContext = mainViewModel };
            window.Opened += (_, _) => mainViewModel.StartAutoUpdateCheck();
            desktop.Exit += (_, _) => (Services as IDisposable)?.Dispose();
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }
}
