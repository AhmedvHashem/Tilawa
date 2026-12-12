using System.Diagnostics;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Windows.UI;
using CoreCollection = Tilawa.Core.Domain.Model.RecitationCollection;
using CoreQuranLibrary = Tilawa.Core.Api.QuranLibrary;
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
            TestThemeContrast();
            TestAyahLensLookup();
            TestSeekClock();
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

        AyahSpan[] repeated = [new(1, 2, 5), new(1, 5, 10), new(2, 12, 19)];
        Assert(AyahLens.AccessibleTarget(repeated, 0) == 0, "Lead-in remains reachable");
        Assert(AyahLens.AccessibleTarget(repeated, 1) == 2, "First occurrence starts after the lead-in");
        Assert(AyahLens.AccessibleTarget(repeated, 2) == 5, "Repeated ayah has a separate adjustment");
        Assert(AyahLens.AccessibleTarget(repeated, 3) == 12, "Adjustment skips the timing gap");
        Assert(AyahLens.AccessibleTarget(repeated, 4) == null && AyahLens.AccessibleTarget([], 0) == null,
            "Missing and out-of-range timing cannot seek");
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

        var today = Text.Added(Text.NowMs);
        Assert(today == "Today", $"Today label expected, got {today}");

        var r1 = new Recording("mp3quran", 10, 1, 5, "Al-Husary", "Murattal", "Hafs", "r1");
        var r2 = new Recording("mp3quran", 10, 1, 5, "Al-Husary", "Murattal", "Hafs", "r2");
        var r3 = new Recording("mp3quran", 10, 2, 5, "Al-Husary", "Murattal", "Hafs", "r1");
        Assert(r1.SameTrack(r2) && !r1.SameTrack(r3), "SameTrack matches provider, edition, and chapter");

        L.Start("ar");
        Assert(Text.ClockTime(65) == "١:٠٥", "Arabic-Indic clock formatting");
        L.Start("en");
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
