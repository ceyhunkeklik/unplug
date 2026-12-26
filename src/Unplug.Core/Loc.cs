using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Unplug;

/// <summary>
/// All user-visible text. One embedded JSON file per language in the Languages folder; adding a language means adding a file.
/// </summary>
public static class Loc
{
    const string Fallback = "en-US", Prefix = "lang.", Suffix = ".json";

    sealed record Table(string Setting, string Tag, CultureInfo Format, bool RightToLeft, Dictionary<string, string> Texts);

    static readonly CultureInfo s_windowsLanguage = CultureInfo.CurrentUICulture, s_windowsFormat = CultureInfo.CurrentCulture;
    static readonly Dictionary<string, string> s_english = Read(Fallback);

    public static IReadOnlyList<string> Tags { get; } =
        [.. typeof(Loc).Assembly.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).Select(n => n[Prefix.Length..^Suffix.Length]).Order(StringComparer.Ordinal)];

    static volatile Table s_now = Build("");

    /// <summary>The chosen language, empty when it follows Windows.</summary>
    public static string Setting => s_now.Setting;
    public static string Tag => s_now.Tag;
    public static bool RightToLeft => s_now.RightToLeft;

    /// <summary>
    /// Call first thing in a process. Everything not formatted through this class is then culture-independent, so files
    /// and pipe messages look the same whatever the language is.
    /// </summary>
    public static void Start(string setting)
    {
        Use(setting);
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
    }

    /// <summary>An empty setting follows Windows. Returns whether anything changed.</summary>
    public static bool Use(string? setting)
    {
        if (s_now.Setting == (setting ?? "")) return false;
        s_now = Build(setting ?? "");
        return true;
    }

    static Table Build(string setting)
    {
        var tag = Match(setting);
        var language = CultureInfo.GetCultureInfo(tag);
        var format = setting == "" ? s_windowsFormat : language;
        // Windows shows Western digits, which do not go with the Arabic decimal sign.
        if (format.NumberFormat.NumberDecimalSeparator == "\u066B") format = CultureInfo.InvariantCulture;
        return new Table(setting, tag, format, language.TextInfo.IsRightToLeft, tag == Fallback ? s_english : Read(tag));
    }

    /// <summary>Exact language, then the nearest relative with the same parent, then English. Empty means the Windows language.</summary>
    public static string Match(string wanted)
    {
        if (wanted == "") wanted = s_windowsLanguage.Name;
        if (Tags.FirstOrDefault(t => t.Equals(wanted, StringComparison.OrdinalIgnoreCase)) is { } exact) return exact;
        CultureInfo culture;
        try { culture = CultureInfo.GetCultureInfo(wanted); } catch (CultureNotFoundException) { return Fallback; }
        // These two languages have a second variant that is closer to most other countries.
        if (culture.Name.StartsWith("es-", StringComparison.Ordinal)) return "es-MX";
        if (culture.Name.StartsWith("en-", StringComparison.Ordinal) && culture.Name != "en-PH") return "en-GB";
        for (var c = culture; c.Name != ""; c = c.Parent)
        {
            var close = Tags.Where(t => Parents(t).Contains(c.Name)).ToList();
            // French means France before Canada, Portuguese means Portugal before Brazil.
            if (close.Count > 0) return close.Find(t => t.Equals($"{c.Name}-{c.Name}", StringComparison.OrdinalIgnoreCase)) ?? close.Find(t => t == Fallback) ?? close[0];
        }
        return Fallback;
    }

    static IEnumerable<string> Parents(string tag)
    {
        for (var c = CultureInfo.GetCultureInfo(tag); c.Name != ""; c = c.Parent) yield return c.Name;
    }

    public static Dictionary<string, string> Read(string tag)
    {
        using var s = typeof(Loc).Assembly.GetManifestResourceStream(Prefix + tag + Suffix) ?? throw new FileNotFoundException(tag);
        return JsonSerializer.Deserialize(s, LocJson.Default.DictionaryStringString)!;
    }

    public static string T(string key) => s_now.Texts.TryGetValue(key, out var text) ? text : s_english.GetValueOrDefault(key, key);

    public static string T(string key, params object[] args) => string.Format(s_now.Format, T(key), [.. args.Select(a => a is string s ? Ltr(s) : a)]);

    public static string Number(double value, string format = "0.##") => value.ToString(format, s_now.Format);

    /// <summary>Keeps names, sizes and units in reading order inside Arabic and Hebrew text.</summary>
    public static string Ltr(string s) =>
        !s_now.RightToLeft || s == "" || s[0] == '\u202A' || s.Any(c => c is >= '\u0590' and <= '\u08FF') ? s : $"\u202A{s}\u202C";
}

[JsonSerializable(typeof(Dictionary<string, string>))]
partial class LocJson : JsonSerializerContext;
