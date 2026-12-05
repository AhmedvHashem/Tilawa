using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Tilawa.Core.Api;
using TilawaWindows.Playback;

namespace TilawaWindows.Core;

/// <summary>The app-lifetime models every view reads. Created once at launch.</summary>
public static class Services
{
    private static CancellationTokenSource _shutdown = new();
    private static int _shutdownStarted;

    public static QuranLibrary Library { get; private set; } = null!;
    public static Catalog Catalog { get; private set; } = null!;
    public static ListeningHistory History { get; private set; } = null!;
    public static UserLibrary UserLibrary { get; private set; } = null!;
    public static PlaybackController Player { get; private set; } = null!;
    public static NowPlaying NowPlaying { get; private set; } = null!;
    public static Router Router { get; } = new();
    public static Preferences Preferences { get; } = new();
    public static CancellationToken ShutdownToken => _shutdown.Token;

    public static void Start(DispatcherQueue dispatcher)
    {
        _shutdown = new CancellationTokenSource();
        _shutdownStarted = 0;
        Library = new QuranLibrary();
        Catalog = new Catalog(Library);
        History = new ListeningHistory(Library);
        UserLibrary = new UserLibrary(Library);
        Player = new PlaybackController(dispatcher);
        NowPlaying = new NowPlaying(Library, Player, History);
    }

    /// <summary>
    /// Saves the active listening session, cancels in-flight native calls, disposes all
    /// native handles, and drains the shared coroutine scope before the window closes.
    /// </summary>
    public static async Task ShutdownAsync()
    {
        if (Interlocked.Exchange(ref _shutdownStarted, 1) != 0) return;
        try { NowPlaying.SaveSession(); } catch (Exception) { }
        try { _shutdown.Cancel(); } catch (Exception) { }
        NowPlaying.Dispose();
        Player.Dispose();
        Catalog.Dispose();
        try
        {
            await Library.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3));
        }
        catch (Exception)
        {
            Library.Dispose();
        }
        finally
        {
            _shutdown.Dispose();
        }
    }

    /// <summary>Synchronous fallback when the window closes without going through AppWindow.Closing.</summary>
    public static void ShutdownSync()
    {
        if (Interlocked.Exchange(ref _shutdownStarted, 1) != 0) return;
        try { NowPlaying.SaveSession(); } catch (Exception) { }
        try { _shutdown.Cancel(); } catch (Exception) { }
        NowPlaying.Dispose();
        Player.Dispose();
        Catalog.Dispose();
        Library.Dispose();
        _shutdown.Dispose();
    }
}
