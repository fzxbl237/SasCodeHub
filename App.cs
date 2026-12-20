using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Microsoft.Extensions.DependencyInjection;
using SasCodeHub.Services;
using SasCodeHub.Settings;
using SasCodeHub.ViewModels;
using SasCodeHub.Views;

namespace SasCodeHub;

public class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    public override void OnFrameworkInitializationCompleted()
    {
        Services = AppServices.Build();
        AppSettings.Current.TrackTheme();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow { DataContext = Services.GetRequiredService<MainViewModel>() };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
