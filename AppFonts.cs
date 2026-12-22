using Avalonia.Media;

namespace SasCodeHub;

/// <summary>Font stacks shared across views and the editor.</summary>
internal static class AppFonts
{
    public const string ChineseFallback = "Microsoft YaHei, Microsoft YaHei UI";

    public const string MonoFamily = "avares://SasCodeHub/Assets/Fonts#Cascadia Mono, " + ChineseFallback;
}
