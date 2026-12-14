using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Tilawa.Core.Api;
using TilawaWindows.Components;
using TilawaWindows.Library;
using TilawaWindows.Platform;
using TilawaWindows.Playback;
using TilawaWindows.Shell;

namespace TilawaWindows;

/// <summary>
/// The app-lifetime models, created once at launch. The window hands each page only the ones it
/// uses, and this owner saves and releases them at exit.
/// </summary>
public sealed class AppDependencies
{
    private readonly CancellationTokenSource _shutdown = new();
    private readonly CancellationToken _shutdownToken;
    private readonly Task<QuranLibrary> _libraryTask;
    private QuranLibrary? _library;
    private int _shutdownStarted;

    public AppDependencies(DispatcherQueue dispatcher, Preferences preferences)
    {
        _shutdownToken = _shutdown.Token;
        Preferences = preferences;
        var writes = new LibraryWriteQueue(GetLibraryAsync, _shutdownToken);
        History = new ListeningHistory(dispatcher, writes);
        UserLibrary = new UserLibrary(dispatcher, writes);
        Catalog = new Catalog(GetLibraryAsync, dispatcher, _shutdownToken);
        Router = new AppRouter(Catalog);
        Player = new PlaybackController(dispatcher);
        NowPlaying = new NowPlaying(GetLibraryAsync, Player, History);
        Updates = new AppUpdater(dispatcher, SaveBeforeExit, _shutdownToken);

        // Catalog and history arrive independently on the UI dispatcher.
        Catalog.Changed += RestorePlayback;
        History.Changed += RestorePlayback;
        void RestorePlayback()
        {
            if (!Catalog.IsLoaded || History.Sessions.Count == 0) return;
            Catalog.Changed -= RestorePlayback;
            History.Changed -= RestorePlayback;
            // The session Continue offers, so the player and the card agree.
            if (!NowPlaying.CanPlay && ContinueCard.Unfinished(History.Sessions, Catalog) is { } session) NowPlaying.Restore(Catalog, session);
        }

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

    public Preferences Preferences { get; }
    public Catalog Catalog { get; }
    public ListeningHistory History { get; }
    public UserLibrary UserLibrary { get; }
    public PlaybackController Player { get; }
    public NowPlaying NowPlaying { get; }
    public AppUpdater Updates { get; }
    public AppRouter Router { get; }

    private Task<QuranLibrary> GetLibraryAsync(CancellationToken cancellation)
    {
        if (_library is { } ready) return Task.FromResult(ready);
        return cancellation.CanBeCanceled ? _libraryTask.WaitAsync(cancellation) : _libraryTask;
    }

    /// <summary>Flushes active playback state before an OS-initiated restart.</summary>
    public void SaveBeforeExit()
    {
        try { NowPlaying.SaveSession(); } catch (Exception) { }
        try { History.Flush(); } catch (Exception) { }
        try { UserLibrary.Flush(); } catch (Exception) { }
        try { Preferences.Flush(); } catch (Exception) { }
        try { Diagnostics.Flush(); } catch (Exception) { }
        TrayIcon.Remove();
    }

    /// <summary>
    /// Saves the active listening session, cancels in-flight native calls, disposes all
    /// native handles, and drains the shared coroutine scope before the window closes.
    /// </summary>
    public async Task ShutdownAsync()
    {
        if (!BeginShutdown()) return;
        if (ReadyLibrary() is { } library)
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
        EndShutdown();
    }

    /// <summary>Synchronous fallback when the window closes without going through AppWindow.Closing.</summary>
    public void ShutdownSync()
    {
        if (!BeginShutdown()) return;
        ReadyLibrary()?.Dispose();
        EndShutdown();
    }

    /// <summary>Saves, flushes, cancels and disposes everything but the library, once.</summary>
    private bool BeginShutdown()
    {
        if (Interlocked.Exchange(ref _shutdownStarted, 1) != 0) return false;
        try { NowPlaying.SaveSession(); } catch (Exception) { }
        History.Flush();
        UserLibrary.Flush();
        Preferences.Flush();
        try { _shutdown.Cancel(); } catch (Exception) { }
        SurahLengths.Cancel();
        NowPlaying.Dispose();
        Player.Dispose();
        Catalog.Dispose();
        return true;
    }

    private QuranLibrary? ReadyLibrary() =>
        _library ?? (_libraryTask is { IsCompletedSuccessfully: true } done ? done.Result : null);

    private void EndShutdown()
    {
        Diagnostics.Flush();
        _shutdown.Dispose();
    }
}
