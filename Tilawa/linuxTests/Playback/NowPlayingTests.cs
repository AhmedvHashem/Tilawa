using Tilawa.Linux;
using static TilawaLinuxTests.Program;

namespace TilawaLinuxTests;

internal static class NowPlayingTests
{
    private static QueueItem[] Items() => [TestItem(1), TestItem(2), TestItem(3), TestItem(4), TestItem(5)];

    /// <summary>Runs with audio disabled, so the player never loads and tests set its clock. Leaves History empty.</summary>
    public static void Run(AppDependencies app)
    {
        var nowPlaying = app.NowPlaying;
        // Untimed guard: NextAyah / PreviousAyah must remain safe no-ops without timing.
        Assert(!nowPlaying.HasTiming, "Fresh playback starts untimed");
        nowPlaying.PreviousAyah();
        nowPlaying.NextAyah();
        Queue(nowPlaying);
        PreviousSurah(nowPlaying);
        SessionSaves(nowPlaying, app.History);
        RepeatSurah(nowPlaying);
        nowPlaying.Stop();
        app.History.ClearHistory();
    }

    /// <summary>The shared rule: Previous within a surah's first three seconds goes back, later it restarts.</summary>
    private static void PreviousSurah(NowPlaying nowPlaying)
    {
        nowPlaying.Play(Items(), start: 2);
        nowPlaying.Player.Position = 3_000;
        nowPlaying.PreviousSurah();
        Assert(nowPlaying.Current?.Item.Chapter.Id == 2, "Previous within three seconds opens the previous surah");
        nowPlaying.Player.Position = 3_001;
        nowPlaying.PreviousSurah();
        Assert(nowPlaying.Current?.Item.Chapter.Id == 2, "Previous after three seconds stays on the surah");
        nowPlaying.Play(Items(), start: 0);
        nowPlaying.PreviousSurah();
        Assert(nowPlaying.Current?.Item.Chapter.Id == 1, "Previous on the first surah stays on it");
    }

    /// <summary>Repeat Surah plays the surah again when it ends; Next still moves on.</summary>
    private static void RepeatSurah(NowPlaying nowPlaying)
    {
        nowPlaying.Play(Items(), start: 0);
        nowPlaying.RepeatsSurah = true;
        nowPlaying.Finish();
        Assert(nowPlaying.Current?.Item.Chapter.Id == 1, "Repeat Surah keeps the surah when it ends");
        nowPlaying.NextSurah();
        Assert(nowPlaying.Current?.Item.Chapter.Id == 2, "Next still moves on with Repeat Surah on");
        nowPlaying.RepeatsSurah = false;
        nowPlaying.Finish();
        Assert(nowPlaying.Current?.Item.Chapter.Id == 3, "The end of a surah moves on with Repeat Surah off");
    }

    /// <summary>The shared rule: a session needs a known duration and more than a second of listening.</summary>
    private static void SessionSaves(NowPlaying nowPlaying, ListeningHistory history)
    {
        history.ClearHistory();
        nowPlaying.Play(Items(), start: 0);
        (nowPlaying.Player.Position, nowPlaying.Player.Duration) = (1_000, 60_000);
        nowPlaying.Pause();
        Assert(!history.HasSessions, "A second of listening is not a session");
        (nowPlaying.Player.Position, nowPlaying.Player.Duration) = (20_000, 0);
        nowPlaying.Pause();
        Assert(!history.HasSessions, "An unknown duration is not a session");
        (nowPlaying.Player.Position, nowPlaying.Player.Duration) = (1_001, 60_000);
        nowPlaying.Pause();
        Assert(history.Sessions is [{ Position: 1_001, Recording.ChapterId: 1 }], "Pause saves more than a second of listening");

        nowPlaying.Play(Items(), start: 1, position: 40_000, autoplay: false);
        Assert(history.Sessions is [{ Position: 1_001 }], "Opening another queue saves the surah it leaves");
        history.ClearHistory();
        (nowPlaying.Player.Position, nowPlaying.Player.Duration) = (40_000, 60_000);
        nowPlaying.Pause();
        Assert(!history.HasSessions, "A session restored paused is not saved again until it plays");
    }

    /// <summary>The queue: Played, Current and Upcoming keep their entries through every edit.</summary>
    private static void Queue(NowPlaying nowPlaying)
    {
        Assert(!nowPlaying.Played.Any() && nowPlaying.Current == null && !nowPlaying.Upcoming.Any(),
            "Idle playback has empty Played, Current, and Upcoming");
        nowPlaying.PlayPlayed(Guid.NewGuid());
        Assert(nowPlaying.Current == null && !nowPlaying.Played.Any(),
            "PlayPlayed is a no-op when idle");

        var tracks = Items();
        nowPlaying.Play(tracks, start: 2, position: 40_000, autoplay: false);
        Assert(nowPlaying.Current?.Item.Chapter.Id == 3 && !nowPlaying.Player.WantsPlayback,
            "Restoring a session selects its surah without requesting audio");
        nowPlaying.Play(tracks, start: 0);
        Assert(nowPlaying.Player.WantsPlayback, "Explicit playback still requests audio after restore");
        Assert(!nowPlaying.Played.Any(), "Starting at index 0 leaves Played empty");
        Assert(nowPlaying.Current?.Item.Chapter.Id == 1, "Starting at index 0 sets Current to surah 1");
        Assert(nowPlaying.Upcoming.Select(e => e.Item.Chapter.Id).SequenceEqual([2, 3, 4, 5]),
            "Starting at index 0 puts remaining tracks in Upcoming");

        nowPlaying.Play(tracks, start: 3);
        Assert(nowPlaying.Played.Select(e => e.Item.Chapter.Id).SequenceEqual([1, 2, 3]),
            "Starting mid-queue puts earlier tracks in Played oldest-first");
        Assert(nowPlaying.Current?.Item.Chapter.Id == 4, "Current matches started track");
        Assert(nowPlaying.Upcoming.Select(e => e.Item.Chapter.Id).SequenceEqual([5]),
            "Upcoming holds tracks after Current");

        var playedEntries = nowPlaying.Played.ToArray();
        var currentEntry = nowPlaying.Current!;
        var upcomingEntry = nowPlaying.Upcoming.Single();

        // MoveQueued and RemoveQueued must ignore played IDs and current ID.
        nowPlaying.MoveQueued(playedEntries[0].Id, upcomingEntry.Id);
        nowPlaying.MoveQueued(upcomingEntry.Id, playedEntries[0].Id);
        nowPlaying.MoveQueued(playedEntries[0].Id, playedEntries[1].Id);
        nowPlaying.MoveQueued(currentEntry.Id, upcomingEntry.Id);
        nowPlaying.RemoveQueued(playedEntries[0].Id);
        nowPlaying.RemoveQueued(playedEntries[2].Id);
        nowPlaying.RemoveQueued(currentEntry.Id);
        Assert(nowPlaying.Played.Select(e => e.Id).SequenceEqual(playedEntries.Select(e => e.Id)),
            "MoveQueued and RemoveQueued leave Played unchanged");
        Assert(nowPlaying.Current?.Id == currentEntry.Id,
            "MoveQueued and RemoveQueued leave Current unchanged");
        Assert(nowPlaying.Upcoming.Select(e => e.Id).SequenceEqual([upcomingEntry.Id]),
            "MoveQueued and RemoveQueued with non-upcoming IDs leave Upcoming unchanged");

        // Enqueue (Play Next & Add to Queue) adds copies to Upcoming without removing from Played.
        nowPlaying.Enqueue(tracks[0], next: true);
        nowPlaying.Enqueue(tracks[1], next: false);
        Assert(nowPlaying.Played.Select(e => e.Id).SequenceEqual(playedEntries.Select(e => e.Id)),
            "Enqueue leaves Played intact");
        Assert(nowPlaying.Current?.Id == currentEntry.Id, "Enqueue leaves Current intact");
        var afterEnqueue = nowPlaying.Upcoming.ToArray();
        Assert(afterEnqueue.Select(e => e.Item.Chapter.Id).SequenceEqual([1, 5, 2]),
            "Play Next inserts immediately after Current and Add to Queue appends to end");
        Assert(afterEnqueue[0].Id != playedEntries[0].Id && afterEnqueue[2].Id != playedEntries[1].Id,
            "Enqueued copies get distinct queue entry IDs");

        // ClearUpcoming clears only Upcoming while preserving Played and Current.
        nowPlaying.ClearUpcoming();
        Assert(!nowPlaying.Upcoming.Any(), "ClearUpcoming empties Upcoming");
        Assert(nowPlaying.Played.Select(e => e.Id).SequenceEqual(playedEntries.Select(e => e.Id)),
            "ClearUpcoming keeps Played intact");
        Assert(nowPlaying.Current?.Id == currentEntry.Id, "ClearUpcoming keeps Current intact");

        // Re-populate Upcoming, then PlayPlayed to jump back to an earlier played slot.
        nowPlaying.Enqueue(tracks[4], next: false);
        var preservedUpcoming = nowPlaying.Upcoming.Single();
        nowPlaying.PlayPlayed(currentEntry.Id);
        nowPlaying.PlayPlayed(preservedUpcoming.Id);
        nowPlaying.PlayPlayed(Guid.NewGuid());
        Assert(nowPlaying.Current?.Id == currentEntry.Id,
            "PlayPlayed ignores current, upcoming, and unknown IDs");

        nowPlaying.PlayPlayed(playedEntries[1].Id);
        Assert(nowPlaying.Played.Select(e => e.Id).SequenceEqual([playedEntries[0].Id]),
            "PlayPlayed keeps only slots earlier than target in Played");
        Assert(nowPlaying.Current?.Id == playedEntries[1].Id,
            "PlayPlayed moves target entry into Current");
        Assert(nowPlaying.Upcoming.Select(e => e.Id).SequenceEqual([playedEntries[2].Id, currentEntry.Id, preservedUpcoming.Id]),
            "PlayPlayed returns intervening played entries and old Current to Upcoming");

        nowPlaying.PlayPlayed(playedEntries[0].Id);
        Assert(!nowPlaying.Played.Any(), "PlayPlayed to first slot leaves Played empty");
        Assert(nowPlaying.Current?.Id == playedEntries[0].Id, "PlayPlayed to first slot sets Current");
        Assert(nowPlaying.Upcoming.Select(e => e.Id).SequenceEqual([playedEntries[1].Id, playedEntries[2].Id, currentEntry.Id, preservedUpcoming.Id]),
            "PlayPlayed to first slot moves all later entries into Upcoming");

        // Starting a new queue from index 0 clears Played.
        nowPlaying.Play(tracks, start: 0);
        Assert(!nowPlaying.Played.Any() && nowPlaying.Current?.Item.Chapter.Id == 1,
            "Starting a new queue from surah 1 clears Played");
    }
}
