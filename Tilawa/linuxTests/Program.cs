using System.Diagnostics;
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

    private static void UseStore(string tempDir)
    {
        SetEnv("XDG_STATE_HOME", tempDir, 1);
        SetEnv("XDG_DATA_HOME", tempDir, 1);
        SetEnv("XDG_CACHE_HOME", tempDir, 1);
    }

    public static async Task<int> Main(string[] args)
    {
        if (args is ["--reopen", var directory])
        {
            UseStore(directory);
            GLib.Module.Initialize();
            L.Start("en");
            await using var library = new Library();
            Assert(DisplayedFavorites(library).SequenceEqual([1, 3, 2]), "Manual order survives a process restart");
            library.ToggleFavorite(Favorite(4));
            Assert(DisplayedFavorites(library).SequenceEqual([4, 1, 3, 2]), "New favorite precedes manual order");
            Assert(library.HasSessions && library.Sessions.Select(s => s.Recording.ChapterId).SequenceEqual([3, 1]),
                "Saved sessions survive async write chain + DisposeAsync + process restart");
            Assert(library.Sessions[0].Position == 40_000 && library.Sessions[1].Position == 22_000,
                "Persisted session positions survive process restart");
            library.RemoveSession(Favorite(3));
            Assert(library.Sessions.Select(s => s.Recording.ChapterId).SequenceEqual([1]),
                "RemoveSession updates reopened store immediately");
            library.ClearHistory();
            Assert(!library.HasSessions && library.Sessions.Length == 0,
                "ClearHistory clears reopened store immediately");
            return 0;
        }

        var tempDir = Path.Combine(Path.GetTempPath(), $"tilawa-linux-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        UseStore(tempDir);

        try
        {
            GLib.Module.Initialize();
            L.Start("en");
            TestTimingAndAyahLookup();
            TestNamesAndLocalization();
            await TestMp3DurationProber();
            await TestLibraryCollectionsAndPlaybackGuards();

            // Reopen through a fresh native runtime after disposing the original store.
            var start = new ProcessStartInfo("dotnet") { UseShellExecute = false };
            start.ArgumentList.Add(typeof(Program).Assembly.Location);
            start.ArgumentList.Add("--reopen");
            start.ArgumentList.Add(tempDir);
            using var child = Process.Start(start) ?? throw new InvalidOperationException("Cannot reopen test store");
            child.WaitForExit();
            Assert(child.ExitCode == 0, "Favorites restart and subsequent insertion");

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
        var rules = Names.Rules;
        Assert(rules.Matches("الْإِخْلَاص", "الاخلاص"), "Arabic marks and hamza");
        Assert(rules.SearchKey("١۱٤") == "114", "Mixed Arabic and Persian digits");
        Assert(rules.MatchesEdition("1", "Mujawwad", true, null, "Mujawwad", true), "Match a filtered recording");
        Assert(!rules.MatchesEdition("1", "Murattal", true, null, "Mujawwad", true), "Reject a conflicting style");
        Assert(rules.ShuffleOrder(114, 9).Order().SequenceEqual(Enumerable.Range(0, 114)), "Every playable slot once");
        var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Assert(Names.RelativeDate(nowMs) == "Today", "RelativeDate formats today");
        Assert(L.T("Listened") == "Listened", "English Listened heading string");
        Assert(L.F("{0}, listened", "Al-Fatihah, Reciter A") == "Al-Fatihah, Reciter A, listened", "English listened accessible label");

        L.Start("ar");
        Assert(Names.Time(65_000) == "١:٠٥", "Arabic-Indic time formatting");
        Assert(L.T("Listened") == "استمعت إليها", "Arabic Listened heading string");
        Assert(L.F("{0}, listened", "الفاتحة، القارئ") == "الفاتحة، القارئ، استمعت إليها", "Arabic listened accessible label");
        L.Start("en");
    }

    private static Recording Favorite(int chapter) =>
        new(new("mp3quran", 1), chapter, new("mp3quran", 1), "Reciter A", "Murattal", "Hafs", "r1");

    private static Track TestTrack(int chapterId)
    {
        var reciter = new ReciterInfo(new("mp3quran", 1), "Reciter A", "القارئ أ", "القارئ أ");
        var edition = new EditionInfo(
            new("mp3quran", 1),
            reciter.Key,
            "Ḥafṣ ʿan ʿĀṣim",
            "Murattal",
            "r1",
            new SurahBitSet(0b11111UL, 0UL),
            Timed: false,
            Featured: true,
            Core: null!,
            RiwayahId: 1,
            ArabicRiwayah: "حفص عن عاصم",
            ArabicStyle: "مرتل",
            Variant: null,
            ArabicVariant: null);
        var chapter = new ChapterInfo(chapterId, $"Surah {chapterId}", $"Translation {chapterId}", $"سورة {chapterId}", 7);
        return new Track(edition, chapter, reciter);
    }

    private static IEnumerable<int> DisplayedFavorites(Library library) =>
        library.Favorites.Items.Reverse().Select(item => item.Recording.ChapterId);

    private static async Task TestLibraryCollectionsAndPlaybackGuards()
    {
        await using var library = new Library();
        using var playback = new Playback(library);

        // Untimed guard: NextAyah / PreviousAyah must remain safe no-ops without timing.
        Assert(!playback.HasTiming, "Fresh playback starts untimed");
        playback.PreviousAyah();
        playback.NextAyah();
        Assert(playback.Position == 0, "Untimed ayah commands leave position untouched");

        var recA = Favorite(1);
        var recB = Favorite(2);
        var recC = Favorite(3);

        var colId = library.CreateCollection("Parity Test", recA);
        Assert(!string.IsNullOrWhiteSpace(colId), "CreateCollection succeeds");
        library.AddToCollection(colId!, recB);

        var created = library.Collections.First(c => c.Id == colId);
        Assert(created.Items.Length == 2, "Collection stores both added tracks");
        Assert(created.Items[0].Recording.ChapterId == 1, "Custom collection preserves insertion order");

        library.ToggleFavorite(recA);
        library.ToggleFavorite(recB);
        library.ToggleFavorite(recC);
        Assert(DisplayedFavorites(library).SequenceEqual([3, 2, 1]), "Favorites displays newest first");
        library.MoveRecordingItem(library.Favorites.Id, recA, recC);
        Assert(DisplayedFavorites(library).SequenceEqual([1, 3, 2]), "Move uses displayed order");

        library.DeleteCollection(colId!);
        Assert(library.Collections.All(c => c.Id != colId), "DeleteCollection removes collection");

        // Non-blocking session updates: immediate visibility, dedup, max heard, remove/clear, and persistence across reopen.
        Assert(!library.HasSessions && library.Sessions.Length == 0, "Fresh library starts with no sessions");
        library.SaveSession(recA, position: 15_000, duration: 60_000, ayah: 2);
        Assert(library.HasSessions && library.Sessions.Length == 1, "SaveSession is immediately visible in memory");
        Assert(library.Sessions[0].Position == 15_000 && Math.Abs(library.Sessions[0].Heard - 0.25) < 1e-9,
            "SaveSession records position and heard fraction");

        library.SaveSession(recB, position: 10_000, duration: 100_000, ayah: null);
        Assert(library.Sessions.Select(s => s.Recording.ChapterId).SequenceEqual([2, 1]),
            "SaveSession orders newest session first");

        library.SaveSession(recA, position: 6_000, duration: 60_000, ayah: 1);
        Assert(library.Sessions.Select(s => s.Recording.ChapterId).SequenceEqual([1, 2]),
            "Replaying a surah deduplicates by track and moves it to front");
        Assert(library.Sessions[0].Position == 6_000 && Math.Abs(library.Sessions[0].Heard - 0.25) < 1e-9,
            "Heard keeps furthest point reached on same revision");

        library.SaveSession(recA with { Revision = "r2" }, position: 3_000, duration: 60_000, ayah: 1);
        Assert(Math.Abs(library.Sessions[0].Heard - 0.05) < 1e-9,
            "Changed revision resets heard fraction");

        library.SaveSession(recC, position: 1_000, duration: 0, ayah: null);
        Assert(library.Sessions.Length == 2, "SaveSession ignores non-positive duration");

        library.RemoveSession(recB);
        Assert(library.Sessions.Select(s => s.Recording.ChapterId).SequenceEqual([1]),
            "RemoveSession removes session immediately");

        library.ClearHistory();
        Assert(!library.HasSessions && library.Sessions.Length == 0,
            "ClearHistory clears sessions immediately");

        library.SaveSession(recA, position: 22_000, duration: 60_000, ayah: 3);
        library.SaveSession(recC, position: 40_000, duration: 80_000, ayah: 5);

        TestQueuePlayedList(library);
    }

    private static void TestQueuePlayedList(Library library)
    {
        using var queuePlayback = new Playback(library, loadAudio: false);
        Assert(!queuePlayback.Played.Any() && queuePlayback.Current == null && !queuePlayback.Upcoming.Any(),
            "Idle playback has empty Played, Current, and Upcoming");
        queuePlayback.PlayPlayed(Guid.NewGuid());
        Assert(queuePlayback.Current == null && !queuePlayback.Played.Any(),
            "PlayPlayed is a no-op when idle");

        Track[] tracks = [TestTrack(1), TestTrack(2), TestTrack(3), TestTrack(4), TestTrack(5)];
        queuePlayback.PlayTracks(tracks, start: 0);
        Assert(!queuePlayback.Played.Any(), "Starting at index 0 leaves Played empty");
        Assert(queuePlayback.Current?.Track.Chapter.Id == 1, "Starting at index 0 sets Current to surah 1");
        Assert(queuePlayback.Upcoming.Select(e => e.Track.Chapter.Id).SequenceEqual([2, 3, 4, 5]),
            "Starting at index 0 puts remaining tracks in Upcoming");

        queuePlayback.PlayTracks(tracks, start: 3);
        Assert(queuePlayback.Played.Select(e => e.Track.Chapter.Id).SequenceEqual([1, 2, 3]),
            "Starting mid-queue puts earlier tracks in Played oldest-first");
        Assert(queuePlayback.Current?.Track.Chapter.Id == 4, "Current matches started track");
        Assert(queuePlayback.Upcoming.Select(e => e.Track.Chapter.Id).SequenceEqual([5]),
            "Upcoming holds tracks after Current");

        var playedEntries = queuePlayback.Played.ToArray();
        var currentEntry = queuePlayback.Current!;
        var upcomingEntry = queuePlayback.Upcoming.Single();

        // MoveQueued and RemoveQueued must ignore played IDs and current ID.
        queuePlayback.MoveQueued(playedEntries[0].Id, upcomingEntry.Id);
        queuePlayback.MoveQueued(upcomingEntry.Id, playedEntries[0].Id);
        queuePlayback.MoveQueued(playedEntries[0].Id, playedEntries[1].Id);
        queuePlayback.MoveQueued(currentEntry.Id, upcomingEntry.Id);
        queuePlayback.RemoveQueued(playedEntries[0].Id);
        queuePlayback.RemoveQueued(playedEntries[2].Id);
        queuePlayback.RemoveQueued(currentEntry.Id);
        Assert(queuePlayback.Played.Select(e => e.Id).SequenceEqual(playedEntries.Select(e => e.Id)),
            "MoveQueued and RemoveQueued leave Played unchanged");
        Assert(queuePlayback.Current?.Id == currentEntry.Id,
            "MoveQueued and RemoveQueued leave Current unchanged");
        Assert(queuePlayback.Upcoming.Select(e => e.Id).SequenceEqual([upcomingEntry.Id]),
            "MoveQueued and RemoveQueued with non-upcoming IDs leave Upcoming unchanged");

        // Enqueue (Play Next & Add to Queue) adds copies to Upcoming without removing from Played.
        queuePlayback.Enqueue(tracks[0], next: true);
        queuePlayback.Enqueue(tracks[1], next: false);
        Assert(queuePlayback.Played.Select(e => e.Id).SequenceEqual(playedEntries.Select(e => e.Id)),
            "Enqueue leaves Played intact");
        Assert(queuePlayback.Current?.Id == currentEntry.Id, "Enqueue leaves Current intact");
        var afterEnqueue = queuePlayback.Upcoming.ToArray();
        Assert(afterEnqueue.Select(e => e.Track.Chapter.Id).SequenceEqual([1, 5, 2]),
            "Play Next inserts immediately after Current and Add to Queue appends to end");
        Assert(afterEnqueue[0].Id != playedEntries[0].Id && afterEnqueue[2].Id != playedEntries[1].Id,
            "Enqueued copies get distinct queue entry IDs");

        // ClearUpcoming clears only Upcoming while preserving Played and Current.
        queuePlayback.ClearUpcoming();
        Assert(!queuePlayback.Upcoming.Any(), "ClearUpcoming empties Upcoming");
        Assert(queuePlayback.Played.Select(e => e.Id).SequenceEqual(playedEntries.Select(e => e.Id)),
            "ClearUpcoming keeps Played intact");
        Assert(queuePlayback.Current?.Id == currentEntry.Id, "ClearUpcoming keeps Current intact");

        // Re-populate Upcoming, then PlayPlayed to jump back to an earlier played slot.
        queuePlayback.Enqueue(tracks[4], next: false);
        var preservedUpcoming = queuePlayback.Upcoming.Single();
        queuePlayback.PlayPlayed(currentEntry.Id);
        queuePlayback.PlayPlayed(preservedUpcoming.Id);
        queuePlayback.PlayPlayed(Guid.NewGuid());
        Assert(queuePlayback.Current?.Id == currentEntry.Id,
            "PlayPlayed ignores current, upcoming, and unknown IDs");

        queuePlayback.PlayPlayed(playedEntries[1].Id);
        Assert(queuePlayback.Played.Select(e => e.Id).SequenceEqual([playedEntries[0].Id]),
            "PlayPlayed keeps only slots earlier than target in Played");
        Assert(queuePlayback.Current?.Id == playedEntries[1].Id,
            "PlayPlayed moves target entry into Current");
        Assert(queuePlayback.Upcoming.Select(e => e.Id).SequenceEqual([playedEntries[2].Id, currentEntry.Id, preservedUpcoming.Id]),
            "PlayPlayed returns intervening played entries and old Current to Upcoming");

        queuePlayback.PlayPlayed(playedEntries[0].Id);
        Assert(!queuePlayback.Played.Any(), "PlayPlayed to first slot leaves Played empty");
        Assert(queuePlayback.Current?.Id == playedEntries[0].Id, "PlayPlayed to first slot sets Current");
        Assert(queuePlayback.Upcoming.Select(e => e.Id).SequenceEqual([playedEntries[1].Id, playedEntries[2].Id, currentEntry.Id, preservedUpcoming.Id]),
            "PlayPlayed to first slot moves all later entries into Upcoming");

        // Starting a new queue from index 0 clears Played.
        queuePlayback.PlayTracks(tracks, start: 0);
        Assert(!queuePlayback.Played.Any() && queuePlayback.Current?.Track.Chapter.Id == 1,
            "Starting a new queue from surah 1 clears Played");
    }

    private static async Task TestMp3DurationProber()
    {
        // MPEG-1 Layer III, 128 kbps, 44100 Hz, stereo, padding=0 (frame header 0xFF 0xFB 0x90 0x00, frameLen=417)
        static byte[] MakeMpegFrame(uint header, int length)
        {
            var buf = new byte[length];
            buf[0] = (byte)(header >> 24);
            buf[1] = (byte)(header >> 16);
            buf[2] = (byte)(header >> 8);
            buf[3] = (byte)header;
            return buf;
        }

        static void WriteBE32(Span<byte> dest, uint val)
        {
            dest[0] = (byte)(val >> 24);
            dest[1] = (byte)(val >> 16);
            dest[2] = (byte)(val >> 8);
            dest[3] = (byte)val;
        }

        // 1. MPEG-1 Layer III + Xing header (1000 frames @ 1152/44100 = 26122 ms)
        var xingFrame = MakeMpegFrame(0xFFFB9000, 417);
        var xing = xingFrame.AsSpan(4 + 32);
        "Xing"u8.CopyTo(xing);
        WriteBE32(xing[4..], 0x01); // frames flag
        WriteBE32(xing[8..], 1000);
        Assert(Mp3DurationProber.ParseMpegDurationMs(xingFrame, 0, null) == 26_122,
            "MPEG-1 Xing calculates exact VBR duration");

        // 2. MPEG-1 Layer III Mono + Info header (sideInfo=17, header 0xFF 0xFB 0x90 0xC0)
        var infoFrame = MakeMpegFrame(0xFFFB90C0, 417);
        var info = infoFrame.AsSpan(4 + 17);
        "Info"u8.CopyTo(info);
        WriteBE32(info[4..], 0x01);
        WriteBE32(info[8..], 2000);
        Assert(Mp3DurationProber.ParseMpegDurationMs(infoFrame, 0, null) == 52_245,
            "MPEG-1 Mono Info calculates duration");

        // 3. MPEG-1 Layer III + VBRI header (at +32 bytes past 4-byte header)
        var vbriFrame = MakeMpegFrame(0xFFFB9000, 417);
        var vbri = vbriFrame.AsSpan(4 + 32);
        "VBRI"u8.CopyTo(vbri);
        WriteBE32(vbri[14..], 1500);
        Assert(Mp3DurationProber.ParseMpegDurationMs(vbriFrame, 0, null) == 39_184,
            "MPEG-1 VBRI calculates duration");

        // 4. Raw CBR (2 consecutive frames, no Xing/VBRI, 128000 bytes -> 8000 ms @ 128 kbps)
        var cbr = new byte[417 * 2];
        MakeMpegFrame(0xFFFB9000, 417).CopyTo(cbr, 0);
        MakeMpegFrame(0xFFFB9000, 417).CopyTo(cbr, 417);
        Assert(Mp3DurationProber.ParseMpegDurationMs(cbr, 0, 128_000) == 8_000,
            "Raw CBR calculates duration across 2 consecutive matching frames");

        // 5. MPEG-2 Layer III (24000 Hz -> 576 samples/frame, header 0xFF 0xF3 0x84 0x00: 64 kbps, 24000 Hz -> frameLen 192)
        var mpeg2Frame = MakeMpegFrame(0xFFF38400, 192);
        var x2 = mpeg2Frame.AsSpan(4 + 17);
        "Xing"u8.CopyTo(x2);
        WriteBE32(x2[4..], 0x01);
        WriteBE32(x2[8..], 500);
        Assert(Mp3DurationProber.ParseMpegDurationMs(mpeg2Frame, 0, null) == 12_000,
            "MPEG-2 Layer III Xing uses 576 samples per frame");

        // 6. ID3v2 syncsafe skip + footer flag + large ID3v2 offset request
        var withId3 = new byte[20 + xingFrame.Length];
        "ID3"u8.CopyTo(withId3);
        withId3[3] = 4; // ID3v2.4
        withId3[5] = 0x10; // footer present (+10)
        withId3[9] = 0; // 0 payload -> 10 + 0 + 10 = 20
        xingFrame.CopyTo(withId3, 20);
        Assert(Mp3DurationProber.SkipId3v2(withId3, out var tagEnd) == 20 && tagEnd == 20,
            "ID3v2 with footer skips exact tag + footer bytes");
        Assert(Mp3DurationProber.InspectInitialBuffer(withId3, withId3.Length).DurationMs == 26_122,
            "InspectInitialBuffer finds Xing duration after ID3v2 header");

        var largeId3 = new byte[128];
        "ID3"u8.CopyTo(largeId3);
        largeId3[3] = 3;
        largeId3[7] = 0x08; // (8 << 14) = 131072 bytes + 10 = 131082
        var largeInspect = Mp3DurationProber.InspectInitialBuffer(largeId3, 500_000);
        Assert(largeInspect.DurationMs == null && largeInspect.NextOffset == 131_082,
            "Large ID3v2 requests exact follow-up range offset");

        // 7. Corrupt / false sync bytes reject cleanly
        byte[] junk = [0xFF, 0xFB, 0x90, 0x00, 0x11, 0x22, 0x33, 0x44, 0x55, 0x66];
        Assert(Mp3DurationProber.ParseMpegDurationMs(junk, 0, 128_000) == null,
            "Single isolated sync pattern without second valid frame is rejected");

        // 8. Local file:// round-trip
        var mp3Path = Path.Combine(Path.GetTempPath(), $"tilawa-test-{Guid.NewGuid():N}.mp3");
        try
        {
            await File.WriteAllBytesAsync(mp3Path, withId3);
            var localUri = new Uri(mp3Path).AbsoluteUri;
            var probed = await Mp3DurationProber.ProbeAsync(localUri);
            Assert(probed == 26_122, "Local file:// MP3 probe returns exact duration");
        }
        finally
        {
            try { File.Delete(mp3Path); } catch { }
        }
    }
}
