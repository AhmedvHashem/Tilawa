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
    private static CancellationToken _shutdownToken = _shutdown.Token;
    private static Task<QuranLibrary>? _libraryTask;
    private static QuranLibrary? _library;
    private static int _shutdownStarted;

    public static QuranLibrary? Library => _library;
    public static Catalog Catalog { get; private set; } = null!;
    public static ListeningHistory History { get; private set; } = null!;
    public static UserLibrary UserLibrary { get; private set; } = null!;
    public static PlaybackController Player { get; private set; } = null!;
    public static NowPlaying NowPlaying { get; private set; } = null!;
    public static AppUpdater Updates { get; private set; } = null!;
    public static Router Router { get; } = new();
    public static Preferences Preferences { get; } = new();
    public static CancellationToken ShutdownToken => _shutdownToken;

    public static void Start(DispatcherQueue dispatcher)
    {
        _shutdown = new CancellationTokenSource();
        _shutdownToken = _shutdown.Token;
        _shutdownStarted = 0;
        _library = null;
        var coordinator = new LibraryWriteCoordinator();
        History = new ListeningHistory(dispatcher, coordinator);
        UserLibrary = new UserLibrary(dispatcher, coordinator);
        Catalog = new Catalog(GetLibraryAsync, dispatcher);
        Player = new PlaybackController(dispatcher);
        NowPlaying = new NowPlaying(GetLibraryAsync, Player, History);
        Updates = new AppUpdater(dispatcher);

        // Load kn_tilawa_core.dll, Kotlin/Native runtime, and durable stores off the UI thread so the
        // window paints immediately instead of blocking OnLaunched for ~450 ms.
        _libraryTask = Task.Run(() =>
        {
            var library = new QuranLibrary();
            _library = library;
            History.Attach(library);
            UserLibrary.Attach(library);
            return library;
        });
    }

    public static Task<QuranLibrary> GetLibraryAsync(CancellationToken cancellation = default)
    {
        if (_library is { } ready) return Task.FromResult(ready);
        var task = _libraryTask ?? throw new InvalidOperationException("Services.Start has not run.");
        return cancellation.CanBeCanceled ? task.WaitAsync(cancellation) : task;
    }

    /// <summary>Flushes active playback state before an OS-initiated restart.</summary>
    public static void SaveBeforeExit()
    {
        try { NowPlaying.SaveSession(); } catch (Exception) { }
        try { History.Flush(); } catch (Exception) { }
        try { UserLibrary.Flush(); } catch (Exception) { }
        try { Preferences.Flush(); } catch (Exception) { }
        try { Diagnostics.Flush(); } catch (Exception) { }
        Shell.TrayIcon.Remove();
    }

    /// <summary>
    /// Saves the active listening session, cancels in-flight native calls, disposes all
    /// native handles, and drains the shared coroutine scope before the window closes.
    /// </summary>
    public static async Task ShutdownAsync()
    {
        if (Interlocked.Exchange(ref _shutdownStarted, 1) != 0) return;
        try { NowPlaying.SaveSession(); } catch (Exception) { }
        History.Flush();
        UserLibrary.Flush();
        Preferences.Flush();
        try { _shutdown.Cancel(); } catch (Exception) { }
        NowPlaying.Dispose();
        Player.Dispose();
        Catalog.Dispose();
        var library = _library;
        if (library == null && _libraryTask is { IsCompletedSuccessfully: true } done) library = done.Result;
        if (library != null)
        {
            try
            {
                await library.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3));
            }
            catch (Exception)
            {
                library.Dispose();
            }
        }
        Diagnostics.Flush();
        _shutdown.Dispose();
    }

    /// <summary>Synchronous fallback when the window closes without going through AppWindow.Closing.</summary>
    public static void ShutdownSync()
    {
        if (Interlocked.Exchange(ref _shutdownStarted, 1) != 0) return;
        try { NowPlaying.SaveSession(); } catch (Exception) { }
        History.Flush();
        UserLibrary.Flush();
        Preferences.Flush();
        try { _shutdown.Cancel(); } catch (Exception) { }
        NowPlaying.Dispose();
        Player.Dispose();
        Catalog.Dispose();
        var library = _library;
        if (library == null && _libraryTask is { IsCompletedSuccessfully: true } done) library = done.Result;
        library?.Dispose();
        Diagnostics.Flush();
        _shutdown.Dispose();
    }
}
