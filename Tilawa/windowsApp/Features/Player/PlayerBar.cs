using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using TilawaWindows.Components;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;
using TilawaWindows.Platform;
using TilawaWindows.Playback;

namespace TilawaWindows.Features.Player;

/// <summary>The persistent player. Only its time rule and lens observe clock ticks.</summary>
public sealed partial class PlayerBar : UserControl, IDisposable
{
    private readonly ContentControl _title = new() { IsTabStop = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly ContentControl _previousName = new() { IsTabStop = false, Opacity = 0.6 };
    private readonly ContentControl _nextName = new() { IsTabStop = false, Opacity = 0.6 };
    private readonly TextBlock _error = V.Text("", 11, "CriticalText");
    private readonly Button _previous;
    private readonly Button _next;
    private readonly Button _play;
    private readonly Button _favorite;
    private readonly ToggleButton _repeat;
    private readonly FontIcon _playIcon = V.Icon(Glyph.Play, 15);
    private readonly FontIcon _favoriteIcon = V.Icon(Glyph.StarOutline, 12, "TertiaryIcon");
    private readonly FontIcon _repeatIcon = V.Icon(Glyph.RepeatOne, 12, "TertiaryIcon");
    private readonly FontIcon _volumeIcon = V.Icon(Glyph.Volume, 14);
    private readonly ProgressRing _ring = new() { IsActive = false, Style = V.Style("OnAccentRing") };
    private readonly Slider _seek = new() { Minimum = 0, Maximum = 1, StepFrequency = 0.1, SmallChange = 5, LargeChange = 30, IsThumbToolTipEnabled = false };
    private readonly TextBlock _elapsed = V.Secondary("", 10.5);
    private readonly TextBlock _duration = V.Secondary("", 10.5);
    private readonly Button _retry;
    private readonly RecordingActions _actions;
    private readonly AyahLens _lens;
    private readonly StackPanel _body;
    private readonly Grid _stopBand = V.Columns(10, "auto", "*", "auto");
    private readonly TextBlock _stopText = V.Secondary("", 11.5);
    private readonly Button _stopSkip;
    private readonly Button _stopPlaySaved;
    private OfflineStop? _shownStop;
    private QueueItem? _shownItem;
    private bool? _shownFavorite;
    private string? _shownFavoriteTitle;
    private int? _shownPreviousChapterId;
    private int? _shownNextChapterId;
    private string _shownPreviousStatus = "";
    private string _shownNextStatus = "";
    private FrameworkElement? _byline;
    private string? _announcedError;
    private bool _scrubbing;
    private bool _updating;

    public PlayerBar(RecordingActions actions)
    {
        _actions = actions;
        _lens = new AyahLens(actions.NowPlaying);
        var now = actions.NowPlaying;
        AutomationProperties.SetLiveSetting(_error, AutomationLiveSetting.Assertive);
        _previous = Neighbour(true, _previousName, now.PreviousSurah);
        _next = Neighbour(false, _nextName, now.NextSurah);
        var glyph = new Grid();
        glyph.Add(_playIcon, _ring);
        _play = new Button { Style = V.Style("AccentButtonStyle"), Width = 38, Height = 38, Padding = new Thickness(0), CornerRadius = new CornerRadius(19), Content = glyph };
        _play.Click += (_, _) => now.TogglePlay();

        _seek.Named(L.T("Position"));
        _seek.AddHandler(PointerPressedEvent, new PointerEventHandler((_, _) => _scrubbing = true), true);
        _seek.AddHandler(PointerReleasedEvent, new PointerEventHandler((_, _) => EndScrub()), true);
        _seek.AddHandler(PointerCaptureLostEvent, new PointerEventHandler((_, _) => EndScrub()), true);
        _seek.ValueChanged += (_, e) =>
        {
            if (_updating) return;
            if (!_scrubbing) Seek(e.NewValue);
            UpdateTimeText(e.NewValue);
        };
        _elapsed.Width = _duration.Width = 44;
        _duration.TextAlignment = TextAlignment.Right;
        _elapsed.VerticalAlignment = _duration.VerticalAlignment = VerticalAlignment.Center;
        var time = V.Columns(8, 44, "*", 44);
        time.Margin = new Thickness(16, 0, 16, 0);
        time.Height = 28;
        time.FlowDirection = FlowDirection.LeftToRight;
        time.Add(_elapsed.At(0), _seek.At(1), _duration.At(2));

        _favorite = new Button
        {
            Style = V.Style("SubtleButton"),
            Width = 28,
            Height = 28,
            MinWidth = 0,
            MinHeight = 0,
            CornerRadius = new CornerRadius(14),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Content = _favoriteIcon,
            Visibility = Visibility.Collapsed,
        };
        _favorite.Click += (_, _) =>
        {
            if (_actions.NowPlaying.Current is { } current) _actions.Library.ToggleFavorite(current.Recording);
        };

        // A toggle, so Narrator reads its state. Only the glyph's color shows it on, without the checked fill.
        _repeat = new ToggleButton
        {
            Width = 28,
            Height = 28,
            MinWidth = 0,
            MinHeight = 0,
            Padding = new Thickness(0),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(14),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Content = _repeatIcon,
            Visibility = Visibility.Collapsed,
        }.Tip(L.T("Repeat Surah"));
        foreach (var state in new[] { "", "Checked", "CheckedPointerOver", "CheckedPressed" })
            _repeat.Resources[$"ToggleButtonBackground{state}"] = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
        // Checked/Unchecked, not Click, so a screen reader's Toggle also reaches the model.
        _repeat.Checked += (_, _) => now.RepeatsSurah = true;
        _repeat.Unchecked += (_, _) => now.RepeatsSurah = false;

        var pager = V.Columns(0, 108, 224, 108);
        pager.FlowDirection = FlowDirection.LeftToRight;
        var titleDirection = L.IsArabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        // Equal 28 px outer columns, Repeat and the circular star, keep the calligraphy dead-centre.
        var titleSlot = V.Columns(2, 28, "*", 28);
        titleSlot.Margin = new Thickness(2, 0, 2, 0);
        titleSlot.FlowDirection = titleDirection;
        _title.FlowDirection = titleDirection;
        titleSlot.Add(_repeat.At(0), _title.At(1), _favorite.At(2));
        pager.Add(_previous.At(0), titleSlot.At(1), _next.At(2));
        var capsule = new Border { Style = V.Style("PagerCapsuleBorder"), Child = pager };
        _retry = V.Button(L.T("Retry"), null, now.Retry);
        var volume = new Slider { Width = 140, Minimum = 0, Maximum = 100, Value = _actions.NowPlaying.Player.Volume * 100 };
        volume.Named(L.T("Volume")).ValueChanged += (_, e) =>
        {
            _actions.NowPlaying.Player.Volume = e.NewValue / 100;
            UpdateVolumeGlyph(_actions.NowPlaying.Player.Volume);
        };
        var speaker = V.IconButton(Glyph.Volume, L.T("Volume"), () => { }, 32, 14);
        UpdateVolumeGlyph(_actions.NowPlaying.Player.Volume);
        speaker.Content = _volumeIcon;
        speaker.Flyout = new Flyout { Content = volume };
        var trailing = V.HStack(8, _retry, speaker);
        trailing.HorizontalAlignment = HorizontalAlignment.Right;
        var controls = V.Columns(8, "*", "auto", "*");
        controls.Height = 56;
        controls.Padding = new Thickness(16, 0, 16, 7);
        _play.HorizontalAlignment = HorizontalAlignment.Left;
        controls.Add(_play.At(0), capsule.At(1), trailing.At(2));
        // Where the queue waits at a surah that isn't on this PC, in the āyah lens's place: what
        // happened, and the three ways on. Nothing here changes the queue's order.
        _stopSkip = V.Button(L.T("Skip"), null, now.Skip);
        _stopPlaySaved = V.Button(L.T("Play Downloaded"), null, now.PlayDownloaded);
        _stopText.TextTrimming = TextTrimming.CharacterEllipsis;
        _stopText.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetLiveSetting(_stopText, AutomationLiveSetting.Assertive);
        var stopIcon = V.Icon(Glyph.Warning, 13, "SecondaryIcon");
        stopIcon.VerticalAlignment = VerticalAlignment.Center;
        _stopBand.Add(stopIcon.At(0), _stopText.At(1), V.HStack(8, V.Button(L.T("Retry"), null, now.Retry), _stopSkip, _stopPlaySaved).At(2));
        _stopBand.Padding = new Thickness(16, 6, 16, 8);
        _stopBand.Visibility = Visibility.Collapsed;
        _body = V.VStack(0, time, controls, _lens, _stopBand);
        Content = new Border { Style = V.Style("PlayerBarBorder"), Child = _body };
        this.Named(L.T("Player"));
        AutomationProperties.SetLandmarkType(this, AutomationLandmarkType.Custom);
        AutomationProperties.SetLocalizedLandmarkType(this, L.T("Player"));
        now.Changed += Update;
        _actions.NowPlaying.Player.Changed += Update;
        _actions.NowPlaying.Player.Clock.Tick += UpdateClock;
        _actions.Catalog.Changed += OnCatalogChanged;
        _actions.Library.Changed += UpdateFavorite;
        Update();
    }

    private static Button Neighbour(bool previous, ContentControl name, Action action)
    {
        var icon = V.Icon(previous ? Glyph.Previous : Glyph.Next, 13);
        var row = previous ? V.HStack(6, icon, name) : V.HStack(6, name, icon);
        var button = new Button
        {
            Style = V.Style("SubtleButton"),
            Width = 108,
            Height = 38,
            CornerRadius = new CornerRadius(19),
            Padding = new Thickness(10, 0, 10, 0),
            HorizontalContentAlignment = previous ? HorizontalAlignment.Left : HorizontalAlignment.Right,
            Content = row,
        };
        button.Tip(previous ? L.T("Previous Surah (Ctrl+Left)") : L.T("Next Surah (Ctrl+Right)"));
        button.Click += (_, _) => action();
        button.PointerEntered += (_, _) => name.Opacity = 1;
        button.PointerExited += (_, _) => name.Opacity = 0.6;
        return button;
    }

    private void UpdateVolumeGlyph(double volume) =>
        _volumeIcon.Glyph = volume <= 0 ? "\uE74F" : volume < 0.34 ? "\uE993" : volume < 0.67 ? "\uE994" : Glyph.Volume;

    private void OnCatalogChanged()
    {
        _shownItem = null;
        _shownFavorite = null;
        _shownFavoriteTitle = null;
        _shownPreviousChapterId = -1;
        _shownNextChapterId = -1;
        Update();
    }

    public void Dispose()
    {
        _actions.NowPlaying.Changed -= Update;
        _actions.NowPlaying.Player.Changed -= Update;
        _actions.NowPlaying.Player.Clock.Tick -= UpdateClock;
        _actions.Catalog.Changed -= OnCatalogChanged;
        _actions.Library.Changed -= UpdateFavorite;
        _lens.Dispose();
    }

    private void EndScrub()
    {
        if (!_scrubbing) return;
        _scrubbing = false;
        Seek(_seek.Value);
    }

    private void Seek(double target) =>
        _actions.NowPlaying.Player.Seek(Math.Clamp(target, 0, _actions.NowPlaying.Player.Duration * 0.999));

    private void Update()
    {
        var now = _actions.NowPlaying;
        var player = _actions.NowPlaying.Player;
        var item = now.Current;
        if (!ReferenceEquals(item, _shownItem) || _title.Content == null)
        {
            _shownItem = item;
            _scrubbing = false;
            // Parent stays null until the content joins the live tree, and two updates can land in one tick.
            if (_title.Content is Panel previousPanel) previousPanel.Children.Remove(_error);
            if (item == null)
            {
                _byline = null;
                _title.ContextFlyout = null;
                Grid.SetColumn(_title, 0);
                Grid.SetColumnSpan(_title, 3);
                var emptyTitle = V.Text(L.T("No surah selected"), 13, semibold: true);
                emptyTitle.TextAlignment = TextAlignment.Center;
                var emptySubtitle = V.Secondary(L.T("Choose a reciter to start listening"), 10.5);
                emptySubtitle.TextAlignment = TextAlignment.Center;
                var empty = V.VStack(1, emptyTitle, emptySubtitle);
                empty.HorizontalAlignment = HorizontalAlignment.Center;
                _title.Content = empty;
            }
            else
            {
                Grid.SetColumn(_title, 1);
                Grid.SetColumnSpan(_title, 1);
                _title.ContextFlyout ??= V.Menu(items =>
                {
                    if (_actions.NowPlaying.Current is { } current) _actions.Menu(items, current.Recording, _actions.NowPlaying.Player.Play);
                });
                var calligraphy = V.Link(Calligraphy(item.Chapter.Id, 22, 160), () => _actions.Router.OpenRecording(item.Edition, item.Chapter.Id), item.Chapter.DisplayName);
                calligraphy.HorizontalAlignment = HorizontalAlignment.Stretch;
                calligraphy.HorizontalContentAlignment = HorizontalAlignment.Center;
                var byline = new Grid
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    FlowDirection = L.IsArabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
                };
                // An import has no calligraphy, so its title is in the byline in every language.
                if (L.IsArabic && item.Import == null)
                {
                    byline.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    byline.Add(_actions.ReciterName(item.Recording, 10.5).At(0));
                }
                else
                {
                    byline.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    byline.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    byline.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    var dot = V.Secondary("·", 10.5);
                    dot.Margin = new Thickness(4, 0, 4, 0);
                    dot.VerticalAlignment = VerticalAlignment.Center;
                    byline.Add(
                        V.Link(item.Chapter.DisplayName, () => _actions.Router.OpenRecording(item.Edition, item.Chapter.Id), 10.5).At(0),
                        dot.At(1),
                        _actions.ReciterName(item.Recording, 10.5).At(2));
                }
                _byline = byline;
                _title.Content = item.Import == null ? V.VStack(1, calligraphy, byline, _error) : V.VStack(1, byline, _error);
            }
        }
        UpdateFavorite();
        var previousItem = now.PreviousItem;
        var previousId = previousItem?.Chapter.Id;
        if (previousId != _shownPreviousChapterId)
        {
            _shownPreviousChapterId = previousId;
            _previousName.Content = previousId is int id ? Calligraphy(id, 15, 62) : null;
        }
        var prevStatus = previousItem?.Chapter.DisplayName ?? "";
        if (prevStatus != _shownPreviousStatus)
        {
            _shownPreviousStatus = prevStatus;
            AutomationProperties.SetItemStatus(_previous, prevStatus);
        }

        var nextItem = now.NextItem;
        var nextId = nextItem?.Chapter.Id;
        if (nextId != _shownNextChapterId)
        {
            _shownNextChapterId = nextId;
            _nextName.Content = nextId is int id ? Calligraphy(id, 15, 62) : null;
        }
        var nextStatus = nextItem?.Chapter.DisplayName ?? "";
        if (nextStatus != _shownNextStatus)
        {
            _shownNextStatus = nextStatus;
            AutomationProperties.SetItemStatus(_next, nextStatus);
        }
        _previous.IsEnabled = item != null;
        _next.IsEnabled = now.NextItem != null;
        _play.IsEnabled = now.CanPlay;
        var stop = now.Stop;
        if (stop != _shownStop)
        {
            _shownStop = stop;
            _stopBand.Visibility = stop == null ? Visibility.Collapsed : Visibility.Visible;
            if (stop != null)
            {
                _stopText.Inlines.Clear();
                _stopText.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = L.F("{0} isn’t downloaded", stop.Title), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
                _stopText.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run
                {
                    Text = "  " + (stop.IsOffline ? L.T("You’re offline.") : L.T("Could not connect.")) + " "
                        + L.F("{0} of {1} surahs in this queue are saved on this PC.", stop.Saved, stop.Total),
                });
                _stopPlaySaved.IsEnabled = stop.Saved > 0;
                FrameworkElementAutomationPeer.FromElement(_stopText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
        }
        _stopSkip.IsEnabled = now.NextItem != null;
        var error = stop != null ? null : now.ErrorMessage ?? (player.State == PlaybackState.Failed ? L.T("Couldn't play this surah") : null);
        _error.Text = error ?? "";
        _error.Visibility = error == null ? Visibility.Collapsed : Visibility.Visible;
        if (_byline != null) _byline.Visibility = error == null ? Visibility.Visible : Visibility.Collapsed;
        if (error != _announcedError)
        {
            _announcedError = error;
            if (error != null) FrameworkElementAutomationPeer.FromElement(_error)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
        _retry.Visibility = error == null ? Visibility.Collapsed : Visibility.Visible;
        var busy = error == null && (now.IsLoading || player.State is PlaybackState.Preparing or PlaybackState.Buffering);
        _ring.IsActive = busy;
        _ring.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        _playIcon.Visibility = busy ? Visibility.Collapsed : Visibility.Visible;
        _playIcon.Glyph = player.IsPlaying ? Glyph.Pause : Glyph.Play;
        _play.Tip(player.IsActive ? L.T("Pause (Space)") : L.T("Play (Space)"));
        _seek.IsEnabled = item != null && player.Duration > 0;
        _updating = true;
        _seek.Maximum = Math.Max(player.Duration, 1);
        _updating = false;
        _duration.Text = item == null || player.Duration <= 0 ? "" : Text.ClockTime(player.Duration);
        _lens.Visibility = item != null && stop == null && (now.HasTiming || now.IsTimingLoading) ? Visibility.Visible : Visibility.Collapsed;
        _lens.Refresh();
        UpdateClock();
    }

    private void UpdateFavorite()
    {
        var item = _actions.NowPlaying.Current;
        if (item == null)
        {
            _favorite.Visibility = _repeat.Visibility = Visibility.Collapsed;
            _shownFavorite = null;
            _shownFavoriteTitle = null;
            return;
        }
        _favorite.Visibility = _repeat.Visibility = Visibility.Visible;
        var repeats = _actions.NowPlaying.RepeatsSurah;
        _repeat.IsChecked = repeats;
        _repeatIcon.Style = V.Style(repeats ? "AccentIcon" : "TertiaryIcon");
        var isFavorite = _actions.Library.IsFavorite(item.Recording);
        var title = item.Chapter.DisplayName;
        if (_shownFavorite == isFavorite && _shownFavoriteTitle == title) return;
        _shownFavorite = isFavorite;
        _shownFavoriteTitle = title;
        _favoriteIcon.Glyph = isFavorite ? Glyph.Star : Glyph.StarOutline;
        _favoriteIcon.Style = V.Style(isFavorite ? "AccentIcon" : "TertiaryIcon");
        _favorite.Tip(isFavorite ? L.F("Remove {0} from Favorites", title) : L.F("Add {0} to Favorites", title));
    }

    private FrameworkElement Calligraphy(int id, double height, double maxWidth)
    {
        if (SurahArtwork.Outline(id) is not { } outline) return V.Text(_actions.Catalog.Chapter(id)?.DisplayName ?? L.Number(id), height * 0.6);
        // Font outlines overlap, so they fill by winding as GDI+ and DirectWrite do; even-odd erased Al-Fatihah.
        var geometry = new PathGeometry { FillRule = FillRule.Nonzero };
        PathFigure? figure = null;
        for (var i = 0; i < outline.Points.Length; i++)
        {
            var type = outline.Types[i] & 7;
            if (type == 0)
            {
                figure = new PathFigure { StartPoint = outline.Points[i], IsFilled = true };
                geometry.Figures.Add(figure);
            }
            else if (figure != null && type == 1) figure.Segments.Add(new LineSegment { Point = outline.Points[i] });
            else if (figure != null && type == 3 && i + 2 < outline.Points.Length)
            {
                figure.Segments.Add(new BezierSegment { Point1 = outline.Points[i], Point2 = outline.Points[i + 1], Point3 = outline.Points[i + 2] });
                i += 2;
            }
            if (figure != null && (outline.Types[i] & 0x80) != 0) figure.IsClosed = true;
        }
        var width = Math.Min(maxWidth, height * outline.Width / outline.Height);
        return new Microsoft.UI.Xaml.Shapes.Path { Style = V.Style("CalligraphyPath"), Data = geometry, Stretch = Stretch.Uniform, FlowDirection = FlowDirection.LeftToRight, Width = width, Height = Math.Min(height, width * outline.Height / outline.Width), HorizontalAlignment = HorizontalAlignment.Center };
    }

    private void UpdateTimeText(double time)
    {
        var hasItem = _actions.NowPlaying.Current != null;
        _elapsed.Text = hasItem ? Text.ClockTime(time) : "";
        AutomationProperties.SetItemStatus(_seek, hasItem ? L.F("{0} of {1}", Text.ClockTime(time), Text.ClockTime(_actions.NowPlaying.Player.Duration)) : "");
    }

    private void UpdateClock()
    {
        if (_scrubbing) return;
        var time = _actions.NowPlaying.Player.Elapsed;
        _updating = true;
        _seek.Value = _actions.NowPlaying.Current == null ? 0 : Math.Min(time, _seek.Maximum);
        _updating = false;
        UpdateTimeText(time);
    }
}
