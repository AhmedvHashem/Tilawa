namespace Tilawa.Linux;

/// <summary>
/// Surah lengths for the rows that show them, as the player measures them or as read from the start of the MP3.
/// Two reads run at once, and a failed one waits 30 seconds before it is tried again.
/// </summary>
internal sealed class SurahLengths : IDisposable
{
    private readonly record struct Key(CatalogKey Edition, int Chapter, string Revision);

    private readonly NowPlaying nowPlaying;
    private readonly Downloads downloads;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Dictionary<Key, long> known = [];
    private readonly Dictionary<string, Key> pendingByUri = [];
    private readonly HashSet<Key> pending = [];
    private readonly Dictionary<Key, long> failedUntil = [];

    /// <summary>A length became known, or a read ended and another can start.</summary>
    public event Action? Changed;

    public SurahLengths(NowPlaying nowPlaying, Downloads downloads)
    {
        this.nowPlaying = nowPlaying;
        this.downloads = downloads;
        nowPlaying.ClockChanged += Measure;
    }

    public bool Busy => pendingByUri.Count >= 2;

    /// <summary>The length as text, or empty while it is unknown.</summary>
    public string Time(QueueItem item) => item.Import is { } import ? Text.Time(import.DurationMs)
        : known.TryGetValue(KeyOf(item), out var length) && length > 0 ? Text.Time(length) : "";

    /// <summary>Starts reading the length unless it is known, already being read, or failed recently. Returns whether it started.</summary>
    public bool Probe(QueueItem item)
    {
        var key = KeyOf(item);
        // An import's length was measured when it came in.
        if (item.Import != null) return false;
        if (Busy || known.ContainsKey(key) || pending.Contains(key) || lifetime.IsCancellationRequested) return false;
        if (failedUntil.TryGetValue(key, out var retryAt) && Environment.TickCount64 < retryAt) return false;
        // A saved copy is read from its file, with no connection. One opened from Downloads has nothing else to read.
        var saved = item.PlaysSavedCopy || downloads.IsSaved(item.Recording.DownloadKey) ? downloads.SavedFile(item.Recording.DownloadKey) : null;
        if (saved == null && item.PlaysSavedCopy) return false;
        var uri = saved ?? item.Edition.Core.AudioUrl(item.Chapter.Id);
        if (pendingByUri.ContainsKey(uri)) return false;
        pendingByUri[uri] = key;
        pending.Add(key);
        _ = Read(uri, key);
        return true;
    }

    private static Key KeyOf(QueueItem item) => new(item.Edition.Key, item.Chapter.Id, item.Edition.Revision);

    private void Measure()
    {
        if (nowPlaying.Current is not { } current || nowPlaying.Player.Duration <= 0) return;
        var key = KeyOf(current.Item);
        if (known.TryGetValue(key, out var length) && length == nowPlaying.Player.Duration) return;
        known[key] = nowPlaying.Player.Duration;
        Changed?.Invoke();
    }

    private async Task Read(string uri, Key key)
    {
        long? length = null;
        try
        {
            length = await Mp3DurationProber.ProbeAsync(uri, lifetime.Token).ConfigureAwait(false);
        }
        catch
        {
            length = null;
        }
        GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_DEFAULT_IDLE, () =>
        {
            Complete(uri, key, length);
            return false;
        });
    }

    private void Complete(string uri, Key key, long? length)
    {
        if (pendingByUri.TryGetValue(uri, out var active) && active == key) pendingByUri.Remove(uri);
        pending.Remove(key);
        if (lifetime.IsCancellationRequested) return;
        if (length is > 0)
        {
            failedUntil.Remove(key);
            known[key] = length.Value;
        }
        else
        {
            failedUntil[key] = Environment.TickCount64 + 30_000;
        }
        Changed?.Invoke();
    }

    public void Dispose()
    {
        if (lifetime.IsCancellationRequested) return;
        nowPlaying.ClockChanged -= Measure;
        lifetime.Cancel();
        pendingByUri.Clear();
        pending.Clear();
    }
}
