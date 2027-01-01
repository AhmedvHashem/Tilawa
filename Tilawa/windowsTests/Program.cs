using System.Diagnostics;
using System.Runtime.InteropServices;
using CoreCollection = Tilawa.Core.Domain.Model.RecitationCollection;
using CoreQuranLibrary = Tilawa.Core.Api.QuranLibrary;
using TilawaWindows;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;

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
            Tilawa.Desktop.Tests.DownloadsTests.Run(Assert);
            Tilawa.Desktop.Tests.ImportsTests.Run(Assert);
            TestCollectionOrder();
            TestRowUpdates();
            TestThemeContrast();
            TestAyahLensLookup();
            TestReader();
            TestManagedEditionModel();
            TestSeekClock();
            TestQueuePlayed();
            TestPlaybackPolicy();
            TestSurahOutlines();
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
}
