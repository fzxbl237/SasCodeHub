using Microsoft.Extensions.DependencyInjection;
using SasCodeHub.Data;
using SasCodeHub.ViewModels;

namespace SasCodeHub.Services;

/// <summary>Registers the repository service and the shell view model.</summary>
public static class AppServices
{
    public static IServiceProvider Build()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IPostService>(_ => new PostService(AppPaths.DataDirectory));
        services.AddSingleton<IUpdateService>(_ => new GiteeUpdateService());
        services.AddSingleton<MainViewModel>();
        return services.BuildServiceProvider();
    }
}
