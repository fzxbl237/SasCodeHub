using Avalonia.Threading;
using AvaloniaEdit;
using SasCodeHub.Syntax;

namespace SasCodeHub.Controls;

/// <summary>Debounces SAS tokenization on a background thread and hands the result to the colorizer.</summary>
internal sealed class SasHighlighter
{
    private static readonly Lazy<SasLexer> s_lexer = new(static () => new SasLexer(SasKeywordData.Load()));
    private static readonly TimeSpan DebounceInterval = TimeSpan.FromMilliseconds(120);

    private readonly TextEditor _editor;
    private readonly SasColorizer _colorizer;
    private readonly DispatcherTimer _timer;
    private int _version;

    public SasHighlighter(TextEditor editor, SasColorizer colorizer)
    {
        _editor = editor;
        _colorizer = colorizer;
        _timer = new DispatcherTimer { Interval = DebounceInterval };
        _timer.Tick += OnTimerTick;
    }

    public void Schedule()
    {
        _version++;
        _timer.Stop();
        _timer.Start();
    }

    public void Cancel()
    {
        _version++;
        _timer.Stop();
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        _timer.Stop();
        _ = TokenizeAsync();
    }

    private async Task TokenizeAsync()
    {
        var version = _version;
        var text = _editor.Text;
        SasDocument document;
        try
        {
            document = await Task.Run(() => s_lexer.Value.Tokenize(text));
        }
        catch (Exception)
        {
            return;
        }

        if (version != _version || !string.Equals(_editor.Text, text, StringComparison.Ordinal))
        {
            return;
        }

        _colorizer.Tokens = document;
        _editor.TextArea.TextView.Redraw();
    }
}
