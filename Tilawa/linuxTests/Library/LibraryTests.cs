using Tilawa.Linux;
using static TilawaLinuxTests.Program;

namespace TilawaLinuxTests;

internal static class LibraryTests
{
    /// <summary>Collections and sessions; leaves the store that <see cref="Reopen"/> checks after a restart.</summary>
    public static void Run(AppDependencies library)
    {
        var recA = Favorite(1);
        var recB = Favorite(2);
        var recC = Favorite(3);

        var colId = library.UserLibrary.CreateCollection("Parity Test", recA);
        Assert(!string.IsNullOrWhiteSpace(colId), "CreateCollection succeeds");
        library.UserLibrary.AddToCollection(colId!, recB);

        var created = library.UserLibrary.Collections.First(c => c.Id == colId);
        Assert(created.Items.Length == 2, "Collection stores both added tracks");
        Assert(created.Items[0].Recording.ChapterId == 1, "Custom collection preserves insertion order");

        library.UserLibrary.ToggleFavorite(recA);
        library.UserLibrary.ToggleFavorite(recB);
        library.UserLibrary.ToggleFavorite(recC);
        Assert(DisplayedFavorites(library).SequenceEqual([3, 2, 1]), "Favorites displays newest first");
        library.UserLibrary.MoveRecordingItem(library.UserLibrary.Favorites.Id, recA, recC);
        Assert(DisplayedFavorites(library).SequenceEqual([1, 3, 2]), "Move uses displayed order");

        library.UserLibrary.DeleteCollection(colId!);
        Assert(library.UserLibrary.Collections.All(c => c.Id != colId), "DeleteCollection removes collection");

        // Non-blocking session updates: immediate visibility, dedup, max heard, remove/clear, and persistence across reopen.
        Assert(!library.History.HasSessions && library.History.Sessions.Length == 0, "Fresh library starts with no sessions");
        library.History.SaveSession(recA, position: 15_000, duration: 60_000, ayah: 2);
        Assert(library.History.HasSessions && library.History.Sessions.Length == 1, "SaveSession is immediately visible in memory");
        Assert(library.History.Sessions[0].Position == 15_000 && Math.Abs(library.History.Sessions[0].Heard - 0.25) < 1e-9,
            "SaveSession records position and heard fraction");

        library.History.SaveSession(recB, position: 10_000, duration: 100_000, ayah: null);
        Assert(library.History.Sessions.Select(s => s.Recording.ChapterId).SequenceEqual([2, 1]),
            "SaveSession orders newest session first");

        library.History.SaveSession(recA, position: 6_000, duration: 60_000, ayah: 1);
        Assert(library.History.Sessions.Select(s => s.Recording.ChapterId).SequenceEqual([1, 2]),
            "Replaying a surah deduplicates by track and moves it to front");
        Assert(library.History.Sessions[0].Position == 6_000 && Math.Abs(library.History.Sessions[0].Heard - 0.25) < 1e-9,
            "Heard keeps furthest point reached on same revision");

        library.History.SaveSession(recA with { Revision = "r2" }, position: 3_000, duration: 60_000, ayah: 1);
        Assert(Math.Abs(library.History.Sessions[0].Heard - 0.05) < 1e-9,
            "Changed revision resets heard fraction");

        library.History.SaveSession(recC, position: 1_000, duration: 0, ayah: null);
        Assert(library.History.Sessions.Length == 2, "SaveSession ignores non-positive duration");

        library.History.RemoveSession(recB);
        Assert(library.History.Sessions.Select(s => s.Recording.ChapterId).SequenceEqual([1]),
            "RemoveSession removes session immediately");

        library.History.ClearHistory();
        Assert(!library.History.HasSessions && library.History.Sessions.Length == 0,
            "ClearHistory clears sessions immediately");

        library.History.SaveSession(recA, position: 22_000, duration: 60_000, ayah: 3);
        library.History.SaveSession(recC, position: 40_000, duration: 80_000, ayah: 5);
    }

    /// <summary>Runs in a second process, after the first disposed its store.</summary>
    public static async Task Reopen()
    {
        await using var library = new AppDependencies(loadAudio: false);
        Assert(DisplayedFavorites(library).SequenceEqual([1, 3, 2]), "Manual order survives a process restart");
        library.UserLibrary.ToggleFavorite(Favorite(4));
        Assert(DisplayedFavorites(library).SequenceEqual([4, 1, 3, 2]), "New favorite precedes manual order");
        Assert(library.History.HasSessions && library.History.Sessions.Select(s => s.Recording.ChapterId).SequenceEqual([3, 1]),
            "Saved sessions survive async write chain + DisposeAsync + process restart");
        Assert(library.History.Sessions[0].Position == 40_000 && library.History.Sessions[1].Position == 22_000,
            "Persisted session positions survive process restart");
        library.History.RemoveSession(Favorite(3));
        Assert(library.History.Sessions.Select(s => s.Recording.ChapterId).SequenceEqual([1]),
            "RemoveSession updates reopened store immediately");
        library.History.ClearHistory();
        Assert(!library.History.HasSessions && library.History.Sessions.Length == 0,
            "ClearHistory clears reopened store immediately");
    }
}
