using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using TKCode.Arc;

namespace SasCodeHub.Syntax;

/// <summary>
/// Gives an Arc <see cref="CodeEditor"/> SAS syntax highlighting.
/// <para>
/// Arc 1.3.4 ships 89 Monaco languages but has no public hook for a custom one, so this attaches the SAS-Syntax
/// lexer (<see cref="SasLexer"/>, ported from <c>D:\WpfControls\SAS-Syntax</c>) to the editor's own tokenization
/// pipeline: a small runtime-implemented <c>ITokenizationSupport</c> is registered for the language id <c>sas</c>,
/// and each SAS token type is mapped to a Monaco token class (keyword, comment, string, number, ...) so the
/// editor's light/dark theme colours it, with the bold tokens of the SAS-Syntax palette set through the font-style
/// bits of the token metadata.
/// </para>
/// </summary>
public static class SasCodeEditorSyntax
{
    public const string LanguageId = "sas";

    private static readonly ConditionalWeakTable<CodeEditor, SasEditorTokenizationBridge> s_bridges = new();
    private static readonly object s_sync = new();

    /// <summary>Registers the SAS language on <paramref name="editor"/> and turns its highlighting on.</summary>
    public static void Attach(CodeEditor editor)
    {
        lock (s_sync)
        {
            if (s_bridges.TryGetValue(editor, out var existing))
            {
                existing.UpdateText(editor.Text);
                return;
            }

            try
            {
                var bridge = SasEditorTokenizationBridge.Create(editor);
                s_bridges.Add(editor, bridge);
                editor.TextChanged += (_, _) => bridge.UpdateText(editor.Text);
                bridge.UpdateText(editor.Text);
                bridge.Register();
                if (editor.LanguageId == LanguageId)
                {
                    // Re-assigning the same value raises no change; step through plaintext so the model re-tokenizes.
                    editor.LanguageId = "plaintext";
                }

                editor.LanguageId = LanguageId;
                editor.Loaded += (_, _) => DisableAmbiguousUnicodeHighlight(editor);
                if (editor.IsLoaded)
                {
                    DisableAmbiguousUnicodeHighlight(editor);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[SasCodeEditorSyntax] Attach failed: {ex}");
            }
        }
    }

    /// <summary>
    /// Turns off the editor's yellow "ambiguous character" boxes: Chinese SAS code is full of full-width
    /// punctuation such as （） that the editor would otherwise outline as confusable with ASCII.
    /// </summary>
    private static void DisableAmbiguousUnicodeHighlight(CodeEditor editor)
    {
        try
        {
            var contributionType = Type.GetType("TKCode.Arc.UnicodeHighlighterContribution, TKCode.Arc.Editor.Controls");
            if (contributionType is null)
            {
                return;
            }

            var anyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var contribution = contributionType.GetMethod("Get", BindingFlags.Static | BindingFlags.Public)!.Invoke(null, [editor]);
            if (contribution is null)
            {
                return;
            }

            var optionsProperty = contributionType.GetProperty("Options", anyInstance)!;
            var options = optionsProperty.GetValue(contribution)!;
            var optionsType = options.GetType();
            var updated = optionsType.GetMethod("<Clone>$", anyInstance)!.Invoke(options, null)!;
            optionsType.GetProperty("AmbiguousCharacters", anyInstance)!.SetValue(updated, false);
            optionsProperty.SetValue(contribution, updated);
            contributionType.GetMethod("ClearDecorations", anyInstance)!.Invoke(contribution, null);
            contributionType.GetMethod("UpdateHighlighter", anyInstance)!.Invoke(contribution, null);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[SasCodeEditorSyntax] DisableAmbiguousUnicodeHighlight failed: {ex}");
        }
    }

    // Entry points called by the emitted ITokenizationSupport (public so the dynamic assembly can reach them).
    public static object GetInitialState(int handle) =>
        SasEditorTokenizationBridge.Get(handle).GetInitialState();

    public static object Tokenize(int handle, string line, bool hasEol, object state) =>
        SasEditorTokenizationBridge.Get(handle).Tokenize(line, hasEol, state);

    public static object TokenizeEncoded(int handle, string line, bool hasEol, object state) =>
        SasEditorTokenizationBridge.Get(handle).TokenizeEncoded(line, hasEol, state);
}

/// <summary>One editor's SAS tokenizer: the SAS-Syntax lexer plus the editor's token theme and language services.</summary>
internal sealed class SasEditorTokenizationBridge
{
    private static readonly Lazy<SasLexer> s_lexer = new(static () => new SasLexer(SasKeywordData.Load()));
    // Weak, because the bridge is kept alive by the editor's ConditionalWeakTable entry: once the detail view
    // (and its editor) is collected the bridge can go too instead of leaking one per visited post.
    private static readonly Dictionary<int, WeakReference<SasEditorTokenizationBridge>> s_byHandle = new();
    private static int s_nextHandle;
    private static readonly Lazy<DynamicTypes> s_dynamic = new(CreateDynamicTypes);

    private readonly object _sync = new();
    private readonly int _handle;
    private readonly object _services;
    private readonly object _themeService;
    private readonly MethodInfo _getColorTheme;
    private readonly MethodInfo _match;
    private readonly uint _fontStyleMask;
    private readonly uint _boldMask;
    private object? _encodedLanguageId;

    private string _text = string.Empty;
    private string _cachedText = string.Empty;
    private SasDocument? _document;
    private int _documentVersion;
    private int _version;

    private object? _cachedTheme;
    private PropertyInfo? _themeProperty;
    private readonly Dictionary<(string Type, bool Bold), uint> _metadataCache = new();

    private SasEditorTokenizationBridge(int handle, object services)
    {
        _handle = handle;
        _services = services;
        _themeService = GetProperty(services, "ThemeService");
        _getColorTheme = _themeService.GetType().GetMethod("GetColorTheme", AnyInstance)!;

        var metadata = s_dynamic.Value.MetadataConstsType;
        _fontStyleMask = (uint)metadata.GetField("FontStyleMask", AnyStatic)!.GetRawConstantValue()!;
        _boldMask = (uint)metadata.GetField("BoldMask", AnyStatic)!.GetRawConstantValue()!;
        _match = s_dynamic.Value.TokenThemeType.GetMethod("Match", AnyInstance)!;
    }

    private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    public static SasEditorTokenizationBridge Create(CodeEditor editor)
    {
        var services = typeof(CodeEditor).GetProperty("LanguageServices", AnyInstance)!.GetValue(editor)!;
        var handle = Interlocked.Increment(ref s_nextHandle);
        var bridge = new SasEditorTokenizationBridge(handle, services);
        lock (s_byHandle)
        {
            s_byHandle[handle] = new WeakReference<SasEditorTokenizationBridge>(bridge);
        }

        return bridge;
    }

    public static SasEditorTokenizationBridge Get(int handle)
    {
        lock (s_byHandle)
        {
            if (s_byHandle.TryGetValue(handle, out var weak) && weak.TryGetTarget(out var bridge))
            {
                return bridge;
            }
        }

        throw new InvalidOperationException($"SAS tokenizer handle {handle} is no longer alive.");
    }

    public void UpdateText(string? text)
    {
        lock (_sync)
        {
            _text = text ?? string.Empty;
        }
    }

    /// <summary>Registers the <c>sas</c> language metadata and its tokenizer with this editor's language services.</summary>
    public void Register()
    {
        var dynamic = s_dynamic.Value;
        var languageService = GetProperty(_services, "LanguageService");
        var languageServiceType = languageService.GetType();

        var extensionPointType = dynamic.ExtensionPointType;
        var extensionPoint = Activator.CreateInstance(
            extensionPointType,
            AnyInstance,
            binder: null,
            args: [SasCodeEditorSyntax.LanguageId],
            culture: null)!;
        extensionPointType.GetProperty("Extensions", AnyInstance)!.SetValue(extensionPoint, new[] { ".sas" });
        extensionPointType.GetProperty("Aliases", AnyInstance)!.SetValue(extensionPoint, new[] { "SAS", "sas" });
        languageServiceType.GetMethod("RegisterLanguage", AnyInstance)!.Invoke(languageService, [extensionPoint]);

        var codec = GetProperty(languageService, "Codec");
        _encodedLanguageId = codec.GetType().GetMethod("EncodeLanguageId", AnyInstance)!
            .Invoke(codec, [SasCodeEditorSyntax.LanguageId]);

        var support = dynamic.SupportConstructor.Invoke([_handle]);
        var registry = GetProperty(_services, "TokenizationRegistry");
        var register = registry.GetType().GetMethod(
            "Register",
            AnyInstance,
            binder: null,
            types: [typeof(string), dynamic.TokenizationSupportType],
            modifiers: null)!;
        register.Invoke(registry, [SasCodeEditorSyntax.LanguageId, support]);
    }

    public object GetInitialState()
    {
        lock (_sync)
        {
            _version++;
            return s_dynamic.Value.StateConstructor.Invoke([0, _version]);
        }
    }

    public object Tokenize(string line, bool hasEol, object state)
    {
        lock (_sync)
        {
            var dynamic = s_dynamic.Value;
            var (lineIndex, version) = ReadState(state);
            var spans = GetLineSpans(lineIndex, version);
            var tokenType = dynamic.TokenType;
            var tokens = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(tokenType))!;
            var first = spans.Length > 0 ? spans[0].Start : int.MaxValue;
            if (first > 0)
            {
                tokens.Add(dynamic.TokenConstructor.Invoke([0, string.Empty, SasCodeEditorSyntax.LanguageId]));
            }

            foreach (var span in spans)
            {
                tokens.Add(dynamic.TokenConstructor.Invoke(
                    [span.Start, MapTokenType(span.Type).MonacoType, SasCodeEditorSyntax.LanguageId]));
            }

            var endState = dynamic.StateConstructor.Invoke([lineIndex + 1, version]);
            return dynamic.TokenizationResultConstructor.Invoke([tokens, endState]);
        }
    }

    public object TokenizeEncoded(string line, bool hasEol, object state)
    {
        lock (_sync)
        {
            var dynamic = s_dynamic.Value;
            var (lineIndex, version) = ReadState(state);
            var spans = GetLineSpans(lineIndex, version);
            var theme = GetCurrentTheme();
            if (!ReferenceEquals(theme, _cachedTheme))
            {
                _cachedTheme = theme;
                _metadataCache.Clear();
            }

            var tokens = new List<uint>(Math.Min(spans.Length * 2 + 2, 128));
            var lastMetadata = 0u;
            var first = spans.Length > 0 ? spans[0].Start : int.MaxValue;
            if (first > 0)
            {
                Emit(0, GetMetadata(string.Empty, bold: false));
            }

            foreach (var span in spans)
            {
                var mapped = MapTokenType(span.Type);
                Emit(span.Start, GetMetadata(mapped.MonacoType, mapped.Bold));
            }

            var endState = dynamic.StateConstructor.Invoke([lineIndex + 1, version]);
            return dynamic.EncodedTokenizationResultConstructor.Invoke([tokens.ToArray(), endState]);

            void Emit(int offset, uint metadata)
            {
                if (metadata == lastMetadata)
                {
                    return;
                }

                lastMetadata = metadata;
                tokens.Add((uint)Math.Max(0, offset));
                tokens.Add(metadata);
            }
        }
    }

    private (int LineIndex, int Version) ReadState(object state)
    {
        var dynamic = s_dynamic.Value;
        var lineIndex = (int)dynamic.LineField.GetValue(state)!;
        var version = (int)dynamic.VersionField.GetValue(state)!;
        return (lineIndex, version);
    }

    private SasTokenSpan[] GetLineSpans(int lineIndex, int version)
    {
        if (_document is null || !string.Equals(_cachedText, _text, StringComparison.Ordinal) || _documentVersion != version)
        {
            _cachedText = _text;
            _document = s_lexer.Value.Tokenize(_text);
            _documentVersion = version;
        }

        return (uint)lineIndex < (uint)_document.Lines.Count
            ? _document.Lines[lineIndex]
            : [];
    }

    private object GetCurrentTheme()
    {
        var colorTheme = _getColorTheme.Invoke(_themeService, null)!;
        _themeProperty ??= colorTheme.GetType().GetProperty("TokenTheme", AnyInstance)!;
        return _themeProperty.GetValue(colorTheme)!;
    }

    private uint GetMetadata(string monacoType, bool bold)
    {
        if (_metadataCache.TryGetValue((monacoType, bold), out var metadata))
        {
            return metadata;
        }

        metadata = (uint)_match.Invoke(_cachedTheme, [_encodedLanguageId, monacoType])!;
        if (bold)
        {
            metadata = (metadata & ~_fontStyleMask) | _boldMask;
        }

        _metadataCache[(monacoType, bold)] = metadata;
        return metadata;
    }

    /// <summary>
    /// Maps a SAS-Syntax token type to a Monaco token class of the editor's theme and whether the SAS-Syntax palette
    /// draws it bold. The choices follow the SAS-Syntax light/dark colours: blue keywords and proc names, green
    /// comments, red strings, teal numbers and dates, light-blue macro parameters.
    /// </summary>
    private static (string MonacoType, bool Bold) MapTokenType(SasTokenType type) => type switch
    {
        SasTokenType.Keyword => ("keyword", false),
        SasTokenType.SectionKeyword => ("keyword", true),
        SasTokenType.ProcName => ("keyword", true),
        SasTokenType.Comment => ("comment", false),
        SasTokenType.MacroComment => ("comment", false),
        SasTokenType.MacroKeyword => ("keyword", false),
        SasTokenType.MacroRef => (string.Empty, true),
        SasTokenType.MacroSectionKeyword => (string.Empty, true),
        SasTokenType.MacroKeywordParam => ("variable", false),
        SasTokenType.CardsData => ("string", false),
        SasTokenType.String => ("string", false),
        SasTokenType.Date => ("number", true),
        SasTokenType.Time => ("number", true),
        SasTokenType.DateTime => ("number", true),
        SasTokenType.Bitmask => ("number", true),
        SasTokenType.NameLiteral => ("string", true),
        SasTokenType.HexLiteral => ("number", true),
        SasTokenType.Numeric => ("number", true),
        SasTokenType.Format => ("number", false),
        _ => (string.Empty, false)
    };

    private static object GetProperty(object target, string name) =>
        target.GetType().GetProperty(name, AnyInstance)!.GetValue(target)!;

    private sealed class DynamicTypes
    {
        public required Type TokenizationSupportType { get; init; }

        public required Type TokenType { get; init; }

        public required Type StateType { get; init; }

        public required Type ExtensionPointType { get; init; }

        public required Type TokenThemeType { get; init; }

        public required Type MetadataConstsType { get; init; }

        public required ConstructorInfo SupportConstructor { get; init; }

        public required ConstructorInfo StateConstructor { get; init; }

        public required ConstructorInfo TokenizationResultConstructor { get; init; }

        public required ConstructorInfo EncodedTokenizationResultConstructor { get; init; }

        public required ConstructorInfo TokenConstructor { get; init; }

        public required FieldInfo LineField { get; init; }

        public required FieldInfo VersionField { get; init; }
    }

    /// <summary>
    /// Builds the two tiny runtime types the editor's tokenizer contract needs: a line state carrying the line
    /// index and document version, and an <c>ITokenizationSupport</c> forwarding to this bridge. They live in a
    /// dynamic assembly marked with <c>IgnoresAccessChecksTo</c> for TKCode.Arc.Monarch, whose contracts are internal.
    /// </summary>
    private static DynamicTypes CreateDynamicTypes()
    {
        var monarch = Assembly.Load("TKCode.Arc.Monarch");
        var iState = monarch.GetType("TKCode.Arc.Editor.Languages.IState")!;
        var iSupport = monarch.GetType("TKCode.Arc.Editor.Languages.ITokenizationSupport")!;
        var tokenizationResult = monarch.GetType("TKCode.Arc.Editor.Languages.TokenizationResult")!;
        var encodedResult = monarch.GetType("TKCode.Arc.Editor.Languages.EncodedTokenizationResult")!;
        var token = monarch.GetType("TKCode.Arc.Editor.Languages.Token")!;
        var extensionPoint = monarch.GetType("TKCode.Arc.Editor.Languages.LanguageExtensionPoint")!;
        var tokenTheme = monarch.GetType("TKCode.Arc.Editor.Languages.TokenTheme")!;
        var metadataConsts = monarch.GetType("TKCode.Arc.Editor.Tokens.MetadataConsts")!;

        var assemblyName = new AssemblyName("SasCodeHub.SasEditorDynamic");
        var assembly = AssemblyBuilder.DefineDynamicAssembly(assemblyName, AssemblyBuilderAccess.Run);
        var module = assembly.DefineDynamicModule("Main");

        var attributeType = DefineIgnoresAccessChecksTo(module);
        assembly.SetCustomAttribute(new CustomAttributeBuilder(
            attributeType.GetConstructor([typeof(string)])!,
            ["TKCode.Arc.Monarch"]));

        // ---- SasLineState : IState
        var stateBuilder = module.DefineType(
            "SasCodeHub.Syntax.Dynamic.SasLineState",
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class,
            typeof(object),
            [iState]);
        var lineField = stateBuilder.DefineField("LineIndex", typeof(int), FieldAttributes.Public);
        var versionField = stateBuilder.DefineField("Version", typeof(int), FieldAttributes.Public);
        var stateCtor = stateBuilder.DefineConstructor(
            MethodAttributes.Public, CallingConventions.Standard, [typeof(int), typeof(int)]);
        var il = stateCtor.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, typeof(object).GetConstructor(Type.EmptyTypes)!);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Stfld, lineField);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_2);
        il.Emit(OpCodes.Stfld, versionField);
        il.Emit(OpCodes.Ret);

        var clone = stateBuilder.DefineMethod(
            "Clone",
            MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.NewSlot | MethodAttributes.HideBySig,
            iState,
            Type.EmptyTypes);
        il = clone.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, lineField);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, versionField);
        il.Emit(OpCodes.Newobj, stateCtor);
        il.Emit(OpCodes.Ret);
        stateBuilder.DefineMethodOverride(clone, iState.GetMethod("Clone")!);

        var equals = stateBuilder.DefineMethod(
            "Equals",
            MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.NewSlot | MethodAttributes.HideBySig,
            typeof(bool),
            [iState]);
        il = equals.GetILGenerator();
        var notEqual = il.DefineLabel();
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Isinst, stateBuilder);
        il.Emit(OpCodes.Brfalse, notEqual);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Castclass, stateBuilder);
        il.Emit(OpCodes.Ldfld, lineField);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, lineField);
        il.Emit(OpCodes.Bne_Un, notEqual);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Castclass, stateBuilder);
        il.Emit(OpCodes.Ldfld, versionField);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, versionField);
        il.Emit(OpCodes.Bne_Un, notEqual);
        il.Emit(OpCodes.Ldc_I4_1);
        il.Emit(OpCodes.Ret);
        il.MarkLabel(notEqual);
        il.Emit(OpCodes.Ldc_I4_0);
        il.Emit(OpCodes.Ret);
        stateBuilder.DefineMethodOverride(equals, iState.GetMethod("Equals", [iState])!);
        var stateType = stateBuilder.CreateType()!;

        // ---- SasTokenizationSupport : ITokenizationSupport
        var bridgeType = typeof(SasCodeEditorSyntax);
        var getInitialState = bridgeType.GetMethod(nameof(SasCodeEditorSyntax.GetInitialState), BindingFlags.Public | BindingFlags.Static)!;
        var tokenize = bridgeType.GetMethod(nameof(SasCodeEditorSyntax.Tokenize), BindingFlags.Public | BindingFlags.Static)!;
        var tokenizeEncoded = bridgeType.GetMethod(nameof(SasCodeEditorSyntax.TokenizeEncoded), BindingFlags.Public | BindingFlags.Static)!;

        var supportBuilder = module.DefineType(
            "SasCodeHub.Syntax.Dynamic.SasTokenizationSupport",
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class,
            typeof(object),
            [iSupport]);
        var handleField = supportBuilder.DefineField("_handle", typeof(int), FieldAttributes.Private);
        var supportCtor = supportBuilder.DefineConstructor(
            MethodAttributes.Public, CallingConventions.Standard, [typeof(int)]);
        il = supportCtor.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, typeof(object).GetConstructor(Type.EmptyTypes)!);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Stfld, handleField);
        il.Emit(OpCodes.Ret);

        const MethodAttributes InterfaceMethod =
            MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.Final | MethodAttributes.NewSlot | MethodAttributes.HideBySig;

        var getInitialMethod = supportBuilder.DefineMethod("GetInitialState", InterfaceMethod, iState, Type.EmptyTypes);
        il = getInitialMethod.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, handleField);
        il.Emit(OpCodes.Call, getInitialState);
        il.Emit(OpCodes.Castclass, iState);
        il.Emit(OpCodes.Ret);
        supportBuilder.DefineMethodOverride(getInitialMethod, iSupport.GetMethod("GetInitialState")!);

        var tokenizeMethod = supportBuilder.DefineMethod(
            "Tokenize", InterfaceMethod, tokenizationResult, [typeof(string), typeof(bool), iState]);
        il = tokenizeMethod.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, handleField);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Ldarg_2);
        il.Emit(OpCodes.Ldarg_3);
        il.Emit(OpCodes.Call, tokenize);
        il.Emit(OpCodes.Castclass, tokenizationResult);
        il.Emit(OpCodes.Ret);
        supportBuilder.DefineMethodOverride(tokenizeMethod, iSupport.GetMethod("Tokenize")!);

        var tokenizeEncodedMethod = supportBuilder.DefineMethod(
            "TokenizeEncoded", InterfaceMethod, encodedResult, [typeof(string), typeof(bool), iState]);
        il = tokenizeEncodedMethod.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, handleField);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Ldarg_2);
        il.Emit(OpCodes.Ldarg_3);
        il.Emit(OpCodes.Call, tokenizeEncoded);
        il.Emit(OpCodes.Castclass, encodedResult);
        il.Emit(OpCodes.Ret);
        supportBuilder.DefineMethodOverride(tokenizeEncodedMethod, iSupport.GetMethod("TokenizeEncoded")!);

        var supportType = supportBuilder.CreateType()!;

        return new DynamicTypes
        {
            TokenizationSupportType = iSupport,
            TokenType = token,
            StateType = stateType,
            ExtensionPointType = extensionPoint,
            TokenThemeType = tokenTheme,
            MetadataConstsType = metadataConsts,
            SupportConstructor = supportType.GetConstructor([typeof(int)])!,
            StateConstructor = stateType.GetConstructor([typeof(int), typeof(int)])!,
            TokenizationResultConstructor = tokenizationResult.GetConstructor([typeof(IReadOnlyList<>).MakeGenericType(token), iState])!,
            EncodedTokenizationResultConstructor = encodedResult.GetConstructor([typeof(uint[]), iState])!,
            TokenConstructor = token.GetConstructor([typeof(int), typeof(string), typeof(string)])!,
            LineField = stateType.GetField("LineIndex", AnyInstance)!,
            VersionField = stateType.GetField("Version", AnyInstance)!
        };
    }

    private static Type DefineIgnoresAccessChecksTo(ModuleBuilder module)
    {
        var builder = module.DefineType(
            "System.Runtime.CompilerServices.IgnoresAccessChecksToAttribute",
            TypeAttributes.Public | TypeAttributes.Sealed | TypeAttributes.Class,
            typeof(Attribute));
        var nameField = builder.DefineField("_assemblyName", typeof(string), FieldAttributes.Private);
        var ctor = builder.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, [typeof(string)]);
        var il = ctor.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Call, typeof(Attribute).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, Type.EmptyTypes)!);
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Stfld, nameField);
        il.Emit(OpCodes.Ret);

        var getter = builder.DefineMethod(
            "get_AssemblyName",
            MethodAttributes.Public | MethodAttributes.SpecialName | MethodAttributes.HideBySig,
            typeof(string),
            Type.EmptyTypes);
        il = getter.GetILGenerator();
        il.Emit(OpCodes.Ldarg_0);
        il.Emit(OpCodes.Ldfld, nameField);
        il.Emit(OpCodes.Ret);
        var property = builder.DefineProperty("AssemblyName", PropertyAttributes.None, typeof(string), null);
        property.SetGetMethod(getter);

        return builder.CreateType()!;
    }
}
