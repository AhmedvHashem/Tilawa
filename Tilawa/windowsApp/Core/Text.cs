using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace TilawaWindows.Core;

/// <summary>Formatting and matching shared by every screen.</summary>
public static class Text
{
    private static readonly CompareInfo Compare = CultureInfo.InvariantCulture.CompareInfo;
    private static readonly string[] ArabicIndicTable = Enumerable.Range(0, 115)
        .Select(static v => FormatArabicIndic(v)).ToArray();

    /// <summary>
    /// Case-, mark- and width-insensitive matching, never for display: folds Latin diacritics
    /// and Arabic harakat and hamza seats alike, like the macOS app's searchKey.
    /// shortcut: Foundation-style folding; switch to the shared core's normalization once T1 adds it.
    /// </summary>
    public static bool Matches(this string text, string query) => MatchesTrimmed(text, query.Trim());

    public static bool MatchesTrimmed(this string text, string trimmedQuery) =>
        trimmedQuery.Length == 0 || Compare.IndexOf(text, trimmedQuery,
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreWidth | CompareOptions.IgnoreKanaType) >= 0;

    /// <summary><c>Ḥafṣ</c> from <c>Ḥafṣ ʿan ʿĀṣim</c>; also reads names saved before the formal spelling.</summary>
    public static string ShortRiwayah(string name)
    {
        var cut = name.IndexOf(" ʿan ", StringComparison.Ordinal);
        if (cut < 0) cut = name.IndexOf(" A'n ", StringComparison.Ordinal);
        return cut >= 0 ? name[..cut] : name;
    }

    /// <summary>Arabic-Indic digits, for surah numbers.</summary>
    public static string ArabicIndic(int value) =>
        (uint)value < (uint)ArabicIndicTable.Length ? ArabicIndicTable[value] : FormatArabicIndic(value);

    private static string FormatArabicIndic(int value)
    {
        var digits = value.ToString(CultureInfo.InvariantCulture);
        return string.Create(digits.Length, digits, static (span, src) =>
        {
            for (var i = 0; i < src.Length; i++) span[i] = (char)(src[i] - '0' + 0x0660);
        });
    }

    /// <summary><c>0:22</c>, <c>2:12:40</c>, or <c>--:--</c> while an item is still loading.</summary>
    public static string ClockTime(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) return "--:--";
        var total = (long)seconds;
        return total >= 3600
            ? $"{total / 3600}:{total / 60 % 60:00}:{total % 60:00}"
            : $"{total / 60}:{total % 60:00}";
    }

    /// <summary>The family name for tight spots, like the design's "Al-Husary".</summary>
    public static string ShortName(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2) return name;
        var keep = words[^2] is "Al" or "Abdul" or "El" ? 2 : 1;
        return keep < words.Length ? string.Join(' ', words[^keep..]) : name;
    }

    /// <summary>Arabic names for the styles the catalog uses; others show English only.</summary>
    public static string? ArabicStyle(string style) => style switch
    {
        "Murattal" => "مرتل",
        "Mujawwad" => "مجود",
        "Muʿallim" => "معلم",
        _ => null,
    };

    public static readonly string[] StyleOrder = ["Murattal", "Mujawwad", "Muʿallim"];

    public static string Plural(int count, string one, string many) =>
        count == 1 ? $"1 {one}" : $"{count.ToString("N0", CultureInfo.CurrentCulture)} {many}";

    public static DateTime FromMs(long milliseconds) =>
        DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).LocalDateTime;

    public static long NowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private static int DaysAgo(DateTime date) => (DateTime.Today - date.Date).Days;

    /// <summary>Today, yesterday, earlier this week, then by month.</summary>
    public static string DayGroup(long milliseconds)
    {
        var date = FromMs(milliseconds);
        var days = DaysAgo(date);
        if (days <= 0) return "Today";
        if (days == 1) return "Yesterday";
        if (days < 7) return "Earlier this week";
        return date.ToString("MMMM yyyy", CultureInfo.CurrentCulture);
    }

    /// <summary>Minutes for the last hour, the time today and yesterday, then the day.</summary>
    public static string HistoryTime(long milliseconds)
    {
        var date = FromMs(milliseconds);
        var age = DateTime.Now - date;
        if (age < TimeSpan.FromMinutes(1)) return "Just now";
        if (age < TimeSpan.FromHours(1)) return $"{(int)age.TotalMinutes} min ago";
        var days = DaysAgo(date);
        if (days <= 1) return date.ToString("t", CultureInfo.CurrentCulture);
        if (days < 7) return date.ToString("ddd", CultureInfo.CurrentCulture);
        return date.ToString("d MMM", CultureInfo.CurrentCulture);
    }

    /// <summary>When a recording joined Favorites.</summary>
    public static string Added(long milliseconds)
    {
        var date = FromMs(milliseconds);
        var days = DaysAgo(date);
        if (days <= 0) return "Today";
        if (days == 1) return "Yesterday";
        if (days < 7) return $"{days} days ago";
        return date.ToString("d MMM", CultureInfo.CurrentCulture);
    }

    /// <summary>"2 days ago", for a collection's last update.</summary>
    public static string Relative(long milliseconds)
    {
        var date = FromMs(milliseconds);
        var age = DateTime.Now - date;
        if (age < TimeSpan.FromMinutes(1)) return "just now";
        if (age < TimeSpan.FromHours(1)) return Plural((int)age.TotalMinutes, "minute", "minutes") + " ago";
        var days = DaysAgo(date);
        if (days <= 0) return Plural((int)age.TotalHours, "hour", "hours") + " ago";
        if (days == 1) return "yesterday";
        if (days < 7) return $"{days} days ago";
        if (days < 30) return Plural(days / 7, "week", "weeks") + " ago";
        return days < 365 ? Plural(days / 30, "month", "months") + " ago" : Plural(days / 365, "year", "years") + " ago";
    }

    /// <summary>Distinct elements in their first-seen order.</summary>
    public static List<T> Uniqued<T>(this IEnumerable<T> values) => values.Distinct().ToList();
}
