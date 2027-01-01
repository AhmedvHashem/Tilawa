using System.Diagnostics;
using System.Runtime.InteropServices;
using Tilawa.Linux;

namespace TilawaLinuxTests;

/// <summary>Runs every test file in order, then reopens the store in a second process.</summary>
public static class Program
{
    [DllImport("libc", EntryPoint = "setenv")]
    private static extern int SetEnv(string name, string value, int overwrite);

    private static int passed;

    internal static void Assert(bool condition, string message)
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
            await LibraryTests.Reopen();
            return 0;
        }

        var tempDir = Path.Combine(Path.GetTempPath(), $"tilawa-linux-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        UseStore(tempDir);

        try
        {
            GLib.Module.Initialize();
            L.Start("en");
            AyahLensTests.Run();
            ReaderPaneTests.Run();
            TextTests.Run();
            Tilawa.Desktop.Tests.DownloadsTests.Run(Assert);
            Tilawa.Desktop.Tests.ImportsTests.Run(Assert);
            RecitersViewModelTests.Run();
            AppRouterTests.Run();
            await Mp3DurationProberTests.Run();
            await using (var app = new AppDependencies(loadAudio: false))
            {
                NowPlayingTests.Run(app);
                LibraryTests.Run(app);
            }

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

    internal static Recording Favorite(int chapter) =>
        new(new("mp3quran", 1), chapter, new("mp3quran", 1), "Reciter A", "Murattal", "Hafs", "r1");

    internal static QueueItem TestItem(int chapterId)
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
        return new QueueItem(edition, chapter, reciter);
    }

    internal static IEnumerable<int> DisplayedFavorites(AppDependencies library) =>
        library.UserLibrary.Favorites.Items.Reverse().Select(item => item.Recording.ChapterId);
}
