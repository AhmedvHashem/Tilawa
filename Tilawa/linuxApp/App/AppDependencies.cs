using Tilawa.Core.Api;

namespace Tilawa.Linux;

/// <summary>
/// The app's long-lived services over one shared core. Program creates them on first activation and disposes them
/// after the window: the session saves, pending history writes drain, then the core closes.
/// </summary>
internal sealed class AppDependencies : IAsyncDisposable
{
    private readonly QuranLibrary core = new();
    public Catalog Catalog { get; }
    public ListeningHistory History { get; }
    public UserLibrary UserLibrary { get; }
    public NowPlaying NowPlaying { get; }

    /// <param name="loadAudio">False in tests: the queue works without streams or GStreamer.</param>
    public AppDependencies(bool loadAudio = true)
    {
        // The core's local store is shared by collection edits and queued history writes.
        var storeLock = new Lock();
        Catalog = new(core);
        UserLibrary = new(core, storeLock);
        History = new(core, storeLock);
        NowPlaying = new(core, History, loadAudio);
    }

    public async ValueTask DisposeAsync()
    {
        NowPlaying.Dispose();
        await History.PendingWrites();
        Catalog.Dispose();
        await core.DisposeAsync();
    }
}
