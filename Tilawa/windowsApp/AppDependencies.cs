using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Tilawa.Core.Api;
using System.Linq;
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
        // Load kn_tilawa_core.dll, Kotlin/Native runtime, and durable stores off the UI thread so the
        // window paints immediately instead of blocking OnLaunched for ~450 ms.
        // Before anything that writes: a write waits on this task, and the downloads read theirs at once.
        _libraryTask = Task.Run(() =>
        {
            var library = new QuranLibrary();
            _library = library;
            History.Attach(library);
            UserLibrary.Attach(library);
            return library;
        });
        // Beside the core's documents, found as the core finds them: local app data is never emptied by the system.
        var local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
        if (string.IsNullOrWhiteSpace(local)) local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        Downloads = new Downloads(new DownloadsHost
        {
            Root = Path.Combine(local, "Tilawa"),
            Write = write => writes.Enqueue(write, "Downloads"),
            LimitBytes = () => preferences.DownloadLimitBytes,
            AllowsMetered = () => preferences.DownloadsOnMetered,
            Network = () => NetworkState.Current,
            Announce = text => Announced?.Invoke(text),
        });
        NowPlaying.Downloads = Downloads;
        Imports = new Imports(new ImportsHost
        {
            Root = Path.Combine(local, "Tilawa"),
            Write = write => writes.Enqueue(write, "Imports"),
            Probe = PlayableLength,
            AddToCollection = (import, id) =>
            {
                if (UserLibrary.Collections.All(c => c.Id != id)) return false;
                UserLibrary.Add(QueueItem.Imported(import).Recording, id);
                return true;
            },
            BytesReplaced = ForgetSession,
            Renamed = NowPlaying.Refresh,
            Deleting = NowPlaying.Forget,
            // The core dropped it everywhere; the lists held here drop it too.
            Deleted = import =>
            {
                var recording = QueueItem.Imported(import).Recording;
                foreach (var collection in UserLibrary.Collections.Where(c => UserLibrary.Contains(recording, c.Id)).ToList())
                    UserLibrary.Remove(recording, collection.Id);
                ForgetSession(import);
            },
            Announce = text => Announced?.Invoke(text),
        });
        Catalog.Imports = NowPlaying.Imports = Imports;
        void ForgetSession(ImportEntry import)
        {
            var recording = QueueItem.Imported(import).Recording;
            if (History.Sessions.FirstOrDefault(s => s.Recording.SameTrack(recording)) is { } session) History.Remove(session);
        }
        preferences.DownloadsChanged += () =>
        {
            Downloads.RetryBlocked();
            Downloads.NetworkChanged();
        };
        NetworkState.Watch(Downloads.NetworkChanged);
        // Transfers left from the last launch get their recordings back once both have loaded.
        void AttachDownloads()
        {
            if (Catalog.IsLoaded && Downloads.IsLoaded) Downloads.Attach(key => Catalog.Item(key)?.Request);
        }
        void DownloadsLoaded()
        {
            if (!Downloads.IsLoaded) return;
            Downloads.Changed -= DownloadsLoaded;
            AttachDownloads();
        }
        Catalog.Changed += AttachDownloads;
        Downloads.Changed += DownloadsLoaded;

        // Catalog, history and imports arrive independently on the UI dispatcher.
        Catalog.Changed += RestorePlayback;
        History.Changed += RestorePlayback;
        Imports.Changed += RestorePlayback;
        void RestorePlayback()
        {
            if (!Catalog.IsLoaded || !Imports.IsLoaded || History.Sessions.Count == 0) return;
            Catalog.Changed -= RestorePlayback;
            History.Changed -= RestorePlayback;
            Imports.Changed -= RestorePlayback;
            if (!NowPlaying.CanPlay && History.Sessions.FirstOrDefault(s =>
                Catalog.Item(s.Recording) is { } item && s.ResumePositionMs(item.Edition.Revision) > 0) is { } session) NowPlaying.Restore(Catalog, session);
        }
    }

    public Preferences Preferences { get; }
    public Catalog Catalog { get; }
    public ListeningHistory History { get; }
    public UserLibrary UserLibrary { get; }
    public PlaybackController Player { get; }
    public NowPlaying NowPlaying { get; }
    public AppUpdater Updates { get; }
    public AppRouter Router { get; }
    public Downloads Downloads { get; }
    public Imports Imports { get; }

    /// <summary>The file's length once Windows has opened it as audio it can seek in; null when it can't play it.</summary>
    private static async Task<long?> PlayableLength(string file)
    {
        try
        {
            using var player = new Windows.Media.Playback.MediaPlayer { AutoPlay = false, IsMuted = true };
            // Not a second entry in the system's media controls.
            player.CommandManager.IsEnabled = false;
            var opened = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            player.MediaOpened += (_, _) => opened.TrySetResult(true);
            player.MediaFailed += (_, _) => opened.TrySetResult(false);
            player.Source = Windows.Media.Core.MediaSource.CreateFromUri(new Uri(file));
            if (await Task.WhenAny(opened.Task, Task.Delay(10_000)) != opened.Task || !await opened.Task) return null;
            var session = player.PlaybackSession;
            var length = (long)session.NaturalDuration.TotalMilliseconds;
            return session.CanSeek && length > 0 ? length : null;
        }
        catch (Exception) { return null; }
    }
    /// <summary>A line for the screen reader, raised by the window.</summary>
    public event Action<string>? Announced;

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
        Imports.Quit();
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
