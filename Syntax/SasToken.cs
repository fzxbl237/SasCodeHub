namespace SasCodeHub.Syntax;

public enum SasTokenType
{
    Text,
    Separator,
    Keyword,
    SectionKeyword,
    ProcName,
    Comment,
    MacroKeyword,
    MacroComment,
    MacroRef,
    MacroSectionKeyword,
    MacroKeywordParam,
    CardsData,
    String,
    Date,
    Time,
    DateTime,
    Bitmask,
    NameLiteral,
    HexLiteral,
    Numeric,
    Format,
    EmbeddedCode
}

public readonly record struct SasTokenSpan(int Start, int Length, SasTokenType Type);

public sealed class SasDocument
{
    public SasDocument(string text, IReadOnlyList<SasTokenSpan[]> lines)
    {
        Text = text;
        Lines = lines;
    }

    public string Text { get; }

    public IReadOnlyList<SasTokenSpan[]> Lines { get; }
}
