using System.Text.Json;
using System.Text.Json.Serialization;

namespace SasCodeHub.Syntax;

public sealed class SasKeywordData
{
    private static readonly string[] SqlExtras =
    [
        "CREATE", "TABLE", "VIEW", "INDEX", "INSERT", "UPDATE", "DELETE", "ALTER", "DROP",
        "SET", "VALUES", "ON", "USING", "NATURAL", "CONSTRAINT", "DEFAULT", "CHECK",
        "DATABASE", "SCHEMA", "PROCEDURE", "TRIGGER", "VALIDATE", "DESCRIBE", "CONTENTS",
        "RESET", "REMOVE", "WITH", "OPTION", "CONNECTION", "TO", "SEPARATED", "EXCLUSIVE",
        "FOR", "OF", "ESCAPE", "ANY", "SOME", "NULL", "IS", "CALCULATED", "FEEDBACK",
        "PRINT", "NOPRINT", "OUTOBS", "INOBS", "TIMING", "STIMER", "NOEXEC", "UNDO_POLICY",
        "REPLACE", "SINGLE", "MULTIPLE", "DATA", "OUT", "BY", "ORDER", "GROUP",
        "ADD", "COLUMN", "RENAME", "MODIFY", "CASCADE", "RESTRICT", "CURSOR", "FETCH",
        "OPEN", "CLOSE", "PREPARE", "EXECUTE", "COMMIT", "ROLLBACK", "TRANSACTION",
        "AUTOCOMMIT", "THREADS", "CONSTRAINT", "DISTINCTROW", "TRUNCATE"
    ];

    private static readonly string[] DataStepExtras =
    [
        "LINES", "LINES4", "PARMCARDS", "PARMCARDS4"
    ];

    private static readonly string[] OptionExtras =
    [
        "_NULL_", "_ALL_", "_NUMERIC_", "_CHARACTER_", "DESCENDING", "NOPRINT", "NOOBS",
        "NOMISS", "NODUPKEY", "NODUP", "AUTONAME", "MISSING", "UNIQUE", "SORTEDBY"
    ];

    private static readonly string[] ProcStatementExtras =
    [
        "SUBMIT", "INTERACTIVE", "I", "ENDSUBMIT", "ENDINTERACTIVE", "ODS", "TITLE",
        "FOOTNOTE", "OPTIONS", "LIBNAME", "FILENAME", "WHERE", "BY", "CLASS", "VAR",
        "TABLES", "MODEL", "WEIGHT", "ID", "OUTPUT", "FORMAT", "LABEL"
    ];

    private SasKeywordData()
    {
    }

    public required HashSet<string> ProcNames { get; init; }

    public required HashSet<string> DataStepStatements { get; init; }

    public required HashSet<string> GlobalStatements { get; init; }

    public required HashSet<string> DataSetOptions { get; init; }

    public required HashSet<string> MacroKeywords { get; init; }

    public required HashSet<string> SqlKeywords { get; init; }

    public required HashSet<string> Functions { get; init; }

    public required HashSet<string> ProcStatements { get; init; }

    public required HashSet<string> ProcGlobalStatements { get; init; }

    public required HashSet<string> ProcOptions { get; init; }

    public required IReadOnlyDictionary<string, HashSet<string>> GlobalStatementOptions { get; init; }

    public required IReadOnlyDictionary<string, HashSet<string>> DataStepStatementOptions { get; init; }

    public required IReadOnlyDictionary<string, HashSet<string>> MacroStatementOptions { get; init; }

    public required IReadOnlyDictionary<string, HashSet<string>> ProcHeaderOptions { get; init; }

    public required IReadOnlyDictionary<string, IReadOnlyDictionary<string, HashSet<string>>> ProcStatementOptions { get; init; }

    public bool IsKnownProc(string procName) =>
        ProcHeaderOptions.ContainsKey(procName) || ProcStatementOptions.ContainsKey(procName);

    public static SasKeywordData Load()
    {
        using var stream = typeof(SasKeywordData).Assembly
            .GetManifestResourceStream("SasCodeHub.Assets.sas-keywords.json")
            ?? throw new InvalidOperationException("未找到内置的 SAS 关键字数据。");

        var data = JsonSerializer.Deserialize(stream, SasKeywordJsonContext.Default.KeywordFile)
            ?? throw new InvalidOperationException("无法解析内置的 SAS 关键字数据。");

        var globalOptions = BuildMap(data.GlobalStatementOptions);
        var macroOptions = BuildMap(data.MacroStatementOptions);
        if (globalOptions.TryGetValue("ODS", out var odsOptions))
        {
            odsOptions.Add("ATTRS");
            odsOptions.Add("CHTML");
        }

        if (macroOptions.TryGetValue("MACRO", out var macroDefinitionOptions))
        {
            macroDefinitionOptions.Add("PBUFF");
        }

        return new SasKeywordData
        {
            ProcNames = BuildSet(data.ProcNames),
            DataStepStatements = BuildSet(data.DataStepStatements, DataStepExtras),
            GlobalStatements = BuildSet(data.GlobalStatements, ["ODS"]),
            DataSetOptions = BuildSet(data.DsOptions, OptionExtras),
            MacroKeywords = BuildSet(data.MacroStatements, data.MacroFunctions),
            SqlKeywords = BuildSet(data.SqlKeywords, SqlExtras),
            Functions = BuildSet(data.Functions),
            ProcStatements = BuildSet(data.ProcStatements, ProcStatementExtras),
            ProcGlobalStatements = BuildSet(data.ProcGlobalStatements),
            ProcOptions = BuildSet(data.ProcOptions, OptionExtras),
            GlobalStatementOptions = globalOptions,
            DataStepStatementOptions = BuildMap(data.DataStepStatementOptions),
            MacroStatementOptions = macroOptions,
            ProcHeaderOptions = BuildMap(data.ProcHeaderOptions),
            ProcStatementOptions = BuildProcStatementMap(data.ProcStatementOptions)
        };
    }

    private static Dictionary<string, IReadOnlyDictionary<string, HashSet<string>>> BuildProcStatementMap(
        Dictionary<string, Dictionary<string, string[]>>? source)
    {
        var map = new Dictionary<string, IReadOnlyDictionary<string, HashSet<string>>>(StringComparer.Ordinal);
        if (source is null)
        {
            return map;
        }

        foreach (var (procName, statements) in source)
        {
            var statementMap = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            if (statements is not null)
            {
                foreach (var (statement, values) in statements)
                {
                    statementMap[statement.Trim().ToUpperInvariant()] = new HashSet<string>(
                        (values ?? []).Select(value => value.Trim().ToUpperInvariant()).Where(value => value.Length > 0),
                        StringComparer.Ordinal);
                }
            }

            map[procName.Trim().ToUpperInvariant()] = statementMap;
        }

        return map;
    }

    private static Dictionary<string, HashSet<string>> BuildMap(Dictionary<string, string[]>? source)
    {
        var map = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        if (source is null)
        {
            return map;
        }

        foreach (var (key, values) in source)
        {
            var options = BuildSet(values);
            if (options.Count > 0)
            {
                map[key.Trim().ToUpperInvariant()] = options;
            }
        }

        return map;
    }

    private static HashSet<string> BuildSet(IEnumerable<string>? values, params string[] extras) =>
        new(
            (values ?? []).Concat(extras)
                .Select(value => value.Trim().ToUpperInvariant())
                .Where(value => value.Length > 0),
            StringComparer.Ordinal);

    internal sealed class KeywordFile
    {
        public string[] ProcNames { get; set; } = [];

        public string[] DataStepStatements { get; set; } = [];

        public string[] GlobalStatements { get; set; } = [];

        public string[] DsOptions { get; set; } = [];

        public string[] MacroStatements { get; set; } = [];

        public string[] MacroFunctions { get; set; } = [];

        public string[] SqlKeywords { get; set; } = [];

        public string[] Functions { get; set; } = [];

        public string[] ProcStatements { get; set; } = [];

        public string[] ProcGlobalStatements { get; set; } = [];

        public string[] ProcOptions { get; set; } = [];

        public Dictionary<string, string[]>? GlobalStatementOptions { get; set; }

        public Dictionary<string, string[]>? DataStepStatementOptions { get; set; }

        public Dictionary<string, string[]>? MacroStatementOptions { get; set; }

        public Dictionary<string, string[]>? ProcHeaderOptions { get; set; }

        public Dictionary<string, Dictionary<string, string[]>>? ProcStatementOptions { get; set; }
    }
}

/// <summary>The keyword file's serializer, generated at build time (no reflection, trimming and AOT safe).</summary>
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(SasKeywordData.KeywordFile))]
internal sealed partial class SasKeywordJsonContext : JsonSerializerContext
{
}
