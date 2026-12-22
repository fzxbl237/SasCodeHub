using Avalonia.Media;
using SasCodeHub.Syntax;

namespace SasCodeHub.Controls;

internal readonly record struct SasTokenStyle(IBrush Brush, bool Bold);

/// <summary>Light and dark SAS editor palettes, matching the SAS-Syntax project.</summary>
internal sealed class SasEditorTheme
{
    private SasEditorTheme()
    {
    }

    public required IBrush Background { get; init; }

    public required IBrush Foreground { get; init; }

    public required IBrush LineNumber { get; init; }

    public required IBrush CurrentLine { get; init; }

    public required IBrush Selection { get; init; }

    public required IBrush SelectionForeground { get; init; }

    public required IBrush Caret { get; init; }

    public required IBrush SearchResult { get; init; }

    public required IReadOnlyDictionary<SasTokenType, SasTokenStyle> TokenStyles { get; init; }

    public SasTokenStyle GetStyle(SasTokenType type) =>
        TokenStyles.TryGetValue(type, out var style) ? style : new SasTokenStyle(Foreground, false);

    public static SasEditorTheme Dark { get; } = BuildDark();

    public static SasEditorTheme Light { get; } = BuildLight();

    private static SasEditorTheme BuildDark()
    {
        var foreground = Brush("#DDDFE4");
        return new SasEditorTheme
        {
            Background = Brush("#021727"),
            Foreground = foreground,
            LineNumber = Brush("#5D7C93"),
            CurrentLine = Brush("#06283E"),
            Selection = Brush("#559FB6C6"),
            SelectionForeground = Brush("#FFFFFF"),
            Caret = Brush("#F2F6FA"),
            SearchResult = Brush("#8A6D1F"),
            TokenStyles = new Dictionary<SasTokenType, SasTokenStyle>
            {
                [SasTokenType.Text] = new(foreground, false),
                [SasTokenType.Separator] = new(foreground, false),
                [SasTokenType.Keyword] = new(Brush("#4398F9"), false),
                [SasTokenType.SectionKeyword] = new(Brush("#92C3FC"), true),
                [SasTokenType.ProcName] = new(Brush("#92C3FC"), true),
                [SasTokenType.Comment] = new(Brush("#97C03F"), false),
                [SasTokenType.MacroKeyword] = new(Brush("#4398F9"), false),
                [SasTokenType.MacroComment] = new(Brush("#97C03F"), false),
                [SasTokenType.MacroRef] = new(foreground, true),
                [SasTokenType.MacroSectionKeyword] = new(foreground, true),
                [SasTokenType.MacroKeywordParam] = new(Brush("#97C6FC"), false),
                [SasTokenType.CardsData] = new(Brush("#FAAA6B"), false),
                [SasTokenType.String] = new(Brush("#F17E70"), false),
                [SasTokenType.Date] = new(Brush("#54B6A4"), true),
                [SasTokenType.Time] = new(Brush("#54B6A4"), true),
                [SasTokenType.DateTime] = new(Brush("#54B6A4"), true),
                [SasTokenType.Bitmask] = new(Brush("#54B6A4"), true),
                [SasTokenType.NameLiteral] = new(Brush("#F17E70"), true),
                [SasTokenType.HexLiteral] = new(Brush("#54B6A4"), true),
                [SasTokenType.Numeric] = new(Brush("#54B6A4"), true),
                [SasTokenType.Format] = new(Brush("#54B6A4"), false),
                [SasTokenType.EmbeddedCode] = new(foreground, false)
            }
        };
    }

    private static SasEditorTheme BuildLight()
    {
        var foreground = Brush("#1B1D22");
        return new SasEditorTheme
        {
            Background = Brush("#FFFFFF"),
            Foreground = foreground,
            LineNumber = Brush("#8A949E"),
            CurrentLine = Brush("#F1F6FB"),
            Selection = Brush("#99ADD6FF"),
            SelectionForeground = Brush("#102A43"),
            Caret = Brush("#102A43"),
            SearchResult = Brush("#FFE58A"),
            TokenStyles = new Dictionary<SasTokenType, SasTokenStyle>
            {
                [SasTokenType.Text] = new(foreground, false),
                [SasTokenType.Separator] = new(foreground, false),
                [SasTokenType.Keyword] = new(Brush("#3578C5"), false),
                [SasTokenType.SectionKeyword] = new(Brush("#224C7C"), true),
                [SasTokenType.ProcName] = new(Brush("#224C7C"), true),
                [SasTokenType.Comment] = new(Brush("#647F29"), false),
                [SasTokenType.MacroKeyword] = new(Brush("#3578C5"), false),
                [SasTokenType.MacroComment] = new(Brush("#647F29"), false),
                [SasTokenType.MacroRef] = new(foreground, true),
                [SasTokenType.MacroSectionKeyword] = new(foreground, true),
                [SasTokenType.MacroKeywordParam] = new(Brush("#054894"), false),
                [SasTokenType.CardsData] = new(Brush("#AD6531"), false),
                [SasTokenType.String] = new(Brush("#8F4238"), false),
                [SasTokenType.Date] = new(Brush("#3C8275"), true),
                [SasTokenType.Time] = new(Brush("#3C8275"), true),
                [SasTokenType.DateTime] = new(Brush("#3C8275"), true),
                [SasTokenType.Bitmask] = new(Brush("#3C8275"), true),
                [SasTokenType.NameLiteral] = new(Brush("#8F4238"), true),
                [SasTokenType.HexLiteral] = new(Brush("#3C8275"), true),
                [SasTokenType.Numeric] = new(Brush("#3C8275"), true),
                [SasTokenType.Format] = new(Brush("#3C8275"), false),
                [SasTokenType.EmbeddedCode] = new(foreground, false)
            }
        };
    }

    private static IBrush Brush(string hex) => new SolidColorBrush(Color.Parse(hex));
}
