using TilawaWindows.Playback;

namespace TilawaWindowsTests;

public static partial class Program
{
    /// <summary>The player bar draws each surah's name from the bundled font's outline.</summary>
    private static void TestSurahOutlines()
    {
        var missing = Enumerable.Range(1, 114).Where(id => SurahArtwork.Outline(id) is not { Points.Length: > 0 }).ToList();
        Assert(missing.Count == 0, $"Every surah has a calligraphy outline (missing: {string.Join(", ", missing)})");
    }
}
