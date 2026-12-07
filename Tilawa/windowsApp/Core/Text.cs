using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace TilawaWindows.Core;

/// <summary>Formatting and matching shared by every screen.</summary>
public static class Text
{
    private static readonly CompareInfo Compare = CultureInfo.InvariantCulture.CompareInfo;

    /// <summary>
    /// Case-, mark- and width-insensitive matching, never for display: folds Latin diacritics
    /// and Arabic harakat and hamza seats alike, like the macOS app's searchKey.
    /// shortcut: Foundation-style folding; switch to the shared core's normalization once T1 adds it.
    /// </summary>
    public static bool Matches(this string text, string query) => MatchesTrimmed(text, query.Trim());

    public static bool MatchesTrimmed(this string text, string trimmedQuery) =>
        trimmedQuery.Length == 0 || Compare.IndexOf(text, trimmedQuery,
            CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreWidth | CompareOptions.IgnoreKanaType) >= 0;

    /// <summary>
    /// <c>Ḥafṣ</c> from <c>Ḥafṣ ʿan ʿĀṣim</c>, <c>حفص</c> from <c>حفص عن عاصم</c>;
    /// also reads names saved before the formal spelling.
    /// </summary>
    public static string ShortRiwayah(string name)
    {
        foreach (var separator in new[] { " ʿan ", " A'n ", " عن " })
        {
            var cut = name.IndexOf(separator, StringComparison.Ordinal);
            if (cut >= 0) return name[..cut];
        }
        return name;
    }

    /// <summary>Typed Arabic-Indic or Persian digits as ASCII, so a surah number parses.</summary>
    public static string AsciiDigits(this string text)
    {
        var chars = text.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] is >= '٠' and <= '٩') chars[i] = (char)('0' + chars[i] - '٠');
            else if (chars[i] is >= '۰' and <= '۹') chars[i] = (char)('0' + chars[i] - '۰');
        }
        return new string(chars);
    }

    /// <summary>Written in Arabic script, so drawn in the Quran font.</summary>
    public static bool IsArabic(string text) => text.Length > 0 && text[0] is >= '؀' and <= 'ۿ';


    /// <summary><c>0:22</c>, <c>2:12:40</c>, or <c>--:--</c> while an item is still loading.</summary>
    public static string ClockTime(double seconds)
    {
        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0) return "--:--";
        var total = (long)seconds;
        return L.Digits(total >= 3600
            ? $"{total / 3600}:{total / 60 % 60:00}:{total % 60:00}"
            : $"{total / 60}:{total % 60:00}");
    }

    /// <summary>The family name for tight spots, like the design's "Al-Husary".</summary>
    public static string ShortName(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2) return name;
        var keep = words[^2] is "Al" or "Abdul" or "El" ? 2 : 1;
        return keep < words.Length ? string.Join(' ', words[^keep..]) : name;
    }

    public static readonly string[] StyleOrder = ["Murattal", "Mujawwad", "Muʿallim"];


    public static DateTime FromMs(long milliseconds) =>
        DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).LocalDateTime;

    public static long NowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private static int DaysAgo(DateTime date) => (DateTime.Today - date.Date).Days;

    /// <summary>Today, yesterday, earlier this week, then by month.</summary>
    public static string DayGroup(long milliseconds)
    {
        var date = FromMs(milliseconds);
        var days = DaysAgo(date);
        if (days <= 0) return L.T("Today");
        if (days == 1) return L.T("Yesterday");
        if (days < 7) return L.T("Earlier this week");
        return L.Digits(date.ToString("MMMM yyyy", CultureInfo.CurrentCulture));
    }

    /// <summary>Minutes for the last hour, the time today and yesterday, then the day.</summary>
    public static string HistoryTime(long milliseconds)
    {
        var date = FromMs(milliseconds);
        var age = DateTime.Now - date;
        if (age < TimeSpan.FromMinutes(1)) return L.T("Just now");
        if (age < TimeSpan.FromHours(1)) return L.F("{0} min ago", (int)age.TotalMinutes);
        var days = DaysAgo(date);
        if (days <= 1) return L.Digits(date.ToString("t", CultureInfo.CurrentCulture));
        if (days < 7) return L.Digits(date.ToString("ddd", CultureInfo.CurrentCulture));
        return L.Digits(date.ToString("d MMM", CultureInfo.CurrentCulture));
    }

    /// <summary>When a recording joined Favorites.</summary>
    public static string Added(long milliseconds)
    {
        var date = FromMs(milliseconds);
        var days = DaysAgo(date);
        if (days <= 0) return L.T("Today");
        if (days == 1) return L.T("Yesterday");
        if (days < 7) return L.N(days, "{0} day ago", "{0} days ago");
        return L.Digits(date.ToString("d MMM", CultureInfo.CurrentCulture));
    }

    /// <summary>"updated 2 days ago", for a collection's last update.</summary>
    public static string Updated(long milliseconds)
    {
        var date = FromMs(milliseconds);
        var age = DateTime.Now - date;
        if (age < TimeSpan.FromMinutes(1)) return L.T("updated just now");
        if (DaysAgo(date) == 1) return L.T("updated yesterday");
        return L.F("updated {0}", Relative(date, age));
    }

    private static string Relative(DateTime date, TimeSpan age)
    {
        if (age < TimeSpan.FromHours(1)) return L.N((int)age.TotalMinutes, "{0} minute ago", "{0} minutes ago");
        var days = DaysAgo(date);
        if (days <= 0) return L.N((int)age.TotalHours, "{0} hour ago", "{0} hours ago");
        if (days < 7) return L.N(days, "{0} day ago", "{0} days ago");
        if (days < 30) return L.N(days / 7, "{0} week ago", "{0} weeks ago");
        return days < 365 ? L.N(days / 30, "{0} month ago", "{0} months ago") : L.N(days / 365, "{0} year ago", "{0} years ago");
    }

    /// <summary>What a shared-core failure means, in the interface language.</summary>
    public static string Failure(QuranErrorCode code) => code switch
    {
        QuranErrorCode.Network => L.T("Could not connect. Please try again."),
        QuranErrorCode.EditionNotFound => L.T("This recording is no longer available."),
        _ => L.T("This surah is unavailable in the selected recording."),
    };
}
