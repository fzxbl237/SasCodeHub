using Avalonia;
using Avalonia.Media;
using SasCodeHub.Settings;
using TKCode.Arc;
using TKCode.Arc.Fonts;

namespace SasCodeHub;

/// <summary>Fonts, Arc packages and the saved first-frame theme.</summary>
public static class AppSetup
{
    public static AppBuilder UseArcApp(this AppBuilder builder) =>
        builder.With(new FontManagerOptions
               {
                   FontFallbacks =
                   [
                       new FontFallback { FontFamily = new FontFamily(AppFonts.ChineseFallback) }
                   ]
               })
               .WithInterFont()
               .WithArcFonts()
               .UseArc(arc => arc
                   .UseArcControls()
                   .UseArcBlocksApp(static b => b.UseSidebar())
                   .WithTheme(AppSettings.Current.ApplyTheme));
}
