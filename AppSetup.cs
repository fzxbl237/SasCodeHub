using Avalonia;
using SasCodeHub.Settings;
using TKCode.Arc;
using TKCode.Arc.Fonts;

namespace SasCodeHub;

/// <summary>Fonts, Arc packages and the saved first-frame theme.</summary>
public static class AppSetup
{
    public static AppBuilder UseArcApp(this AppBuilder builder) =>
        builder.WithInterFont()
               .WithArcFonts()
               .UseArc(arc => arc
                   .UseArcControls()
                   .UseArcBlocksApp(static b => b.UseSidebar())
                   .UseArcHighlighting()
                   .UseArcCodeEditor()
                   .WithTheme(AppSettings.Current.ApplyTheme));
}
