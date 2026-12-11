using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Tilawa.Core.Api;
using TilawaWindows.Core;

namespace TilawaWindows.Playback;

/// <summary>
/// The queue the player works through and the surah it holds. Lives for the whole app
/// session, so playback survives every navigation.
/// </summary>
public sealed class NowPlaying : IDisposable
{
    private readonly Func<CancellationToken, Task<QuranLibrary>> _getLibrary;
    private readonly ListeningHistory _history;
    private readonly List<QueueEntry> _queue = [];
    private QuranLibrary? _library;
    private int? _index;
    private CancellationTokenSource? _loadCts;
    private int _loadGeneration;
    private DateTime _lastSaved = DateTime.MinValue;
    private bool _disposed;

    public NowPlaying(Func<CancellationToken, Task<QuranLibrary>> getLibrary, PlaybackController player, ListeningHistory history)
    {
        _getLibrary = getLibrary;
        Player = player;
        _history = history;

        player.Clock.Tick += ElapsedChanged;
        // A pause and the end of a surah are natural resume points.
        player.Changed += OnPlayerChanged;
        player.Finished += OnPlayerFinished;
        player.NextRequested += Next;
        player.PreviousRequested += Previous;
    }

    private void OnPlayerChanged()
    {
        if (!_disposed && Player.State is PlaybackState.Paused or PlaybackState.Ended) SaveSession();
    }

    private void OnPlayerFinished() => Advance(saveCurrent: false);

    public PlaybackController Player { get; }

    /// <summary>The ayah start times of the current surah; empty when untimed.</summary>
    public long[] TimingStarts { get; private set; } = [];
    public bool IsLoading { get; private set; }
    public string? ErrorMessage { get; private set; }

    /// <summary>The queue, current surah, timing, loading or error changed.</summary>
    public event Action? Changed;

    public QueueItem? Current => _index is int i && i < _queue.Count ? _queue[i].Item : null;

    public IReadOnlyList<QueueEntry> Upcoming => _queue.Skip((_index ?? -1) + 1).ToList();

    private int UpcomingStart => (_index ?? -1) + 1;

    public bool CanPlay => _queue.Count > 0;

    /// <summary>The ayah at the media position; only a timed recording has one.</summary>
    public int? Ayah => Player.Clock.Ayah;

    public bool HasTiming => TimingStarts.Length > 0;

    public double Progress => Player.Duration > 0 ? Math.Clamp(Player.Elapsed / Player.Duration, 0, 1) : 0;

    public bool IsCurrent(Recording recording) => Current?.Recording.SameTrack(recording) ?? false;

    // Queue

    /// <summary>Plays <paramref name="items"/> from <paramref name="start"/>, resuming at <paramref name="positionMs"/> when given.</summary>
    public void Play(IReadOnlyList<QueueItem> items, int start = 0, long positionMs = 0) =>
        Open(start, items.Select(i => new QueueEntry(i)).ToList(), positionMs);

    public void Shuffle(IReadOnlyList<QueueItem> items)
    {
        // shortcut: system shuffle; P0 still has to define the shuffle rule.
        var shuffled = items.ToArray();
        Random.Shared.Shuffle(shuffled);
        Play(shuffled);
    }

    public void Retry()
    {
        if (_index is int i) Open(i);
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
    private void Open(int newIndex, List<QueueEntry>? items = null, long positionMs = 0, bool saveCurrent = true)
    {
        if (_disposed) return;
        var source = items ?? _queue;
        if (newIndex < 0 || newIndex >= source.Count) return;
        if (saveCurrent) SaveSession();
        CancelPendingLoad();
        var generation = ++_loadGeneration;
        var cts = _loadCts = new CancellationTokenSource();
        Player.Clear(notify: false);
        if (items != null)
        {
            _queue.Clear();
            _queue.AddRange(items);
        }
        _index = newIndex;
        TimingStarts = [];
        Player.Clock.Ayah = null;
        ErrorMessage = null;
        IsLoading = true;
        Changed?.Invoke();

        _ = LoadAsync(_queue[newIndex].Item, generation, positionMs, cts.Token);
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
        try
        {
            var library = _library ??= await _getLibrary(cancellation);
            using var result = await library.SurahStreamAsync(item.Chapter.Id, item.Edition.Id, cancellation);
            if (_disposed || generation != _loadGeneration || cancellation.IsCancellationRequested) return;
            IsLoading = false;
            using var failure = result.Failure;
            using var track = result.Track;
            if (track == null || !Uri.TryCreate(track.TrackUrl, UriKind.Absolute, out var url))
            {
                Diagnostics.Log($"Surah unavailable: {failure?.Code.ToString() ?? "no track"}");
                ErrorMessage = failure != null ? Text.Failure(failure.Code) : L.T("This surah can't be played right now.");

                Changed?.Invoke();
                return;
            }
            SetTiming(track.Timing);
            Player.Load(url,
                new PlaybackMetadata(item.Chapter.Id, item.Chapter.DisplayName, item.Reciter.DisplayName, $"{item.Edition.RiwayahDisplayName} · {item.Edition.RecordingName}"),
                positionMs / 1000.0, autoplay: true);
            Changed?.Invoke();

            if (!HasTiming && item.Edition.HasTiming)
            {
                // Timing comes after the audio has started, so it never delays playback.
                IReadOnlyList<VerseTiming> fetched;
                try { fetched = await library.SurahTimingAsync(item.Chapter.Id, item.Edition.Id, cancellation); }
                catch (Exception) { return; } // Untimed playback is the fallback.
                if (_disposed || generation != _loadGeneration || cancellation.IsCancellationRequested || fetched.Count == 0)
                {
                    foreach (var timing in fetched) timing.Dispose();
                    return;
                }
                SetTiming(fetched);
                ElapsedChanged();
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
            ErrorMessage = L.T("Couldn't load this surah. Try again.");
            Changed?.Invoke();
        }
    }

    private void SetTiming(IReadOnlyList<VerseTiming>? timing)
    {
        if (timing is not { Count: > 0 })
        {
            TimingStarts = [];
            return;
        }
        var starts = new long[timing.Count];
        try
        {
            for (var i = 0; i < timing.Count; i++) starts[i] = timing[i].StartMs;
        }
        finally
        {
            // Shared core holds the validated timing in its lock-free cache; dispose FFI handles at once.
            foreach (var handle in timing) handle.Dispose();
        }
        TimingStarts = starts;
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
        else if (ErrorMessage != null || Player.State == PlaybackState.Failed) Retry();
        else Player.Toggle();
    }

    /// <summary>The next ayah in a timed surah, otherwise the next surah.</summary>
    public void Next()
    {
        var targetMs = (long)(Player.Elapsed * 1000) + 51;
        var starts = TimingStarts;
        var idx = Array.BinarySearch(starts, targetMs);
        if (idx < 0) idx = ~idx;
        if (idx < starts.Length) Player.Seek(starts[idx] / 1000.0);
        else Advance();
    }

    /// <summary>The start of this ayah, the previous ayah, or the previous surah.</summary>
    public void Previous()
    {
        var elapsedMs = (long)(Player.Elapsed * 1000);
        var starts = TimingStarts;
        var idx = Array.BinarySearch(starts, elapsedMs);
        var currentIndex = idx >= 0 ? idx : (~idx) - 1;
        if (currentIndex >= 0)
        {
            if (elapsedMs - starts[currentIndex] > 2000)
            {
                Player.Seek(starts[currentIndex] / 1000.0);
                return;
            }
            if (currentIndex > 0)
            {
                Player.Seek(starts[currentIndex - 1] / 1000.0);
                return;
            }
        }
        else if (Player.Elapsed > 2)
        {
            Player.Restart();
            return;
        }
        if (_index is int index && index > 0) Open(index - 1);
        else Player.Restart();
    }

    public void SeekToFraction(double fraction)
    {
        if (Player.Duration > 0) Player.Seek(fraction * Player.Duration);
    }

    // History

    private void ElapsedChanged()
    {
        if (_disposed) return;
        int? number = null;
        if (HasTiming && Current is { } item && _library is { } library &&
            library.AyahAt(item.Edition.Id, item.Chapter.Id, (long)(Player.Elapsed * 1000)) is int verse && verse > 0)
        {
            number = verse;
        }
        Player.Clock.Ayah = number;
        if (Player.IsPlaying && DateTime.Now - _lastSaved > TimeSpan.FromSeconds(10)) SaveSession();
    }

    public void SaveSession()
    {
        if (_disposed || Current is not QueueItem item || Player.Duration <= 0 || Player.Elapsed <= 1) return;
        _lastSaved = DateTime.Now;
        _history.Record(item.Recording, (long)(Player.Elapsed * 1000), (long)(Player.Duration * 1000), Ayah);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _loadGeneration++;
        CancelPendingLoad();
        Player.Clock.Tick -= ElapsedChanged;
        Player.Changed -= OnPlayerChanged;
        Player.Finished -= OnPlayerFinished;
        Player.NextRequested -= Next;
        Player.PreviousRequested -= Previous;
        TimingStarts = [];
    }
}
