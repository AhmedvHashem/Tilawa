using CoreQuranLibrary = Tilawa.Core.Api.QuranLibrary;
using CoreRecitationEdition = Tilawa.Core.Domain.Model.RecitationEdition;
using CoreRiwayah = Tilawa.Core.Domain.Model.Riwayah;
using TilawaWindows;
using TilawaWindows.Library;
using TilawaWindows.Platform;
using TilawaWindows.Playback;

namespace TilawaWindowsTests;

public static partial class Program
{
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

    private static void TestPlaybackPolicy()
    {
        using var riwayah = new CoreRiwayah(1, "Ḥafṣ ʿan ʿĀṣim", "حفص عن عاصم");
        using var nativeEdition = new CoreRecitationEdition(
            id: 103, reciterId: 30, riwayah: riwayah, style: "Murattal",
            serverBaseUrl: "https://server8.mp3quran.net/afs/", availableSurahs: new HashSet<int> { 1, 2, 3 },
            hasTiming: false, isFeatured: false, provider: "mp3quran.net", revision: "rev-c", arabicStyle: "مرتل");
        var edition = new EditionItem(nativeEdition);
        var reciter = new ReciterItem { Id = 30, Name = "Reciter C", ArabicName = "قارئ ج", Provider = "mp3quran.net", ArtworkName = "ج" };
        var items = Enumerable.Range(1, 3).Select(i => new QueueItem(reciter, edition,
            new ChapterItem { Id = i, Name = $"Surah {i}", TranslatedName = $"Chapter {i}", ArabicName = $"سورة {i}", VersesCount = 7 })).ToArray();

        var clock = new PlaybackClock();
        var history = new ListeningHistory(null!, new LibraryWriteQueue(_ => Task.FromCanceled<CoreQuranLibrary>(new CancellationToken(true)), CancellationToken.None));
        using var queue = new NowPlaying(clock, history);

        queue.Play(items, start: 0);
        queue.PreviousSurah();
        Assert(queue.Current?.Chapter.Id == 1, "Previous Surah stays on the first queued surah");

        queue.Play(items, start: 1);
        clock.Reset(2.5);
        queue.PreviousSurah();
        Assert(queue.Current?.Chapter.Id == 1, "Previous Surah goes back early in a surah");

        queue.Play(items, start: 1);
        clock.Reset(3.5);
        queue.PreviousSurah();
        Assert(queue.Current?.Chapter.Id == 2, "Previous Surah restarts the surah after the core's threshold");

        clock.Duration = 0;
        clock.Reset(30);
        queue.SaveSession();
        Assert(history.Sessions.Count == 0, "A recording without a duration isn't saved");

        clock.Duration = 60;
        clock.Reset(0.9);
        queue.SaveSession();
        Assert(history.Sessions.Count == 0, "A position the core treats as unstarted isn't saved");

        clock.Reset(1.5);
        queue.SaveSession();
        Assert(history.Sessions is [{ PositionMs: 1500, DurationMs: 60000 } session] && session.Recording.ChapterId == 2,
            "A started surah is saved at its position and duration");

        queue.Play(items, start: 0);
        queue.RepeatsSurah = true;
        queue.OnPlayerFinished();
        Assert(queue.Current?.Chapter.Id == 1, "Repeat Surah keeps the surah when it ends");
        queue.NextSurah();
        Assert(queue.Current?.Chapter.Id == 2, "Next still moves on with Repeat Surah on");
        queue.RepeatsSurah = false;
        queue.OnPlayerFinished();
        Assert(queue.Current?.Chapter.Id == 3, "The end of a surah moves on with Repeat Surah off");
    }
}
