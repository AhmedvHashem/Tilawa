using System.Runtime.InteropServices;
using Tilawa.Core.Api;
using Tilawa.Linux;

namespace TilawaLinuxTests;

public static class Program
{
    [DllImport("libc", EntryPoint = "setenv")]
    private static extern int SetEnv(string name, string value, int overwrite);

    private static int passed;

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException($"Assertion failed: {message}");
        passed++;
    }

    public static async Task<int> Main()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"tilawa-linux-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        SetEnv("XDG_STATE_HOME", tempDir, 1);
        SetEnv("XDG_DATA_HOME", tempDir, 1);
        SetEnv("XDG_CACHE_HOME", tempDir, 1);

        try
        {
            GLib.Module.Initialize();
            L.Start("en");
            TestTimingAndAyahLookup();
            TestNamesAndLocalization();
            await TestLibraryCollectionsAndPlaybackGuards();

            Console.WriteLine($"TilawaLinuxTests passed ({passed} assertions).");
            return 0;
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private static void TestTimingAndAyahLookup()
    {
        Playback.TimingSegment[] segments =
        [
            new(0, 0, 2500),
            new(1, 2500, 8000),
            new(2, 8000, 15000),
        ];

        Assert(Playback.SegmentAt([], 1000) == -1, "Empty timing returns -1");
        Assert(Playback.SegmentAt(segments, 0) == 0, "Start hits intro segment");
        Assert(Playback.SegmentAt(segments, 2460) == 1, "50 ms margin snaps across boundary to next ayah");
        Assert(Playback.SegmentAt(segments, 8000) == 2, "Second ayah segment matches at start");

        Assert(AyahLens.SpanIndex([], 1000) == -1, "AyahLens SpanIndex handles empty");
        Assert(AyahLens.SpanIndex(segments, 2550) == 1, "AyahLens SpanIndex resolves active segment");
    }

    private static void TestNamesAndLocalization()
    {
        L.Start("en");
        Assert(Names.Time(65_000) == "1:05", "English time formatting");
        Assert(Names.ShortRiwayah("Ḥafṣ ʿan ʿĀṣim") == "Ḥafṣ", "Short Riwayah extracts narrator");
        Assert(Names.Matches("hafs", "Hafs") && Names.Matches("haf", "Ḥafṣ"), "Diacritic-folded search key works");
        var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Assert(Names.RelativeDate(nowMs) == "Today", "RelativeDate formats today");

        L.Start("ar");
        Assert(Names.Time(65_000) == "١:٠٥", "Arabic-Indic time formatting");
        L.Start("en");
    }

    private static async Task TestLibraryCollectionsAndPlaybackGuards()
    {
        await using var library = new Library();
        using var playback = new Playback(library);

        // Untimed guard: NextAyah / PreviousAyah must remain safe no-ops without timing.
        Assert(!playback.HasTiming, "Fresh playback starts untimed");
        playback.PreviousAyah();
        playback.NextAyah();
        Assert(playback.Position == 0, "Untimed ayah commands leave position untouched");

        var recA = new Recording(new("mp3quran", 1), 1, new("mp3quran", 1), "Reciter A", "Murattal", "Hafs", "r1");
        var recB = new Recording(new("mp3quran", 2), 2, new("mp3quran", 1), "Reciter A", "Murattal", "Hafs", "r1");

        var colId = library.CreateCollection("Parity Test", recA);
        Assert(!string.IsNullOrWhiteSpace(colId), "CreateCollection succeeds");
        library.AddToCollection(colId!, recB);

        var created = library.Collections.First(c => c.Id == colId);
        Assert(created.Items.Length == 2, "Collection stores both added tracks");
        Assert(created.Items[0].Recording.ChapterId == 1, "Custom collection preserves insertion order");

        library.ToggleFavorite(recA);
        library.ToggleFavorite(recB);
        var displayedFav = library.Favorites.Items.Reverse().ToArray();
        Assert(displayedFav.Length == 2 && displayedFav[0].Recording.ChapterId == 2, "Favorites displays newest first");

        library.MoveRecordingItem(library.Favorites.Id, displayedFav[0].Recording, displayedFav[1].Recording);
        var afterMove = library.Favorites.Items.Reverse().ToArray();
        Assert(afterMove[0].Recording.ChapterId == 1 && afterMove[1].Recording.ChapterId == 2,
            "MoveRecordingItem reorders Favorites using displayed reversed order");

        library.DeleteCollection(colId!);
        Assert(library.Collections.All(c => c.Id != colId), "DeleteCollection removes collection");
    }
}
