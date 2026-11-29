using System.Globalization;
using System.Text.RegularExpressions;

namespace TrayDeck.Core.I18n;

/// <summary>
/// Engine-side texts come from the same four language files as the UI. The key is the Korean source sentence itself
/// (gettext style), so a converted call site keeps its meaning visible and a missing translation falls back to Korean
/// instead of showing a key. Language order: explicit language (a deck session's locale) → the engine's UI language →
/// the OS language → English for non-Korean systems.
/// </summary>
public static partial class Loc
{
    private static volatile string _lang = Detect();

    public static string Lang { get => _lang; set => _lang = I18nCatalog.Normalize(value); }

    public static string Detect()
    {
        try
        {
            var two = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.ToLowerInvariant();
            return two switch { "ko" => "ko", "ja" => "ja", "zh" => "zh-CN", _ => "en" };
        }
        catch { return "en"; }
    }

    /// <summary>Sets the engine language (Studio setting "ui.lang"; "auto" clears the override).</summary>
    public static void Set(string? choice)
    {
        _lang = string.IsNullOrWhiteSpace(choice) || choice == "auto" ? Detect() : I18nCatalog.Normalize(choice);
    }

    /// <summary>The sentence in the current engine language, or the Korean source when there is no translation.</summary>
    public static string T(string ko) => I18nCatalog.Get(_lang, ko) ?? ko;

    /// <summary>The sentence in a specific language (used for messages addressed to a deck session).</summary>
    public static string T(string? lang, string ko) => I18nCatalog.Get(I18nCatalog.Normalize(lang), ko) ?? ko;

    /// <summary>Translates a template and fills {name} placeholders.</summary>
    public static string F(string ko, params (string key, object? value)[] args)
    {
        var s = T(ko);
        foreach (var (k, v) in args) s = s.Replace("{" + k + "}", Format(v));
        return s;
    }

    public static string F(string? lang, string ko, params (string key, object? value)[] args)
    {
        var s = T(lang, ko);
        foreach (var (k, v) in args) s = s.Replace("{" + k + "}", Format(v));
        return s;
    }

    private static string Format(object? v) => v switch
    {
        null => "",
        IFormattable f => f.ToString(null, CultureInfo.CurrentCulture),
        _ => v.ToString() ?? "",
    };

    [GeneratedRegex(@"\{([A-Za-z_][A-Za-z0-9_]*)\}")]
    private static partial Regex Placeholder();
}
