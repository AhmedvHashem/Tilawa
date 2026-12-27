using System;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.Windows.System.Power;
using Windows.Media;
using Windows.Media.Core;
using Windows.Media.Playback;
using TilawaWindows.DesignSystem;
using TilawaWindows.Platform;

namespace TilawaWindows.Playback;

public enum PlaybackState { Idle, Preparing, Buffering, Playing, Paused, Ended, Failed }

public sealed record PlaybackMetadata(int ChapterId, string Title, string Artist, string Album);

/// <summary>
/// The playback position, which ticks five times a second, and the ayah at it. Kept apart
/// from the controller so only the views showing the position refresh on each tick.
/// </summary>
public sealed class PlaybackClock
{
    private int? _ayah;
    private int? _recited;

    // The scrubber, lens and transport commands share one optimistic position.
    // A second seek replaces it immediately, even while the media timer is paused.
    private DateTime? _seekRequestedAt;
    public double Elapsed { get; private set; }
    public double Duration { get; internal set; }

    internal void Reset(double position = 0)
    {
        _seekRequestedAt = null;
        Elapsed = position;
    }

    internal void Seek(double target)
    {
        Elapsed = target;
        _seekRequestedAt = DateTime.UtcNow;
        RaiseTick();
    }

    internal void Resume()
    {
        if (_seekRequestedAt != null) _seekRequestedAt = DateTime.UtcNow;
    }

    internal void Observe(double seconds)
    {
        if (_seekRequestedAt is DateTime requested && Math.Abs(seconds - Elapsed) >= 0.8 &&
            DateTime.UtcNow - requested <= TimeSpan.FromSeconds(3)) return;
        Reset(seconds);
    }

    /// <summary>The ayah at the position; only a timed recording has one.</summary>
    public int? Ayah
    {
        get => _ayah;
        set { if (_ayah != value) { _ayah = value; AyahChanged?.Invoke(); } }
    }

    /// <summary>The ayah whose recitation started last, for the reader. It lasts through the silence after an ayah.</summary>
    public int? Recited
    {
        get => _recited;
        set { if (_recited != value) { _recited = value; RecitedChanged?.Invoke(); } }
    }

    public event Action? Tick;
    public event Action? AyahChanged;
    public event Action? RecitedChanged;

    internal void RaiseTick() => Tick?.Invoke();
}

/// <summary>
/// The app-owned player. Its observed MediaPlayer state is the only playback truth; the
/// system media transport controls follow it, and media keys reach it through them.
/// </summary>
public sealed class PlaybackController : IDisposable
{
    private readonly MediaPlayer _player = new() { AutoPlay = false, AudioCategory = MediaPlayerAudioCategory.Media };
    private readonly DispatcherQueue _dispatcher;
    private readonly DispatcherQueueTimer _timer;
    private MediaSource? _source;
    private MediaPlaybackItem? _item;
    private PlaybackMetadata? _metadata;
    private double _pendingStart;
    private bool _pendingAutoplay;
    private FirstAudio? _firstAudio;
    private double _volume = 1;
    private int _thumbnailGeneration;
    private bool _disposed;

    public PlaybackController(DispatcherQueue dispatcher)
    {
        _dispatcher = dispatcher;
        _timer = dispatcher.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(200);
        _timer.Tick += (_, _) => Diagnostics.Guard(ReadPosition);

        _player.MediaOpened += (sender, _) => OnUi(sender, () =>
        {
            var autoplay = _pendingAutoplay;
            _pendingAutoplay = false;
            if (_pendingStart > 0)
            {
                _player.PlaybackSession.Position = TimeSpan.FromSeconds(_pendingStart);
                var start = _pendingStart;
                _pendingStart = 0;
                Clock.Seek(start);
            }
            RefreshDuration();
            if (autoplay) _player.Play();
            RefreshState();
        });
        _player.MediaEnded += (sender, _) => OnUi(sender, () =>
        {
            Clock.Reset(Duration);
            Clock.RaiseTick();
            SetState(PlaybackState.Ended);
            Finished?.Invoke();
        });
        _player.MediaFailed += (sender, args) => OnUi(sender, () =>
        {
            // The error kind and code only: the message can name the file.
            Diagnostics.Log($"Playback failed: {args.Error} 0x{args.ExtendedErrorCode?.HResult:X8}");
            _firstAudio = null;
            FailureMessage = string.IsNullOrWhiteSpace(args.ErrorMessage) ? L.T("Playback failed") : args.ErrorMessage;
            SetState(PlaybackState.Failed);
        });
        _player.PlaybackSession.PlaybackStateChanged += (_, _) => _dispatcher.Enqueue(RefreshState);
        _player.PlaybackSession.NaturalDurationChanged += (_, _) => _dispatcher.Enqueue(RefreshDuration);

        // Next and previous move through the queue, which the player doesn't know.
        var commands = _player.CommandManager;
        commands.NextBehavior.EnablingRule = MediaCommandEnablingRule.Never;
        commands.PreviousBehavior.EnablingRule = MediaCommandEnablingRule.Always;
        commands.NextReceived += (_, args) => { args.Handled = true; _dispatcher.Enqueue(() => { if (!_disposed) NextRequested?.Invoke(); }); };
        commands.PreviousReceived += (_, args) => { args.Handled = true; _dispatcher.Enqueue(() => { if (!_disposed) PreviousRequested?.Invoke(); }); };
        ThemeService.AccentChanged += RefreshArtwork;
        PowerManager.SystemSuspendStatusChanged += OnSuspendStatusChanged;
    }

    public PlaybackClock Clock { get; } = new();
    public PlaybackState State { get; private set; } = PlaybackState.Idle;
    public string? FailureMessage { get; private set; }
    public double Duration { get => Clock.Duration; private set => Clock.Duration = value; }
    public double Elapsed => Clock.Elapsed;
    public bool IsPlaying => State == PlaybackState.Playing;
    public bool IsActive => State is PlaybackState.Playing or PlaybackState.Buffering;

    public double Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0, 1);
            if (!_disposed) _player.Volume = _volume;
        }
    }

    /// <summary>State or duration changed.</summary>
    public event Action? Changed;
    public event Action? Finished;
    public event Action? NextRequested;
    public event Action? PreviousRequested;

    /// <summary>The system is about to sleep and playback has paused.</summary>
    public event Action? Sleeping;

    /// <summary>Whether the system controls offer Next: only while the queue has a next surah.</summary>
    public void SetCanGoNext(bool canGoNext)
    {
        if (_disposed) return;
        _player.CommandManager.NextBehavior.EnablingRule = canGoNext ? MediaCommandEnablingRule.Always : MediaCommandEnablingRule.Never;
    }

    /// <summary>Loads an item; <paramref name="startAt"/> is applied once the item has opened.</summary>
    public void Load(Uri? url, PlaybackMetadata? metadata = null, double startAt = 0, bool autoplay = false)
    {
        if (_disposed) return;
        _pendingStart = Math.Max(startAt, 0);
        _pendingAutoplay = autoplay && _pendingStart > 0;
        Clock.Reset();
        Duration = 0;
        FailureMessage = null;
        _firstAudio = null;
        Clock.RaiseTick();

        var previousSource = _source;
        _source = null;
        _item = null;
        _metadata = null;
        _thumbnailGeneration++;
        _player.Source = null;
        previousSource?.Dispose();

        if (url == null)
        {
            _pendingAutoplay = false;
            SetState(PlaybackState.Idle);
            return;
        }

        var source = MediaSource.CreateFromUri(url);
        var item = new MediaPlaybackItem(source);
        _source = source;
        _item = item;
        _metadata = metadata;
        _thumbnailGeneration++;
        if (metadata != null) ApplyDisplayProperties(item, metadata);
        _player.Source = item;
        _player.Volume = _volume;
        SetState(PlaybackState.Preparing);
        if (autoplay) _firstAudio = new FirstAudio();
        // When resuming mid-surah, wait for MediaOpened to seek before starting playback so 0:00 never blips.
        if (autoplay && _pendingStart <= 0) _player.Play();
    }

    public void Play()
    {
        if (_disposed || _item == null) return;
        if (_pendingStart > 0 && State == PlaybackState.Preparing)
        {
            _pendingAutoplay = true;
            return;
        }
        if (State == PlaybackState.Ended) Seek(0);
        Clock.Resume();
        _player.Play();
    }

    public void Pause()
    {
        if (_disposed) return;
        _pendingAutoplay = false;
        _player.Pause();
    }

    public void Toggle()
    {
        if (IsActive || State == PlaybackState.Preparing) Pause(); else Play();
    }

    public void Seek(double seconds)
    {
        if (_disposed || _item == null) return;
        var target = Math.Max(seconds, 0);
        if (Duration > 0) target = Math.Min(target, Duration);
        if (_pendingStart > 0 && State == PlaybackState.Preparing)
        {
            _pendingStart = target;
            Clock.Seek(target);
            return;
        }
        _player.PlaybackSession.Position = TimeSpan.FromSeconds(target);
        if (State == PlaybackState.Ended) SetState(PlaybackState.Paused);
        Clock.Seek(target);
    }

    public void Restart() => Seek(0);

    public void Clear(bool notify = true)
    {
        if (notify) { Load(null); return; }
        if (_disposed) return;
        _pendingStart = 0;
        _pendingAutoplay = false;
        Clock.Reset();
        Duration = 0;
        FailureMessage = null;
        _firstAudio = null;
        var previousSource = _source;
        _source = null;
        _item = null;
        _metadata = null;
        _thumbnailGeneration++;
        _player.Source = null;
        previousSource?.Dispose();
        State = PlaybackState.Idle;
        _timer.Stop();
    }

    private void ApplyDisplayProperties(MediaPlaybackItem item, PlaybackMetadata metadata)
    {
        var properties = item.GetDisplayProperties();
        properties.Type = MediaPlaybackType.Music;
        properties.MusicProperties.Title = metadata.Title;
        properties.MusicProperties.Artist = metadata.Artist;
        properties.MusicProperties.AlbumTitle = metadata.Album;
        item.ApplyDisplayProperties(properties);

        _ = ApplyThumbnailAsync(item, metadata.ChapterId, ThemeService.CurrentAccentRgb(), ++_thumbnailGeneration);
    }

    private async Task ApplyThumbnailAsync(MediaPlaybackItem item, int chapterId, uint accentRgb, int generation)
    {
        try
        {
            var thumbnail = await Task.Run(() =>
                _disposed || generation != _thumbnailGeneration ? null : SurahArtwork.Thumbnail(chapterId, accentRgb)).ConfigureAwait(false);
            if (thumbnail == null || _disposed || generation != _thumbnailGeneration) return;
            _dispatcher.Enqueue(() =>
            {
                if (_disposed || generation != _thumbnailGeneration || !ReferenceEquals(item, _item)) return;
                var properties = item.GetDisplayProperties();
                properties.Thumbnail = thumbnail;
                item.ApplyDisplayProperties(properties);
            });
        }
        catch (Exception error)
        {
            Diagnostics.Log($"Thumbnail update failed for chapter {chapterId}: {error.GetType().Name}");
        }
    }

    private void OnSuspendStatusChanged(object? sender, object args)
    {
        if (PowerManager.SystemSuspendStatus == SystemSuspendStatus.Entering) PauseForSleep();
    }

    /// <summary>Pauses before the system sleeps, so waking leaves playback paused.</summary>
    private void PauseForSleep()
    {
        if (_disposed) return;
        void PauseOnUi()
        {
            if (_disposed) return;
            Pause();
            Sleeping?.Invoke();
        }
        if (_dispatcher.HasThreadAccess) { PauseOnUi(); return; }
        // The system sleeps once this handler returns, so wait briefly for the pause to land.
        var paused = new TaskCompletionSource();
        if (_dispatcher.Enqueue(() => { try { PauseOnUi(); } finally { paused.TrySetResult(); } }))
            paused.Task.Wait(1000);
    }

    private void RefreshArtwork()
    {
        if (_disposed || _item == null || _metadata == null) return;
        _ = ApplyThumbnailAsync(_item, _metadata.ChapterId, ThemeService.CurrentAccentRgb(), ++_thumbnailGeneration);
    }

    /// <summary>Runs MediaPlayer's worker-thread events on the UI thread, ignoring a replaced item's.</summary>
    private void OnUi(MediaPlayer sender, Action action)
    {
        if (_disposed) return;
        var item = sender.Source;
        _dispatcher.Enqueue(() =>
        {
            if (!_disposed && item != null && ReferenceEquals(item, _item)) action();
        });
    }

    private void ReadPosition()
    {
        if (_disposed || _item == null || State is not (PlaybackState.Playing or PlaybackState.Buffering)) return;
        var seconds = _player.PlaybackSession.Position.TotalSeconds;
        Clock.Observe(double.IsFinite(seconds) ? Math.Max(seconds, 0) : 0);
        RefreshDuration();
        Clock.RaiseTick();
    }

    private void RefreshDuration()
    {
        if (_disposed || _item == null) return;
        var seconds = _player.PlaybackSession.NaturalDuration.TotalSeconds;
        var duration = double.IsFinite(seconds) && seconds > 0 ? seconds : 0;
        if (Duration == duration) return;
        Duration = duration;
        Changed?.Invoke();
    }

    private void RefreshState()
    {
        if (_disposed) return;
        if (_item == null) { SetState(PlaybackState.Idle); return; }
        if (State is PlaybackState.Failed) return;
        switch (_player.PlaybackSession.PlaybackState)
        {
            case MediaPlaybackState.Opening:
                SetState(PlaybackState.Preparing);
                break;
            case MediaPlaybackState.Buffering:
                SetState(PlaybackState.Buffering);
                break;
            case MediaPlaybackState.Playing:
                SetState(PlaybackState.Playing);
                break;
            case MediaPlaybackState.Paused when State != PlaybackState.Ended && State != PlaybackState.Preparing:
                SetState(PlaybackState.Paused);
                break;
            case MediaPlaybackState.Paused when State == PlaybackState.Preparing && Duration > 0:
                // Opened without autoplay.
                SetState(PlaybackState.Paused);
                break;
        }
    }

    private void SetState(PlaybackState state)
    {
        if (State == state) return;
        State = state;
        if (state is PlaybackState.Playing or PlaybackState.Buffering)
        {
            if (!_timer.IsRunning) _timer.Start();
        }
        else if (_timer.IsRunning)
        {
            _timer.Stop();
        }
        if (state == PlaybackState.Playing)
        {
            _firstAudio?.End();
            _firstAudio = null;
        }
        Changed?.Invoke();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ThemeService.AccentChanged -= RefreshArtwork;
        PowerManager.SystemSuspendStatusChanged -= OnSuspendStatusChanged;
        _timer.Stop();
        var source = _source;
        _source = null;
        _item = null;
        _player.Source = null;
        source?.Dispose();
        _player.Dispose();
    }
}
