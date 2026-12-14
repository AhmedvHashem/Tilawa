using Tilawa.Linux;
using static TilawaLinuxTests.Program;

namespace TilawaLinuxTests;

internal static class TextTests
{
    public static void Run()
    {
        L.Start("en");
        Assert(Text.Time(65_000) == "1:05", "English time formatting");
        Assert(Text.ShortRiwayah("Ḥafṣ ʿan ʿĀṣim") == "Ḥafṣ", "Short Riwayah extracts narrator");
        Assert(Text.Matches("hafs", "Hafs") && Text.Matches("haf", "Ḥafṣ"), "Diacritic-folded search key works");
        var rules = Text.Rules;
        Assert(rules.Matches("الْإِخْلَاص", "الاخلاص"), "Arabic marks and hamza");
        Assert(rules.SearchKey("١۱٤") == "114", "Mixed Arabic and Persian digits");
        Assert(rules.MatchesEdition("1", "Mujawwad", true, null, "Mujawwad", true), "Match a filtered recording");
        Assert(!rules.MatchesEdition("1", "Murattal", true, null, "Mujawwad", true), "Reject a conflicting style");
        Assert(rules.ShuffleOrder(114, 9).Order().SequenceEqual(Enumerable.Range(0, 114)), "Every playable slot once");
        var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Assert(Text.RelativeDate(nowMs) == "Today", "RelativeDate formats today");
        Assert(L.T("Listened") == "Listened", "English Listened heading string");
        Assert(L.F("{0}, listened", "Al-Fatihah, Reciter A") == "Al-Fatihah, Reciter A, listened", "English listened accessible label");

        L.Start("ar");
        Assert(Text.Time(65_000) == "١:٠٥", "Arabic-Indic time formatting");
        Assert(L.T("Listened") == "استمعت إليها", "Arabic Listened heading string");
        Assert(L.F("{0}, listened", "الفاتحة، القارئ") == "الفاتحة، القارئ، استمعت إليها", "Arabic listened accessible label");
        L.Start("en");
    }
}
