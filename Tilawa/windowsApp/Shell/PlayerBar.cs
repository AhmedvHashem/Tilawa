using System;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Shapes;
using TilawaWindows.Core;
using TilawaWindows.Playback;
using TilawaWindows.Ui;

namespace TilawaWindows.Shell;

/// <summary>
/// Present on every screen. It shows the observed player state, never the last button pressed.
/// Lives for the whole app session.
/// </summary>
public sealed partial class PlayerBar : UserControl, IDisposable
{
    private const double ThumbHalf = 9;

    private readonly ContentControl _tile = new()
    {
        IsTabStop = false, Width = 52, Height = 52,
        HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch,
    };
    private readonly ContentControl _title = new() { IsTabStop = false };
    private readonly ContentControl _byline = new() { IsTabStop = false };
    private readonly TextBlock _error = V.Text("", 11.5, "CriticalText");
    private readonly Grid _leading;
    private readonly MenuFlyout _leadingMenu;
    private readonly Button _previous;
    private readonly Button _next;
    private readonly Button _play;
    private readonly FontIcon _playIcon = V.Icon(Glyph.Play, 15);
    private readonly ProgressRing _ring = new() { IsActive = false, Style = V.Style("OnAccentRing") };
    private readonly ProgressRing _bufferingRing = new() { IsActive = false, Width = 14, Height = 14, MinWidth = 14, MinHeight = 14 };
    private readonly StackPanel _transport;
    private readonly Slider _seek = new()
    {
        Minimum = 0, Maximum = 1, StepFrequency = 0.1, SmallChange = 5, LargeChange = 30,
        IsThumbToolTipEnabled = false, VerticalAlignment = VerticalAlignment.Center,
    };
    private readonly Canvas _ticks = new() { IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Stretch };
    private readonly TextBlock _elapsed = V.Secondary("", 10.5);
    private readonly TextBlock _duration = V.Secondary("", 10.5);
    private readonly Border _ayah = V.Pill("");
    private readonly StackPanel _buffering;
    private readonly Button _retry;
    private readonly QueueToggle _queueToggle = new();
    private QueueItem? _shownItem;
    private string? _announcedError;
    private long[]? _lastTimingStarts;
    private double _lastMarkerDuration;
    private double[] _markers = [];
    private long _lastElapsedSec = -1;
    private long _lastDurationSec = -1;
    private bool _scrubbing;
    private bool _updating;

    public PlayerBar()
    {
        var nowPlaying = Services.NowPlaying;
        var player = Services.Player;

        // Leading: the surah and its reciter, each with its Arabic name.

        _title.HorizontalContentAlignment = HorizontalAlignment.Left;
        AutomationProperties.SetLiveSetting(_error, AutomationLiveSetting.Assertive);
        var info = V.VStack(2, _title, _byline, _error);
        info.VerticalAlignment = VerticalAlignment.Center;
        _leading = V.Columns(12, 52, "*");
        _leading.Add(_tile.At(0), info.At(1));
        _leadingMenu = V.Menu(items =>
        {
            if (Services.NowPlaying.Current is { } item) Menus.Recording(items, item.Recording, Services.Player.Play);
        });

        // Centre: transport and the seek row.
        _previous = V.IconButton(Glyph.Previous, L.T("Previous āyah or surah (Ctrl+Left)"), nowPlaying.Previous, 32, 14);
        _next = V.IconButton(Glyph.Next, L.T("Next āyah or surah (Ctrl+Right)"), nowPlaying.Next, 32, 14);
        var glyph = new Grid();
        glyph.Add(_playIcon, _ring);
        _play = new Button
        {
            Style = V.Style("AccentButtonStyle"), Width = 38, Height = 38, Padding = new Thickness(0),
            CornerRadius = new CornerRadius(19), Content = glyph,
        };
        _play.Click += (_, _) => Services.NowPlaying.TogglePlay();
        _transport = V.HStack(8, _previous, _play, _next);
        _transport.HorizontalAlignment = HorizontalAlignment.Center;

        AutomationProperties.SetName(_seek, L.T("Position"));
        _seek.AddHandler(PointerPressedEvent, new PointerEventHandler((_, _) => _scrubbing = true), true);
        _seek.AddHandler(PointerReleasedEvent, new PointerEventHandler((_, _) => EndScrub()), true);
        _seek.AddHandler(PointerCaptureLostEvent, new PointerEventHandler((_, _) => EndScrub()), true);
        _seek.ValueChanged += (_, e) =>
        {
            // The keyboard seeks at once; a pointer seeks when it lets go.
            if (!_updating && !_scrubbing) Services.Player.Seek(e.NewValue);
        };
        _ticks.SizeChanged += (_, _) => DrawTicks();
        var track = new Grid();
        track.Add(_seek, _ticks);
        _elapsed.HorizontalAlignment = HorizontalAlignment.Right;
        _elapsed.MinWidth = 44;
        _duration.MinWidth = 44;
        _elapsed.VerticalAlignment = _duration.VerticalAlignment = VerticalAlignment.Center;
        var seekRow = V.Columns(10, "auto", "*", "auto");
        seekRow.MaxWidth = 460;
        seekRow.Add(_elapsed.At(0), track.At(1), _duration.At(2));
        var center = V.VStack(2, _transport, seekRow);
        center.VerticalAlignment = VerticalAlignment.Center;
        // Playback controls and the timeline keep their direction in right-to-left languages.
        center.FlowDirection = FlowDirection.LeftToRight;

        // Trailing: the āyah, buffering or a retry, then volume.
        _buffering = V.HStack(8, _bufferingRing, V.Secondary(L.T("Buffering…")));
        _retry = V.Button(L.T("Retry"), null, Services.NowPlaying.Retry);
        var volume = new Slider { Width = 72, Minimum = 0, Maximum = 100, Value = 100, VerticalAlignment = VerticalAlignment.Center };
        volume.Named(L.T("Volume")).ValueChanged += (_, e) => Services.Player.Volume = e.NewValue / 100;
        var trailing = V.HStack(12, _ayah, _buffering, _retry, _queueToggle, V.HStack(7, V.Icon(Glyph.Volume, 12, "SecondaryIcon"), volume));
        trailing.HorizontalAlignment = HorizontalAlignment.Right;
        AutomationProperties.SetLiveSetting(_ayah, AutomationLiveSetting.Polite);

        var grid = new Grid { ColumnSpacing = 16 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 200, MaxWidth = 320 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.5, GridUnitType.Star), MinWidth = 280 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 260 });
        grid.Add(_leading.At(0), center.At(1), trailing.At(2));
        Content = new Border { Style = V.Style("PlayerBarBorder"), MinHeight = 84, Padding = new Thickness(18, 8, 18, 8), Child = grid };
        AutomationProperties.SetName(this, L.T("Player"));
        AutomationProperties.SetLandmarkType(this, AutomationLandmarkType.Custom);
        AutomationProperties.SetLocalizedLandmarkType(this, L.T("Player"));

        nowPlaying.Changed += Update;
        player.Changed += Update;
        player.Clock.Tick += UpdateClock;
        player.Clock.AyahChanged += UpdateAyah;
        Services.Catalog.Changed += OnCatalogChanged;
        ShowItem(null);
        Update();
    }

    private void OnCatalogChanged()
    {
        _shownItem = null;
        Update();
    }

    public void Dispose()
    {
        Services.NowPlaying.Changed -= Update;
        Services.Player.Changed -= Update;
        Services.Player.Clock.Tick -= UpdateClock;
        Services.Player.Clock.AyahChanged -= UpdateAyah;
        Services.Catalog.Changed -= OnCatalogChanged;
        _queueToggle.Dispose();
    }

    private void EndScrub()
    {
        if (!_scrubbing) return;
        _scrubbing = false;
        Services.Player.Seek(_seek.Value);
    }

    private void Update()
    {
        var nowPlaying = Services.NowPlaying;
        var player = Services.Player;
        var item = nowPlaying.Current;
        if (!ReferenceEquals(item, _shownItem))
        {
            _scrubbing = false;
            _shownItem = item;
            ShowItem(item);
        }

        var error = nowPlaying.ErrorMessage ?? (player.State == PlaybackState.Failed ? L.T("Couldn't play this surah") : null);
        _error.Text = error ?? (item == null ? L.T("Choose a reciter to start listening") : "");
        _error.Style = V.Style(error != null ? "CriticalText" : "SecondaryText");
        _error.Visibility = _error.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (error != _announcedError)
        {
            _announcedError = error;
            if (error != null)
                FrameworkElementAutomationPeer.FromElement(_error)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
        _retry.Visibility = error != null ? Visibility.Visible : Visibility.Collapsed;
        var isBuffering = error == null && player.State == PlaybackState.Buffering;
        _buffering.Visibility = isBuffering ? Visibility.Visible : Visibility.Collapsed;
        _bufferingRing.IsActive = isBuffering;

        _previous.IsEnabled = _next.IsEnabled = item != null;
        _play.IsEnabled = nowPlaying.CanPlay;
        _transport.Opacity = nowPlaying.CanPlay ? 1 : 0.45;
        var isBusy = error == null && (nowPlaying.IsLoading || player.State is PlaybackState.Preparing or PlaybackState.Buffering);
        _ring.IsActive = isBusy;
        _ring.Visibility = isBusy ? Visibility.Visible : Visibility.Collapsed;
        _playIcon.Visibility = isBusy ? Visibility.Collapsed : Visibility.Visible;
        _playIcon.Glyph = player.IsPlaying ? Glyph.Pause : Glyph.Play;
        _play.Tip(player.IsActive ? L.T("Pause (Space)") : L.T("Play (Space)"));

        _seek.IsEnabled = item != null && player.Duration > 0;
        _updating = true;
        _seek.Maximum = Math.Max(player.Duration, 1);
        _updating = false;
        _duration.Text = item == null || player.Duration == 0 ? "" : Text.ClockTime(player.Duration);

        var duration = player.Duration;
        var timingStarts = nowPlaying.TimingStarts;
        if (!ReferenceEquals(timingStarts, _lastTimingStarts) || Math.Abs(duration - _lastMarkerDuration) > 0.01)
        {
            _lastTimingStarts = timingStarts;
            _lastMarkerDuration = duration;
            var durationMs = duration * 1000;
            double[] markers;
            if (item == null || durationMs <= 0 || timingStarts.Length == 0 || timingStarts.Length >= 120)
            {
                markers = [];
            }
            else
            {
                var list = new System.Collections.Generic.List<double>(timingStarts.Length);
                foreach (var start in timingStarts)
                {
                    var f = start / durationMs;
                    if (f > 0 && f < 1) list.Add(f);
                }
                markers = [.. list];
            }
            if (!markers.SequenceEqual(_markers))
            {
                _markers = markers;
                DrawTicks();
            }
        }
        UpdateClock();
        UpdateAyah();
    }

    private void ShowItem(QueueItem? item)
    {
        _leading.ContextFlyout = item != null ? _leadingMenu : null;
        if (item == null)
        {
            var empty = new Grid();
            empty.Add(new Rectangle { Style = V.Style("EmptyTile") }, V.Icon(Glyph.Music, 18, "TertiaryIcon"));
            _tile.Content = empty;
            _title.Content = V.Text(L.T("Not Playing"), 13.5, "SecondaryText", semibold: true);
            _byline.Content = null;
            return;
        }
        _tile.Content = V.NumberTile(item.Chapter.Id, 52, 22);
        var title = V.WithArabic(V.Text(item.Chapter.DisplayName, 13.5, semibold: true), item.Chapter.SecondaryName, 14.5);
        _title.Content = V.Link(title, () => Services.Router.OpenRecording(item.Edition, item.Chapter.Id), item.Chapter.DisplayName);
        _byline.Content = V.ReciterName(item.Recording);
    }

    /// <summary>Five times a second while playing: slider moves smoothly, text/UIA update once per second.</summary>
    private void UpdateClock()
    {
        var player = Services.Player;
        var hasItem = Services.NowPlaying.Current != null;
        var elapsedSec = hasItem ? (long)Math.Max(player.Elapsed, 0) : -1;
        var durationSec = hasItem ? (long)Math.Max(player.Duration, 0) : -1;
        if (elapsedSec != _lastElapsedSec || durationSec != _lastDurationSec)
        {
            _lastElapsedSec = elapsedSec;
            _lastDurationSec = durationSec;
            var elapsedText = hasItem ? Text.ClockTime(player.Elapsed) : "";
            _elapsed.Text = elapsedText;
            AutomationProperties.SetItemStatus(_seek, hasItem ? L.F("{0} of {1}", elapsedText, Text.ClockTime(player.Duration)) : "");
        }
        if (_scrubbing) return;
        _updating = true;
        _seek.Value = hasItem ? Math.Min(player.Elapsed, _seek.Maximum) : 0;
        _updating = false;
    }

    private void UpdateAyah()
    {
        var item = Services.NowPlaying.Current;
        var ayah = Services.Player.Clock.Ayah;
        var show = item != null && ayah != null && Services.NowPlaying.ErrorMessage == null;
        _ayah.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show && _ayah.Child is TextBlock text)
        {
            text.Text = L.F("Āyah {0} of {1}", ayah, item!.Chapter.VersesCount);
            AutomationProperties.SetName(_ayah, L.F("Ayah {0} of {1}", ayah, item.Chapter.VersesCount));
        }
    }

    /// <summary>One tick per āyah boundary; none for an untimed recording or a crowded surah.</summary>
    private void DrawTicks()
    {
        _ticks.Children.Clear();
        var width = _ticks.ActualWidth - 2 * ThumbHalf;
        if (width <= 0 || _markers.Length is 0 or >= 120) return;
        var top = (_ticks.ActualHeight - 7) / 2;
        foreach (var marker in _markers)
        {
            var tick = new Rectangle { Style = V.Style("AyahTick") };
            Canvas.SetLeft(tick, ThumbHalf + marker * width);
            Canvas.SetTop(tick, top);
            _ticks.Children.Add(tick);
        }
    }
}
