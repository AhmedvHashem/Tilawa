using System.Diagnostics;
using Tilawa.Core.Api;

if (args is ["--library-probe", var marker, var phase])
{
    await using var library = new QuranLibrary();
    var sessions = library.Sessions();
    try
    {
        using var recording = sessions.Single().Recording;
        // Refuse to write unless the native bridge read this run's private fixture.
        if (recording.Revision != marker) throw new Exception("Unexpected library directory.");
        if (phase == "write")
        {
            library.RecordSession(recording, 60_000, 60_000, null, 1);
            library.RecordSession(recording, 59_000, 60_000, null, 2);
            library.RecordSession(recording, 30_000, 60_000, null, 3);
            using var collection = library.CreateCollection(marker, 4) ?? throw new Exception("Collection write failed.");
            if (!library.AddToCollection(collection.Id, recording, 5)) throw new Exception("Item write failed.");
            library.SaveQueue([recording], 0);
        }
        else
        {
            var session = sessions.Single();
            if (session.ResumePositionMs(marker) != 30_000 || session.ResumePositionMs("changed") != 0 ||
                session.HeardFraction != 1) throw new Exception("Replay did not survive restart.");
            var collections = library.Collections();
            try
            {
                var items = collections.Single(c => c.Name == marker).Items;
                try
                {
                    using var saved = items.Single().Recording;
                    if (saved.Revision != marker) throw new Exception("Wrong saved recording.");
                }
                finally { foreach (var item in items) item.Dispose(); }
            }
            finally { foreach (var collection in collections) collection.Dispose(); }
            using var queue = library.RestoredQueue(recording) ?? throw new Exception("Queue did not survive restart.");
            var queued = queue.Recordings;
            try
            {
                if (queue.Index != 0 || queued.Single().Revision != marker) throw new Exception("Wrong restored queue.");
            }
            finally { foreach (var item in queued) item.Dispose(); }
        }
    }
    finally { foreach (var session in sessions) session.Dispose(); }
    return;
}

RunLibraryProbe();

// Empty recordings stay visible to explicit filters, but are never an automatic play target.
using (var hafs = new Riwayah(1, "Hafs", "حفص"))
using (var empty = new RecitationEdition(51, 51, hafs, "Mujawwad", "https://example.invalid/",
           new HashSet<int>(), false, false, "mp3quran.net", "1", "مجود"))
using (var result = new EditionsResult([empty], null, [], [], [], []))
{
    if (result.MatchingEditionIndices(null, null, false).Any() ||
        !result.MatchingEditionIndices(null, "Mujawwad", false).SequenceEqual([0]))
        throw new Exception("An empty recording became a default or disappeared from filters.");
}

static void RunLibraryProbe()
{
    var root = Directory.CreateTempSubdirectory("tilawa-smoke-");
    try
    {
        var marker = Guid.NewGuid().ToString();
        var folder = root.CreateSubdirectory(OperatingSystem.IsWindows() ? "Tilawa" : "tilawa");
        File.WriteAllText(Path.Combine(folder.FullName, "sessions.json"), $$$"""
            [{"recording":{"editionId":123,"chapterId":1,"reciterId":123,"reciterName":"Test","style":"Murattal","riwayah":"Hafs","revision":"{{{marker}}}"},"positionMs":0,"durationMs":60000,"heardFraction":0,"lastPlayedAtMs":0}]
            """);
        foreach (var phase in new[] { "write", "read" })
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
            start.Environment[OperatingSystem.IsWindows() ? "LOCALAPPDATA" : "XDG_STATE_HOME"] = root.FullName;
            start.ArgumentList.Add("--library-probe");
            start.ArgumentList.Add(marker);
            start.ArgumentList.Add(phase);
            using var child = Process.Start(start)!;
            child.WaitForExit();
            if (child.ExitCode != 0) throw new Exception($"Library {phase} failed.");
        }
        Console.WriteLine("Cross-process replay, revision and collection checks passed.");
    }
    finally { root.Delete(recursive: true); }
}

// Run on each real RID; compilation alone cannot prove native loading or disposal.
await using (var library = new QuranLibrary())
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    using var result = await library.RecitersAsync(timeout.Token);
    using var failure = result.Failure;
    if (failure != null) throw new Exception(failure.Message);
    var reciters = result.Reciters;
    try
    {
        if (reciters.Count == 0 || reciters.Any(r => string.IsNullOrWhiteSpace(r.Name)))
            throw new Exception("The live catalog did not return reciter models.");
        Console.WriteLine($"Loaded {reciters.Count} reciters through generated bindings.");
    }
    finally
    {
        foreach (var reciter in reciters) reciter.Dispose();
    }

    // Exercise the batch bridge with the same catalog and identities as the Swift smoke test.
    using var snapshot = await library.AllEditionsAsync(timeout.Token);
    using var catalogFailure = snapshot.Failure;
    if (catalogFailure != null) throw new Exception(catalogFailure.Message);
    var editions = snapshot.Editions;
    try
    {
        int SelectedId(string? style) => snapshot.MatchingEditionIndices(null, style, false)
            .Select(index => editions[index])
            .Single(e => e.Provider == "mp3quran.net" && e.ReciterId == 51).Id;
        if (SelectedId(null) != 53 || SelectedId("Mujawwad") != 51)
            throw new Exception("Default and filtered recordings disagree with the catalog contract.");
        Console.WriteLine("Recording selection passed (default 53, Mujawwad 51).");
    }
    finally
    {
        foreach (var edition in editions) edition.Dispose();
    }

    // Āyah lookups read the timing the core cached here, as in the Swift smoke test.
    var timing = await library.SurahTimingAsync(1, 123, timeout.Token);
    try
    {
        if (timing.Count != 7) throw new Exception($"Expected 7 timing segments, got {timing.Count}.");
        var (first, second, last) = (timing[0], timing[1], timing[6]);
        if (library.AyahAt(123, 1, first.StartMs) != first.VerseNumber ||
            library.RecitedAyahAt(123, 1, last.EndMs) != last.VerseNumber ||
            library.NextAyahStartMs(123, 1, first.StartMs) != second.StartMs ||
            library.PreviousAyahStartMs(123, 1, second.StartMs) != first.StartMs ||
            library.NextAyahStartMs(123, 1, last.StartMs) != null ||
            library.AyahAt(999_999, 1, first.StartMs) != null)
            throw new Exception("Cached āyah navigation disagrees with the timing.");
    }
    finally
    {
        foreach (var segment in timing) segment.Dispose();
    }
    using var rules = new ListeningRules();
    if (!rules.PreviousSurahGoesBack(3_000, 1) || rules.PreviousSurahGoesBack(3_001, 1) || rules.PreviousSurahGoesBack(0, 0) ||
        !rules.RecordsSession(1_001, 60_000) || rules.RecordsSession(1_000, 60_000) || rules.RecordsSession(5_000, 0) ||
        !rules.PeriodicSaveDue(10_001) || rules.PeriodicSaveDue(10_000))
        throw new Exception("Playback rules disagree with the shared policy.");
    Console.WriteLine("Playback rules and cached āyah navigation passed.");
}

await using (var library = new QuranLibrary())
{
    using var cancelled = new CancellationTokenSource();
    var pending = library.RecitersAsync(cancelled.Token);
    cancelled.Cancel();
    try
    {
        using var unexpected = await pending.WaitAsync(TimeSpan.FromSeconds(10));
        foreach (var reciter in unexpected.Reciters) reciter.Dispose();
        throw new Exception("Cancellation did not reach the shared operation.");
    }
    catch (OperationCanceledException) when (cancelled.IsCancellationRequested)
    {
        Console.WriteLine("Cancellation propagated; disposing the native coroutine scope.");
    }
}
await using (var library = new QuranLibrary())
{
    using var streamResult = await library.SurahStreamAsync(1, 123);
    using var streamFailure = streamResult.Failure;
    if (streamFailure != null) throw new Exception(streamFailure.Message);
    using var track = streamResult.Track ?? throw new Exception("SurahStreamAsync returned no track.");
    if (string.IsNullOrWhiteSpace(track.TrackUrl)) throw new Exception("SurahStreamAsync returned empty URL.");
    var timing = await library.SurahTimingAsync(1, 123);
    try
    {
        if (timing.Count != 7) throw new Exception($"Expected 7 timing segments, got {timing.Count}.");
    }
    finally
    {
        foreach (var segment in timing) segment.Dispose();
    }

    using var result = await library.SurahAsync(115, 123);
    using var failure = result.Failure;
    if (failure == null || failure.Retryable || failure.Code != QuranErrorCode.SurahUnavailable)
        throw new Exception("Structured domain failure did not survive the native bridge.");
}
Console.WriteLine("Native loading, models, cancellation, disposal and structured failures passed.");

// The reader's text: all of Al-Baqarah crosses the bridge with its markers and plain spelling intact.
await using (var library = new QuranLibrary())
{
    using var baqarahResult = await library.SurahStreamAsync(2, 123);
    using var baqarah = baqarahResult.Track ?? throw new Exception("SurahStreamAsync returned no track for Al-Baqarah.");
    using var reader = library.ReaderText(baqarah) ?? throw new Exception("ReaderText returned nothing for a Hafs recording.");
    var verses = reader.Verses;
    try
    {
        if (verses.Count != 286 || string.IsNullOrEmpty(reader.Basmalah))
            throw new Exception($"Expected 286 ayat and a basmalah, got {verses.Count}.");
        foreach (var verse in verses)
            if (verse.Plain.Length == 0 || verse.Text[^1] != (char)(0xFC00 + verse.Number - 1))
                throw new Exception($"Ayah {verse.Number} did not survive the native bridge.");
    }
    finally
    {
        foreach (var verse in verses) verse.Dispose();
    }
}
Console.WriteLine("Reader text round-tripped 286 ayat of Al-Baqarah.");
