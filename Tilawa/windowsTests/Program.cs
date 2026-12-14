using System.Diagnostics;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Windows.UI;
using CoreCollection = Tilawa.Core.Domain.Model.RecitationCollection;
using CoreQuranLibrary = Tilawa.Core.Api.QuranLibrary;
using CoreRecitationEdition = Tilawa.Core.Domain.Model.RecitationEdition;
using CoreRiwayah = Tilawa.Core.Domain.Model.Riwayah;
using CoreVerseTiming = Tilawa.Core.Domain.Model.VerseTiming;
using TilawaWindows;
using TilawaWindows.Core;
using TilawaWindows.Playback;
using TilawaWindows.Shell;
using TilawaWindows.Ui;

namespace TilawaWindowsTests;

public static partial class Program
{
    [LibraryImport("msvcrt.dll", EntryPoint = "_wputenv", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MsvcrtPutEnv(string entry);

    [LibraryImport("ucrtbase.dll", EntryPoint = "_wputenv", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int UcrtPutEnv(string entry);

    private static void SetEnv(string name, string value)
    {
        Environment.SetEnvironmentVariable(name, value);
        MsvcrtPutEnv($"{name}={value}");
        UcrtPutEnv($"{name}={value}");
    }

    private static int _passed;

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException($"Assertion failed: {message}");
        _passed++;
    }

    private static void UseStore(string tempDir)
    {
        SetEnv("LOCALAPPDATA", tempDir);
        SetEnv("APPDATA", tempDir);
    }

    public static int Main(string[] args)
    {
        if (args is ["--reopen", var directory])
        {
            UseStore(directory);
            using var library = new CoreQuranLibrary();
            Assert(DisplayedFavorites(library).SequenceEqual(new[] { 1, 3, 2 }), "Manual order survives a process restart");
            using var fourth = new Recording("mp3quran", 4, 4, 1, "Reciter A", "Murattal", "Hafs", "r1").ToNative();
            Assert(library.AddToCollection(CoreCollection.FavoritesId, fourth, 1_000_060), "Add favorite after restart");
            Assert(DisplayedFavorites(library).SequenceEqual(new[] { 4, 1, 3, 2 }), "New favorite precedes manual order");
            return 0;
        }

        var tempDir = Path.Combine(Path.GetTempPath(), $"tilawa-win-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        UseStore(tempDir);

        try
        {
            L.Start("en");
            TestCollectionOrder();
            TestRowUpdates();
            TestThemeContrast();
            TestAyahLensLookup();
            TestManagedEditionModel();
            TestSeekClock();
            TestQueuePlayed();
            TestTextAndLocalization();
            TestLocalCollectionsStore(tempDir);

            // Reopen through a fresh native runtime after disposing the original store.
            var start = new ProcessStartInfo("dotnet") { UseShellExecute = false };
            start.ArgumentList.Add(typeof(Program).Assembly.Location);
            start.ArgumentList.Add("--reopen");
            start.ArgumentList.Add(tempDir);
            using var child = Process.Start(start) ?? throw new InvalidOperationException("Cannot reopen test store");
            child.WaitForExit();
            Assert(child.ExitCode == 0, "Favorites restart and subsequent insertion");

            Console.WriteLine($"TilawaWindowsTests passed ({_passed} assertions).");
            return 0;
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private static void TestCollectionOrder()
    {
        var stored = new[] { "first", "second", "third" };
        var regular = CollectionOrder.Display(stored, favorites: false);
        Assert(regular.SequenceEqual(stored), "Regular collection preserves storage order");

        string[] thirdFirst = ["third", "second", "first"];
        var fav = CollectionOrder.Display(stored, favorites: true);
        Assert(fav.SequenceEqual(thirdFirst), "Favorites reverses storage order");

        var move = CollectionOrder.Move(stored, "third", "first", string.Equals);
        Assert(move == (2, 0), "Move resolves displayed source/target to stored indices");
        Assert(CollectionOrder.Move(stored, "first", "first", string.Equals) == null, "Same item move returns null");
        Assert(CollectionOrder.Move(stored, "missing", "first", string.Equals) == null, "Missing source returns null");
    }

    private static void TestRowUpdates()
    {
        var rows = new ObservableCollection<string> { "a", "b", "c", "d" };
        var changes = new List<NotifyCollectionChangedAction>();
        rows.CollectionChanged += (_, e) => changes.Add(e.Action);
        rows.Move(1, 2);
        changes.Clear();
        CollectionOrder.UpdateRows(rows, new[] { "a", "c", "b", "d" });
        Assert(changes.Count == 0, "A completed drag does not republish the list");
        CollectionOrder.UpdateRows(rows, new[] { "a", "b", "d" });
        Assert(changes.SequenceEqual(new[] { NotifyCollectionChangedAction.Remove }) && rows[1] == "b",
            "Removing one favorite keeps its neighbors intact");
        CollectionOrder.UpdateRows(rows, new[] { "x", "a", "b", "d" });
        Assert(changes.Count == 2 && changes[1] == NotifyCollectionChangedAction.Add && rows[0] == "x",
            "A new favorite inserts at the front");
        CollectionOrder.UpdateRows(rows, new[] { "d", "a", "x", "b" });
        Assert(rows.SequenceEqual(new[] { "d", "a", "x", "b" }), "Reordered rows follow the new display order");
        CollectionOrder.UpdateRows(rows, new[] { "e", "f" });
        Assert(rows.SequenceEqual(new[] { "e", "f" }) && !changes.Contains(NotifyCollectionChangedAction.Reset),
            "Switching to a shorter edition does not reset the source");
    }

    private static void TestThemeContrast()
    {
        var darkSurface = Color.FromArgb(0xFF, 0x2C, 0x2C, 0x2C);
        var darkRed = Color.FromArgb(0xFF, 0xA4, 0x26, 0x2C);
        Assert(ThemeService.ContrastRatio(darkRed, darkSurface) < 4.5, "Dark red starts below 4.5:1 against dark card");
        var raised = ThemeService.EnsureContrast(darkRed, darkSurface, lighten: true);
        Assert(ThemeService.ContrastRatio(raised, darkSurface) >= 4.5, "Lightened accent reaches >= 4.5:1 contrast");

        var lightSurface = Color.FromArgb(0xFF, 0xF9, 0xF9, 0xF9);
        var greenDark1 = Color.FromArgb(0xFF, 0x1B, 0x7A, 0x5A);
        var kept = ThemeService.EnsureContrast(greenDark1, lightSurface, lighten: false);
        Assert(kept == greenDark1, "Accessible accent stays unmodified");

        Color[] rampA = [Color.FromArgb(0xFF, 1, 2, 3), Color.FromArgb(0xFF, 4, 5, 6)];
        Color[] rampASame = [Color.FromArgb(0xFF, 1, 2, 3), Color.FromArgb(0xFF, 4, 5, 6)];
        Color[] rampB = [Color.FromArgb(0xFF, 1, 2, 3), Color.FromArgb(0xFF, 7, 8, 9)];
        Assert(ThemeService.RampsEqual(rampA, rampASame), "Equal accent ramps compare equal");
        Assert(!ThemeService.RampsEqual(null, rampA) && !ThemeService.RampsEqual(rampA, rampB), "Null or different accent ramps differ");
        Assert(!ThemeService.ShouldDoubleFlipTheme(false, null, rampA), "Initial apply skips RequestedTheme double-flip");
        Assert(!ThemeService.ShouldDoubleFlipTheme(true, rampA, rampASame), "Unchanged accent ramp skips double-flip");
        Assert(ThemeService.ShouldDoubleFlipTheme(true, rampA, rampB), "Changed accent ramp requests theme double-flip");
        Assert(ThemeService.ShouldNotifyAccent(false, 0x3FBF8Fu, 0x3FBF8Fu, false), "Initial apply notifies AccentChanged");
        Assert(!ThemeService.ShouldNotifyAccent(true, 0x3FBF8Fu, 0x3FBF8Fu, false), "Unchanged accent skips AccentChanged");
        Assert(ThemeService.ShouldNotifyAccent(true, 0x3FBF8Fu, 0xD8B463u, false), "Changed accent RGB notifies AccentChanged");
        Assert(ThemeService.ShouldNotifyAccent(true, 0x3FBF8Fu, 0x3FBF8Fu, true), "Changed accent ramp notifies AccentChanged");

        static Color AlphaOver(byte alpha, byte fgRgb, Color bg) => Color.FromArgb(
            0xFF,
            (byte)Math.Round(bg.R * (1 - alpha / 255.0) + fgRgb * (alpha / 255.0)),
            (byte)Math.Round(bg.G * (1 - alpha / 255.0) + fgRgb * (alpha / 255.0)),
            (byte)Math.Round(bg.B * (1 - alpha / 255.0) + fgRgb * (alpha / 255.0)));

        var lightPaneBase = Color.FromArgb(0xFF, 0xF3, 0xF3, 0xF3);
        var lightPaneHover = Color.FromArgb(0xFF, 0xEA, 0xEA, 0xEA);
        var lightMuted = AlphaOver(0x90, 0x00, lightPaneBase);
        var lightMutedHover = AlphaOver(0x90, 0x00, lightPaneHover);
        Assert(ThemeService.ContrastRatio(lightMuted, lightPaneBase) >= 4.5, "Light played muted ink reaches >= 4.5:1 on pane base");
        Assert(ThemeService.ContrastRatio(lightMutedHover, lightPaneHover) >= 4.5, "Light played muted ink reaches >= 4.5:1 on row hover");

        var darkPaneBase = Color.FromArgb(0xFF, 0x20, 0x20, 0x20);
        var darkPaneHover = Color.FromArgb(0xFF, 0x2D, 0x2D, 0x2D);
        var darkMuted = AlphaOver(0x87, 0xFF, darkPaneBase);
        var darkMutedHover = AlphaOver(0x87, 0xFF, darkPaneHover);
        Assert(ThemeService.ContrastRatio(darkMuted, darkPaneBase) >= 4.5, "Dark played muted ink reaches >= 4.5:1 on pane base");
        Assert(ThemeService.ContrastRatio(darkMutedHover, darkPaneHover) >= 4.5, "Dark played muted ink reaches >= 4.5:1 on row hover");
    }

    private static void TestAyahLensLookup()
    {
        var spans = new[]
        {
            new AyahSpan(0, 0, 2.5),
            new AyahSpan(1, 2.5, 8.0),
            new AyahSpan(2, 8.0, 15.0),
        };
        Assert(AyahLens.SpanIndex([], 1.0) == -1, "Empty spans returns -1");
        Assert(AyahLens.SpanIndex(spans, 0) == 0, "Zero hits intro span");
        Assert(AyahLens.SpanAt(spans, 1.0).Ayah == 0, "Intro region has no verse number");
        Assert(AyahLens.SpanAt(spans, 2.46, margin: 0.05).Ayah == 1, "50 ms margin snaps across boundary to next ayah");
        Assert(AyahLens.SpanAt(spans, 8.0).Ayah == 2, "Second ayah span matches at start");
        Assert(AyahLens.SpanAt(spans, 16.0).Ayah == 0, "Past end returns empty span");

        AyahSpan[] gapped = [new(0, 0, 2.0), new(1, 2.0, 5.0), new(2, 7.0, 10.0)];
        Assert(AyahLens.SpanAt(gapped, 1.5).Ayah == 0, "Intro region resolves to ayah 0");
        Assert(AyahLens.SpanAt(gapped, 2.0).Ayah == 1, "Exact start resolves to ayah 1");
        Assert(AyahLens.SpanAt(gapped, 5.0).Ayah == 0, "Exact end returns empty span");
        Assert(AyahLens.SpanAt(gapped, 6.0).Ayah == 0, "Gap between spans returns empty span");
        Assert(AyahLens.SpanAt(gapped, 8.5).Ayah == 2, "Span after gap resolves to ayah 2");

        using var library = new CoreQuranLibrary();
        var nativeTiming = new CoreVerseTiming[] { new(0, 0, 2000), new(1, 2000, 5000), new(2, 7000, 10000) };
        try
        {
            foreach (var seconds in new[] { 0.0, 1.5, 2.0, 4.9, 5.0, 6.0, 7.0, 9.9, 10.0 })
            {
                var hit = AyahLens.SpanAt(gapped, seconds);
                int? local = hit.Ayah > 0 ? hit.Ayah : null;
                var core = library.VerseAt((long)(seconds * 1000), nativeTiming);
                int? coreNormalized = core is int v && v > 0 ? v : null;
                Assert(local == coreNormalized, $"Local SpanAt matches core VerseAt at {seconds}s");
            }
        }
        finally
        {
            foreach (var t in nativeTiming) t.Dispose();
        }

        AyahSpan[] repeated = [new(1, 2, 5), new(1, 5, 10), new(2, 12, 19)];
        Assert(AyahLens.AccessibleTarget(repeated, 0) == 0, "Lead-in remains reachable");
        Assert(AyahLens.AccessibleTarget(repeated, 1) == 2, "First occurrence starts after the lead-in");
        Assert(AyahLens.AccessibleTarget(repeated, 2) == 5, "Repeated ayah has a separate adjustment");
        Assert(AyahLens.AccessibleTarget(repeated, 3) == 12, "Adjustment skips the timing gap");
        Assert(AyahLens.AccessibleTarget(repeated, 4) == null && AyahLens.AccessibleTarget([], 0) == null,
            "Missing and out-of-range timing cannot seek");
    }

    private static void TestManagedEditionModel()
    {
        L.Start("en");
        using var riwayah = new CoreRiwayah(1, "Ḥafṣ ʿan ʿĀṣim", "حفص عن عاصم");
        using var nativeEdition = new CoreRecitationEdition(
            id: 123,
            reciterId: 123,
            riwayah: riwayah,
            style: "Murattal",
            serverBaseUrl: "https://server8.mp3quran.net/afs/",
            availableSurahs: new HashSet<int> { 1, 2, 114 },
            hasTiming: true,
            isFeatured: true,
            provider: "mp3quran.net",
            revision: "mp3quran.net:123:https://server8.mp3quran.net/afs",
            arabicStyle: "مرتل");
        var edition = new EditionItem(nativeEdition);
        foreach (var ch in new[] { 1, 12, 114 })
        {
            Assert(edition.AudioUrl(ch) == nativeEdition.AudioUrl(ch), $"Pure C# AudioUrl matches core for surah {ch}");
            Assert(EditionItem.FormatAudioUrl("https://server8.mp3quran.net/afs", ch) == nativeEdition.AudioUrl(ch),
                $"Normalized base URL formats surah {ch} identically");
        }
        var reciter = new ReciterItem
        {
            Id = 123,
            Name = "Mishary Rashid Alafasy",
            ArabicName = "مشاري راشد العفاسي",
            Provider = "mp3quran.net",
            ArtworkName = "العفاسي",
        };
        using var nativeRec = nativeEdition.Recording(1, reciter.Name, reciter.ArabicName);
        var expected = Recording.From(nativeRec);
        var actual = edition.Recording(1, reciter);
        Assert(actual == expected, "Pure C# EditionItem.Recording matches core snapshot");

        L.Start("ar");
        Assert(edition.AudioUrl(1) == nativeEdition.AudioUrl(1), "AudioUrl keeps ASCII digits under Arabic locale");
        L.Start("en");
    }

    private static void TestSeekClock()
    {
        var clock = new PlaybackClock();
        var positions = new List<double>();
        clock.Tick += () => positions.Add(clock.Elapsed);
        clock.Seek(42);
        clock.Seek(57);
        Assert(positions.SequenceEqual(new[] { 42d, 57d }), "A second paused seek updates both controls immediately");
        clock.Resume();
        clock.Observe(42);
        Assert(clock.Elapsed == 57, "An old media sample cannot undo the latest seek");
        clock.Observe(57.1);
        clock.Observe(60);
        Assert(clock.Elapsed == 60, "Confirmed position follows the media clock");
        clock.Seek(90);
        clock.Reset();
        clock.Observe(1);
        Assert(clock.Elapsed == 1, "Changing tracks clears a pending seek");
    }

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

    private static void TestQueuePlayed()
    {
        using var riwayah = new CoreRiwayah(1, "Ḥafṣ ʿan ʿĀṣim", "حفص عن عاصم");
        using var nativeEditionA = new CoreRecitationEdition(
            id: 101,
            reciterId: 10,
            riwayah: riwayah,
            style: "Murattal",
            serverBaseUrl: "https://server8.mp3quran.net/afs/",
            availableSurahs: new HashSet<int> { 1, 2, 3, 4, 5, 6, 7 },
            hasTiming: false,
            isFeatured: false,
            provider: "mp3quran.net",
            revision: "rev-a",
            arabicStyle: "مرتل");
        using var nativeEditionB = new CoreRecitationEdition(
            id: 102,
            reciterId: 20,
            riwayah: riwayah,
            style: "Mujawwad",
            serverBaseUrl: "https://server8.mp3quran.net/husr/",
            availableSurahs: new HashSet<int> { 1, 2, 3, 4 },
            hasTiming: false,
            isFeatured: false,
            provider: "mp3quran.net",
            revision: "rev-b",
            arabicStyle: "مجود");

        var editionA = new EditionItem(nativeEditionA);
        var editionB = new EditionItem(nativeEditionB);
        var reciterA = new ReciterItem { Id = 10, Name = "Reciter A", ArabicName = "قارئ أ", Provider = "mp3quran.net", ArtworkName = "أ" };
        var reciterB = new ReciterItem { Id = 20, Name = "Reciter B", ArabicName = "قارئ ب", Provider = "mp3quran.net", ArtworkName = "ب" };

        QueueItem Item(ReciterItem reciter, EditionItem edition, int chapterId) => new(
            reciter,
            edition,
            new ChapterItem { Id = chapterId, Name = $"Surah {chapterId}", TranslatedName = $"Chapter {chapterId}", ArabicName = $"سورة {chapterId}", VersesCount = 7 });

        using var queue = new NowPlaying();
        Assert(queue.Current == null && queue.Played.Count == 0 && queue.Upcoming.Count == 0, "Idle queue has no played or upcoming entries");
        queue.PlayPlayed(Guid.NewGuid());
        Assert(queue.Current == null && queue.Played.Count == 0, "PlayPlayed is a no-op when queue is idle");

        var itemsA = Enumerable.Range(1, 5).Select(i => Item(reciterA, editionA, i)).ToArray();
        queue.Play(itemsA, start: 0);
        Assert(queue.Played.Count == 0, "Starting at index 0 leaves Played empty");
        Assert(queue.Current?.Chapter.Id == 1, "Index 0 plays first item");
        Assert(queue.Upcoming.Select(e => e.Item.Chapter.Id).SequenceEqual(new[] { 2, 3, 4, 5 }), "Index 0 places rest in Upcoming");

        queue.Play(itemsA, start: 2);
        Assert(queue.Current?.Chapter.Id == 3, "Mid-queue start sets current surah");
        Assert(queue.Played.Select(e => e.Item.Chapter.Id).SequenceEqual(new[] { 1, 2 }), "Played slice holds entries before Current oldest-first");
        Assert(queue.Upcoming.Select(e => e.Item.Chapter.Id).SequenceEqual(new[] { 4, 5 }), "Upcoming holds entries after Current");

        var extraNext = Item(reciterA, editionA, 6);
        var extraLast = Item(reciterA, editionA, 7);
        queue.Enqueue(extraNext, next: true);
        queue.Enqueue(extraLast, next: false);
        Assert(queue.Played.Select(e => e.Item.Chapter.Id).SequenceEqual(new[] { 1, 2 }), "Enqueue does not remove from Played");
        Assert(queue.Upcoming.Select(e => e.Item.Chapter.Id).SequenceEqual(new[] { 6, 4, 5, 7 }), "Enqueue inserts into Upcoming without disturbing Played");

        var played0 = queue.Played[0].Id;
        var played1 = queue.Played[1].Id;
        var upcoming0 = queue.Upcoming[0].Id;
        var upcomingIds = queue.Upcoming.Select(e => e.Id).ToArray();

        queue.MoveQueued(played0, upcoming0);
        queue.MoveQueued(upcoming0, played0);
        Assert(queue.Played.Select(e => e.Id).SequenceEqual(new[] { played0, played1 }), "MoveQueued ignores played IDs in Played");
        Assert(queue.Upcoming.Select(e => e.Id).SequenceEqual(upcomingIds), "MoveQueued with played ID leaves Upcoming unchanged");

        queue.ReorderUpcoming((Guid[])[played0, .. upcomingIds]);
        queue.ReorderUpcoming((Guid[])[played0, played1]);
        Assert(queue.Played.Select(e => e.Id).SequenceEqual(new[] { played0, played1 }), "ReorderUpcoming ignores played IDs");
        Assert(queue.Upcoming.Select(e => e.Id).SequenceEqual(upcomingIds), "ReorderUpcoming rejects lists containing played IDs");

        queue.RemoveQueued(played0);
        Assert(queue.Played.Select(e => e.Id).SequenceEqual(new[] { played0, played1 }), "RemoveQueued ignores played IDs");
        Assert(queue.Upcoming.Select(e => e.Id).SequenceEqual(upcomingIds), "RemoveQueued with played ID leaves Upcoming intact");

        queue.PlayPlayed(upcoming0);
        queue.PlayPlayed(Guid.NewGuid());
        Assert(queue.Current?.Chapter.Id == 3 && queue.Played.Count == 2 && queue.Upcoming.Count == 4, "PlayPlayed ignores upcoming and unknown IDs");

        queue.PlayPlayed(played0);
        Assert(queue.Played.Count == 0, "Jumping back to first played entry clears Played");
        Assert(queue.Current?.Chapter.Id == 1, "PlayPlayed activates selected played entry");
        Assert(queue.Upcoming.Select(e => e.Item.Chapter.Id).SequenceEqual(new[] { 2, 3, 6, 4, 5, 7 }),
            "PlayPlayed restores subsequent played items and previous Current to Upcoming");
        Assert(queue.Upcoming[0].Id == played1, "Restored Upcoming keeps original QueueEntry identity");

        var idOfSurah4 = queue.Upcoming[3].Id;
        queue.PlayQueued(idOfSurah4);
        Assert(queue.Current?.Chapter.Id == 4, "PlayQueued advances to surah 4");
        Assert(queue.Played.Select(e => e.Item.Chapter.Id).SequenceEqual(new[] { 1, 2, 3, 6 }), "Advancing moves previous items into Played");

        queue.ClearUpcoming();
        Assert(queue.Upcoming.Count == 0, "ClearUpcoming empties Upcoming");
        Assert(queue.Current?.Chapter.Id == 4, "ClearUpcoming preserves Current");
        Assert(queue.Played.Select(e => e.Item.Chapter.Id).SequenceEqual(new[] { 1, 2, 3, 6 }), "ClearUpcoming keeps Played intact");

        queue.PlayPlayed(played1);
        Assert(queue.Played.Select(e => e.Item.Chapter.Id).SequenceEqual(new[] { 1 }), "PlayPlayed works after ClearUpcoming");
        Assert(queue.Current?.Chapter.Id == 2, "PlayPlayed updates Current after ClearUpcoming");
        Assert(queue.Upcoming.Select(e => e.Item.Chapter.Id).SequenceEqual(new[] { 3, 6, 4 }), "PlayPlayed restores remaining items after ClearUpcoming");

        var itemsB = Enumerable.Range(1, 4).Select(i => Item(reciterB, editionB, i)).ToArray();
        queue.Play(itemsB, start: 0);
        Assert(queue.Played.Count == 0 && queue.Current?.Edition.Id == 102 && queue.Upcoming.Count == 3,
            "Playing a new recording from surah 1 replaces queue with empty Played");

        queue.Play(itemsB, start: 2);
        Assert(queue.Played.Select(e => e.Item.Chapter.Id).SequenceEqual(new[] { 1, 2 }) && queue.Current?.Chapter.Id == 3,
            "Playing a new recording mid-edition places its earlier surahs in Played");
    }

    private static CollectionInfo Favorites(CoreQuranLibrary library) => library.Collections().Select(c =>
    {
        using (c) return CollectionInfo.From(c);
    }).Single(c => c.IsFavorites);

    private static IEnumerable<int> DisplayedFavorites(CoreQuranLibrary library) =>
        CollectionOrder.Display(Favorites(library).Items, favorites: true).Select(item => item.Recording.ChapterId);

    private static void TestLocalCollectionsStore(string tempDir)
    {
        using var library = new CoreQuranLibrary();
        using var created = library.CreateCollection("Parity Test", 1_000_000);
        Assert(created != null, "Local collection creation succeeds");
        Assert(Directory.Exists(Path.Combine(tempDir, "Tilawa")), "Isolated test storage used");
        var colId = created!.Id;

        var recA = new Recording("mp3quran", 1, 1, 1, "Reciter A", "Murattal", "Hafs", "r1");
        var recB = new Recording("mp3quran", 2, 2, 1, "Reciter A", "Murattal", "Hafs", "r1");
        using var nC = (recA with { ChapterId = 3 }).ToNative();
        using (var nA = recA.ToNative())
        using (var nB = recB.ToNative())
        {
            Assert(library.AddToCollection(colId, nA, 1_000_010), "Add first recording");
            Assert(library.AddToCollection(colId, nB, 1_000_020), "Add second recording");
            Assert(library.AddToCollection(CoreCollection.FavoritesId, nA, 1_000_030), "Add first favorite");
            Assert(library.AddToCollection(CoreCollection.FavoritesId, nB, 1_000_040), "Add second favorite");
            Assert(library.AddToCollection(CoreCollection.FavoritesId, nC, 1_000_045), "Add third favorite");
        }

        var fav = Favorites(library);
        Assert(DisplayedFavorites(library).SequenceEqual(new[] { 3, 2, 1 }), "Favorites displays newest first");
        var storedOrder = fav.Items.Select(i => i.Recording).ToList();
        var move = CollectionOrder.Move(storedOrder, recA, recA with { ChapterId = 3 }, (x, y) => x.SameTrack(y));
        Assert(move != null && library.MoveCollectionItem(fav.Id, move.Value.From, move.Value.To, 1_000_050), "MoveCollectionItem reorders Favorites safely");
        Assert(library.DeleteCollection(colId), "Cleanup test collection");
    }
}
