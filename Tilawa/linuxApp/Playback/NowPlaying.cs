using System.Diagnostics;
using Tilawa.Core.Api;

namespace Tilawa.Linux;

/// <summary>One timing segment of the surah, which the āyah lens draws. Āyah 0 is an unlabeled region.</summary>
internal readonly record struct AyahSpan(int Ayah, long StartMs, long EndMs);

/// <summary>
/// The queue the player works through, the surah it holds and its listening session. Lives for the whole app
/// session, so playback survives every navigation. It opens each surah's stream and timing through the shared core,
/// follows the shared transport rules and leaves the engine to <see cref="Player"/>.
/// </summary>
internal sealed class NowPlaying : IDisposable
{
    private readonly QuranLibrary core;
    private readonly ListeningHistory history;
    private readonly bool loadAudio;
    private readonly List<QueueEntry> queue = [];
    private CancellationTokenSource? request;
    private int index = -1;
    private AyahSpan[] timing = [];
    // A session restored paused is not saved until it plays, so opening Tilawa never reorders History.
    private bool restoredPaused;
    private bool repeatsSurah;
    private long lastSaved;
    private PlaybackState observed;
    private bool disposed;
    private Guid[] savedQueue = [];
    private int savedIndex = -1;

    /// <param name="loadAudio">False in tests: the queue works without streams or GStreamer.</param>
    public NowPlaying(QuranLibrary core, ListeningHistory history, bool loadAudio = true)
    {
        this.core = core;
        this.history = history;
        this.loadAudio = loadAudio;
        Player.Changed += PlayerChanged;
        Player.Tick += ClockTick;
        Player.Seeked += PlayerSeeked;
        Player.Finished += Finish;
        Player.Sleeping += Pause;
        Changed += SaveQueueIfChanged;
    }

    /// <summary>Saves the queue when its surahs or place change, so a relaunch restores it rather than the whole edition.</summary>
    private void SaveQueueIfChanged()
    {
        if (index == savedIndex && queue.Select(entry => entry.Id).SequenceEqual(savedQueue)) return;
        savedIndex = index;
        savedQueue = queue.Select(entry => entry.Id).ToArray();
        history.SaveQueue(queue.Select(entry => entry.Item.Recording).ToArray(), index);
    }

    public PlaybackController Player { get; } = new();

    /// <summary>Plays the surah again when it ends instead of moving on. Next, Previous and the queue still move freely. Off at each launch.</summary>
    public bool RepeatsSurah
    {
        get => repeatsSurah;
        set
        {
            if (repeatsSurah == value) return;
            repeatsSurah = value;
            Changed?.Invoke();
        }
    }
    /// <summary>The queue, timing or player state changed.</summary>
    public event Action? Changed;
    /// <summary>The position or āyah moved.</summary>
    public event Action? ClockChanged;
    public event Action<long>? Seeked;
    public int? Ayah { get; private set; }
    /// <summary>The āyah whose recitation started last, for the reader. It lasts through the silence after an āyah.</summary>
    public int? Recited { get; private set; }
    /// <summary>The surah's timing; empty while it loads and for an untimed recording.</summary>
    public IReadOnlyList<AyahSpan> Timing => timing;
    public bool HasTiming => timing.Length > 0;
    /// <summary>A timed recording's timing is on its way, so the bar keeps room for the lens.</summary>
    public bool TimingLoading { get; private set; }
    /// <summary>The surah's text for the reader. Null while it loads and for a recording the core has no verified text for.</summary>
    public ReaderSurah? Reader { get; private set; }
    public QueueEntry? Current => index >= 0 ? queue[index] : null;
    public IEnumerable<QueueEntry> Played => index > 0 ? queue.Take(index) : [];
    public IEnumerable<QueueEntry> Upcoming => queue.Skip(index + 1);
    public bool CanPlay => Current != null || queue.Count > 0;
    /// <summary>The queued surahs either side of the current one, which the bar can name.</summary>
    public QueueEntry? PreviousEntry => index > 0 ? queue[index - 1] : null;
    public QueueEntry? NextEntry => index + 1 < queue.Count ? queue[index + 1] : null;
    public bool CanPreviousSurah => Current != null;
    public bool CanNextSurah => NextEntry != null;

    public bool IsCurrent(Recording recording) => Current?.Item.Recording.Key == recording.Key;

    /// <summary>Replaces the queue and opens <paramref name="start"/>; a restored session passes its position and no autoplay.</summary>
    public void Play(IEnumerable<QueueItem> items, int start = 0, long position = 0, bool autoplay = true)
    {
        var entries = items.Select(item => new QueueEntry(item)).ToArray();
        if (start < 0 || start >= entries.Length) return;
        Save();
        queue.Clear();
        queue.AddRange(entries);
        Open(start, position, save: false, autoplay: autoplay);
    }

    public void Enqueue(QueueItem item, bool next)
    {
        queue.Insert(next ? index + 1 : queue.Count, new(item));
        Changed?.Invoke();
    }

    public void PlayPlayed(Guid id)
    {
        var target = IndexOfPlayed(id);
        if (target >= 0) Open(target);
    }

    public void PlayQueued(Guid id)
    {
        var target = IndexOfUpcoming(id);
        if (target >= 0) Open(target);
    }

    public void MoveQueued(Guid id, Guid target)
    {
        var from = IndexOfUpcoming(id);
        var to = IndexOfUpcoming(target);
        if (from < 0 || to < 0 || from == to) return;
        var entry = queue[from];
        queue.RemoveAt(from);
        queue.Insert(to, entry);
        Changed?.Invoke();
    }

    public void RemoveQueued(Guid id)
    {
        var position = IndexOfUpcoming(id);
        if (position < 0) return;
        queue.RemoveAt(position);
        Changed?.Invoke();
    }

    public void ClearUpcoming()
    {
        queue.RemoveRange(index + 1, queue.Count - index - 1);
        Changed?.Invoke();
    }

    private int IndexOfPlayed(Guid id) => index > 0 ? queue.FindIndex(0, index, entry => entry.Id == id) : -1;
    private int IndexOfUpcoming(Guid id) => queue.FindIndex(index + 1, entry => entry.Id == id);

    public void Toggle()
    {
        if (Player.WantsPlayback) Pause();
        else Play();
    }

    /// <summary>Plays or resumes; after the end it starts the queue again, and after a failure it retries.</summary>
    public void Play()
    {
        if (index < 0 || Player.State == PlaybackState.Ended)
        {
            if (queue.Count > 0) Open(Math.Max(0, index));
            return;
        }
        if (Player.State == PlaybackState.Failed)
        {
            if (Player.Retryable) Open(index, Player.ResumePosition);
            return;
        }
        Player.Play();
    }

    public void Pause()
    {
        Player.Pause();
        Save();
    }

    public void Stop()
    {
        Save();
        CancelLoad();
        index = -1;
        queue.Clear();
        ClearTiming();
        Reader = null;
        Player.Clear();
    }

    /// <summary>The next surah in the queue; nothing at the end of the queue.</summary>
    public void NextSurah()
    {
        if (CanNextSurah) Open(index + 1);
    }

    /// <summary>The previous surah near this one's start, otherwise the start of this surah.</summary>
    public void PreviousSurah()
    {
        if (Text.Rules.PreviousSurahGoesBack(Player.Position, index)) Open(index - 1);
        else Player.Seek(0);
    }

    /// <summary>The start of the next āyah. The last stays in this surah.</summary>
    public void NextAyah()
    {
        if (HasTiming && Current is { Item: var item }
            && core.NextAyahStartMs(item.Edition.Key.Id, item.Chapter.Id, Player.Position) is { } start)
            Player.Seek(start);
    }

    /// <summary>The start of the previous āyah, or the start of the surah from the first.</summary>
    public void PreviousAyah()
    {
        if (HasTiming && Current is { Item: var item }
            && core.PreviousAyahStartMs(item.Edition.Key.Id, item.Chapter.Id, Player.Position) is { } start)
            Player.Seek(start);
    }

    private void Open(int target, long position = 0, bool save = true, bool autoplay = true)
    {
        if (save) Save();
        CancelLoad();
        index = target;
        lastSaved = Stopwatch.GetTimestamp();
        restoredPaused = !autoplay;
        ClearTiming();
        Reader = null;
        TimingLoading = queue[index].Item.Edition.Timed;
        Player.Prepare(position, autoplay);
        request = new CancellationTokenSource();
        if (loadAudio) _ = Load(queue[index].Item, request.Token);
    }

    private async Task Load(QueueItem item, CancellationToken token)
    {
        try
        {
            var (url, error, retryable, reader) = await Stream(item, token);
            if (token.IsCancellationRequested) return;
            Reader = reader;
            if (reader != null) Changed?.Invoke();
            if (url == null)
            {
                Diagnostics.Log($"Surah unavailable: {error}");
                Player.Fail(error ?? L.T("This surah could not be loaded."), retryable);
                return;
            }
            if (!Player.Load(url)) return;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        catch (Exception error)
        {
            if (!token.IsCancellationRequested)
            {
                Console.Error.WriteLine(error);
                Player.Fail(L.T("This surah could not be opened. Check your connection and try again."), true);
            }
            return;
        }

        await LoadTiming(item, token);
    }

    private async Task<(string? Url, string? Error, bool Retryable, ReaderSurah? Reader)> Stream(QueueItem item, CancellationToken token)
    {
        using var result = await core.SurahStreamAsync(item.Chapter.Id, item.Edition.Key.Id, token);
        using var stream = result.Track;
        using var failure = result.Failure;
        using var surah = stream == null ? null : core.ReaderText(stream);
        var reader = surah == null ? null
            : new ReaderSurah(surah.Basmalah, CoreValues.Copy(surah.Verses, verse => new ReaderAyah(verse.Number, verse.Text, verse.Plain)));
        return (stream?.TrackUrl, failure == null ? null : Text.Failure(failure.Code), failure?.Retryable ?? true, reader);
    }

    private async Task LoadTiming(QueueItem item, CancellationToken token)
    {
        if (!item.Edition.Timed) return;
        try
        {
            // The core validated and ordered the timing and keeps it for AyahAt and the āyah seeks.
            var spans = CoreValues.Copy(await core.SurahTimingAsync(item.Chapter.Id, item.Edition.Key.Id, token),
                mark => new AyahSpan(mark.VerseNumber, mark.StartMs, mark.EndMs));
            if (token.IsCancellationRequested) return;
            timing = spans;
            UpdateAyah();
            Changed?.Invoke();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) { Console.Error.WriteLine(error); }
        finally { if (!token.IsCancellationRequested) { TimingLoading = false; Changed?.Invoke(); } }
    }

    private void UpdateAyah()
    {
        var item = HasTiming ? Current?.Item : null;
        Ayah = item != null ? core.AyahAt(item.Edition.Key.Id, item.Chapter.Id, Player.Position) : null;
        Recited = item != null ? core.RecitedAyahAt(item.Edition.Key.Id, item.Chapter.Id, Player.Position) : null;
    }

    private void ClearTiming()
    {
        timing = [];
        Ayah = null;
        Recited = null;
        TimingLoading = false;
    }

    private void PlayerChanged()
    {
        if (Player.State != observed)
        {
            observed = Player.State;
            switch (observed)
            {
                case PlaybackState.Playing:
                    restoredPaused = false;
                    break;
                case PlaybackState.Paused or PlaybackState.Interrupted:
                    Save();
                    break;
                case PlaybackState.Failed:
                    Save();
                    CancelLoad();
                    ClearTiming();
                    break;
            }
        }
        Changed?.Invoke();
        ClockChanged?.Invoke();
    }

    private void ClockTick()
    {
        UpdateAyah();
        if (Text.Rules.PeriodicSaveDue((long)Stopwatch.GetElapsedTime(lastSaved).TotalMilliseconds)) Save();
        ClockChanged?.Invoke();
    }

    private void PlayerSeeked(long position)
    {
        UpdateAyah();
        ClockChanged?.Invoke();
        Seeked?.Invoke(position);
    }

    /// <summary>The surah ended: with Repeat Surah on it plays again from the top, otherwise the queue moves on.</summary>
    internal void Finish()
    {
        if (!RepeatsSurah) { Advance(); return; }
        Save();
        Player.Seek(0);
        Player.Play();
    }

    /// <summary>The next surah plays, or the queue holds at its end.</summary>
    private void Advance()
    {
        Save();
        if (index + 1 < queue.Count) Open(index + 1, save: false);
        else Player.End();
    }

    private void Save()
    {
        if (restoredPaused || Current is not { } entry || !Text.Rules.RecordsSession(Player.Position, Player.Duration)) return;
        lastSaved = Stopwatch.GetTimestamp();
        try { history.SaveSession(entry.Item.Recording, Player.Position, Player.Duration, Ayah); }
        catch (Exception error) { Console.Error.WriteLine(error); }
    }

    private void CancelLoad()
    {
        request?.Cancel();
        request?.Dispose();
        request = null;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Save();
        CancelLoad();
        Player.Dispose();
    }
}
