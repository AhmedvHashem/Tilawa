using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Tilawa.Core.Api;

namespace Tilawa.Desktop;

/// <summary>One surah in one provider edition: what a download, a row and a saved file are keyed by.</summary>
public readonly record struct TrackKey(string Provider, int EditionId, int ChapterId);

public enum DownloadPhase { Queued, WaitingForNetwork, Downloading, Paused, Verifying, Saved, Failed, Blocked }

/// <summary>
/// Where one surah stands between asked for and saved. Every list, the Downloads page and the
/// row menus use these states and their one set of words. Blocked: the limit or the disk has no room.
/// </summary>
public readonly record struct DownloadState(DownloadPhase Phase, string? Message = null)
{
    /// <summary>Holding a transfer slot, or in line for one.</summary>
    public bool IsActive => Phase is DownloadPhase.Queued or DownloadPhase.WaitingForNetwork or DownloadPhase.Downloading or DownloadPhase.Verifying;
}

/// <summary>The names a surah is saved under: a managed copy of the core's SurahRecording.</summary>
public sealed record RecordingNames(
    string Provider, int EditionId, int ChapterId, int ReciterId, string ReciterName, string Style, string Riwayah,
    string? Revision, string? ReciterArabicName, string? ArabicStyle, string? ArabicRiwayah)
{
    public TrackKey Key => new(Provider, EditionId, ChapterId);

    public static RecordingNames From(SurahRecording native) => new(
        native.Provider, native.EditionId, native.ChapterId, native.ReciterId, native.ReciterName, native.Style,
        native.Riwayah, native.Revision, native.ReciterArabicName, native.ArabicStyle, native.ArabicRiwayah);

    public SurahRecording ToCore() => new(EditionId, ChapterId, ReciterId, ReciterName, Style, Riwayah, Provider, Revision,
        ReciterArabicName, ArabicStyle, ArabicRiwayah);
}

/// <summary>A surah to save: its names, and the title announcements use.</summary>
public sealed record DownloadRequest(RecordingNames Names, string Title);

/// <summary>A surah kept on this computer. Names are null only for a record written before downloads kept them.</summary>
public sealed record SavedSurah(RecordingNames? Names, long Bytes, string Path, string? Revision, bool HasTiming);

/// <summary>What the engine needs from the app it runs in.</summary>
public sealed class DownloadsHost
{
    /// <summary>The folder that holds <c>audio/</c> and the transfers document. Never a cache directory.</summary>
    public required string Root { get; init; }
    /// <summary>Runs a core write off the interface thread, one at a time, in the order asked.</summary>
    public required Action<Action<QuranLibrary>> Write { get; init; }
    /// <summary>The most room downloads may take, in bytes; 0 for no limit.</summary>
    public required Func<long> LimitBytes { get; init; }
    public required Func<bool> AllowsMetered { get; init; }
    public required Func<(bool Offline, bool Metered)> Network { get; init; }
    /// <summary>One spoken line per change that matters, never per percent.</summary>
    public Action<string> Announce { get; init; } = _ => { };
}

/// <summary>
/// Surahs kept on this computer: one audio file per recording and surah, whichever list asked
/// for it. The shared core keeps the saved records and resolves a saved surah to its file; this
/// class moves and checks the bytes, and keeps the unfinished transfers in a document of its own.
/// Windows and Linux share it. Everything but the byte copy runs on the interface thread.
/// </summary>
public sealed class Downloads
{
    /// <summary>Room left alone on the disk, whatever the limit says.</summary>
    private const long Margin = 200L << 20;
    private const int MaxConcurrent = 2;

    /// <summary>What a transfer needs to carry on after a pause or a relaunch.</summary>
    internal sealed class Attempt
    {
        public string Provider { get; set; } = "";
        public int EditionId { get; set; }
        public int ChapterId { get; set; }
        /// <summary>Names the part file, so a late write from an abandoned try never lands in a new one.</summary>
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string? Part { get; set; }
        /// <summary>The validator the part arrived under. A part is only ever continued under it.</summary>
        public string? Etag { get; set; }
        public long? Expected { get; set; }
        public bool Paused { get; set; }
        public bool Blocked { get; set; }
        public string? Failure { get; set; }
    }

    private sealed class Transfer(Attempt attempt)
    {
        public readonly Attempt Attempt = attempt;
        /// <summary>Null after a relaunch until the catalog names it again.</summary>
        public DownloadRequest? Request;
        public CancellationTokenSource? Cancel;
        public long Received;
        public bool AllowsMetered;
        public int Retries;
        public DateTime NotBefore = DateTime.MinValue;
        /// <summary>How long a busy server asked to be left alone, until the next try is planned.</summary>
        public TimeSpan Busy;
    }

    private static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        // The bytes on disk must be the file's own, so no encoding is negotiated.
        AutomaticDecompression = DecompressionMethods.None,
        ConnectTimeout = TimeSpan.FromSeconds(30),
    })
    { Timeout = Timeout.InfiniteTimeSpan };

    private readonly DownloadsHost _host;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private readonly Dictionary<TrackKey, SavedSurah> _saved = [];
    private readonly Dictionary<TrackKey, DownloadState> _transfers = [];
    private readonly Dictionary<TrackKey, Transfer> _attempts = [];
    /// <summary>The order transfers were asked for, which is the order they run in.</summary>
    private readonly List<TrackKey> _order = [];
    private HashSet<TrackKey> _earlier = [];
    private QuranLibrary? _library;
    /// <summary>How many surahs the last request still owes, for one announcement when they are done.</summary>
    private int _announcedBatch;
    private string _persisted = "";

    public Downloads(DownloadsHost host)
    {
        _host = host;
        // A record whose file is gone or the wrong size stops counting, and its surah streams
        // again. Size only: hashing the library would hold up every launch.
        host.Write(library =>
        {
            var saved = new Dictionary<TrackKey, SavedSurah>();
            var gone = new List<DownloadRecord>();
            var records = library.Downloads();
            try
            {
                foreach (var record in records)
                {
                    var key = new TrackKey(record.Provider, record.EditionId, record.ChapterId);
                    var file = record.LocalPath is { } path ? FilePath(path) : null;
                    if (record.Status == DownloadStatus.Downloaded && file != null && record.ByteCount is { } bytes && Size(file) == bytes)
                    {
                        using var recording = record.Recording;
                        using var identity = record.Identity;
                        saved[key] = new SavedSurah(recording == null ? null : RecordingNames.From(recording), bytes,
                            record.LocalPath!, identity?.Revision, record.HasTiming);
                    }
                    else
                    {
                        gone.Add(record);
                    }
                }
                library.RemoveDownloads(gone);
            }
            finally
            {
                foreach (var record in records) record.Dispose();
            }
            // Unfinished transfers come back as they were left: paused ones paused, the rest in
            // line once the catalog names their recordings again.
            List<Attempt> kept = [];
            try
            {
                if (File.Exists(AttemptsFile)) kept = JsonSerializer.Deserialize(File.ReadAllText(AttemptsFile), TransferJson.Default.ListAttempt) ?? [];
            }
            catch (Exception) { }
            var sizes = kept.Select(a => a.Part is { } part && FilePath(part) is { } file ? Size(file) : 0).ToList();
            // Before any new transfer can make a part of its own.
            RemoveStrayParts(kept.Select(a => a.Part).OfType<string>().ToHashSet());
            Post(() =>
            {
                _library = library;
                foreach (var (key, copy) in saved) _saved[key] = copy;
                for (var i = 0; i < kept.Count; i++)
                {
                    var attempt = kept[i];
                    var key = new TrackKey(attempt.Provider, attempt.EditionId, attempt.ChapterId);
                    if (_attempts.ContainsKey(key)) continue;
                    _attempts[key] = new Transfer(attempt) { Received = sizes[i] };
                    _order.Add(key);
                    _transfers[key] = attempt.Paused ? new(DownloadPhase.Paused)
                        : attempt.Blocked ? new(DownloadPhase.Blocked)
                        : attempt.Failure != null ? new(DownloadPhase.Failed, attempt.Failure)
                        : new(DownloadPhase.Queued);
                }
                IsLoaded = true;
                Changed?.Invoke();
                Pump();
            });
        });
    }

    /// <summary>A surah was saved, removed, or its transfer changed state. Never per byte.</summary>
    public event Action? Changed;
    /// <summary>A running transfer moved on, four times a second at most.</summary>
    public event Action? ProgressChanged;

    /// <summary>The saved records have been read.</summary>
    public bool IsLoaded { get; private set; }

    // What is kept

    public IReadOnlyDictionary<TrackKey, SavedSurah> Saved => _saved;
    /// <summary>Every surah that is waiting, transferring, paused or failed, in the order asked for.</summary>
    public IEnumerable<(TrackKey Key, DownloadState State)> Transfers => _order.Where(_transfers.ContainsKey).Select(k => (k, _transfers[k]));
    public int TransferCount => _transfers.Count;
    /// <summary>Saved copies of a version the catalog has since replaced. They play from Downloads alone.</summary>
    public IReadOnlySet<TrackKey> Earlier => _earlier;

    /// <summary>Saved in the version the catalog lists: what a row's check means.</summary>
    public bool IsSaved(TrackKey key) => _saved.ContainsKey(key) && !_earlier.Contains(key);

    /// <summary>One surah's state for a row: its transfer, else whether the listed version is saved.</summary>
    public DownloadState? State(TrackKey key) =>
        _transfers.TryGetValue(key, out var state) ? state : IsSaved(key) ? new DownloadState(DownloadPhase.Saved) : null;

    /// <summary>The recording a transfer is for; null after a relaunch until the catalog names it.</summary>
    public DownloadRequest? Request(TrackKey key) => _attempts.GetValueOrDefault(key)?.Request;

    /// <summary>Bytes arrived, and the whole file's size (0 while the server hasn't said).</summary>
    public (long Received, long Expected) Progress(TrackKey key) =>
        _attempts.TryGetValue(key, out var transfer) ? (Interlocked.Read(ref transfer.Received), transfer.Attempt.Expected ?? 0) : (0, 0);

    public double Fraction(TrackKey key)
    {
        var (received, expected) = Progress(key);
        return expected > 0 ? Math.Min((double)received / expected, 1) : 0;
    }

    public int SavedCount => _saved.Count;
    public long SavedBytes => _saved.Values.Sum(s => s.Bytes);
    /// <summary>Bytes of transfers that haven't finished, which count against the limit too.</summary>
    public long PartialBytes => _attempts.Values.Sum(t => Interlocked.Read(ref t.Received));

    /// <summary>Room left on the volume that holds the downloads.</summary>
    public long? FreeBytes
    {
        get
        {
            try
            {
                Directory.CreateDirectory(_host.Root);
                return new DriveInfo(OperatingSystem.IsWindows() ? Path.GetPathRoot(_host.Root)! : _host.Root).AvailableFreeSpace;
            }
            catch (Exception) { return null; }
        }
    }

    /// <summary>Whether transfers wait because there is no connection at all, not because it is metered.</summary>
    public bool IsOffline => _host.Network().Offline;

    // Requests

    /// <summary>
    /// Saves each surah that isn't saved or on its way, so two lists asking for one surah transfer
    /// it once. A surah that stopped (paused, failed, out of room) goes back in line.
    /// </summary>
    public void Download(IEnumerable<DownloadRequest> requests)
    {
        var started = new List<DownloadRequest>();
        foreach (var request in requests)
        {
            var key = request.Names.Key;
            if (key.Provider.StartsWith(LibraryModels.ImportProvider, StringComparison.Ordinal)) continue;
            if (IsSaved(key) || (_transfers.TryGetValue(key, out var state) && state.IsActive)) continue;
            if (!_attempts.TryGetValue(key, out var transfer))
            {
                transfer = _attempts[key] = new Transfer(new Attempt { Provider = key.Provider, EditionId = key.EditionId, ChapterId = key.ChapterId });
                _order.Add(key);
            }
            transfer.Request = request;
            Requeue(key, transfer);
            started.Add(request);
        }
        if (started.Count == 0) return;
        _announcedBatch = started.Count;
        _host.Announce(started.Count == 1 ? L.F("Downloading {0}", started[0].Title) : L.N(started.Count, "Downloading {0} surah", "Downloading {0} surahs"));
        Pump();
    }

    /// <summary>Puts stopped transfers back in line: paused, failed, or blocked for room.</summary>
    public void Resume(IEnumerable<TrackKey> keys)
    {
        foreach (var key in keys.ToList())
            if (_attempts.TryGetValue(key, out var transfer) && _transfers.TryGetValue(key, out var state) && !state.IsActive) Requeue(key, transfer);
        Pump();
    }

    /// <summary>Stops transfers and keeps what has arrived, to carry on from later.</summary>
    public void Pause(IEnumerable<TrackKey> keys)
    {
        var any = false;
        foreach (var key in keys.ToList())
        {
            if (!_attempts.TryGetValue(key, out var transfer) || !_transfers.TryGetValue(key, out var state) || !state.IsActive) continue;
            Detach(transfer);
            transfer.Attempt.Paused = true;
            _transfers[key] = new(DownloadPhase.Paused);
            any = true;
        }
        if (any) _host.Announce(L.T("Downloads paused"));
        Pump();
    }

    /// <summary>Lets waiting transfers use the metered network this once.</summary>
    public void AllowOnce(IEnumerable<TrackKey> keys)
    {
        foreach (var key in keys) if (_attempts.TryGetValue(key, out var transfer)) transfer.AllowsMetered = true;
        Pump();
    }

    /// <summary>Stops transfers and discards what has arrived. Saved surahs stay.</summary>
    public void Cancel(IEnumerable<TrackKey> keys)
    {
        foreach (var key in keys.ToList())
        {
            if (!_attempts.Remove(key, out var transfer)) continue;
            Detach(transfer);
            Discard(transfer);
            _order.Remove(key);
            _transfers.Remove(key);
        }
        Pump();
    }

    /// <summary>Deletes saved audio. Collections and history keep their rows, which stream again.</summary>
    public void Remove(IEnumerable<TrackKey> keys)
    {
        var removed = new List<(TrackKey Key, SavedSurah Copy)>();
        foreach (var key in keys.ToList())
        {
            if (_saved.Remove(key, out var copy)) removed.Add((key, copy));
            _earlier.Remove(key);
        }
        if (removed.Count == 0) return;
        _host.Write(library =>
        {
            foreach (var (_, copy) in removed)
            {
                // A file still playing is freed when the player lets go of it.
                try { if (FilePath(copy.Path) is { } file) File.Delete(file); } catch (Exception) { }
            }
            var records = removed.ConvertAll(r => library.Download(r.Key.Provider, r.Key.EditionId, r.Key.ChapterId));
            library.RemoveDownloads(records);
            foreach (var record in records) record.Dispose();
        });
        // The room it freed may be what a blocked transfer was waiting for.
        RetryBlocked();
    }

    /// <summary>Tries transfers again that stopped for room, after the limit or the disk changed.</summary>
    public void RetryBlocked() => Resume(_transfers.Where(t => t.Value.Phase == DownloadPhase.Blocked).Select(t => t.Key));

    /// <summary>The network, or the setting that lets metered networks carry downloads, changed.</summary>
    public void NetworkChanged() => Post(Pump);

    /// <summary>
    /// Once the catalog has loaded: transfers left from the last launch get their recordings back,
    /// and saved copies learn whether the catalog still lists their version.
    /// </summary>
    public void Attach(Func<TrackKey, DownloadRequest?> listed)
    {
        foreach (var (key, transfer) in _attempts) transfer.Request ??= listed(key);
        // Nothing can finish a transfer whose recording left the catalog.
        Cancel(_attempts.Where(a => a.Value.Request == null).Select(a => a.Key));
        _earlier = _saved.Where(s => s.Value.Revision is { } revision && listed(s.Key)?.Names.Revision is { } now && now != revision)
            .Select(s => s.Key).ToHashSet();
        Pump();
    }

    // Transfers

    private void Requeue(TrackKey key, Transfer transfer)
    {
        transfer.Attempt.Paused = false;
        transfer.Attempt.Blocked = false;
        transfer.Attempt.Failure = null;
        transfer.Retries = 0;
        transfer.NotBefore = DateTime.MinValue;
        _transfers[key] = new(DownloadPhase.Queued);
    }

    /// <summary>Starts what is in line, two at a time, and saves the line.</summary>
    private void Pump()
    {
        if (_library == null) return;
        var (offline, isMetered) = _host.Network();
        var metered = isMetered && !_host.AllowsMetered();
        if (metered)
        {
            // The network or the setting changed under these. They keep what has arrived.
            foreach (var (key, transfer) in _attempts)
            {
                if (_transfers[key].Phase != DownloadPhase.Downloading || transfer.AllowsMetered) continue;
                Detach(transfer);
                _transfers[key] = new(DownloadPhase.WaitingForNetwork);
            }
        }
        var running = _transfers.Values.Count(s => s.Phase is DownloadPhase.Downloading or DownloadPhase.Verifying);
        var now = DateTime.UtcNow;
        foreach (var key in _order.ToList())
        {
            if (!_attempts.TryGetValue(key, out var transfer) || transfer.Request is not { } request) continue;
            var phase = _transfers[key].Phase;
            if (phase is not (DownloadPhase.Queued or DownloadPhase.WaitingForNetwork)) continue;
            if (offline || (metered && !transfer.AllowsMetered))
            {
                _transfers[key] = new(DownloadPhase.WaitingForNetwork);
                continue;
            }
            if (phase == DownloadPhase.WaitingForNetwork) _transfers[key] = new(DownloadPhase.Queued);
            if (running >= MaxConcurrent || transfer.NotBefore > now) continue;
            if (!HasRoom(0, key))
            {
                Block(key);
                continue;
            }
            running++;
            _transfers[key] = new(DownloadPhase.Downloading);
            _ = Run(transfer, key, request);
        }
        Persist();
        Changed?.Invoke();
    }

    /// <summary>Whether <paramref name="more"/> bytes fit under the limit and on the disk, beside what running transfers still expect.</summary>
    private bool HasRoom(long more, TrackKey apartFrom)
    {
        var reserved = _attempts.Where(a => a.Key != apartFrom && _transfers[a.Key].Phase == DownloadPhase.Downloading && a.Value.Attempt.Expected != null)
            .Sum(a => Math.Max(0, a.Value.Attempt.Expected!.Value - Interlocked.Read(ref a.Value.Received)));
        var limit = _host.LimitBytes();
        if (limit > 0 && SavedBytes + PartialBytes + reserved + more > limit) return false;
        return FreeBytes is not { } free || reserved + more + Margin <= free;
    }

    private bool Owns(Transfer transfer, TrackKey key, DownloadPhase phase) =>
        _attempts.GetValueOrDefault(key) == transfer && _transfers[key].Phase == phase;

    /// <summary>
    /// One try at one surah. The core names the provider's own file and brings the timing a saved
    /// surah keeps; the bytes go to a part file, which is checked and then put in place.
    /// </summary>
    private async Task Run(Transfer transfer, TrackKey key, DownloadRequest request)
    {
        var unavailable = L.T("This surah can't be downloaded right now.");
        var incomplete = L.T("The download didn't finish. Try again.");
        var cancel = transfer.Cancel = new CancellationTokenSource();
        PlaybackTrack? track = null;
        try
        {
            using var result = await _library!.RemoteSurahAsync(key.ChapterId, key.EditionId, cancel.Token);
            using var failure = result.Failure;
            track = result.Track;
            if (!Owns(transfer, key, DownloadPhase.Downloading)) return;
            var path = RelativePath(key, request.Names.Revision ?? "");
            if (track == null || path == null || !Uri.TryCreate(track.TrackUrl, UriKind.Absolute, out var url) || !url.Scheme.StartsWith("http", StringComparison.Ordinal))
            {
                Fail(key, unavailable);
                return;
            }
            var partPath = $"{path[..^4]}.{transfer.Attempt.Id}.part";
            // Each version has a folder of its own, and a part is only ever continued as the version it began.
            if (transfer.Attempt.Part != partPath) Discard(transfer);
            transfer.Attempt.Part = partPath;
            if (FilePath(partPath) is not { } part || FilePath(path) is not { } file)
            {
                Fail(key, unavailable);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(part)!);

            using var message = new HttpRequestMessage(HttpMethod.Get, url);
            message.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("identity"));
            var have = Size(part);
            if (have > 0 && transfer.Attempt.Etag is { } etag)
            {
                message.Headers.Range = new RangeHeaderValue(have, null);
                message.Headers.TryAddWithoutValidation("If-Range", etag);
            }
            else
            {
                // Nothing vouches for a part without its validator, so it starts again.
                File.Delete(part);
                have = 0;
                transfer.Attempt.Expected = null;
            }
            Interlocked.Exchange(ref transfer.Received, have);

            using var headersTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
            headersTimeout.CancelAfter(TimeSpan.FromSeconds(30));
            using var response = await Http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, headersTimeout.Token);
            if (!Owns(transfer, key, DownloadPhase.Downloading)) return;

            if ((int)response.StatusCode is 408 or 429 or >= 500)
            {
                // It can't answer for now, so it is tried again like a dropped connection. A minute at
                // most: past that the listener is asked instead.
                transfer.Busy = response.Headers.RetryAfter?.Delta is { } wait ? TimeSpan.FromSeconds(Math.Min(wait.TotalSeconds, 60)) : TimeSpan.Zero;
                throw new HttpRequestException(null, null, response.StatusCode);
            }
            // The response is read before any byte is kept.
            switch (Resumption((int)response.StatusCode, response.Content.Headers.ContentRange?.ToString(), have, transfer.Attempt.Expected))
            {
                case { Kind: ResumptionKind.Append } when response.Headers.ETag is { } now && now.Tag != transfer.Attempt.Etag:
                    // More of another file than the one the part began.
                    Restart(key, transfer);
                    return;
                case { Kind: ResumptionKind.Append } append:
                    transfer.Attempt.Expected = append.Total;
                    break;
                case { Kind: ResumptionKind.Whole }:
                    // The whole file: a first request, or a server that ignored the range or changed the file.
                    File.Delete(part);
                    Interlocked.Exchange(ref transfer.Received, 0);
                    transfer.Attempt.Expected = response.Content.Headers.ContentLength is > 0 and var length ? length : null;
                    // A weak validator doesn't promise the same bytes.
                    transfer.Attempt.Etag = response.Headers.ETag is { IsWeak: false } tag ? tag.Tag : null;
                    break;
                case { Kind: ResumptionKind.Restart }:
                    Restart(key, transfer);
                    return;
                default:
                    Fail(key, incomplete);
                    return;
            }
            // An error page arrives with a good status too.
            if (response.Content.Headers.ContentType?.MediaType?.StartsWith("text/", StringComparison.OrdinalIgnoreCase) == true)
            {
                Fail(key, incomplete);
                return;
            }
            if (!HasRoom(Math.Max(0, (transfer.Attempt.Expected ?? 0) - Interlocked.Read(ref transfer.Received)), key))
            {
                Block(key);
                return;
            }
            Persist();
            ProgressChanged?.Invoke();

            // The bytes are copied off the interface thread, which hears of them four times a second.
            await Task.Run(async () =>
            {
                await using var body = await response.Content.ReadAsStreamAsync(cancel.Token).ConfigureAwait(false);
                await using var output = new FileStream(part, FileMode.Append, FileAccess.Write, FileShare.Read, 1 << 16);
                var buffer = new byte[1 << 16];
                var published = DateTime.UtcNow;
                using var stalled = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
                while (true)
                {
                    stalled.CancelAfter(TimeSpan.FromSeconds(30));
                    var read = await body.ReadAsync(buffer, stalled.Token).ConfigureAwait(false);
                    if (read == 0) break;
                    await output.WriteAsync(buffer.AsMemory(0, read), cancel.Token).ConfigureAwait(false);
                    Interlocked.Add(ref transfer.Received, read);
                    if ((DateTime.UtcNow - published).TotalMilliseconds < 250) continue;
                    published = DateTime.UtcNow;
                    Post(() =>
                    {
                        ProgressChanged?.Invoke();
                        // No length was given to hold room for, so the room is checked as the bytes arrive.
                        if (transfer.Attempt.Expected == null && Owns(transfer, key, DownloadPhase.Downloading) && !HasRoom(0, key)) Block(key);
                    });
                }
            });
            if (!Owns(transfer, key, DownloadPhase.Downloading)) return;

            // Checked off the interface thread, then put in place and told to the core.
            _transfers[key] = new(DownloadPhase.Verifying);
            Changed?.Invoke();
            var expected = transfer.Attempt.Expected ?? -1;
            var checkedFile = await Task.Run(() => Check(part, expected));
            if (!Owns(transfer, key, DownloadPhase.Verifying)) return;
            if (checkedFile is not { } whole)
            {
                // Not whole, playable audio: nothing of it is worth continuing.
                Discard(transfer);
                Fail(key, incomplete);
                return;
            }
            File.Move(part, file, overwrite: true);

            var names = request.Names;
            var replaced = _saved.GetValueOrDefault(key);
            string revision;
            using (var identity = track.Identity) revision = identity.Revision;
            var timing = track.Timing;
            if (timing != null) foreach (var span in timing) span.Dispose();
            // The write owns the track from here.
            var saving = track;
            track = null;
            _host.Write(library =>
            {
                bool isRecorded;
                using (saving)
                using (var recording = names.ToCore())
                    isRecorded = library.CompleteDownload(key.ChapterId, saving, path, whole.Sha256, whole.Bytes, recording);
                // An earlier version goes only once the new one is on record. Without a record the new one goes.
                if (replaced?.Path != path && (isRecorded ? replaced?.Path : path) is { } stale && FilePath(stale) is { } old)
                    try { File.Delete(old); } catch (Exception) { }
                if (!isRecorded) Post(() => Unrecorded(key, request, path, replaced));
            });
            _saved[key] = new SavedSurah(names, whole.Bytes, path, revision, timing != null);
            _earlier.Remove(key);
            _attempts.Remove(key);
            _order.Remove(key);
            _transfers.Remove(key);
            if (!_transfers.Values.Any(s => s.IsActive))
            {
                _host.Announce(_announcedBatch > 1 ? L.T("Downloads finished") : L.F("{0} downloaded", request.Title));
                _announcedBatch = 0;
            }
            Pump();
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            // Paused, cancelled or failed: whoever decided has already set the state.
        }
        catch (IOException error) when (IsDiskFull(error))
        {
            if (Owns(transfer, key, DownloadPhase.Downloading) || Owns(transfer, key, DownloadPhase.Verifying)) Block(key);
        }
        catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException && Owns(transfer, key, DownloadPhase.Downloading))
        {
            // A dropped or stalled connection keeps its part and tries again a few times before it asks.
            if (transfer.Retries >= 3)
            {
                Fail(key, error is HttpRequestException { StatusCode: not null } ? incomplete : L.T("The connection was lost."));
                return;
            }
            transfer.Retries++;
            var delay = TimeSpan.FromSeconds(Math.Max(Math.Pow(4, transfer.Retries - 1), transfer.Busy.TotalSeconds));
            transfer.Busy = TimeSpan.Zero;
            transfer.NotBefore = DateTime.UtcNow + delay;
            _transfers[key] = new(DownloadPhase.Queued);
            Pump();
            _ = Task.Delay(delay + TimeSpan.FromMilliseconds(100)).ContinueWith(_ => Post(Pump), TaskScheduler.Default);
        }
        catch (Exception)
        {
            if (Owns(transfer, key, DownloadPhase.Downloading) || Owns(transfer, key, DownloadPhase.Verifying)) Fail(key, unavailable);
        }
        finally
        {
            track?.Dispose();
            if (transfer.Cancel == cancel) transfer.Cancel = null;
            cancel.Dispose();
        }
    }

    /// <summary>
    /// The disk refused the record, so the surah isn't saved: what was there before still is, and
    /// Retry fetches the new one again.
    /// </summary>
    private void Unrecorded(TrackKey key, DownloadRequest request, string path, SavedSurah? replaced)
    {
        if (_saved.GetValueOrDefault(key)?.Path != path || _attempts.ContainsKey(key)) return;
        if (replaced == null) _saved.Remove(key);
        else _saved[key] = replaced;
        if (replaced != null && replaced.Path != path) _earlier.Add(key);
        _attempts[key] = new Transfer(new Attempt { Provider = key.Provider, EditionId = key.EditionId, ChapterId = key.ChapterId }) { Request = request };
        _order.Add(key);
        _transfers[key] = new(DownloadPhase.Verifying);
        Fail(key, L.T("The download didn't finish. Try again."));
    }

    /// <summary>Lets go of a transfer's request. Its part stays for whoever decides next.</summary>
    private static void Detach(Transfer transfer)
    {
        try { transfer.Cancel?.Cancel(); } catch (ObjectDisposedException) { }
        transfer.Cancel = null;
    }

    /// <summary>Drops what a transfer has gathered, so its next try starts from nothing.</summary>
    private void Discard(Transfer transfer)
    {
        try { if (transfer.Attempt.Part is { } part && FilePath(part) is { } file) File.Delete(file); } catch (Exception) { }
        transfer.Attempt.Part = null;
        transfer.Attempt.Etag = null;
        transfer.Attempt.Expected = null;
        Interlocked.Exchange(ref transfer.Received, 0);
    }

    /// <summary>Starts a transfer again from nothing: its part can't be continued.</summary>
    private void Restart(TrackKey key, Transfer transfer)
    {
        Detach(transfer);
        Discard(transfer);
        _transfers[key] = new(DownloadPhase.Queued);
        Post(Pump);
    }

    private void Fail(TrackKey key, string message)
    {
        if (!_attempts.TryGetValue(key, out var transfer)) return;
        Detach(transfer);
        transfer.Attempt.Failure = message;
        _transfers[key] = new(DownloadPhase.Failed, message);
        _host.Announce(L.F("Download of {0} failed", transfer.Request?.Title ?? ""));
        Post(Pump);
    }

    private void Block(TrackKey key)
    {
        if (!_attempts.TryGetValue(key, out var transfer)) return;
        Detach(transfer);
        transfer.Attempt.Blocked = true;
        if (_transfers[key].Phase != DownloadPhase.Blocked) _host.Announce(L.T("Not enough space to download"));
        _transfers[key] = new(DownloadPhase.Blocked);
        Post(Pump);
    }

    /// <summary>Transitions only: the line is written when it changes, never per byte.</summary>
    private void Persist()
    {
        var json = JsonSerializer.Serialize(_order.Where(_attempts.ContainsKey).Select(k => _attempts[k].Attempt).ToList(), TransferJson.Default.ListAttempt);
        if (json == _persisted) return;
        _persisted = json;
        // In line behind the core's own writes: a finished surah leaves this document only once it is on record.
        _host.Write(_ =>
        {
            try
            {
                Directory.CreateDirectory(_host.Root);
                var staging = AttemptsFile + ".tmp";
                File.WriteAllText(staging, json);
                File.Move(staging, AttemptsFile, overwrite: true);
            }
            catch (Exception) { }
        });
    }

    private void Post(Action action)
    {
        if (_ui == null) action();
        else _ui.Post(_ => action(), null);
    }

    // Checks

    public enum ResumptionKind { Append, Whole, Restart, Reject }

    /// <summary>
    /// Append: the response continues the part, and the whole file is Total long. Whole: the
    /// response is the whole file from its first byte. Restart: the part can't be continued; ask
    /// again without it.
    /// </summary>
    public readonly record struct ResumptionResult(ResumptionKind Kind, long Total = 0);

    /// <summary>
    /// What a response means for a part of <paramref name="have"/> bytes. Bytes are appended only
    /// to a 206 that starts exactly where the part ends, of a file as long as it was before.
    /// </summary>
    public static ResumptionResult Resumption(int status, string? contentRange, long have, long? expected = null)
    {
        switch (status)
        {
            case 200: return new(ResumptionKind.Whole);
            case 206 when have > 0:
                // "bytes 100-999/1000"
                var parts = (contentRange ?? "").Split([' ', '-', '/'], StringSplitOptions.RemoveEmptyEntries);
                return parts.Length == 4 && parts[0] == "bytes" && long.TryParse(parts[1], out var start) && long.TryParse(parts[2], out var end)
                    && long.TryParse(parts[3], out var total) && start == have && end == total - 1
                    && (expected == null || expected == total)
                    ? new(ResumptionKind.Append, total)
                    : new(ResumptionKind.Restart);
            case 416 when have > 0: return new(ResumptionKind.Restart);
            default: return new(ResumptionKind.Reject);
        }
    }

    /// <summary>The file's SHA-256 and size when it is whole MPEG audio; null for anything else.</summary>
    internal static (string Sha256, long Bytes)? Check(string file, long expectedBytes)
    {
        try
        {
            using var stream = File.OpenRead(file);
            var head = new byte[10];
            var read = stream.Read(head, 0, head.Length);
            // ponytail: an ID3 tag or a frame sync at the first byte. A decoder's own probe if a
            // provider ever serves audio that starts with neither.
            var audio = read >= 3 && ((head[0] == 'I' && head[1] == 'D' && head[2] == '3') || (head[0] == 0xFF && (head[1] & 0xE0) == 0xE0));
            if (!audio || stream.Length == 0 || (expectedBytes >= 0 && stream.Length != expectedBytes)) return null;
            stream.Position = 0;
            return (Convert.ToHexStringLower(SHA256.HashData(stream)), stream.Length);
        }
        catch (Exception) { return null; }
    }

    private static bool IsDiskFull(IOException error) =>
        // ERROR_DISK_FULL, ERROR_HANDLE_DISK_FULL, and ENOSPC.
        (error.HResult & 0xFFFF) is 0x70 or 0x27 || error.HResult == 28;

    // Files

    private string AttemptsFile => Path.Combine(_host.Root, "transfers.json");

    /// <summary>
    /// Where a surah's audio is kept, under the root. Built from ids and a hash alone, so no
    /// name, remote path or raw revision reaches the file system.
    /// </summary>
    public static string? RelativePath(TrackKey key, string revision)
    {
        if (key.Provider != "mp3quran.net") return null;
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(revision)));
        return $"audio/v1/mp3quran.net/{key.EditionId}/{hash}/{key.ChapterId:000}.mp3";
    }

    /// <summary>The file a saved path names, or null when it would land outside the root.</summary>
    public string? FilePath(string relativePath) => FilePath(_host.Root, relativePath);

    public static string? FilePath(string root, string relativePath)
    {
        try
        {
            var home = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
            var file = Path.GetFullPath(Path.Combine(home, relativePath));
            return file.StartsWith(home + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? file : null;
        }
        catch (Exception) { return null; }
    }

    /// <summary>What the player opens: a stream's address, or the saved file when the core resolved a download.</summary>
    public Uri? PlaybackUri(string trackUrl)
    {
        if (Uri.TryCreate(trackUrl, UriKind.Absolute, out var url) && url.Scheme.StartsWith("http", StringComparison.Ordinal)) return url;
        return FilePath(trackUrl) is { } file ? new Uri(file) : null;
    }

    /// <summary>A saved surah's file, which its length is read from without a connection.</summary>
    public string? SavedFile(TrackKey key) => _saved.TryGetValue(key, out var copy) ? FilePath(copy.Path) : null;

    private static long Size(string file)
    {
        try { return new FileInfo(file) is { Exists: true } info ? info.Length : 0; }
        catch (Exception) { return 0; }
    }

    /// <summary>Parts no transfer owns any more, left by a quit between a cancel and its cleanup.</summary>
    private void RemoveStrayParts(HashSet<string> owned)
    {
        try
        {
            var audio = Path.Combine(_host.Root, "audio");
            if (!Directory.Exists(audio)) return;
            var keep = owned.Select(FilePath).OfType<string>().ToHashSet();
            foreach (var part in Directory.EnumerateFiles(audio, "*.part", SearchOption.AllDirectories))
                if (!keep.Contains(Path.GetFullPath(part))) File.Delete(part);
        }
        catch (Exception) { }
    }
}

[JsonSerializable(typeof(List<Downloads.Attempt>))]
internal sealed partial class TransferJson : JsonSerializerContext;
