using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace WavyFi.Localization;

/// <summary>An interface language: its code (the file name under
/// Resources/Lang and the value saved in the settings) and the name it
/// calls itself.</summary>
public sealed record LanguageInfo(string Code, string NativeName);

/// <summary>
/// The interface language shared by the window, the command line and the
/// advice engine. Text lives in one embedded JSON file per language
/// (Resources/Lang/&lt;code&gt;.json) with two sections:
/// <list type="bullet">
/// <item>"texts" — interface strings by key ("col.ssid", "status.paused"),
/// with {0}-style placeholders;</item>
/// <item>"values" — the words the engine puts in table cells ("yes",
/// "push button", "Router"), keyed by their English form.</item>
/// </list>
/// Scan data (network names, vendors, WPS texts), names of standards and
/// units are never translated. Model values stay in English everywhere
/// below the display layer, so logic, sorting keys and scripted CSV output
/// do not depend on the language.
/// </summary>
public static class Loc
{
    public const string DefaultLanguage = "en";

    public static IReadOnlyList<LanguageInfo> Languages { get; } = new[]
    {
        new LanguageInfo("en", "English"),
        new LanguageInfo("bg", "Български"),
        new LanguageInfo("de", "Deutsch"),
        new LanguageInfo("fr", "Français"),
        new LanguageInfo("es", "Español"),
        new LanguageInfo("zh-CN", "简体中文"),
    };

    private static readonly ConcurrentDictionary<string, Catalogue> Loaded = new();
    private static volatile Catalogue _current = In(DefaultLanguage);

    /// <summary>The English catalogue: the source every other language is
    /// checked against, and the fallback for a missing key.</summary>
    public static Catalogue English => In(DefaultLanguage);

    public static Catalogue Current => _current;

    /// <summary>Code of the language in use.</summary>
    public static string Language => _current.Code;

    /// <summary>Raised after the language changed, on the thread that
    /// changed it.</summary>
    public static event Action? LanguageChanged;

    /// <summary>The supported language a code stands for: an exact match,
    /// else the same language of another region ("de-AT" is "de", "zh-TW"
    /// is "zh-CN"), else null.</summary>
    public static string? Resolve(string? code)
    {
        if (string.IsNullOrWhiteSpace(code)) return null;
        code = code.Trim();
        foreach (var language in Languages)
            if (language.Code.Equals(code, StringComparison.OrdinalIgnoreCase))
                return language.Code;

        string primary = code.Split('-', '_')[0];
        foreach (var language in Languages)
            if (language.Code.Split('-')[0].Equals(primary, StringComparison.OrdinalIgnoreCase))
                return language.Code;
        return null;
    }

    /// <summary>Switches the language; an unsupported code selects English.</summary>
    public static void SetLanguage(string? code)
    {
        var catalogue = In(Resolve(code) ?? DefaultLanguage);
        if (ReferenceEquals(catalogue, _current)) return;
        _current = catalogue;
        LanguageChanged?.Invoke();
    }

    /// <summary>The catalogue of one language, whatever the current one is.</summary>
    public static Catalogue In(string code) =>
        Loaded.GetOrAdd(Resolve(code) ?? DefaultLanguage, Catalogue.Load);

    /// <summary>Interface text by key, in the current language.</summary>
    public static string T(string key) => _current.T(key);

    /// <summary>Interface text with its {0}-style placeholders filled in.</summary>
    public static string F(string key, params object?[] args) => _current.F(key, args);

    /// <summary>A table-cell word (or a comma/parenthesis list of them) in
    /// the current language.</summary>
    public static string Value(string canonical) => _current.Value(canonical);

    /// <summary>The stand-in names the engine gives things without one.</summary>
    public static string Placeholder(string canonical) => _current.Placeholder(canonical);
}

/// <summary>The texts of one language.</summary>
public sealed class Catalogue
{
    private readonly Dictionary<string, string> _texts;
    private readonly Dictionary<string, string> _values;
    private readonly Catalogue? _fallback;

    private Catalogue(string code, Dictionary<string, string> texts,
        Dictionary<string, string> values, Catalogue? fallback)
    {
        Code = code;
        _texts = texts;
        _values = values;
        _fallback = fallback;
    }

    public string Code { get; }
    public IReadOnlyDictionary<string, string> Texts => _texts;
    public IReadOnlyDictionary<string, string> Values => _values;

    /// <summary>Text by key; English when this language lacks the key, the
    /// key itself when English lacks it too (visible, so it gets noticed).</summary>
    public string T(string key) =>
        _texts.TryGetValue(key, out var text) ? text : _fallback?.T(key) ?? key;

    /// <summary>Numbers are formatted the same in every language (decimal
    /// point, no grouping) to match the table cells.</summary>
    public string F(string key, params object?[] args) =>
        string.Format(CultureInfo.InvariantCulture, T(key), args);

    /// <summary>Translates an engine value: the whole text when the
    /// vocabulary has it ("on (802.11b device present)"), otherwise piece by
    /// piece between commas and parentheses ("PIN (label, display), push
    /// button"). Anything outside the vocabulary is returned unchanged.</summary>
    public string Value(string canonical)
    {
        if (string.IsNullOrEmpty(canonical)) return "";
        if (_values.TryGetValue(canonical, out var whole)) return whole;
        if (canonical.IndexOfAny(PieceSeparators) < 0) return canonical;

        var result = new StringBuilder(canonical.Length + 16);
        int start = 0;
        for (int i = 0; i <= canonical.Length; i++)
        {
            if (i < canonical.Length && Array.IndexOf(PieceSeparators, canonical[i]) < 0)
                continue;
            AppendPiece(result, canonical.AsSpan(start, i - start));
            if (i < canonical.Length) result.Append(canonical[i]);
            start = i + 1;
        }
        return result.ToString();
    }

    private static readonly char[] PieceSeparators = { ',', '(', ')' };

    private void AppendPiece(StringBuilder result, ReadOnlySpan<char> piece)
    {
        var word = piece.Trim();
        if (word.IsEmpty)
        {
            result.Append(piece);
            return;
        }
        int lead = piece.IndexOf(word);
        result.Append(piece[..lead]);
        var text = word.ToString();
        result.Append(_values.TryGetValue(text, out var translated) ? translated : text);
        result.Append(piece[(lead + word.Length)..]);
    }

    /// <summary>"(hidden)", "(unknown vendor)" and "(unnamed)" stand in for
    /// a missing name; any other text is a real name and is left alone.</summary>
    public string Placeholder(string canonical) => canonical switch
    {
        "(hidden)" => T("net.hidden"),
        "(unknown vendor)" => T("vendor.unknown"),
        "(unnamed)" => T("peer.unnamed"),
        _ => canonical,
    };

    internal static Catalogue Load(string code)
    {
        var assembly = typeof(Catalogue).Assembly;
        using var stream = assembly.GetManifestResourceStream($"WavyFi.Lang.{code}.json")
            ?? throw new InvalidOperationException($"Language file '{code}.json' is not embedded.");
        using var document = JsonDocument.Parse(stream, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });

        var texts = ReadSection(document.RootElement, "texts");
        var values = ReadSection(document.RootElement, "values");
        var fallback = code == Loc.DefaultLanguage ? null : Loc.English;
        return new Catalogue(code, texts, values, fallback);
    }

    private static Dictionary<string, string> ReadSection(JsonElement root, string name)
    {
        var section = new Dictionary<string, string>(StringComparer.Ordinal);
        if (root.TryGetProperty(name, out var element) && element.ValueKind == JsonValueKind.Object)
            foreach (var property in element.EnumerateObject())
                section[property.Name] = property.Value.GetString() ?? "";
        return section;
    }
}
