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
        }
    }
    finally { foreach (var session in sessions) session.Dispose(); }
    return;
}

RunLibraryProbe();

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
