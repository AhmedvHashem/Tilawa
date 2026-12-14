using Tilawa.Core.Api;

namespace Tilawa.Linux;

/// <summary>Search keys, matching and display text for names, times and failures.</summary>
internal static class Text
{
    /// <summary>Written in Arabic script, so drawn in the Arabic face.</summary>
    public static bool IsArabic(string text) => text.Length > 0 && text[0] is >= '\u0600' and <= '\u06FF';

    internal static readonly ListeningRules Rules = new();

    public static string SearchKey(string value) => Rules.SearchKey(value);

    public static bool Matches(string query, params string[] fields) =>
        query.Length == 0 || fields.Any(field => SearchKey(field).Contains(query, StringComparison.Ordinal));

    public static bool MatchesPrecomputed(string query, string key1, string key2) =>
        query.Length == 0
        || key1.Contains(query, StringComparison.Ordinal)
        || key2.Contains(query, StringComparison.Ordinal);

    public static bool MatchesPrecomputed(string query, string key1, string key2, string key3) =>
        query.Length == 0
        || key1.Contains(query, StringComparison.Ordinal)
        || key2.Contains(query, StringComparison.Ordinal)
        || key3.Contains(query, StringComparison.Ordinal);

    /// <summary><c>Ḥafṣ</c> from <c>Ḥafṣ ʿan ʿĀṣim</c>, <c>حفص</c> from <c>حفص عن عاصم</c>.</summary>
    public static string ShortRiwayah(string name)
    {
        foreach (var separator in new[] { " ʿan ", " A'n ", " عن " })
        {
            var cut = name.IndexOf(separator, StringComparison.Ordinal);
            if (cut >= 0) return name[..cut];
        }
        return name;
    }

    /// <summary>What a shared-core failure means, in the interface language.</summary>
    public static string Failure(QuranErrorCode code) => code switch
    {
        QuranErrorCode.Network => L.T("Could not connect. Please try again."),
        QuranErrorCode.EditionNotFound => L.T("This recording is no longer available."),
        _ => L.T("This surah is unavailable in the selected recording."),
    };

    public static string Time(long milliseconds)
    {
        var time = TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
        return L.Digits(time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : time.ToString(@"m\:ss"));
    }
    public static string RelativeDate(long milliseconds)
    {
        var date = LocalDate(milliseconds);
        var days = (DateTime.Today - date.Date).Days;
        if (days == 0) return L.T("Today");
        if (days == 1) return L.T("Yesterday");
        return L.Digits(date.ToString(date.Year == DateTime.Now.Year ? "MMM d" : "MMM d, yyyy", System.Globalization.CultureInfo.CurrentCulture));
    }

    public static string ContextualTime(long milliseconds)
    {
        var date = LocalDate(milliseconds);
        return date.Date == DateTime.Today ? L.Digits(date.ToString("t", System.Globalization.CultureInfo.CurrentCulture))
            : RelativeDate(milliseconds) + " · " + L.Digits(date.ToString("t", System.Globalization.CultureInfo.CurrentCulture));
    }

    public static DateTime LocalDate(long milliseconds) => DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).LocalDateTime;
}
