using Tilawa.Core.Api;

namespace Tilawa.Linux;

/// <summary>
/// The app's long-lived services over one shared core. Program creates them on first activation and disposes them
/// after the window: the session saves, pending history and download writes drain, then the core closes.
/// </summary>
internal sealed class AppDependencies : IAsyncDisposable
{
    private readonly QuranLibrary core = new();
    private readonly Lock writeGate = new();
    private Task writes = Task.CompletedTask;
    private long downloadLimit;
    private bool downloadsOnMetered;
    private bool attached;

    public Catalog Catalog { get; }
    public ListeningHistory History { get; }
    public UserLibrary UserLibrary { get; }
    public NowPlaying NowPlaying { get; }
    public Downloads Downloads { get; }
    public Imports Imports { get; }

    /// <summary>One spoken line about downloads, for the window to announce.</summary>
    public event Action<string>? Announced;

    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "getenv")]
    private static extern IntPtr GetEnv(string name);

    /// <summary>Where downloads are kept: the XDG data directory, never a cache.</summary>
    public static string DataRoot
    {
        get
        {
            // Read as the core reads its own directory: .NET keeps the environment it started with, and the
            // tests point this at a temporary folder after that.
            var data = System.Runtime.InteropServices.Marshal.PtrToStringUTF8(GetEnv("XDG_DATA_HOME"));
            if (string.IsNullOrWhiteSpace(data) || !Path.IsPathFullyQualified(data))
                data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
            return Path.Combine(data, "tilawa");
        }
    }

    /// <param name="loadAudio">False in tests: the queue works without streams or GStreamer.</param>
    public AppDependencies(bool loadAudio = true)
    {
        // The core's local store is shared by collection edits, queued history writes and downloads.
        var storeLock = new Lock();
        var preferences = PreferencesStore.Read();
        downloadLimit = preferences.DownloadLimitBytes;
        downloadsOnMetered = preferences.DownloadsOnMetered;
        Catalog = new(core);
        UserLibrary = new(core, storeLock);
        History = new(core, storeLock);
        NowPlaying = new(core, History, loadAudio);
        // Tests run without Gio, and always count as connected.
        var network = loadAudio ? Gio.NetworkMonitorHelper.GetDefault() : null;
        void Write(Action<QuranLibrary> write)
        {
            lock (writeGate)
                writes = writes.ContinueWith(_ =>
                {
                    try { lock (storeLock) write(core); }
                    // The kind alone: a file error's message holds a path.
                    catch (Exception error) { Console.Error.WriteLine($"Library write failed: {error.GetType().Name}"); }
                }, TaskScheduler.Default);
        }
        Downloads = new(new DownloadsHost
        {
            Root = DataRoot,
            Write = Write,
            LimitBytes = () => downloadLimit,
            AllowsMetered = () => downloadsOnMetered,
            Network = () => network == null ? (false, false) : (!network.NetworkAvailable, network.NetworkMetered),
            Announce = text => Announced?.Invoke(text),
        });
        NowPlaying.Downloads = Downloads;
        Imports = new(new ImportsHost
        {
            Root = DataRoot,
            Write = Write,
            Probe = loadAudio ? PlayableLength : _ => Task.FromResult<long?>(null),
            AddToCollection = (import, id) =>
            {
                if (UserLibrary.Collections.All(c => c.Id != id)) return false;
                UserLibrary.AddToCollection(id, QueueItem.Imported(import).Recording);
                return true;
            },
            BytesReplaced = import => History.RemoveSession(QueueItem.Imported(import).Recording),
            Renamed = NowPlaying.Refresh,
            Deleting = NowPlaying.Forget,
            Deleted = import =>
            {
                History.RemoveSession(QueueItem.Imported(import).Recording);
                UserLibrary.Reload();
            },
            Announce = text => Announced?.Invoke(text),
        });
        Catalog.Imports = NowPlaying.Imports = Imports;
        if (network != null) network.OnNetworkChanged += (_, _) => Downloads.NetworkChanged();
        // Unfinished transfers resume once the catalog names their recordings again.
        void Attach()
        {
            if (!Catalog.Loaded || !Downloads.IsLoaded) return;
            if (!attached) Downloads.Changed -= Attach;
            attached = true;
            Downloads.Attach(key => Catalog.Item(key)?.Request);
        }
        Downloads.Changed += Attach;
        Catalog.Changed += Attach;
    }

    /// <summary>The file's length once GStreamer has opened it as audio it can seek in; null when it can't play it.</summary>
    private static Task<long?> PlayableLength(string file) => Task.Run<long?>(() =>
    {
        try
        {
            var info = GstPbutils.Discoverer.New(10_000_000_000).DiscoverUri(new Uri(file).AbsoluteUri);
            if (info.GetResult() != GstPbutils.DiscovererResult.Ok || !info.GetSeekable()) return null;
            var length = (long)(info.GetDuration() / 1_000_000);
            return length > 0 ? length : null;
        }
        catch (Exception) { return null; }
    });

    /// <summary>The storage limit or the metered choice changed in Preferences.</summary>
    public void SetDownloadPreferences(long limitBytes, bool onMetered)
    {
        downloadLimit = limitBytes;
        downloadsOnMetered = onMetered;
        Downloads.RetryBlocked();
        Downloads.NetworkChanged();
    }

    public async ValueTask DisposeAsync()
    {
        Imports.Quit();
        NowPlaying.Dispose();
        await History.PendingWrites();
        Task pending;
        lock (writeGate) pending = writes;
        await pending;
        Catalog.Dispose();
        await core.DisposeAsync();
    }
}
