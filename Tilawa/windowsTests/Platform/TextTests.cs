using TilawaWindows;
using TilawaWindows.Library;
using TilawaWindows.Platform;

namespace TilawaWindowsTests;

public static partial class Program
{
    private static void TestTextAndLocalization()
    {
        L.Start("en");
        Assert(Text.ClockTime(65) == "1:05", "English clock formatting");
        Assert(Text.ClockTime(3661) == "1:01:01", "English hour clock formatting");
        Assert(Text.ShortRiwayah("Ḥafṣ ʿan ʿĀṣim") == "Ḥafṣ", "Short Riwayah extracts narrator");
        Assert("Ḥafṣ".Matches("haf"), "Diacritic-insensitive matching works");

        var rules = Text.Rules;
        Assert(rules.Matches("الْإِخْلَاص", "الاخلاص"), "Arabic marks and hamza");
        Assert(rules.SearchKey("١۱٤") == "114", "Mixed Arabic and Persian digits");
        Assert(rules.MatchesEdition("1", "Mujawwad", true, null, "Mujawwad", true), "Match a filtered recording");
        Assert(!rules.MatchesEdition("1", "Murattal", true, null, "Mujawwad", true), "Reject a conflicting style");
        Assert(rules.ShuffleOrder(114, 9).Order().SequenceEqual(Enumerable.Range(0, 114)), "Every playable slot once");
        var today = Text.Added(Text.NowMs);
        Assert(today == "Today", $"Today label expected, got {today}");

        var r1 = new Recording("mp3quran", 10, 1, 5, "Al-Husary", "Murattal", "Hafs", "r1");
        var r2 = new Recording("mp3quran", 10, 1, 5, "Al-Husary", "Murattal", "Hafs", "r2");
        var r3 = new Recording("mp3quran", 10, 2, 5, "Al-Husary", "Murattal", "Hafs", "r1");
        Assert(r1.SameTrack(r2) && !r1.SameTrack(r3), "SameTrack matches provider, edition, and chapter");

        L.Start("ar");
        Assert(Text.ClockTime(65) == "١:٠٥", "Arabic-Indic clock formatting");
        Assert(L.T("Listened") == "استمعت إليها", "Arabic Listened heading translation");
        Assert(L.F("{0}, listened", "الفاتحة") == "الفاتحة، استمعت إليها", "Arabic listened accessible row label");
        L.Start("en");
        Assert(L.T("Listened") == "Listened", "English Listened heading");
        Assert(L.F("{0}, listened", "Al-Fatihah") == "Al-Fatihah, listened", "English listened accessible row label");
    }
}
