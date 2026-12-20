namespace SasCodeHub.Syntax;

public sealed class SasLexer
{
    private static readonly HashSet<string> CardsWords = new(StringComparer.Ordinal)
    {
        "CARDS", "LINES", "DATALINES", "CARDS4", "LINES4", "DATALINES4", "PARMCARDS", "PARMCARDS4"
    };

    private static readonly HashSet<string> EmbeddedProcedures = new(StringComparer.Ordinal)
    {
        "PYTHON", "R", "LUA"
    };

    private static readonly string[] Months =
    [
        "JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC"
    ];

    private static readonly int[] MonthDays = [31, 29, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];

    private readonly SasKeywordData _keywords;

    public SasLexer(SasKeywordData keywords) => _keywords = keywords;

    public SasDocument Tokenize(string text)
    {
        var tokens = Scan(text);
        Classify(text, tokens);
        return Split(text, tokens);
    }

    private List<LexToken> Scan(string text)
    {
        var tokens = new List<LexToken>(Math.Max(16, text.Length / 4));
        var lineStarts = GetLineStarts(text);
        var length = text.Length;
        var position = 0;
        var statementStart = true;
        var dataStep = false;
        var procHeader = false;
        var procNameGuess = string.Empty;
        string? pendingCards = null;
        var pendingEmbedded = false;

        while (position < length)
        {
            var current = text[position];

            if (IsNewLine(current))
            {
                position += NewLineLength(text, position);
                continue;
            }

            if (IsSpace(current))
            {
                position++;
                continue;
            }

            var start = position;

            if (current == '/' && NextIs(text, position, '*'))
            {
                var end = text.IndexOf("*/", position + 2, StringComparison.Ordinal);
                position = end < 0 ? length : end + 2;
                Add(tokens, start, position, SasTokenType.Comment);
                continue;
            }

            if (current == '%' && NextIs(text, position, '*'))
            {
                var semicolon = text.IndexOf(';', position + 2);
                position = semicolon < 0 ? length : semicolon + 1;
                Add(tokens, start, position, SasTokenType.MacroComment);
                statementStart = true;
                continue;
            }

            if (current == '*' && statementStart)
            {
                var semicolon = text.IndexOf(';', position + 1);
                position = semicolon < 0 ? length : semicolon + 1;
                Add(tokens, start, position, SasTokenType.Comment);
                statementStart = true;
                continue;
            }

            if (current != ';')
            {
                pendingCards = null;
                pendingEmbedded = false;
            }

            if (current is '\'' or '"')
            {
                position = ScanString(text, position, out var type);
                Add(tokens, start, position, type);
                statementStart = false;
                continue;
            }

            if (char.IsDigit(current) ||
                (current == '.' && position + 1 < length && char.IsDigit(text[position + 1])))
            {
                position = ScanNumber(text, position, out var type);
                Add(tokens, start, position, type);
                statementStart = false;
                continue;
            }

            if (current == '$')
            {
                var probe = position + 1;
                if (probe < length && IsWordStart(text[probe]))
                {
                    probe++;
                    while (probe < length && IsWordPart(text[probe]))
                    {
                        probe++;
                    }

                    var formatEnd = TryReadFormat(text, position + 1, probe);
                    if (formatEnd > probe)
                    {
                        Add(tokens, start, formatEnd, SasTokenType.Format);
                        position = formatEnd;
                        statementStart = false;
                        continue;
                    }
                }
                else if (probe < length && char.IsDigit(text[probe]))
                {
                    while (probe < length && char.IsDigit(text[probe]))
                    {
                        probe++;
                    }

                    if (probe < length && text[probe] == '.')
                    {
                        probe++;
                        while (probe < length && char.IsDigit(text[probe]))
                        {
                            probe++;
                        }

                        Add(tokens, start, probe, SasTokenType.Format);
                        position = probe;
                        statementStart = false;
                        continue;
                    }
                }

                Add(tokens, start, position + 1, SasTokenType.Separator);
                position++;
                statementStart = false;
                continue;
            }

            if (current == '%')
            {
                var probe = position + 1;
                if (probe < length && IsWordStart(text[probe]))
                {
                    probe++;
                    while (probe < length && IsWordPart(text[probe]))
                    {
                        probe++;
                    }

                    var name = text.Substring(position + 1, probe - position - 1).ToUpperInvariant();
                    var type = _keywords.MacroKeywords.Contains(name)
                        ? SasTokenType.MacroKeyword
                        : SasTokenType.MacroRef;
                    Add(tokens, start, probe, type);
                    position = probe;
                    statementStart = false;
                    continue;
                }

                Add(tokens, start, position + 1, SasTokenType.Separator);
                position++;
                statementStart = false;
                continue;
            }

            if (current == ';')
            {
                Add(tokens, start, position + 1, SasTokenType.Separator);
                position++;

                if (pendingCards is not null)
                {
                    position = ScanCardsRegion(text, lineStarts, position, pendingCards, tokens);
                    pendingCards = null;
                }
                else if (pendingEmbedded)
                {
                    position = ScanEmbeddedRegion(text, lineStarts, position, tokens);
                    pendingEmbedded = false;
                }

                statementStart = true;
                procHeader = false;
                continue;
            }

            if (!IsWordStart(current))
            {
                Add(tokens, start, position + 1, SasTokenType.Separator);
                position++;
                statementStart = false;
                continue;
            }

            position++;
            while (position < length && IsWordPart(text[position]))
            {
                position++;
            }

            var word = text.Substring(start, position - start);
            var upper = word.ToUpperInvariant();

            var formatTokenEnd = TryReadFormat(text, start, position);
            if (formatTokenEnd > position)
            {
                Add(tokens, start, formatTokenEnd, SasTokenType.Format);
                position = formatTokenEnd;
                statementStart = false;
                continue;
            }

            if (statementStart)
            {
                switch (upper)
                {
                    case "DATA":
                        if (NextNonSpace(text, position) is not ('=' or ':'))
                        {
                            dataStep = true;
                            procNameGuess = string.Empty;
                        }

                        break;
                    case "PROC":
                    case "PROCEDURE":
                        procHeader = true;
                        procNameGuess = string.Empty;
                        dataStep = false;
                        break;
                    case "RUN":
                    case "QUIT":
                        if (NextNonSpace(text, position) != '=')
                        {
                            dataStep = false;
                            procNameGuess = string.Empty;
                        }

                        break;
                }

                if (dataStep && CardsWords.Contains(upper))
                {
                    pendingCards = upper;
                }

                if (EmbeddedProcedures.Contains(procNameGuess) &&
                    upper is "SUBMIT" or "INTERACTIVE" or "I")
                {
                    pendingEmbedded = true;
                }
            }
            else if (procHeader && procNameGuess.Length == 0)
            {
                procNameGuess = upper;
            }

            Add(tokens, start, position, SasTokenType.Text);
            statementStart = false;
        }

        return tokens;
    }

    private static int ScanString(string text, int start, out SasTokenType type)
    {
        type = SasTokenType.String;
        var quote = text[start];
        var position = start + 1;
        var closed = false;

        while (position < text.Length)
        {
            if (text[position] == quote)
            {
                if (position + 1 < text.Length && text[position + 1] == quote)
                {
                    position += 2;
                    continue;
                }

                position++;
                closed = true;
                break;
            }

            if (IsNewLine(text[position]))
            {
                position += NewLineLength(text, position);
                continue;
            }

            position++;
        }

        if (!closed || position >= text.Length)
        {
            return position;
        }

        switch (char.ToUpperInvariant(text[position]))
        {
            case 'D':
                type = SasTokenType.Date;
                position++;
                if (position < text.Length && char.ToUpperInvariant(text[position]) == 'T')
                {
                    type = SasTokenType.DateTime;
                    position++;
                }

                break;
            case 'T':
                type = SasTokenType.Time;
                position++;
                break;
            case 'B':
                type = SasTokenType.Bitmask;
                position++;
                break;
            case 'N':
                type = SasTokenType.NameLiteral;
                position++;
                break;
            case 'X':
                type = SasTokenType.HexLiteral;
                position++;
                break;
        }

        return position;
    }

    private static int ScanNumber(string text, int start, out SasTokenType type)
    {
        type = SasTokenType.Numeric;
        var length = text.Length;

        if (TryMatchDate(text, start, out var dateEnd))
        {
            type = SasTokenType.Date;
            return dateEnd;
        }

        if (text[start] == '0')
        {
            var hex = start + 1;
            while (hex < length && Uri.IsHexDigit(text[hex]))
            {
                hex++;
            }

            if (hex > start + 1 && hex < length &&
                (text[hex] == 'x' || text[hex] == 'X') &&
                (hex + 1 >= length || !IsWordPart(text[hex + 1])))
            {
                return hex + 1;
            }
        }

        var position = start;
        if (text[position] == '.')
        {
            position++;
            while (position < length && char.IsDigit(text[position]))
            {
                position++;
            }
        }
        else
        {
            while (position < length && char.IsDigit(text[position]))
            {
                position++;
            }

            if (position < length && text[position] == '.')
            {
                position++;
                while (position < length && char.IsDigit(text[position]))
                {
                    position++;
                }
            }
        }

        if (position < length && (text[position] == 'e' || text[position] == 'E'))
        {
            var exponent = position + 1;
            if (exponent < length && (text[exponent] == '+' || text[exponent] == '-'))
            {
                exponent++;
            }

            var digits = exponent;
            while (digits < length && char.IsDigit(text[digits]))
            {
                digits++;
            }

            if (digits > exponent)
            {
                position = digits;
            }
        }

        return Math.Max(position, start + 1);
    }

    private static bool TryMatchDate(string text, int start, out int end)
    {
        end = 0;
        var length = text.Length;
        if (start + 5 > length || !char.IsDigit(text[start]) || !char.IsDigit(text[start + 1]))
        {
            return false;
        }

        var day = (text[start] - '0') * 10 + (text[start + 1] - '0');
        var month = text.Substring(start + 2, 3).ToUpperInvariant();
        var monthIndex = Array.IndexOf(Months, month);

        if (monthIndex >= 0)
        {
            var cursor = start + 5;
            var digitsStart = cursor;
            while (cursor < length && char.IsDigit(text[cursor]) && cursor - digitsStart < 5)
            {
                cursor++;
            }

            var digitCount = cursor - digitsStart;
            if ((digitCount == 2 || digitCount == 4) &&
                cursor < length && !IsWordPart(text[cursor]) &&
                day >= 1 && day <= MonthDays[monthIndex])
            {
                end = cursor;
                return true;
            }

            if (cursor >= length && (digitCount == 2 || digitCount == 4) &&
                day >= 1 && day <= MonthDays[monthIndex])
            {
                end = cursor;
                return true;
            }

            return false;
        }

        if (start + 4 <= length &&
            (text[start + 2] == 'q' || text[start + 2] == 'Q') &&
            text[start + 3] >= '1' && text[start + 3] <= '4' &&
            (start + 4 >= length || !IsWordPart(text[start + 4])))
        {
            end = start + 4;
            return true;
        }

        return false;
    }

    private static int TryReadFormat(string text, int wordStart, int wordEnd)
    {
        if (wordEnd >= text.Length || text[wordEnd] != '.')
        {
            return -1;
        }

        var cursor = wordEnd + 1;
        while (cursor < text.Length && char.IsDigit(text[cursor]))
        {
            cursor++;
        }

        if (cursor < text.Length && text[cursor] == '.')
        {
            var second = cursor + 1;
            while (second < text.Length && char.IsDigit(text[second]))
            {
                second++;
            }

            if (second > cursor + 1)
            {
                cursor = second;
            }
        }

        if (cursor < text.Length && IsWordPart(text[cursor]))
        {
            return -1;
        }

        return cursor;
    }

    private static int ScanCardsRegion(
        string text,
        List<int> lineStarts,
        int afterSemicolon,
        string cardsWord,
        List<LexToken> tokens)
    {
        var line = FindLineIndex(lineStarts, Math.Min(afterSemicolon, text.Length)) + 1;
        while (line < lineStarts.Count && IsBlankLine(text, lineStarts, line))
        {
            line++;
        }

        var bodyStart = line;
        var fourSemicolons = cardsWord.EndsWith('4');
        var terminator = fourSemicolons ? ";;;;" : ";";

        while (line < lineStarts.Count)
        {
            var content = GetLineContent(text, lineStarts, line).TrimStart();
            if (content.StartsWith(terminator, StringComparison.Ordinal))
            {
                break;
            }

            line++;
        }

        for (var bodyLine = bodyStart; bodyLine < line; bodyLine++)
        {
            var start = lineStarts[bodyLine];
            var end = GetLineContentEnd(text, lineStarts, bodyLine);
            if (end > start)
            {
                Add(tokens, start, end, SasTokenType.CardsData);
            }
        }

        return line >= lineStarts.Count ? text.Length : lineStarts[line];
    }

    private static int ScanEmbeddedRegion(
        string text,
        List<int> lineStarts,
        int afterSemicolon,
        List<LexToken> tokens)
    {
        var line = FindLineIndex(lineStarts, Math.Min(afterSemicolon, text.Length)) + 1;
        while (line < lineStarts.Count && IsBlankLine(text, lineStarts, line))
        {
            line++;
        }

        var bodyStart = line;
        while (line < lineStarts.Count)
        {
            var content = GetLineContent(text, lineStarts, line).TrimStart();
            if (IsEmbeddedTerminator(content))
            {
                break;
            }

            line++;
        }

        for (var bodyLine = bodyStart; bodyLine < line; bodyLine++)
        {
            var start = lineStarts[bodyLine];
            var end = GetLineContentEnd(text, lineStarts, bodyLine);
            if (end > start)
            {
                Add(tokens, start, end, SasTokenType.EmbeddedCode);
            }
        }

        return line >= lineStarts.Count ? text.Length : lineStarts[line];
    }

    private static bool IsEmbeddedTerminator(string content)
    {
        if (content.StartsWith("endsubmit", StringComparison.OrdinalIgnoreCase) ||
            content.StartsWith("endinteractive", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!content.EndsWith(';'))
        {
            return false;
        }

        return content.StartsWith("run", StringComparison.OrdinalIgnoreCase) ||
               content.StartsWith("quit", StringComparison.OrdinalIgnoreCase) ||
               content.StartsWith("data", StringComparison.OrdinalIgnoreCase) ||
               content.StartsWith("proc", StringComparison.OrdinalIgnoreCase) ||
               content.StartsWith("%macro", StringComparison.OrdinalIgnoreCase);
    }

    private void Classify(string text, List<LexToken> tokens)
    {
        var section = Section.Global;
        var macroStack = new Stack<Section>();
        var procName = string.Empty;
        var statementStart = true;
        var inHeader = false;
        var headerKind = HeaderKind.None;
        var expectProcName = false;
        var expectMacroName = false;
        var macroParameterDepth = -1;
        var parenDepth = 0;
        var afterSlash = false;
        var pendingSectionEnd = false;
        var pendingMacroQuote = false;
        var macroQuoteDepth = 0;
        HashSet<string>? currentOptions = null;

        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];

            if (token.Type is SasTokenType.Comment or SasTokenType.MacroComment or
                SasTokenType.CardsData or SasTokenType.EmbeddedCode)
            {
                continue;
            }

            if (token.Type is SasTokenType.Text or SasTokenType.MacroKeyword or SasTokenType.MacroRef)
            {
                var raw = text.Substring(token.Start, token.Length);
                var upper = raw.ToUpperInvariant();
                var isMacroVariable = token.Start > 0 && text[token.Start - 1] == '&';
                pendingMacroQuote = false;

                if (token.Type == SasTokenType.MacroKeyword)
                {
                    if (upper == "%MACRO")
                    {
                        macroStack.Push(section);
                        section = Section.Macro;
                        inHeader = true;
                        headerKind = HeaderKind.Macro;
                        expectMacroName = true;
                        expectProcName = false;
                        statementStart = false;
                        pendingSectionEnd = false;
                        currentOptions = null;
                        token.Type = SasTokenType.MacroSectionKeyword;
                    }
                    else if (upper == "%MEND")
                    {
                        section = macroStack.Count > 0 ? macroStack.Pop() : Section.Global;
                        inHeader = false;
                        headerKind = HeaderKind.None;
                        expectMacroName = false;
                        expectProcName = false;
                        statementStart = false;
                        pendingSectionEnd = false;
                        currentOptions = null;
                        token.Type = SasTokenType.MacroSectionKeyword;
                    }
                    else
                    {
                        if (upper is "%STR" or "%NRSTR" or "%QUOTE" or "%NRQUOTE")
                        {
                            pendingMacroQuote = true;
                        }

                        currentOptions = GetMacroStatementOptions(upper[1..]);
                        statementStart = false;
                    }

                    continue;
                }

                if (token.Type == SasTokenType.MacroRef || isMacroVariable)
                {
                    statementStart = false;
                    continue;
                }

                if (expectProcName)
                {
                    procName = upper;
                    section = procName is "SQL" or "FEDSQL" ? Section.Sql : Section.Proc;
                    expectProcName = false;
                    currentOptions = null;
                    token.Type = SasTokenType.ProcName;
                    statementStart = false;
                    continue;
                }

                if (headerKind == HeaderKind.Macro && expectMacroName)
                {
                    expectMacroName = false;
                    statementStart = false;
                    continue;
                }

                if (headerKind == HeaderKind.Macro && macroParameterDepth >= 0 &&
                    parenDepth >= macroParameterDepth && NextIs(text, tokens, index, "="))
                {
                    token.Type = SasTokenType.MacroKeywordParam;
                    statementStart = false;
                    continue;
                }

                if (statementStart)
                {
                    if (NextIs(text, tokens, index, ":"))
                    {
                        statementStart = false;
                        continue;
                    }

                    var nextToken = NextSignificant(tokens, index);
                    var isAssignment = nextToken >= 0 && GetTokenText(text, tokens[nextToken]) == "=";

                    if (!isAssignment && upper == "DATA")
                    {
                        section = Section.Data;
                        inHeader = true;
                        headerKind = HeaderKind.Data;
                        procName = string.Empty;
                        currentOptions = null;
                        token.Type = SasTokenType.SectionKeyword;
                        statementStart = false;
                        pendingSectionEnd = false;
                        continue;
                    }

                    if (!isAssignment && upper is "PROC" or "PROCEDURE")
                    {
                        section = Section.Proc;
                        inHeader = true;
                        headerKind = HeaderKind.Proc;
                        expectProcName = true;
                        procName = string.Empty;
                        currentOptions = null;
                        token.Type = SasTokenType.SectionKeyword;
                        statementStart = false;
                        pendingSectionEnd = false;
                        continue;
                    }

                    if (!isAssignment && upper is "RUN" or "QUIT")
                    {
                        token.Type = SasTokenType.SectionKeyword;
                        var next = NextSignificant(tokens, index);
                        if (next >= 0 && GetTokenText(text, tokens[next]) == "CANCEL")
                        {
                            tokens[next].Type = SasTokenType.SectionKeyword;
                        }

                        pendingSectionEnd = true;
                        currentOptions = null;
                        statementStart = false;
                        continue;
                    }

                    if (isAssignment)
                    {
                        statementStart = false;
                        continue;
                    }

                    if (section == Section.Sql)
                    {
                        if (_keywords.SqlKeywords.Contains(upper))
                        {
                            token.Type = SasTokenType.Keyword;
                        }
                    }
                    else if (IsStatementKeyword(upper, section, procName))
                    {
                        token.Type = SasTokenType.Keyword;
                        currentOptions = GetStatementOptions(upper, section);
                    }
                    else if (IsFunctionCall(text, tokens, index) && _keywords.Functions.Contains(upper))
                    {
                        token.Type = SasTokenType.Keyword;
                    }

                    statementStart = false;
                    continue;
                }

                if (section == Section.Sql)
                {
                    if (_keywords.SqlKeywords.Contains(upper))
                    {
                        token.Type = SasTokenType.Keyword;
                    }
                    else if (IsFunctionCall(text, tokens, index) && _keywords.Functions.Contains(upper))
                    {
                        token.Type = SasTokenType.Keyword;
                    }

                    statementStart = false;
                    continue;
                }

                if (currentOptions is not null && currentOptions.Contains(upper))
                {
                    token.Type = SasTokenType.Keyword;
                }
                else if (inHeader && headerKind is HeaderKind.Data or HeaderKind.Proc &&
                    IsOptionWord(upper, section))
                {
                    if (NextIs(text, tokens, index, "=") || upper == "_NULL_" ||
                        (headerKind == HeaderKind.Proc && !NextIs(text, tokens, index, "(")))
                    {
                        token.Type = SasTokenType.Keyword;
                    }
                }
                else if (IsFunctionCall(text, tokens, index) && _keywords.Functions.Contains(upper))
                {
                    token.Type = SasTokenType.Keyword;
                }
                else if ((afterSlash || NextIs(text, tokens, index, "=")) && IsOptionWord(upper, section))
                {
                    token.Type = SasTokenType.Keyword;
                }
                else if (section == Section.Proc && IsLanguageControlWord(procName, upper))
                {
                    token.Type = SasTokenType.Keyword;
                }

                statementStart = false;
                continue;
            }

            if (token.Type != SasTokenType.Separator)
            {
                pendingMacroQuote = false;
                continue;
            }

            var separator = GetTokenText(text, token);

            if (pendingMacroQuote)
            {
                pendingMacroQuote = false;
                if (separator == "(")
                {
                    macroQuoteDepth = 1;
                    continue;
                }
            }

            if (macroQuoteDepth > 0)
            {
                if (separator == "(")
                {
                    macroQuoteDepth++;
                }
                else if (separator == ")")
                {
                    macroQuoteDepth--;
                }

                continue;
            }

            switch (separator)
            {
                case "(":
                    parenDepth++;
                    if (headerKind == HeaderKind.Macro && !expectMacroName && macroParameterDepth < 0)
                    {
                        macroParameterDepth = parenDepth;
                    }

                    break;
                case ")":
                    if (macroParameterDepth >= 0 && parenDepth <= macroParameterDepth)
                    {
                        macroParameterDepth = -1;
                    }

                    if (parenDepth > 0)
                    {
                        parenDepth--;
                    }

                    break;
                case "/":
                    afterSlash = true;
                    break;
                case ";":
                    if (pendingSectionEnd)
                    {
                        section = macroStack.Count > 0 ? Section.Macro : Section.Global;
                        pendingSectionEnd = false;
                    }

                    inHeader = false;
                    headerKind = HeaderKind.None;
                    expectProcName = false;
                    expectMacroName = false;
                    macroParameterDepth = -1;
                    parenDepth = 0;
                    afterSlash = false;
                    currentOptions = null;
                    statementStart = true;
                    break;
                case ":":
                    statementStart = true;
                    break;
            }
        }
    }

    private bool IsStatementKeyword(string word, Section section, string procName)
    {
        if (section == Section.Sql)
        {
            return _keywords.SqlKeywords.Contains(word);
        }

        if (_keywords.GlobalStatements.Contains(word))
        {
            return true;
        }

        return section switch
        {
            Section.Data => _keywords.DataStepStatements.Contains(word),
            Section.Proc => _keywords.ProcStatements.Contains(word) || IsLanguageControlWord(procName, word),
            _ => false
        };
    }

    private HashSet<string>? GetMacroStatementOptions(string name) =>
        _keywords.MacroStatementOptions.TryGetValue(name, out var macroOptions)
            ? macroOptions
            : _keywords.GlobalStatementOptions.TryGetValue(name, out var globalOptions)
                ? globalOptions
                : null;

    private HashSet<string>? GetStatementOptions(string word, Section section)
    {
        if (section == Section.Data &&
            _keywords.DataStepStatementOptions.TryGetValue(word, out var dataStepOptions))
        {
            return dataStepOptions;
        }

        return _keywords.GlobalStatementOptions.TryGetValue(word, out var globalOptions)
            ? globalOptions
            : null;
    }

    private bool IsOptionWord(string word, Section section)
    {
        return section switch
        {
            Section.Data => _keywords.DataSetOptions.Contains(word),
            Section.Proc => _keywords.ProcOptions.Contains(word) || _keywords.DataSetOptions.Contains(word),
            Section.Sql => false,
            _ => _keywords.DataSetOptions.Contains(word)
        };
    }

    private static bool IsLanguageControlWord(string procName, string word) =>
        EmbeddedProcedures.Contains(procName) &&
        word is "SUBMIT" or "INTERACTIVE" or "I" or "ENDSUBMIT" or "ENDINTERACTIVE";

    private static bool IsFunctionCall(string text, List<LexToken> tokens, int index)
    {
        var next = NextSignificant(tokens, index, skipComments: false);
        return next >= 0 && GetTokenText(text, tokens[next]) == "(";
    }

    private static int NextSignificant(List<LexToken> tokens, int index, bool skipComments = true)
    {
        for (var i = index + 1; i < tokens.Count; i++)
        {
            var type = tokens[i].Type;
            if (type is SasTokenType.Comment or SasTokenType.MacroComment or
                SasTokenType.CardsData or SasTokenType.EmbeddedCode)
            {
                continue;
            }

            return i;
        }

        return -1;
    }

    private static bool NextIs(string text, List<LexToken> tokens, int index, string expected)
    {
        var next = NextSignificant(tokens, index);
        return next >= 0 && GetTokenText(text, tokens[next]) == expected;
    }

    private static string GetTokenText(string text, LexToken token) =>
        text.Substring(token.Start, token.Length);

    private static SasDocument Split(string text, List<LexToken> tokens)
    {
        var lineStarts = GetLineStarts(text);
        var buckets = new List<SasTokenSpan>[lineStarts.Count];
        for (var i = 0; i < buckets.Length; i++)
        {
            buckets[i] = [];
        }

        foreach (var token in tokens)
        {
            var tokenEnd = token.Start + token.Length;
            var line = FindLineIndex(lineStarts, Math.Min(token.Start, Math.Max(0, text.Length - 1)));
            while (line < lineStarts.Count && lineStarts[line] < tokenEnd)
            {
                var lineStart = lineStarts[line];
                var lineEnd = GetLineContentEnd(text, lineStarts, line);
                var segmentStart = Math.Max(token.Start, lineStart);
                var segmentEnd = Math.Min(tokenEnd, lineEnd);
                if (segmentEnd > segmentStart)
                {
                    buckets[line].Add(new SasTokenSpan(
                        segmentStart - lineStart,
                        segmentEnd - segmentStart,
                        token.Type));
                }

                line++;
            }
        }

        return new SasDocument(text, buckets.Select(bucket => bucket.ToArray()).ToArray());
    }

    private static List<int> GetLineStarts(string text)
    {
        var starts = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }

                starts.Add(i + 1);
            }
            else if (text[i] == '\n' || text[i] == '\u2028' || text[i] == '\u2029')
            {
                starts.Add(i + 1);
            }
        }

        return starts;
    }

    private static int FindLineIndex(List<int> lineStarts, int offset)
    {
        var low = 0;
        var high = lineStarts.Count - 1;
        var result = 0;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            if (lineStarts[middle] <= offset)
            {
                result = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return result;
    }

    private static string GetLineContent(string text, List<int> lineStarts, int line)
    {
        var start = lineStarts[line];
        var end = GetLineContentEnd(text, lineStarts, line);
        return text.Substring(start, end - start);
    }

    private static int GetLineContentEnd(string text, List<int> lineStarts, int line)
    {
        var start = lineStarts[line];
        var next = line + 1 < lineStarts.Count ? lineStarts[line + 1] : text.Length;
        var end = next;
        while (end > start && IsNewLine(text[end - 1]))
        {
            end--;
        }

        return end;
    }

    private static bool IsBlankLine(string text, List<int> lineStarts, int line) =>
        GetLineContent(text, lineStarts, line).Trim().Length == 0;

    private static char NextNonSpace(string text, int position)
    {
        for (var i = position; i < text.Length; i++)
        {
            if (!IsSpace(text[i]) && !IsNewLine(text[i]))
            {
                return text[i];
            }
        }

        return '\0';
    }

    private static bool NextIs(string text, int position, char expected) =>
        position + 1 < text.Length && text[position + 1] == expected;

    private static bool IsSpace(char value) => value is ' ' or '\t' or '\u00A0';

    private static bool IsNewLine(char value) =>
        value is '\n' or '\r' or '\u2028' or '\u2029';

    private static int NewLineLength(string text, int position)
    {
        if (text[position] == '\r' && position + 1 < text.Length && text[position + 1] == '\n')
        {
            return 2;
        }

        return 1;
    }

    private static bool IsWordStart(char value) => char.IsLetter(value) || value == '_';

    private static bool IsWordPart(char value) => char.IsLetterOrDigit(value) || value == '_';

    private static void Add(List<LexToken> tokens, int start, int end, SasTokenType type)
    {
        if (end > start)
        {
            tokens.Add(new LexToken(start, end - start, type));
        }
    }

    private enum Section
    {
        Global,
        Data,
        Proc,
        Macro,
        Sql
    }

    private enum HeaderKind
    {
        None,
        Data,
        Proc,
        Macro
    }

    private sealed class LexToken
    {
        public LexToken(int start, int length, SasTokenType type)
        {
            Start = start;
            Length = length;
            Type = type;
        }

        public int Start { get; }

        public int Length { get; }

        public SasTokenType Type { get; set; }
    }
}
