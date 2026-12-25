using Avalonia;
using Avalonia.Data;
using Avalonia.Media;
using Avalonia.Styling;
using AvaloniaEdit;
using AvaloniaEdit.Indentation;
using AvaloniaEdit.Search;

namespace SasCodeHub.Controls;

/// <summary>
/// AOT-safe SAS code editor. Replaces Arc's <c>arc:CodeEditor</c> (whose Monarch tokenizer registration relies on
/// reflection and Reflection.Emit) with a small custom control built on AvaloniaEdit and the project's
/// <see cref="Syntax.SasLexer"/>: full text editing, selection, undo/redo, clipboard, line numbers, scrolling and
/// theme-aware SAS syntax coloring with no runtime code generation.
/// </summary>
public class SasCodeEditor : TextEditor
{
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<SasCodeEditor, string?>(nameof(Text), defaultValue: string.Empty, defaultBindingMode: BindingMode.TwoWay);

    private readonly SasColorizer _colorizer = new();
    private readonly SasHighlighter _highlighter;
    private readonly SearchPanel _searchPanel;
    private bool _syncingText;

    protected override Type StyleKeyOverride => typeof(TextEditor);

    public SasCodeEditor()
    {
        Options.HighlightCurrentLine = true;
        Options.ConvertTabsToSpaces = true;
        Options.IndentationSize = 4;
        Options.AcceptsTab = true;
        Options.EnableHyperlinks = false;
        Options.EnableEmailHyperlinks = false;
        Options.LineHeightFactor = 1.4;
        TextArea.IndentationStrategy = new DefaultIndentationStrategy();
        TextArea.TextView.LineTransformers.Add(_colorizer);

        _searchPanel = SearchPanel.Install(this);
        _highlighter = new SasHighlighter(this, _colorizer);
        LineNumbersMargin = new Thickness(8, 0, 10, 0);
        FontFamily = new FontFamily(AppFonts.MonoFamily);
        FontSize = 13;

        TextChanged += OnEditorTextChanged;
        ActualThemeVariantChanged += OnActualThemeVariantChanged;
        ApplyTheme();
    }

    public void OpenSearch()
    {
        Focus();
        _searchPanel.Open();
    }

    public new string Text
    {
        get => GetValue(TextProperty) ?? string.Empty;
        set => SetValue(TextProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ApplyTheme();
        _highlighter.Schedule();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _highlighter.Cancel();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != TextProperty || _syncingText)
        {
            return;
        }

        var newText = change.GetNewValue<string?>() ?? string.Empty;
        if (string.Equals(base.Text, newText, StringComparison.Ordinal))
        {
            return;
        }

        _syncingText = true;
        try
        {
            base.Text = newText;
        }
        finally
        {
            _syncingText = false;
        }
    }

    private void OnEditorTextChanged(object? sender, EventArgs e)
    {
        _highlighter.Schedule();
        if (_syncingText)
        {
            return;
        }

        _syncingText = true;
        try
        {
            SetCurrentValue(TextProperty, base.Text);
        }
        finally
        {
            _syncingText = false;
        }
    }

    private void OnActualThemeVariantChanged(object? sender, EventArgs e) => ApplyTheme();

    private void ApplyTheme()
    {
        var theme = ActualThemeVariant == ThemeVariant.Dark ? SasEditorTheme.Dark : SasEditorTheme.Light;
        _colorizer.Theme = theme;
        Background = theme.Background;
        Foreground = theme.Foreground;
        LineNumbersForeground = theme.LineNumber;
        SearchResultsBrush = theme.SearchResult;
        _searchPanel.SetSearchResultsBrush(theme.SearchResult);
        TextArea.Background = theme.Background;
        TextArea.SelectionBrush = theme.Selection;
        TextArea.SelectionForeground = theme.SelectionForeground;
        TextArea.CaretBrush = theme.Caret;
        TextArea.TextView.CurrentLineBackground = theme.CurrentLine;
        TextArea.TextView.CurrentLineBorder = null;
        TextArea.TextView.Redraw();
    }
}
