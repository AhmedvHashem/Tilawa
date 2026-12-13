using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Tilawa.Linux;

internal enum PlaybackState { Idle, Preparing, Buffering, Playing, Paused, Interrupted, Ended, Failed }
internal sealed record QueueEntry(Guid Id, Track Track)
{
    public QueueEntry(Track track) : this(Guid.NewGuid(), track) { }
}

internal sealed class Playback : IDisposable
{
    private readonly Library library;
    private readonly bool loadAudio;
    private readonly List<QueueEntry> queue = [];
    private uint timer;
    private bool inClockTick;
    private CancellationTokenSource? request;
    private int index = -1;
    private long resumeAt;
    private bool prepared;
    private bool playRequested;
    private long lastSaved;
    private double volume = 1;
    private bool disposed;

    private const long NanosecondsPerMillisecond = 1_000_000;
    private static readonly int MessageSrcOffset = (int)Marshal.OffsetOf<Gst.Internal.MessageData>("Src");
    private Gst.Element? pipeline;
    private Gst.Bus? bus;
    private uint busWatch;
    private bool buffering;
    private bool interrupted;
    private long activityAt;
    private FirstAudio? firstAudio;
    internal readonly record struct TimingSegment(int Verse, long StartMs, long EndMs);
    private TimingSegment[] timingSegments = [];
    private Gio.DBusProxy? login;

    public Playback(Library library, bool loadAudio = true)
    {
        this.library = library;
        this.loadAudio = loadAudio;
        // The system bus is not needed to start, so it waits for the first idle moment.
        GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_LOW, () => { WatchSleep(); return false; });
    }

    public event Action? Changed;
    public event Action? ClockChanged;
    public event Action<long>? Seeked;
    public PlaybackState State { get; private set; }
    public string? Error { get; private set; }
    public bool Retryable { get; private set; }
    public long Position { get; private set; }
    public long Duration { get; private set; }
    public int? Ayah { get; private set; }
    public long[] TimingStarts { get; private set; } = [];
    public QueueEntry? Current => index >= 0 ? queue[index] : null;
    public IEnumerable<QueueEntry> Played => index > 0 ? queue.Take(index) : [];
    public IEnumerable<QueueEntry> Upcoming => queue.Skip(index + 1);
    public bool CanPlay => Current != null || queue.Count > 0;
    public bool CanSeek => prepared && Duration > 0 && State != PlaybackState.Failed;
    /// <summary>The queued surahs either side of the current one, which the bar can name.</summary>
    public QueueEntry? PreviousEntry => index > 0 ? queue[index - 1] : null;
    public QueueEntry? NextEntry => index + 1 < queue.Count ? queue[index + 1] : null;
    public bool CanPreviousSurah => Current != null;
    public bool CanNextSurah => NextEntry != null;
    public bool HasTiming => timingSegments.Length > 0;
    public IReadOnlyList<TimingSegment> Timing => timingSegments;
    private long? pendingSeek;
    private long pendingSeekAt;
    public bool WantsPlayback => playRequested;
    public bool TimingLoading { get; private set; }
    public double Volume
    {
        get => volume;
        set
        {
            var adjusted = Math.Clamp(value, 0, 1);
            if (volume == adjusted) return;
            volume = adjusted;
            ApplyVolume();
            Changed?.Invoke();
        }
    }

    public bool IsCurrent(Recording recording) => Current?.Track.Recording.Key == recording.Key;

    public void PlayTracks(IEnumerable<Track> tracks, int start = 0, long position = 0)
    {
        var entries = tracks.Select(track => new QueueEntry(track)).ToArray();
        if (start < 0 || start >= entries.Length) return;
        Save();
        queue.Clear();
        queue.AddRange(entries);
        Open(start, position, save: false);
    }

    public void Shuffle(IEnumerable<Track> tracks)
    {
        var items = tracks.ToArray();
        var order = Names.Rules.ShuffleOrder(items.Length, Random.Shared.Next());
        PlayTracks(order.Select(index => items[index]));
    }

    public void Enqueue(Track track, bool next)
    {
        queue.Insert(next ? index + 1 : queue.Count, new(track));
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
        if (playRequested) Pause();
        else Play();
    }

    public void Play()
    {
        if (index < 0 || State == PlaybackState.Ended)
        {
            if (queue.Count > 0) Open(Math.Max(0, index));
            return;
        }
        if (State == PlaybackState.Failed)
        {
            if (Retryable) Open(index, Math.Max(Position, resumeAt));
            return;
        }
        playRequested = true;
        ApplyPlaybackRequest();
        Changed?.Invoke();
    }

    public void Pause()
    {
        playRequested = false;
        // A load paused before its first audio, as before sleep, is not a time to first audio.
        firstAudio = null;
        ApplyPlaybackRequest();
        Save();
        Changed?.Invoke();
    }

    public void Stop()
    {
        Save();
        CancelLoad();
        ResetPipeline();
        playRequested = false;
        index = -1;
        queue.Clear();
        Position = Duration = 0;
        SetState(PlaybackState.Idle);
    }

    /// <summary>The next surah in the queue; nothing at the end of the queue.</summary>
    public void NextSurah()
    {
        if (CanNextSurah) Open(index + 1);
    }

    /// <summary>The start of this surah, or the previous surah within its first three seconds.</summary>
    public void PreviousSurah()
    {
        if (Position <= 3_000 && index > 0) Open(index - 1);
        else Seek(0);
    }

    /// <summary>The start of the next āyah. The last stays in this surah.</summary>
    public void NextAyah()
    {
        if (!HasTiming) return;
        var next = SegmentAt(timingSegments, Position) + 1;
        if (next < timingSegments.Length) Seek(timingSegments[next].StartMs);
    }

    /// <summary>The start of the previous āyah, or the start of the surah from the first.</summary>
    public void PreviousAyah()
    {
        if (!HasTiming) return;
        var current = SegmentAt(timingSegments, Position);
        Seek(current > 0 ? timingSegments[current - 1].StartMs : 0);
    }

    /// <summary>The last segment to have started by <paramref name="position"/>, or -1. The 50 ms margin keeps a seek to a segment's start inside it.</summary>
    internal static int SegmentAt(TimingSegment[] segments, long position)
    {
        var low = 0;
        var high = segments.Length;
        while (low < high)
        {
            var mid = low + ((high - low) >> 1);
            if (segments[mid].StartMs <= position + 50) low = mid + 1;
            else high = mid;
        }
        return low - 1;
    }

    private void WatchSleep()
    {
        if (disposed) return;
        try
        {
            login = Gio.DBusProxy.NewForBusSync(Gio.BusType.System,
                Gio.DBusProxyFlags.DoNotLoadProperties | Gio.DBusProxyFlags.DoNotAutoStart, null,
                "org.freedesktop.login1", "/org/freedesktop/login1", "org.freedesktop.login1.Manager", null);
            login.OnGSignal += OnLoginSignal;
        }
        catch (Exception error) { Diagnostics.Log($"Sleep notifications are unavailable: {error.Message}"); }
    }

    // ponytail: no logind delay inhibitor, so a very fast suspend can beat the pause and it lands on wake; take a delay lock if audio is heard on waking.
    private void OnLoginSignal(Gio.DBusProxy _, Gio.DBusProxy.GSignalSignalArgs args)
    {
        if (args.SignalName != "PrepareForSleep" || args.Parameters == null) return;
        using var starting = args.Parameters.GetChildValue(0);
        // Pausing before sleep also keeps a surah still loading from starting. Waking leaves it paused.
        if (starting.GetBoolean() && playRequested) Pause();
    }

    public void Seek(long position)
    {
        if (!CanSeek) return;
        SeekPipeline(position);
    }

    private void Open(int target, long position = 0, bool save = true)
    {
        if (save) Save();
        CancelLoad();
        ResetPipeline();
        index = target;
        resumeAt = position;
        Position = Duration = 0;
        lastSaved = Stopwatch.GetTimestamp();
        playRequested = true;
        Error = null;
        Retryable = true;
        firstAudio = new FirstAudio();
        SetState(PlaybackState.Preparing);
        TimingLoading = queue[index].Track.Edition.Timed;
        request = new CancellationTokenSource();
        if (loadAudio) _ = Load(queue[index].Track, request.Token);
    }

    private void ApplyPlaybackRequest()
    {
        if (playRequested) interrupted = false;
        if (prepared && (!playRequested || !buffering))
            pipeline?.SetState(playRequested ? Gst.State.Playing : Gst.State.Paused);
    }

    private void SeekPipeline(long position)
    {
        var target = Math.Clamp(position, 0, Duration > 0 ? Duration : long.MaxValue / NanosecondsPerMillisecond);
        if (pipeline?.SeekSimple(Gst.Format.Time, Gst.SeekFlags.Flush | Gst.SeekFlags.Accurate, target * NanosecondsPerMillisecond) == true)
            {
            pendingSeek = target;
            pendingSeekAt = Stopwatch.GetTimestamp();
            UpdateSeekPosition(target);
        }
    }

    private async Task Load(Track track, CancellationToken token)
    {
        try
        {
            var result = await library.Stream(track, token);
            if (token.IsCancellationRequested) return;
            if (result.Url == null)
            {
                Diagnostics.Log($"Surah unavailable: {result.Error}");
                Fail(result.Error ?? L.T("This surah could not be loaded."), result.Retryable);
                return;
            }

            GStreamerRuntime.EnsureInitialized();
            pipeline = Gst.ElementFactory.Make("playbin", null);
            if (pipeline == null)
            {
                Fail(L.T("The GStreamer playback plugin is unavailable."), false);
                return;
            }
            // Gir.Core 0.8.1 adds its own reference to the floating playbin without sinking the floating one,
            // which then outlived Dispose and kept every old pipeline, its HTTP session and buffers alive.
            // Sinking and dropping it is a no-op once Gir.Core sinks the reference itself.
            var handle = pipeline.Handle.DangerousGetHandle();
            GObjectRefSink(handle);
            GObjectUnref(handle);
            using var uri = new GObject.Value(result.Url);
            pipeline.SetProperty("uri", uri);
            ApplyVolume();
            bus = pipeline.GetBus() ?? throw new InvalidOperationException("GStreamer playbin has no message bus.");
            busWatch = bus.AddWatch(0, OnBus);
            activityAt = Stopwatch.GetTimestamp();
            if (pipeline.SetState(Gst.State.Paused) == Gst.StateChangeReturn.Failure)
            {
                Fail(L.T("This surah could not be opened."), true);
                return;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        catch (Exception error)
        {
            if (!token.IsCancellationRequested)
            {
                Console.Error.WriteLine(error);
                Fail(L.T("This surah could not be opened. Check your connection and try again."), true);
            }
            return;
        }

        await LoadTiming(track, token);
    }

    // Gir.Core takes a reference for each message it wraps, and only a finalizer would drop it. A message
    // held that way keeps its source element alive, and with it the old pipeline and its HTTP session.
    private bool OnBus(Gst.Bus _, Gst.Message message)
    {
        using (message) return HandleBus(message);
    }

    private bool HandleBus(Gst.Message message)
    {
        // The callback owns the pipeline at entry. Starting another track can replace it.
        var activePipeline = pipeline;
        switch (message.Type)
        {
            case Gst.MessageType.Error:
                // ponytail: Gir.Core 0.8.1 can't parse the GError; log its domain and code once it can.
                Diagnostics.Log("Playback failed: GStreamer error");
                Fail(L.T("Playback failed. Check your connection or audio output and try again."), true);
                break;
            case Gst.MessageType.Eos:
                Position = Duration;
                Save();
                if (index + 1 < queue.Count) Open(index + 1, save: false);
                else
                {
                    pipeline?.SetState(Gst.State.Paused);
                    playRequested = false;
                    SetState(PlaybackState.Ended);
                }
                break;
            case Gst.MessageType.Buffering:
                message.ParseBuffering(out var percent);
                if (percent != LastBufferPercent) activityAt = Stopwatch.GetTimestamp();
                LastBufferPercent = percent;
                if (buffering == (percent < 100)) break;
                buffering = percent < 100;
                if (prepared) pipeline?.SetState(playRequested && !buffering ? Gst.State.Playing : Gst.State.Paused);
                PublishObservedState();
                break;
            case Gst.MessageType.AsyncDone:
                if (pipeline == null || prepared) break;
                prepared = true;
                activityAt = Stopwatch.GetTimestamp();
                ReadClock();
                if (resumeAt > 0)
                {
                    SeekPipeline(resumeAt);
                    resumeAt = 0;
                }
                if (playRequested && !buffering) pipeline.SetState(Gst.State.Playing);
                PublishObservedState();
                break;
            case Gst.MessageType.StateChanged:
                if (activePipeline != null && MessageSource(message) == activePipeline.Handle.DangerousGetHandle())
                    PublishObservedState();
                break;
            case Gst.MessageType.ClockLost when pipeline != null && prepared && playRequested && !buffering:
                // GStreamer selects a new clock on the next transition to Playing.
                if (pipeline.SetState(Gst.State.Paused) == Gst.StateChangeReturn.Failure
                    || pipeline.SetState(Gst.State.Playing) == Gst.StateChangeReturn.Failure)
                    Fail(L.T("The audio output was interrupted. Choose an output and try again."), true);
                break;
            case Gst.MessageType.RequestState:
                message.ParseRequestState(out var requested);
                if (requested != Gst.State.Paused || !playRequested) break;
                interrupted = true;
                playRequested = false;
                pipeline?.SetState(Gst.State.Paused);
                Save();
                PublishObservedState();
                break;
        }
        return ReferenceEquals(activePipeline, pipeline) && pipeline != null;
    }

    private int LastBufferPercent { get; set; } = -1;

    private void PublishObservedState()
    {
        if (pipeline == null || State == PlaybackState.Ended) return;
        pipeline.GetState(out var state, out _, 0);
        var observed = !prepared
            ? buffering && playRequested ? PlaybackState.Buffering : PlaybackState.Preparing
            : state == Gst.State.Playing ? PlaybackState.Playing
            : interrupted ? PlaybackState.Interrupted
            : buffering && playRequested ? PlaybackState.Buffering
            : playRequested ? PlaybackState.Preparing : PlaybackState.Paused;
        if (observed == State) return;
        if (observed == PlaybackState.Paused) Save();
        SetState(observed);
    }

    private bool UpdateClock()
    {
        var currentId = timer;
        inClockTick = true;
        try
        {
            if (pipeline != null && State is PlaybackState.Preparing or PlaybackState.Buffering
                && Stopwatch.GetElapsedTime(activityAt) > TimeSpan.FromSeconds(35))
            {
                Fail(L.T("Playback timed out. Check your connection and try again."), true);
            }
            if (prepared && State == PlaybackState.Playing)
            {
                ReadClock();
                ReadAyah();
                if (Stopwatch.GetElapsedTime(lastSaved) > TimeSpan.FromSeconds(10))
                    Save();
                ClockChanged?.Invoke();
            }
            return timer == currentId && timer != 0;
        }
        finally
        {
            inClockTick = false;
        }
    }

    private void StartClockTimer()
    {
        if (!disposed && timer == 0)
            timer = GLib.Functions.TimeoutAdd(0, 200, UpdateClock);
    }

    private void StopClockTimer()
    {
        if (timer == 0) return;
        var id = timer;
        timer = 0;
        if (!inClockTick) GLib.Source.Remove(id);
    }

    private void ReadClock()
    {
        if (pipeline?.QueryPosition(Gst.Format.Time, out var position) == true && position >= 0)
            {
            var observed = position / NanosecondsPerMillisecond;
            if (pendingSeek is not { } target || Math.Abs(observed - target) < 1_000
                || Stopwatch.GetElapsedTime(pendingSeekAt) > TimeSpan.FromSeconds(8))
            {
                pendingSeek = null;
                Position = observed;
            }
        }
        if (pipeline?.QueryDuration(Gst.Format.Time, out var duration) == true && duration > 0)
            Duration = duration / NanosecondsPerMillisecond;
    }

    private void ApplyVolume()
    {
        if (pipeline == null) return;
        using var value = new GObject.Value(volume);
        pipeline.SetProperty("volume", value);
    }

    private async Task LoadTiming(Track track, CancellationToken token)
    {
        if (!track.Edition.Timed) return;
        try
        {
            var marks = await library.Timing(track, token);
            long[] starts;
            TimingSegment[] segments;
            try
            {
                if (token.IsCancellationRequested) return;
                starts = new long[marks.Count];
                segments = new TimingSegment[marks.Count];
                for (var i = 0; i < marks.Count; i++)
                {
                    var mark = marks[i];
                    starts[i] = mark.StartMs;
                    segments[i] = new TimingSegment(mark.VerseNumber, mark.StartMs, mark.EndMs);
                }
            }
            finally
            {
                foreach (var mark in marks) mark.Dispose();
            }
            timingSegments = segments.Where(s => s.StartMs >= 0 && s.EndMs > s.StartMs).OrderBy(s => s.StartMs).ToArray();
            TimingStarts = timingSegments.Select(s => s.StartMs).ToArray();
            ReadAyah();
            Changed?.Invoke();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) { Console.Error.WriteLine(error); }
        finally { if (!token.IsCancellationRequested) { TimingLoading = false; Changed?.Invoke(); } }
    }

    private void UpdateSeekPosition(long target)
    {
        Position = target;
        ReadAyah();
        ClockChanged?.Invoke();
        Seeked?.Invoke(target);
    }

    private void ReadAyah()
    {
        if (timingSegments.Length == 0)
        {
            Ayah = null;
            return;
        }
        var position = Position;
        var low = 0;
        var high = timingSegments.Length - 1;
        var candidate = -1;
        while (low <= high)
        {
            var mid = low + ((high - low) >> 1);
            if (timingSegments[mid].StartMs <= position)
            {
                candidate = mid;
                low = mid + 1;
            }
            else high = mid - 1;
        }
        if (candidate >= 0)
        {
            var segment = timingSegments[candidate];
            if (position >= segment.StartMs && position < segment.EndMs && segment.Verse > 0)
            {
                Ayah = segment.Verse;
                return;
            }
        }
        Ayah = null;
    }

    private void Save()
    {
        // A second or less is not a session.
        if (Current is not { } entry || Duration <= 0 || Position <= 1_000) return;
        lastSaved = Stopwatch.GetTimestamp();
        try { library.SaveSession(entry.Track.Recording, Position, Duration, Ayah); }
        catch (Exception error) { Console.Error.WriteLine(error); }
    }

    private void SetState(PlaybackState state)
    {
        State = state;
        if (state is PlaybackState.Preparing or PlaybackState.Buffering or PlaybackState.Playing)
            StartClockTimer();
        else
            StopClockTimer();
        if (state == PlaybackState.Playing)
        {
            firstAudio?.End();
            firstAudio = null;
        }
        Changed?.Invoke();
        ClockChanged?.Invoke();
    }

    private void Fail(string error, bool retryable)
    {
        Save();
        CancelLoad();
        ResetPipeline();
        Error = error;
        Retryable = retryable;
        playRequested = false;
        SetState(PlaybackState.Failed);
    }

    private void CancelLoad()
    {
        request?.Cancel();
        request?.Dispose();
        request = null;
    }

    private static IntPtr MessageSource(Gst.Message message) =>
        Marshal.ReadIntPtr(message.Handle.DangerousGetHandle(), MessageSrcOffset);

    [DllImport("libgobject-2.0.so.0", EntryPoint = "g_object_ref_sink")]
    private static extern IntPtr GObjectRefSink(IntPtr instance);

    [DllImport("libgobject-2.0.so.0", EntryPoint = "g_object_unref")]
    private static extern void GObjectUnref(IntPtr instance);

    [DllImport("libc.so.6", EntryPoint = "malloc_trim")]
    private static extern int MallocTrim(nuint pad);

    private void ResetPipeline(bool sync = false)
    {
        pendingSeek = null;
        TimingLoading = false;
        if (busWatch != 0) GLib.Source.Remove(busWatch);
        busWatch = 0;
        var oldPipeline = pipeline;
        var oldBus = bus;
        bus = null;
        pipeline = null;
        buffering = interrupted = false;
        firstAudio = null;
        LastBufferPercent = -1;
        prepared = false;
        TimingStarts = [];
        timingSegments = [];
        Ayah = null;
        if (oldPipeline == null && oldBus == null) return;
        if (sync)
        {
            oldPipeline?.SetState(Gst.State.Null);
            oldBus?.Dispose();
            oldPipeline?.Dispose();
            return;
        }
        _ = Task.Run(() =>
        {
            try
            {
                oldPipeline?.SetState(Gst.State.Null);
                oldBus?.Dispose();
                oldPipeline?.Dispose();
                // The streaming threads free their buffers into their own malloc arenas, which glibc keeps
                // resident after the threads finish, adding over 100 MB across a listening session.
                MallocTrim(0);
            }
            catch (Exception error)
            {
                Diagnostics.Log($"Pipeline teardown error: {error.Message}");
            }
        });
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (login != null)
        {
            login.OnGSignal -= OnLoginSignal;
            login.Dispose();
            login = null;
        }
        Save();
        StopClockTimer();
        CancelLoad();
        ResetPipeline(sync: true);
    }
}
