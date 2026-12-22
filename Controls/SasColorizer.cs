using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using SasCodeHub.Syntax;

namespace SasCodeHub.Controls;

/// <summary>Applies the SAS token palette to each visual line of the editor.</summary>
internal sealed class SasColorizer : DocumentColorizingTransformer
{
    private readonly Dictionary<string, Typeface> _boldTypefaces = new(StringComparer.Ordinal);

    public SasDocument? Tokens { get; set; }

    public SasEditorTheme Theme { get; set; } = SasEditorTheme.Light;

    protected override void ColorizeLine(DocumentLine line)
    {
        var tokens = Tokens;
        if (tokens is null)
        {
            return;
        }

        var index = line.LineNumber - 1;
        if ((uint)index >= (uint)tokens.Lines.Count)
        {
            return;
        }

        var spans = tokens.Lines[index];
        if (spans.Length == 0)
        {
            return;
        }

        var lineLength = line.Length;
        foreach (var span in spans)
        {
            if (span.Type is SasTokenType.Text or SasTokenType.Separator)
            {
                continue;
            }

            var start = Math.Min(span.Start, lineLength);
            var end = Math.Min(span.Start + span.Length, lineLength);
            if (end <= start)
            {
                continue;
            }

            var style = Theme.GetStyle(span.Type);
            ChangeLinePart(line.Offset + start, line.Offset + end, element =>
            {
                element.TextRunProperties.SetForegroundBrush(style.Brush);
                if (style.Bold)
                {
                    element.TextRunProperties.SetTypeface(GetBoldTypeface(element.TextRunProperties.Typeface));
                }
            });
        }
    }

    private Typeface GetBoldTypeface(Typeface typeface)
    {
        var family = typeface.FontFamily;
        var key = family.Name;
        if (_boldTypefaces.TryGetValue(key, out var bold))
        {
            return bold;
        }

        bold = new Typeface(family, typeface.Style, FontWeight.Bold);
        _boldTypefaces[key] = bold;
        return bold;
    }
}
