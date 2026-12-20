using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace SasCodeHub.Controls;

/// <summary>Code-behind for the local Card theme dictionary (see CardTheme.axaml).</summary>
public partial class CardTheme : ResourceDictionary
{
    public CardTheme()
    {
        AvaloniaXamlLoader.Load(this);
    }
}
