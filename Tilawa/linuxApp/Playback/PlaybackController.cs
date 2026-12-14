using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Tilawa.Linux;

internal enum PlaybackState { Idle, Preparing, Buffering, Playing, Paused, Interrupted, Ended, Failed }

/// <summary>
/// The GStreamer engine for one surah at a time: pipeline, bus, buffering, clock, volume and seeking, and the
/// state it observes. It pauses for system sleep. <see cref="NowPlaying"/> decides what to load and when to save.
/// </summary>
internal sealed class PlaybackController : IDisposable
{
    private const long NanosecondsPerMillisecond = 1_000_000;
    private static readonly int MessageSrcOffset = (int)Marshal.OffsetOf<Gst.Internal.MessageData>("Src");
    private Gst.Element? pipeline;
    private Gst.Bus? bus;
    private uint busWatch;
    private uint timer;
    private bool inClockTick;
    private bool prepared;
    private bool playRequested;
    private bool buffering;
    private bool interrupted;
    private long resumeAt;
    private long activityAt;
    private int lastBufferPercent = -1;
    private long? pendingSeek;
    private long pendingSeekAt;
    private double volume = 1;
    private FirstAudio? firstAudio;
    private Gio.DBusProxy? login;
    private bool disposed;

    public PlaybackController()
    {
        // The system bus is not needed to start, so it waits for the first idle moment.
        GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_LOW, () => { WatchSleep(); return false; });
    }

    /// <summary>The state, error, play request or volume changed.</summary>
    public event Action? Changed;
    /// <summary>The clock was read while playing.</summary>
    public event Action? Tick;
    public event Action<long>? Seeked;
    /// <summary>The surah played to its end.</summary>
    public event Action? Finished;
    /// <summary>The system is about to sleep while playback is wanted.</summary>
    public event Action? Sleeping;

    public PlaybackState State { get; private set; }
    public string? Error { get; private set; }
    public bool Retryable { get; private set; }
    // Tests set the clock directly, with no audio loaded.
    public long Position { get; internal set; }
    public long Duration { get; internal set; }
    public bool WantsPlayback => playRequested;
    public bool CanSeek => prepared && Duration > 0 && State != PlaybackState.Failed;
    /// <summary>Where a retry resumes: the position reached, or the one a load had yet to seek to.</summary>
    public long ResumePosition => Math.Max(Position, resumeAt);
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

    /// <summary>Drops the previous surah and waits for the next one's address.</summary>
    public void Prepare(long position, bool autoplay)
    {
        ResetPipeline();
        resumeAt = position;
        Position = Duration = 0;
        playRequested = autoplay;
        Error = null;
        Retryable = true;
        firstAudio = autoplay ? new FirstAudio() : null;
        SetState(PlaybackState.Preparing);
    }

    /// <summary>Opens <paramref name="url"/> paused; it plays once prepared if playback is wanted. False after a failure.</summary>
    public bool Load(string url)
    {
        GStreamerRuntime.EnsureInitialized();
        pipeline = Gst.ElementFactory.Make("playbin", null);
        if (pipeline == null)
        {
            Fail(L.T("The GStreamer playback plugin is unavailable."), false);
            return false;
        }
        // Gir.Core 0.8.1 adds its own reference to the floating playbin without sinking the floating one,
        // which then outlived Dispose and kept every old pipeline, its HTTP session and buffers alive.
        // Sinking and dropping it is a no-op once Gir.Core sinks the reference itself.
        var handle = pipeline.Handle.DangerousGetHandle();
        GObjectRefSink(handle);
        GObjectUnref(handle);
        using var uri = new GObject.Value(url);
        pipeline.SetProperty("uri", uri);
        ApplyVolume();
        bus = pipeline.GetBus() ?? throw new InvalidOperationException("GStreamer playbin has no message bus.");
        busWatch = bus.AddWatch(0, OnBus);
        activityAt = Stopwatch.GetTimestamp();
        if (pipeline.SetState(Gst.State.Paused) == Gst.StateChangeReturn.Failure)
        {
            Fail(L.T("This surah could not be opened."), true);
            return false;
        }
        return true;
    }

    public void Play()
    {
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
        Changed?.Invoke();
    }

    public void Seek(long position)
    {
        if (!CanSeek) return;
        SeekPipeline(position);
    }

    public void Fail(string error, bool retryable)
    {
        ResetPipeline();
        Error = error;
        Retryable = retryable;
        playRequested = false;
        SetState(PlaybackState.Failed);
    }

    /// <summary>Holds the last surah at its end.</summary>
    public void End()
    {
        pipeline?.SetState(Gst.State.Paused);
        playRequested = false;
        SetState(PlaybackState.Ended);
    }

    /// <summary>Unloads the surah, leaving nothing to play.</summary>
    public void Clear()
    {
        ResetPipeline();
        playRequested = false;
        Position = Duration = 0;
        SetState(PlaybackState.Idle);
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
        if (starting.GetBoolean() && playRequested) Sleeping?.Invoke();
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
            Position = target;
            Seeked?.Invoke(target);
        }
    }

    // Gir.Core takes a reference for each message it wraps, and only a finalizer would drop it. A message
    // held that way keeps its source element alive, and with it the old pipeline and its HTTP session.
    private bool OnBus(Gst.Bus _, Gst.Message message)
    {
        using (message) return HandleBus(message);
    }

    private bool HandleBus(Gst.Message message)
    {
        // The callback owns the pipeline at entry. Starting another surah can replace it.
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
                Finished?.Invoke();
                break;
            case Gst.MessageType.Buffering:
                message.ParseBuffering(out var percent);
                if (percent != lastBufferPercent) activityAt = Stopwatch.GetTimestamp();
                lastBufferPercent = percent;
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
                PublishObservedState();
                break;
        }
        return ReferenceEquals(activePipeline, pipeline) && pipeline != null;
    }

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
        if (observed != State) SetState(observed);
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
                Tick?.Invoke();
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
        if (busWatch != 0) GLib.Source.Remove(busWatch);
        busWatch = 0;
        var oldPipeline = pipeline;
        var oldBus = bus;
        bus = null;
        pipeline = null;
        buffering = interrupted = false;
        firstAudio = null;
        lastBufferPercent = -1;
        prepared = false;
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
        StopClockTimer();
        ResetPipeline(sync: true);
    }
}

/// <summary>GStreamer starts on first use, or when the app is idle after its window opens.</summary>
internal static class GStreamerRuntime
{
    private static bool initialized;

    public static void EnsureInitialized()
    {
        if (initialized) return;
        initialized = true;
        Gst.Module.Initialize();
        string[]? gstArgs = [];
        Gst.Functions.Init(ref gstArgs);
        GstPbutils.Module.Initialize();
        GstPbutils.Functions.PbUtilsInit();
    }
}
