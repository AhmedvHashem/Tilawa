using System.Globalization;
using System.Resources;

namespace TilawaWindows;

/// <summary>
/// Interface text in the interface language. The English text is the key, as in the
/// macOS string catalog, so a string with no translation shows in English.
/// <c>Strings.resx</c> lists every key; <c>scripts/sync_strings.py</c> writes it from this code.
/// </summary>
public static class L
{
    private static readonly ResourceManager Strings = new("TilawaWindows.Strings", typeof(L).Assembly);

    /// <summary>The Arabic interface: Arabic names only, Arabic-Indic digits, right to left.</summary>
    public static bool IsArabic { get; private set; }

    /// <summary>
    /// Sets the interface language before any text loads: "en", "ar", or null to follow the
    /// system. A culture already in that language keeps its region.
    /// </summary>
    public static void Start(string? language)
    {
        language ??= CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        CultureInfo In(CultureInfo culture) =>
            culture.TwoLetterISOLanguageName == language ? culture : CultureInfo.GetCultureInfo(language);
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.CurrentUICulture = In(CultureInfo.CurrentUICulture);
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = In(CultureInfo.CurrentCulture);
        IsArabic = language == "ar";
    }

    /// <summary>Interface text: <c>L.T("Play All")</c>.</summary>
    public static string T(string english) => Lookup(english) ?? english;

    /// <summary>Text with values in it: <c>L.F("Pause {0}", name)</c>. Numbers and dates take the interface's digits.</summary>
    public static string F(string english, params object?[] values)
    {
        values = (object?[])values.Clone();
        for (var i = 0; i < values.Length; i++)
            if (values[i] is int or long or double or System.DateTime) values[i] = new LocalNumber((System.IFormattable)values[i]!);
        return string.Format(CultureInfo.CurrentCulture, T(english), values);
    }

    /// <summary>A number or date formatted as the text asks, such as <c>{0:N0}</c>, then given the interface's digits.</summary>
    private sealed class LocalNumber(System.IFormattable value) : System.IFormattable
    {
        public string ToString(string? format, System.IFormatProvider? provider) => Digits(value.ToString(format, provider));
    }

    /// <summary>
    /// A counted phrase in the form the language uses for that count:
    /// <c>L.N(n, "{0} surah", "{0} surahs")</c>. A translation gives one entry per plural
    /// form, keyed by the English plural and the form, such as <c>"{0} surahs|few"</c>.
    /// </summary>
    public static string N(long count, string one, string other, params object?[] values)
    {
        var form = PluralForm(count);
        var text = Lookup($"{other}|{form}") ?? (form == "one" ? one : other);
        return string.Format(CultureInfo.CurrentCulture, text, [Number(count), .. values]);
    }

    /// <summary>A count, such as 1,248, in the interface's digits.</summary>
    public static string Number(long value) => Digits(value.ToString("N0", CultureInfo.CurrentCulture));

    /// <summary>
    /// Arabic-Indic digits and the Arabic thousands separator in the Arabic interface.
    /// .NET formats every culture with ASCII digits.
    /// </summary>
    public static string Digits(string text)
    {
        if (!IsArabic) return text;
        var chars = text.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
            if (chars[i] is >= '0' and <= '9') chars[i] = (char)('٠' + chars[i] - '0');
            else if (chars[i] == ',') chars[i] = '٬';
        return new string(chars);
    }

    /// <summary>The CLDR plural form of a count in the interface language.</summary>
    private static string PluralForm(long count)
    {
        if (!IsArabic) return count == 1 ? "one" : "other";
        var hundreds = count % 100;
        return count switch
        {
            0 => "zero",
            1 => "one",
            2 => "two",
            _ when hundreds is >= 3 and <= 10 => "few",
            _ when hundreds is >= 11 and <= 99 => "many",
            _ => "other",
        };
    }

    private static string? Lookup(string key) => Strings.GetString(key, CultureInfo.CurrentUICulture);
}
