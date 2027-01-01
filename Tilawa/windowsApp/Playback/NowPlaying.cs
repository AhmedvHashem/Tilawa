using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Tilawa.Core.Api;
using TilawaWindows.Library;
using TilawaWindows.Platform;

namespace TilawaWindows.Playback;

/// <summary>One timing segment of the recording, in seconds. Āyah 0 is an unlabeled region, such as the opening before āyah 1.</summary>
public readonly record struct AyahSpan(int Ayah, double Start, double End);

/// <summary>One āyah as the reader draws it: the publisher's display text, which ends in the āyah marker, and its plain spelling for a screen reader.</summary>
public sealed record ReaderAyah(int Number, string Text, string Plain);

/// <summary>A surah's text for the reader. The basmalah is its unnumbered opening row.</summary>
public sealed record ReaderSurah(string? Basmalah, IReadOnlyList<ReaderAyah> Ayat);

/// <summary>Where the queue waits at a surah that isn't saved and couldn't be reached.</summary>
public sealed record OfflineStop(string Title, int Saved, int Total, bool IsOffline);

/// <summary>
/// The queue the player works through and the surah it holds. Lives for the whole app
/// session, so playback survives every navigation.
/// </summary>
public sealed class NowPlaying : IDisposable
{
    private readonly Func<CancellationToken, Task<QuranLibrary>>? _getLibrary;
    private readonly ListeningHistory? _history;
    private readonly PlaybackController? _player;
    private readonly PlaybackClock _clock;
    private readonly List<QueueEntry> _queue = [];
    private QuranLibrary? _library;
    private int? _index;
    private CancellationTokenSource? _loadCts;
    private int _loadGeneration;
    private DateTime _lastSaved = DateTime.MinValue;
    private bool _autoplayOnLoad = true;
    private bool _restoredPaused;
    private long _requestedMs;
    private bool _repeatsSurah;
    private bool _disposed;
    /// <summary>Resolves a saved surah's path to its file. Set once at launch.</summary>
    public Downloads? Downloads { get; set; }
    private List<Guid> _savedQueue = [];
    private int? _savedIndex;

    public NowPlaying(Func<CancellationToken, Task<QuranLibrary>> getLibrary, PlaybackController player, ListeningHistory history)
    {
        _getLibrary = getLibrary;
        _player = player;
        _clock = player.Clock;
        _history = history;

        player.Clock.Tick += ElapsedChanged;
        // A pause and the end of a surah are natural resume points.
        player.Changed += OnPlayerChanged;
        player.Finished += OnPlayerFinished;
        // System controls mirror the bar's previous and next, which move by surah.
        player.NextRequested += NextSurah;
        player.PreviousRequested += PreviousSurah;
        player.Sleeping += OnSleeping;
        Changed += OnChanged;
    }

    /// <summary>Instance for unit tests without WinUI media: the clock stands in for the player's position.</summary>
    internal NowPlaying(PlaybackClock? clock = null, ListeningHistory? history = null)
    {
        _clock = clock ?? new PlaybackClock();
        _history = history;
        Changed += OnChanged;
    }

    private void OnChanged()
    {
        _player?.SetCanGoNext(NextItem != null);
        SaveQueueIfChanged();
    }

    /// <summary>Saves the queue when its surahs or place change, so a relaunch restores it rather than the whole edition.</summary>
    private void SaveQueueIfChanged()
    {
        if (_history == null || (_index == _savedIndex && _queue.Select(e => e.Id).SequenceEqual(_savedQueue))) return;
        _savedIndex = _index;
        _savedQueue = _queue.Select(e => e.Id).ToList();
        _history.SaveQueue(_queue.Select(e => e.Item.Recording).ToList(), _index ?? -1);
    }

    /// <summary>A load still in progress doesn't start playback once the system has slept.</summary>
    private void OnSleeping() => _autoplayOnLoad = false;

    private void OnPlayerChanged()
    {
        // The player gave up on the audio after it was handed over, as a stream does without a connection.
        if (_player?.State == PlaybackState.Failed && Current is { } failed && Stop == null && ErrorMessage == null && StopOffline(failed))
            Changed?.Invoke();
        if (_player?.State == PlaybackState.Playing) _restoredPaused = false;
        if (!_disposed && _player?.State is PlaybackState.Paused or PlaybackState.Ended) SaveSession();
    }

    /// <summary>The end of a surah already saved its session; with Repeat Surah on, Play starts it again from the top.</summary>
    internal void OnPlayerFinished()
    {
        if (RepeatsSurah) _player?.Play();
        else Advance(saveCurrent: false);
    }

    public PlaybackController Player => _player!;

    /// <summary>The current surah's timing; empty when untimed.</summary>
    public IReadOnlyList<AyahSpan> Spans { get; private set; } = [];
    /// <summary>The current surah's text for the reader. Null while it loads and for a recording the core has no verified text for, which keeps the reader's toggle disabled.</summary>
    public ReaderSurah? Reader { get; private set; }
    public bool IsLoading { get; private set; }
    public bool IsTimingLoading { get; private set; }
    public string? ErrorMessage { get; private set; }
    /// <summary>Set while the queue waits at a surah that needs a connection. Nothing advances past it unasked.</summary>
    public OfflineStop? Stop { get; private set; }

    /// <summary>Plays the surah again when it ends instead of moving on. Next, Previous and the queue still move freely. Off at each launch.</summary>
    public bool RepeatsSurah
    {
        get => _repeatsSurah;
        set
        {
            if (_repeatsSurah == value) return;
            _repeatsSurah = value;
            Changed?.Invoke();
        }
    }

    /// <summary>The queue, current surah, timing, loading or error changed.</summary>
    public event Action? Changed;

    public IReadOnlyList<QueueEntry> Played => _index is int i && i > 0 ? _queue.GetRange(0, Math.Min(i, _queue.Count)) : [];

    public QueueItem? Current => _index is int i && i < _queue.Count ? _queue[i].Item : null;

    public IReadOnlyList<QueueEntry> Upcoming => _queue.Skip((_index ?? -1) + 1).ToList();

    private int UpcomingStart => (_index ?? -1) + 1;

    /// <summary>The queued surahs either side of the current one, which the bar names.</summary>
    public QueueItem? PreviousItem => _index is int i && i > 0 ? _queue[i - 1].Item : null;
    public QueueItem? NextItem => UpcomingStart < _queue.Count ? _queue[UpcomingStart].Item : null;

    public bool CanPlay => _queue.Count > 0;

    /// <summary>The ayah at the media position; only a timed recording has one.</summary>
    public int? Ayah => _clock.Ayah;
    public int? Recited => _clock.Recited;

    public bool HasTiming => Spans.Count > 0;

    private long PositionMs => (long)(_clock.Elapsed * 1000);
    private long DurationMs => (long)(_clock.Duration * 1000);

    public double Progress => _player is { Duration: > 0 } p ? Math.Clamp(p.Elapsed / p.Duration, 0, 1) : 0;

    public bool IsCurrent(Recording recording) => Current?.Recording.SameTrack(recording) ?? false;

    /// <summary>The importer, which names an imported recording's file.</summary>
    public Imports? Imports { get; set; }

    private static bool Is(QueueEntry entry, ImportEntry import) => entry.Item.Import?.Id == import.Id;

    public bool Holds(ImportEntry import) => _queue.Any(entry => Is(entry, import));

    /// <summary>Shows an import's new title and reciter wherever the queue holds it. Playback carries on.</summary>
    public void Refresh(ImportEntry import)
    {
        if (!Holds(import)) return;
        var item = QueueItem.Imported(import);
        foreach (var entry in _queue)
            if (Is(entry, import)) entry.Item = item;
        Changed?.Invoke();
    }

    /// <summary>
    /// Takes a deleted import out of the queue. Playing, it stops there: what follows is opened paused and
    /// nothing starts by itself.
    /// </summary>
    public void Forget(ImportEntry import)
    {
        if (!Holds(import)) return;
        var wasCurrent = _index is int place && place < _queue.Count && Is(_queue[place], import);
        var kept = _queue.Take(_index ?? 0).Count(entry => !Is(entry, import));
        var rest = _queue.Where(entry => !Is(entry, import)).ToList();
        if (!wasCurrent)
        {
            _queue.Clear();
            _queue.AddRange(rest);
            if (_index != null) _index = kept;
            Changed?.Invoke();
            return;
        }
        // Nothing is saved for the deleted file.
        if (rest.Count > 0)
        {
            Open(Math.Min(kept, rest.Count - 1), rest, saveCurrent: false, autoplay: false);
            return;
        }
        CancelPendingLoad();
        ++_loadGeneration;
        _queue.Clear();
        _index = null;
        Spans = [];
        Reader = null;
        ErrorMessage = null;
        Stop = null;
        IsLoading = IsTimingLoading = false;
        _player?.Clear();
        Changed?.Invoke();
    }

    // Queue

    /// <summary>Plays <paramref name="items"/> from <paramref name="start"/>, resuming at <paramref name="positionMs"/> when given.</summary>
    public void Play(IReadOnlyList<QueueItem> items, int start = 0, long positionMs = 0) =>
        Open(start, items.Select(i => new QueueEntry(i)).ToList(), positionMs);

    internal void OpenSession(Catalog catalog, Session session, bool autoplay)
    {
        if (catalog.Item(session.Recording) is not { } item) return;
        // An import belongs to no edition: it resumes alone.
        var queue = item.Import != null ? [item] : catalog.Queue(item.Edition);
        var start = queue.FindIndex(q => q.Chapter.Id == item.Chapter.Id);
        Open(start, queue.Select(q => new QueueEntry(q)).ToList(),
            session.ResumePositionMs(item.Edition.Revision), autoplay: autoplay);
    }

    /// <summary>Opens a session's surah at launch, paused, in the queue it was played from.</summary>
    internal void Restore(Catalog catalog, Session session)
    {
        if (_history?.RestoredQueue(session.Recording) is not { } saved || catalog.Item(session.Recording) is not { } item)
        {
            OpenSession(catalog, session, autoplay: false);
            return;
        }
        // Surahs that left the catalog drop out around the restored one.
        var before = saved.Recordings.Take(saved.Index).Select(catalog.Item).OfType<QueueItem>().ToList();
        var after = saved.Recordings.Skip(saved.Index + 1).Select(catalog.Item).OfType<QueueItem>();
        Open(before.Count, before.Append(item).Concat(after).Select(q => new QueueEntry(q)).ToList(),
            session.ResumePositionMs(item.Edition.Revision), autoplay: false);
    }

    /// <summary>Resumes a session in its recording's queue, from its latest saved position.</summary>
    public void Resume(Catalog catalog, Session session)
    {
        if (IsCurrent(session.Recording)) { _player?.Play(); return; }
        var latest = _history?.Sessions.FirstOrDefault(s => s.Recording.SameTrack(session.Recording)) ?? session;
        OpenSession(catalog, latest, autoplay: true);
    }

    public void Retry()
    {
        // From where the surah stopped, or where it was asked to start if it never did.
        if (_index is int i) Open(i, positionMs: PositionMs > 0 ? PositionMs : _requestedMs);
    }

    /// <summary>Plays without a connection: saved in the listed version, or a saved copy opened from Downloads.</summary>
    private bool IsSaved(QueueItem item) => item.Import != null ||
        Downloads is { } downloads && (item.PlaysSavedCopy ? downloads.Saved.ContainsKey(item.Recording.Key) : downloads.IsSaved(item.Recording.Key));

    /// <summary>
    /// A surah that isn't saved couldn't be reached: the queue waits at it. False for a saved one,
    /// whose failure is the file's and not the connection's.
    /// </summary>
    private bool StopOffline(QueueItem item)
    {
        if (Downloads == null || IsSaved(item)) return false;
        Stop = new OfflineStop(item.Chapter.DisplayName, _queue.Count(e => IsSaved(e.Item)), _queue.Count, Downloads.IsOffline);
        return true;
    }

    /// <summary>Moves past the surah the queue stopped at. At the end of the queue there is nothing to move to.</summary>
    public void Skip() => Advance();

    /// <summary>Keeps only what plays without a connection, in the queue's order, and plays from where it stopped.</summary>
    public void PlayDownloaded()
    {
        if (_index is not int index) return;
        var kept = _queue.Select((entry, position) => (entry, position)).Where(e => IsSaved(e.entry.Item)).ToList();
        if (kept.Count == 0) return;
        var start = kept.FindIndex(e => e.position > index);
        Open(Math.Max(start, 0), kept.Select(e => e.entry).ToList());
    }

    public void Enqueue(QueueItem item, bool next = false)
    {
        _queue.Insert(next ? UpcomingStart : _queue.Count, new QueueEntry(item));
        Changed?.Invoke();
    }

    public void PlayQueued(Guid id)
    {
        var position = _queue.FindIndex(UpcomingStart, e => e.Id == id);
        if (position >= 0) Open(position);
    }

    public void PlayPlayed(Guid id)
    {
        var count = Math.Min(_index ?? 0, _queue.Count);
        if (count <= 0) return;
        var position = _queue.FindIndex(0, count, e => e.Id == id);
        if (position >= 0) Open(position);
    }

    /// <summary>Moves an upcoming entry to <paramref name="target"/>'s place.</summary>
    public void MoveQueued(Guid id, Guid target)
    {
        if (id == target) return;
        var source = _queue.FindIndex(UpcomingStart, e => e.Id == id);
        var destination = _queue.FindIndex(UpcomingStart, e => e.Id == target);
        if (source < 0 || destination < 0) return;
        var entry = _queue[source];
        _queue.RemoveAt(source);
        _queue.Insert(destination, entry);
        Changed?.Invoke();
    }

    /// <summary>Sets the upcoming order after a drag; the entries must be the same set.</summary>
    public void ReorderUpcoming(IReadOnlyList<Guid> order)
    {
        var upcoming = _queue.Skip(UpcomingStart).ToDictionary(e => e.Id);
        if (order.Count != upcoming.Count || !order.All(upcoming.ContainsKey)) return;
        _queue.RemoveRange(UpcomingStart, upcoming.Count);
        _queue.AddRange(order.Select(id => upcoming[id]));
        Changed?.Invoke();
    }

    public void RemoveQueued(Guid id)
    {
        var position = _queue.FindIndex(UpcomingStart, e => e.Id == id);
        if (position < 0) return;
        _queue.RemoveAt(position);
        Changed?.Invoke();
    }

    public void ClearUpcoming()
    {
        _queue.RemoveRange(UpcomingStart, _queue.Count - UpcomingStart);
        Changed?.Invoke();
    }

    /// <summary>Saves where the current surah stopped, then loads <paramref name="newIndex"/>.</summary>
    private void Open(int newIndex, List<QueueEntry>? items = null, long positionMs = 0, bool saveCurrent = true, bool autoplay = true)
    {
        if (_disposed) return;
        var source = items ?? _queue;
        if (newIndex < 0 || newIndex >= source.Count) return;
        if (saveCurrent) SaveSession();
        CancelPendingLoad();
        var generation = ++_loadGeneration;
        _autoplayOnLoad = autoplay;
        _restoredPaused = !autoplay;
        _requestedMs = positionMs;
        _player?.Clear(notify: false);
        if (items != null)
        {
            _queue.Clear();
            _queue.AddRange(items);
        }
        _index = newIndex;
        Spans = [];
        Reader = null;
        _clock.Ayah = null;
        _clock.Recited = null;
        ErrorMessage = null;
        Stop = null;
        if (_getLibrary != null)
        {
            var cts = _loadCts = new CancellationTokenSource();
            IsLoading = true;
            IsTimingLoading = Current?.Edition.HasTiming == true;
            Changed?.Invoke();

            _ = LoadAsync(_queue[newIndex].Item, generation, positionMs, cts.Token);
        }
        else
        {
            IsLoading = false;
            IsTimingLoading = false;
            Changed?.Invoke();
        }
    }

    private void CancelPendingLoad()
    {
        if (_loadCts == null) return;
        try { _loadCts.Cancel(); }
        finally
        {
            _loadCts.Dispose();
            _loadCts = null;
        }
    }

    private async Task LoadAsync(QueueItem item, int generation, long positionMs, CancellationToken cancellation)
    {
        if (_getLibrary is not { } getLibrary || _player is not { } player) return;
        if (item.Import is { } import)
        {
            // The file itself: an import has no surah identity, timing or text.
            IsLoading = false;
            IsTimingLoading = false;
            if (Imports?.PlayableFile(import) is { } file && System.IO.File.Exists(file))
                player.Load(new Uri(file), new PlaybackMetadata(0, import.Title, item.Reciter.DisplayName, ""),
                    positionMs / 1000.0, autoplay: _autoplayOnLoad);
            else ErrorMessage = L.T("This import’s file is missing.");
            Changed?.Invoke();
            return;
        }
        try
        {
            var library = _library ??= await getLibrary(cancellation);
            // Downloads plays its saved copy whatever the catalog lists; other lists use a saved
            // copy only while it is the listed version, and stream otherwise.
            using var result = item.PlaysSavedCopy ? null : await library.SurahStreamAsync(item.Chapter.Id, item.Edition.Id, cancellation);
            using var saved = item.PlaysSavedCopy ? await library.SavedSurahAsync(item.Chapter.Id, item.Edition.Id, cancellation) : null;
            if (_disposed || generation != _loadGeneration || cancellation.IsCancellationRequested) return;
            using var failure = result?.Failure;
            using var streamed = result?.Track;
            var track = saved ?? streamed;
            var url = track == null ? null
                : Downloads != null ? Downloads.PlaybackUri(track.TrackUrl)
                : Uri.TryCreate(track.TrackUrl, UriKind.Absolute, out var remote) ? remote : null;
            if (track == null || url == null)
            {
                Diagnostics.Log($"Surah unavailable: {failure?.Code.ToString() ?? "no track"}");
                IsLoading = false;
                IsTimingLoading = false;
                if (failure is not { Code: QuranErrorCode.Network } || !StopOffline(item))
                    ErrorMessage = failure != null ? Text.Failure(failure.Code) : L.T("This surah can't be played right now.");
                Changed?.Invoke();
                return;
            }

            var trackTiming = track.Timing;
            AyahSpan[] initialSpans;
            if (trackTiming is { Count: > 0 })
            {
                initialSpans = await Task.Run(() => ConvertTiming(trackTiming));
                if (_disposed || generation != _loadGeneration || cancellation.IsCancellationRequested) return;
            }
            else
            {
                initialSpans = [];
            }

            Spans = initialSpans;
            Reader = ReadText(library.ReaderText(track));
            IsLoading = false;
            player.Load(url,
                new PlaybackMetadata(item.Chapter.Id, item.Chapter.DisplayName, item.Reciter.DisplayName, $"{item.Edition.RiwayahDisplayName} · {item.Edition.RecordingName}"),
                positionMs / 1000.0, autoplay: _autoplayOnLoad);
            IsTimingLoading = !HasTiming && item.Edition.HasTiming;
            if (HasTiming) ElapsedChanged();
            Changed?.Invoke();

            if (!HasTiming && item.Edition.HasTiming)
            {
                // Timing comes after the audio has started, so it never delays playback.
                AyahSpan[] fetchedSpans = [];
                try
                {
                    fetchedSpans = await Task.Run(async () =>
                    {
                        var fetched = await library.SurahTimingAsync(item.Chapter.Id, item.Edition.Id, cancellation).ConfigureAwait(false);
                        return ConvertTiming(fetched);
                    });
                }
                catch (Exception)
                {
                    // Untimed playback is the fallback.
                }
                if (_disposed || generation != _loadGeneration || cancellation.IsCancellationRequested) return;
                IsTimingLoading = false;
                if (fetchedSpans.Length > 0)
                {
                    Spans = fetchedSpans;
                    ElapsedChanged();
                }
                Changed?.Invoke();
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception error)
        {
            if (_disposed || generation != _loadGeneration) return;
            Diagnostics.Log($"Surah failed to load: {error.GetType().Name}");
            IsLoading = false;
            IsTimingLoading = false;
            if (!StopOffline(item)) ErrorMessage = L.T("Couldn't load this surah. Try again.");
            Changed?.Invoke();
        }
    }

    /// <summary>Copies the timing into immutable spans, then disposes the native handles at once.</summary>
    private static AyahSpan[] ConvertTiming(IReadOnlyList<VerseTiming>? timing)
    {
        if (timing == null || timing.Count == 0) return [];
        var spans = new AyahSpan[timing.Count];
        try
        {
            for (var i = 0; i < spans.Length; i++)
            {
                var segment = timing[i];
                spans[i] = new AyahSpan(segment.VerseNumber, segment.StartMs / 1000.0, segment.EndMs / 1000.0);
            }
        }
        finally
        {
            foreach (var handle in timing) handle.Dispose();
        }
        return spans;
    }

    /// <summary>Copies the surah's text into managed rows, then disposes the native handles at once.</summary>
    private static ReaderSurah? ReadText(ReaderText? text)
    {
        if (text == null) return null;
        using (text)
        {
            var verses = text.Verses;
            try
            {
                return new ReaderSurah(text.Basmalah, verses.Select(v => new ReaderAyah(v.Number, v.Text, v.Plain)).ToList());
            }
            finally
            {
                foreach (var verse in verses) verse.Dispose();
            }
        }
    }

    /// <summary>Continues to the next queued surah, or stops at the end of the queue.</summary>
    private void Advance(bool saveCurrent = true)
    {
        if (UpcomingStart < _queue.Count) Open(UpcomingStart, saveCurrent: saveCurrent);
    }

    // Transport

    public void TogglePlay()
    {
        if (Current == null) Advance();
        else if (ErrorMessage != null || _player?.State == PlaybackState.Failed) Retry();
        else _player?.Toggle();
    }

    /// <summary>The next surah in the queue; nothing at the end of the queue.</summary>
    public void NextSurah() => Advance();

    /// <summary>The previous surah early in this one, otherwise the start of this one; the core decides.</summary>
    public void PreviousSurah()
    {
        if (_index is int index && Text.Rules.PreviousSurahGoesBack(PositionMs, index)) Open(index - 1);
        else _player?.Restart();
    }

    /// <summary>The start of the next āyah; nothing after the last, so it stays in this surah.</summary>
    public void NextAyah()
    {
        if (_player is { } player && HasTiming && Current is { } item &&
            _library?.NextAyahStartMs(item.Edition.Id, item.Chapter.Id, PositionMs) is long ms) player.Seek(ms / 1000.0);
    }

    /// <summary>The start of the previous āyah, or the start of the surah from the first.</summary>
    public void PreviousAyah()
    {
        if (_player is { } player && HasTiming && Current is { } item &&
            _library?.PreviousAyahStartMs(item.Edition.Id, item.Chapter.Id, PositionMs) is long ms) player.Seek(ms / 1000.0);
    }

    public void SeekToFraction(double fraction)
    {
        if (_player is { Duration: > 0 } player) player.Seek(fraction * player.Duration);
    }

    // History

    private void ElapsedChanged()
    {
        if (_disposed || _player is not { } player) return;
        var item = HasTiming ? Current : null;
        _clock.Ayah = item != null ? _library?.AyahAt(item.Edition.Id, item.Chapter.Id, PositionMs) : null;
        _clock.Recited = item != null ? _library?.RecitedAyahAt(item.Edition.Id, item.Chapter.Id, PositionMs) : null;
        if (player.IsPlaying && Text.Rules.PeriodicSaveDue((long)(DateTime.Now - _lastSaved).TotalMilliseconds)) SaveSession();
    }

    public void SaveSession()
    {
        if (_disposed || _restoredPaused || _history is not { } history || Current is not QueueItem item ||
            !Text.Rules.RecordsSession(PositionMs, DurationMs)) return;
        _lastSaved = DateTime.Now;
        history.Record(item.Recording, PositionMs, DurationMs, Ayah);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _loadGeneration++;
        CancelPendingLoad();
        if (_player is { } player)
        {
            player.Clock.Tick -= ElapsedChanged;
            player.Changed -= OnPlayerChanged;
            player.Finished -= OnPlayerFinished;
            player.NextRequested -= NextSurah;
            player.PreviousRequested -= PreviousSurah;
            player.Sleeping -= OnSleeping;
        }
        Changed -= OnChanged;
        Spans = [];
    }
}
