using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using TilawaWindows.Core;
using TilawaWindows.Playback;
using TilawaWindows.Ui;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace TilawaWindows.Shell;

/// <summary>
/// The queue pane beside the page: Played (when non-empty), Now Playing, and Up Next in playback order.
/// Deferred while collapsed and natively virtualized while open so playing a 114-surah edition
/// creates zero hidden controls and opening the pane realizes only the visible rows.
/// </summary>
public sealed partial class QueuePane : UserControl, IDisposable
{
    private readonly PlayedRowFactory _playedFactory = new();
    private readonly HashSet<PlayedQueueRow> _realizedPlayed = [];
    private ObservableCollection<QueueEntry> _played = [];
    private readonly ItemsRepeater _playedRepeater;
    private readonly TextBlock _playedCount = V.Secondary("", 11);
    private readonly StackPanel _playedSection;
    private readonly ContentControl _now = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, IsTabStop = false };
    private readonly ObservableCollection<QueueEntry> _upcoming = [];
    private readonly TextBlock _empty = new() { Style = V.Style("SecondaryText"), FontSize = 13, TextWrapping = TextWrapping.Wrap };
    private readonly Button _clear;
    private readonly TextBlock _upNextCount = V.Secondary("", 11);
    private readonly StackPanel _header;
    private readonly VirtualListView _list;
    private readonly Border _titleBand = new() { Height = 48 };
    // Reaches a little below the title bar so the list fades out rather than meeting an edge.
    private const double FadeOverhang = 12;
    private readonly Border _titleBarFade = new()
    {
        Style = V.Style("TitleBarFade"),
        Height = 48 + FadeOverhang,
        VerticalAlignment = VerticalAlignment.Top,
        IsHitTestVisible = false,
        Opacity = 0,
    };
    private readonly TextBlock _nowPlayingTitle = V.Text(L.T("Listening Now"), 13, semibold: true);
    private readonly Border _filler = new() { Height = 0 };
    private ScrollViewer? _scroller;
    private CancellationTokenSource _openCts = new();
    private QueueItem? _shownCurrent;
    private bool _built;
    private bool _dirty = true;
    private bool _pendingAnchor;
    private bool _layoutHooked;
    private int _anchorGeneration;
    private NumberPlayButton? _currentPlay;
    private FontIcon? _currentPlayIcon;
    private TextBlock? _currentLength;
    private bool _currentLengthResolved;

    public QueuePane()
    {
        var playedTitle = V.Text(L.T("Listened"), 13, semibold: true);
        AutomationProperties.SetHeadingLevel(playedTitle, AutomationHeadingLevel.Level2);
        _playedCount.VerticalAlignment = VerticalAlignment.Center;
        var playedHeading = V.HStack(8, playedTitle, _playedCount);
        playedHeading.Margin = new Thickness(4, 0, 0, 2);

        _playedRepeater = new ItemsRepeater
        {
            ItemTemplate = _playedFactory,
            VerticalCacheLength = 1.0,
            Layout = new StackLayout { Orientation = Orientation.Vertical },
            ItemsSource = _played,
        };
        AutomationProperties.SetName(_playedRepeater, L.T("Listened"));
        _playedRepeater.ElementPrepared += (_, args) =>
        {
            if (args.Element is PlayedQueueRow row && args.Index >= 0 && args.Index < _played.Count)
            {
                row.Bind(_played[args.Index], showsDivider: args.Index < _played.Count - 1, _openCts.Token);
                _realizedPlayed.Add(row);
            }
        };
        _playedRepeater.ElementClearing += (_, args) =>
        {
            if (args.Element is PlayedQueueRow row)
            {
                _realizedPlayed.Remove(row);
                row.Unbind();
            }
        };

        _playedSection = V.VStack(4, playedHeading, _playedRepeater);
        _playedSection.Margin = new Thickness(0, 0, 0, 12);
        _playedSection.Visibility = Visibility.Collapsed;

        AutomationProperties.SetHeadingLevel(_nowPlayingTitle, AutomationHeadingLevel.Level2);
        _nowPlayingTitle.Margin = new Thickness(4, 0, 0, 2);

        _clear = new Button { Content = V.Text(L.T("Clear"), 12, "AccentText", semibold: true), Style = V.Style("SubtleButton"), Padding = new Thickness(8, 2, 8, 2) };
        _clear.Tip(L.T("Clear upcoming surahs")).Click += (_, _) => Services.NowPlaying.ClearUpcoming();
        AutomationProperties.SetName(_clear, L.T("Clear Upcoming Queue"));
        var upNext = V.Columns(8, "*", "auto");
        var upNextTitle = V.Text(L.T("Up Next"), 13, semibold: true);
        AutomationProperties.SetHeadingLevel(upNextTitle, AutomationHeadingLevel.Level2);
        _upNextCount.VerticalAlignment = VerticalAlignment.Center;
        var upNextHeading = V.HStack(8, upNextTitle, _upNextCount);
        upNextHeading.VerticalAlignment = VerticalAlignment.Center;
        upNext.Add(upNextHeading.At(0), _clear.At(1));
        upNext.Margin = new Thickness(4, 4, 0, 0);
        _empty.Margin = new Thickness(4, 6, 4, 0);

        _header = V.VStack(4, _titleBand, _playedSection, _nowPlayingTitle, _now, upNext, _empty);
        _header.Padding = new Thickness(12, 0, 12, 4);

        _list = new VirtualListView(
            L.T("Up Next"),
            "VirtualQueueRowTemplate",
            "QueueItem",
            (container, root, item, showsDivider) => ((QueueRow)root).Bind(container, (QueueEntry)item, showsDivider, _openCts.Token),
            root => ((QueueRow)root).Unbind(),
            reorderable: true)
        {
            Header = _header,
            Footer = _filler,
            ItemsSource = _upcoming,
            Padding = new Thickness(12, 0, 12, 12),
        };
        ScrollViewer.SetHorizontalScrollMode(_list, ScrollMode.Disabled);
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        _list.DragItemsCompleted += (_, e) =>
        {
            if (e.DropResult == DataPackageOperation.Move)
            {
                Services.NowPlaying.ReorderUpcoming(_upcoming.Select(entry => entry.Id).ToList());
                _list.RefreshDividers();
            }
        };

        // The pane runs up behind the transparent title bar: an empty spacer holds the caption band
        // height and content scrolls under the top fade gradient as it leaves the viewport.
        _list.SizeChanged += HookScroll;
        var root = new Grid();
        root.Add(_list, _titleBarFade);
        Content = root;
        AutomationProperties.SetName(this, L.T("Queue"));
        AutomationProperties.SetLandmarkType(this, AutomationLandmarkType.Custom);
        AutomationProperties.SetLocalizedLandmarkType(this, L.T("Queue"));

        Services.NowPlaying.Changed += OnNowPlayingChanged;
        Services.Player.Changed += OnPlayerChanged;
        Services.Router.QueueToggled += OnQueueToggled;
        if (Services.Router.ShowsQueue)
        {
            _pendingAnchor = true;
            Update();
            ScheduleAnchor();
        }
    }

    /// <summary>The title bar's height, which the top spacer and fade band match.</summary>
    public double TitleBarHeight
    {
        set
        {
            _titleBand.Height = value;
            _titleBarFade.Height = value + FadeOverhang;
        }
    }

    // The pane starts collapsed, and a collapsed list has no template, so its scroll viewer exists
    // only once the pane is first shown and laid out.
    private void HookScroll(object sender, SizeChangedEventArgs e)
    {
        if (VisualTreeHelper.GetChildrenCount(_list) == 0 ||
            ((FrameworkElement)VisualTreeHelper.GetChild(_list, 0)).FindName("ScrollViewer") is not ScrollViewer scroller) return;
        _list.SizeChanged -= HookScroll;
        _scroller = scroller;
        scroller.ViewChanged += OnScrollChanged;
        if (_pendingAnchor) ScheduleAnchor();
    }

    private void OnScrollChanged(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        if (_scroller != null) _titleBarFade.Opacity = Math.Min(1, _scroller.VerticalOffset / 16);
    }

    public void Dispose()
    {
        Services.NowPlaying.Changed -= OnNowPlayingChanged;
        Services.Player.Changed -= OnPlayerChanged;
        Services.Router.QueueToggled -= OnQueueToggled;
        _list.SizeChanged -= HookScroll;
        DetachLayoutAnchor();
        if (_scroller != null) _scroller.ViewChanged -= OnScrollChanged;
        _anchorGeneration++;
        CancelProbes();
        _openCts.Dispose();
    }

    private void OnQueueToggled()
    {
        if (Services.Router.ShowsQueue)
        {
            if (_openCts.IsCancellationRequested)
            {
                _openCts.Dispose();
                _openCts = new CancellationTokenSource();
            }
            _pendingAnchor = true;
            if (_dirty)
            {
                Update();
            }
            else
            {
                RefreshCurrent();
                if (_shownCurrent != null && _currentLength != null && !_currentLengthResolved)
                    LoadCurrentLength(_shownCurrent, _currentLength, _openCts.Token);
                foreach (var row in _realizedPlayed)
                    row.EnsureLength(_openCts.Token);
                foreach (var row in _list.RealizedRows)
                    if (row is QueueRow queueRow) queueRow.EnsureLength(_openCts.Token);
            }
            ScheduleAnchor();
        }
        else
        {
            _pendingAnchor = false;
            _anchorGeneration++;
            DetachLayoutAnchor();
            CancelProbes();
        }
    }

    private void OnNowPlayingChanged()
    {
        if (!Services.Router.ShowsQueue)
        {
            _dirty = true;
            return;
        }
        Update();
    }

    private void OnPlayerChanged()
    {
        if (!Services.Router.ShowsQueue) return;
        RefreshCurrent();
    }

    private void CancelProbes()
    {
        try { _openCts.Cancel(); } catch (ObjectDisposedException) { }
    }

    private void Update()
    {
        _dirty = false;
        var nowPlaying = Services.NowPlaying;

        var played = nowPlaying.Played;
        SyncPlayed(played);
        _playedSection.Visibility = played.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _playedCount.Text = played.Count > 0 ? L.Number(played.Count) : "";

        var current = nowPlaying.Current;
        if (!_built || !ReferenceEquals(current, _shownCurrent))
        {
            // Each new surah brings Now Playing back to the top.
            if (_built)
            {
                _pendingAnchor = true;
                ScheduleAnchor();
            }
            _built = true;
            _shownCurrent = current;
            _currentPlay = null;
            _currentLength = null;
            _currentLengthResolved = false;
            if (current == null)
            {
                _currentPlayIcon = null;
                _now.Content = V.Text(L.T("No surah selected"), 13, "SecondaryText");
                ((FrameworkElement)_now.Content).Margin = new Thickness(4, 0, 0, 8);
            }
            else
            {
                _currentPlayIcon = V.Icon(Glyph.Play, 11, "AccentIcon");
                var track = BuildCurrentTrack(current, _currentPlayIcon, out _currentPlay, out _currentLength, out var menu);
                _now.Content = new Border
                {
                    Style = V.Style("CurrentRowBorder"),
                    CornerRadius = new CornerRadius(4),
                    Margin = new Thickness(0, 0, 0, 8),
                    ContextFlyout = menu,
                    Child = track,
                };
                LoadCurrentLength(current, _currentLength, _openCts.Token);
            }
        }
        RefreshCurrent();

        var upcoming = nowPlaying.Upcoming;
        var sameOrder = upcoming.Count == _upcoming.Count;
        if (sameOrder)
        {
            for (var i = 0; i < upcoming.Count; i++)
            {
                if (_upcoming[i].Id != upcoming[i].Id) { sameOrder = false; break; }
            }
        }
        if (!sameOrder)
        {
            if (upcoming.Count < _upcoming.Count && _scroller != null)
            {
                // Rows leaving a short Up Next would let the list fall short and slide Now Playing down,
                // so the room under it takes their place at once and is trimmed once laid out.
                var rowHeight = (_list.ContainerFromIndex(0) as FrameworkElement)?.ActualHeight ?? 52;
                _filler.Height += (_upcoming.Count - upcoming.Count + 1) * rowHeight;
                DispatcherQueue?.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
                {
                    if (Services.Router.ShowsQueue) SizeFiller();
                });
            }
            // Changed in place: a new source would send the list back to the top.
            var keep = new HashSet<Guid>(upcoming.Select(entry => entry.Id));
            for (var i = _upcoming.Count - 1; i >= 0; i--)
                if (!keep.Contains(_upcoming[i].Id)) _upcoming.RemoveAt(i);
            for (var i = 0; i < upcoming.Count; i++)
            {
                if (i < _upcoming.Count && _upcoming[i].Id == upcoming[i].Id) continue;
                var from = -1;
                for (var j = i + 1; j < _upcoming.Count; j++)
                    if (_upcoming[j].Id == upcoming[i].Id) { from = j; break; }
                if (from >= 0) _upcoming.Move(from, i);
                else _upcoming.Insert(i, upcoming[i]);
            }
            _list.RefreshDividers();
        }
        _clear.Visibility = upcoming.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _upNextCount.Text = upcoming.Count > 0 ? L.Number(upcoming.Count) : "";
        _empty.Text = current == null ? L.T("Play a surah or add one from its menu.") : L.T("No upcoming surahs");
        _empty.Visibility = upcoming.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SyncPlayed(IReadOnlyList<QueueEntry> played)
    {
        if (SameEntries(_played, played)) return;

        if (played.Count == _played.Count + 1 && HasPrefix(_played, played))
        {
            _played.Add(played[^1]);
            RefreshPlayedDividers();
            return;
        }
        if (played.Count < _played.Count && HasPrefix(played, _played))
        {
            while (_played.Count > played.Count) _played.RemoveAt(_played.Count - 1);
            RefreshPlayedDividers();
            return;
        }

        _played = new ObservableCollection<QueueEntry>(played);
        _playedRepeater.ItemsSource = _played;
        RefreshPlayedDividers();
    }

    private static bool SameEntries(IReadOnlyList<QueueEntry> a, IReadOnlyList<QueueEntry> b)
    {
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
            if (a[i].Id != b[i].Id) return false;
        return true;
    }

    private static bool HasPrefix(IReadOnlyList<QueueEntry> prefix, IReadOnlyList<QueueEntry> list)
    {
        for (var i = 0; i < prefix.Count; i++)
            if (prefix[i].Id != list[i].Id) return false;
        return true;
    }

    private void RefreshPlayedDividers()
    {
        for (var i = 0; i < _played.Count; i++)
        {
            if (_playedRepeater.TryGetElement(i) is PlayedQueueRow row)
                row.ShowsDivider = i < _played.Count - 1;
        }
    }

    private void ScheduleAnchor()
    {
        var gen = ++_anchorGeneration;
        DispatcherQueue?.TryEnqueue(() => ApplyAnchor(gen, pass: 0, lastAppliedTarget: null));
    }

    private void AttachLayoutAnchor()
    {
        if (_layoutHooked) return;
        _layoutHooked = true;
        _list.LayoutUpdated += OnListLayoutUpdated;
    }

    private void DetachLayoutAnchor()
    {
        if (!_layoutHooked) return;
        _layoutHooked = false;
        _list.LayoutUpdated -= OnListLayoutUpdated;
    }

    private void OnListLayoutUpdated(object? sender, object e)
    {
        if (!_pendingAnchor || !Services.Router.ShowsQueue)
        {
            DetachLayoutAnchor();
            return;
        }
        if (_list.ActualHeight > 0 && _header.ActualHeight > 0 && (_played.Count == 0 || _playedRepeater.ActualHeight > 0))
        {
            DetachLayoutAnchor();
            ScheduleAnchor();
        }
    }

    private void ApplyAnchor(int gen, int pass, double? lastAppliedTarget)
    {
        if (!_pendingAnchor || gen != _anchorGeneration || !Services.Router.ShowsQueue) return;
        if (_scroller == null) return;

        if (_list.ActualHeight <= 0 || _header.ActualHeight <= 0 || (_played.Count > 0 && _playedRepeater.ActualHeight <= 0))
            _list.UpdateLayout();

        if (_list.ActualHeight <= 0 || _header.ActualHeight <= 0 || (_played.Count > 0 && _playedRepeater.ActualHeight <= 0))
        {
            AttachLayoutAnchor();
            return;
        }

        if (lastAppliedTarget is double prev && Math.Abs(_scroller.VerticalOffset - prev) > 2)
        {
            _pendingAnchor = false;
            return;
        }

        var target = SizeFiller();
        if (pass > 0 && Math.Abs(target - _scroller.VerticalOffset) <= 1)
        {
            _pendingAnchor = false;
            return;
        }
        var applied = Math.Min(target, _scroller.ScrollableHeight);
        _scroller.ChangeView(null, applied, null, disableAnimation: true);
        _titleBarFade.Opacity = Math.Min(1, applied / 16);
        if (pass < 6)
            DispatcherQueue?.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => ApplyAnchor(gen, pass + 1, applied));
        else
            _pendingAnchor = false;
    }

    /// <summary>Sizes the room under a short Up Next so Now Playing can still reach the top, and returns
    /// that offset: Now Playing under the title band, where it is with nothing played, with Played above it.</summary>
    private double SizeFiller()
    {
        _list.UpdateLayout();
        var titleTop = _nowPlayingTitle.TransformToVisual(_header).TransformPoint(default).Y;
        var target = Math.Max(0, titleTop - _titleBand.ActualHeight - _header.Spacing);
        // Rows are measured directly: a freshly shown list places its footer, and reports its extent, a pass late.
        double rows = 0;
        for (var i = 0; i < _upcoming.Count; i++)
            rows += (_list.ContainerFromIndex(i) as FrameworkElement)?.ActualHeight ?? 52;
        var filler = Math.Max(0, target + _scroller!.ViewportHeight - (_header.ActualHeight + rows + _list.Padding.Bottom));
        if (Math.Abs(filler - _filler.Height) > 0.5)
        {
            _filler.Height = filler;
            _list.UpdateLayout();
        }
        return target;
    }

    private void RefreshCurrent()
    {
        if (_currentPlay == null || _currentPlayIcon == null) return;
        var canPause = Services.Player.IsActive;
        _currentPlayIcon.Glyph = canPause ? Glyph.Pause : Glyph.Play;
        _currentPlay.Tip(canPause ? L.T("Pause") : L.T("Play"));
    }

    private static Grid BuildCurrentTrack(QueueItem item, FontIcon icon, out NumberPlayButton playButton, out TextBlock length, out MenuFlyout menu)
    {
        var names = V.SurahTitle(item.Chapter.DisplayName, item.Chapter.SecondaryName, out var english, 13, 13);
        english.FontWeight = FontWeights.SemiBold;
        english.Style = V.Style("AccentText");
        var text = V.VStack(2,
            V.Link(names, () => Services.Router.OpenRecording(item.Edition, item.Chapter.Id), item.Chapter.DisplayName),
            V.Byline(item.Recording, size: 11));
        text.VerticalAlignment = VerticalAlignment.Center;
        length = V.Secondary("", 11.5);
        length.VerticalAlignment = VerticalAlignment.Center;

        menu = V.Menu(items => Menus.Recording(items, item.Recording, Services.Player.Play, queueInsertion: false));
        var more = V.MoreButton(menu, L.F("More actions for {0}", item.Chapter.DisplayName));
        more.VerticalAlignment = VerticalAlignment.Center;

        var grid = V.Columns(8, 26, 28, "*", "auto", 28);
        grid.MinHeight = 52;
        grid.Padding = new Thickness(4, 0, 4, 0);
        playButton = new NumberPlayButton(icon, grid) { VerticalAlignment = VerticalAlignment.Center };
        playButton.SetNumber(item.Chapter.Id);
        playButton.Click += (_, _) => Services.NowPlaying.TogglePlay();
        grid.Add(playButton.At(1), text.At(2), length.At(3), more.At(4));
        return grid;
    }

    private async void LoadCurrentLength(QueueItem item, TextBlock target, CancellationToken token)
    {
        var url = item.AudioUrl;
        if (SurahLengths.TryGetSeconds(url, out var cached))
        {
            target.Text = Text.ClockTime(cached);
            _currentLengthResolved = true;
            return;
        }
        try
        {
            var seconds = await SurahLengths.SecondsAsync(url, token);
            if (token.IsCancellationRequested || !ReferenceEquals(_shownCurrent, item) || !ReferenceEquals(_currentLength, target))
                return;
            _currentLengthResolved = true;
            target.Text = seconds is double value ? Text.ClockTime(value) : "";
        }
        catch (Exception) { }
    }
}

internal sealed partial class PlayedRowFactory : IElementFactory
{
    private readonly Stack<PlayedQueueRow> _pool = [];

    public UIElement GetElement(ElementFactoryGetArgs args) =>
        _pool.Count > 0 ? _pool.Pop() : new PlayedQueueRow();

    public void RecycleElement(ElementFactoryRecycleArgs args)
    {
        if (args.Element is PlayedQueueRow row)
        {
            row.Unbind();
            _pool.Push(row);
        }
    }
}

/// <summary>Shared async duration lookup for recyclable queue rows.</summary>
internal sealed class QueueLengthLoader(TextBlock target)
{
    private string? _url;
    private CancellationTokenSource? _cts;
    private int _generation;
    private bool _resolved;

    public void Bind(string url, CancellationToken paneToken)
    {
        Cancel();
        _url = url;
        if (SurahLengths.TryGetSeconds(url, out var cached))
        {
            target.Text = Text.ClockTime(cached);
            _resolved = true;
        }
        else
        {
            target.Text = "";
            _resolved = false;
            Load(url, ++_generation, paneToken);
        }
    }

    public void Ensure(CancellationToken paneToken)
    {
        if (_url is not { } url || _resolved || _cts != null) return;
        if (SurahLengths.TryGetSeconds(url, out var cached))
        {
            target.Text = Text.ClockTime(cached);
            _resolved = true;
        }
        else
        {
            Load(url, ++_generation, paneToken);
        }
    }

    public void Unbind()
    {
        Cancel();
        _url = null;
        _resolved = false;
    }

    private void Cancel()
    {
        _generation++;
        if (_cts is not { } cts) return;
        _cts = null;
        try { cts.Cancel(); }
        finally { cts.Dispose(); }
    }

    private async void Load(string url, int generation, CancellationToken paneToken)
    {
        var cts = _cts = CancellationTokenSource.CreateLinkedTokenSource(paneToken);
        try
        {
            var seconds = await SurahLengths.SecondsAsync(url, cts.Token);
            if (generation != _generation || _url != url || cts.IsCancellationRequested) return;
            _resolved = true;
            target.Text = seconds is double value ? Text.ClockTime(value) : "";
        }
        catch (Exception) { }
        finally
        {
            if (ReferenceEquals(_cts, cts))
            {
                _cts = null;
                cts.Dispose();
            }
        }
    }
}

/// <summary>Recyclable played surah row in the queue header's virtualized repeater.</summary>
public sealed partial class PlayedQueueRow : UserControl
{
    private static readonly SolidColorBrush TransparentBrush = new(Microsoft.UI.Colors.Transparent);
    private readonly Grid _frame;
    private readonly Border _fill = new() { CornerRadius = new CornerRadius(8), IsHitTestVisible = false };
    private readonly Rectangle _divider = V.RowDivider();
    private readonly FontIcon _playIcon = V.Icon(Glyph.Play, 11, "SecondaryIcon");
    private readonly NumberPlayButton _playButton;
    private readonly TextBlock _title;
    private readonly TextBlock _arabic = V.Text("", 13, "PlayedArabicText");
    private readonly WholePairPanel _names;
    private readonly LinkButton _link;
    private readonly BylineView _byline = new(11, "PlayedMutedText");
    private readonly TextBlock _length = V.Text("", 11.5, "PlayedMutedText");
    private readonly QueueLengthLoader _lengthLoader;
    private readonly Button _more;
    private QueueEntry? _entry;
    private bool _showsDivider = true;
    private bool _isHovered;
    private bool _isPressed;

    public PlayedQueueRow()
    {
        IsTabStop = true;
        UseSystemFocusVisuals = true;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        MinHeight = 52;

        _lengthLoader = new QueueLengthLoader(_length);
        _frame = new Grid { MinHeight = 52, Background = TransparentBrush };
        _playButton = new NumberPlayButton(_playIcon, _frame, "PlayedMutedText") { VerticalAlignment = VerticalAlignment.Center };
        _playButton.Click += (_, _) => { if (_entry is { } e) Services.NowPlaying.PlayPlayed(e.Id); };

        _title = V.Text("", 13, "SecondaryText");
        _title.FontWeight = FontWeights.Medium;
        _arabic.TextTrimming = TextTrimming.None;
        _names = V.WholePair(_title, _arabic, 8);
        _link = V.Link(_names, () =>
        {
            if (_entry is { } e) Services.Router.OpenRecording(e.Item.Edition, e.Item.Chapter.Id);
        }, "");
        var text = V.VStack(2, _link, _byline);
        text.VerticalAlignment = VerticalAlignment.Center;
        _length.VerticalAlignment = VerticalAlignment.Center;

        var menu = V.Menu(items =>
        {
            if (_entry is not { } entry) return;
            Menus.Recording(items, entry.Item.Recording, () => Services.NowPlaying.PlayPlayed(entry.Id), queueInsertion: true);
        });
        ContextFlyout = menu;
        _more = V.MoreButton(menu, L.T("Queue actions"));
        _more.VerticalAlignment = VerticalAlignment.Center;

        var grid = V.Columns(8, 26, 28, "*", "auto", 28);
        grid.MinHeight = 52;
        grid.Padding = new Thickness(4, 0, 4, 0);
        grid.Add(_playButton.At(1), text.At(2), _length.At(3), _more.At(4));

        _divider.IsHitTestVisible = false;
        var contentGrid = new Grid { Padding = new Thickness(4, 0, 4, 0) };
        contentGrid.Add(grid, _divider);

        _frame.Add(_fill, contentGrid);
        _frame.PointerEntered += (_, _) => { _isHovered = true; UpdateFill(); };
        _frame.PointerExited += (_, _) => { _isHovered = false; _isPressed = false; UpdateFill(); };
        _frame.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(_frame).Properties.IsLeftButtonPressed && !V.IsInsideButton(e.OriginalSource, _frame))
            {
                _isPressed = true;
                UpdateFill();
            }
        };
        _frame.PointerReleased += (_, _) => { if (_isPressed) { _isPressed = false; UpdateFill(); } };
        _frame.PointerCaptureLost += (_, _) => { if (_isPressed) { _isPressed = false; UpdateFill(); } };

        DoubleTapped += (_, e) =>
        {
            if (V.IsInsideButton(e.OriginalSource, this)) return;
            e.Handled = true;
            Activate();
        };

        Content = _frame;
    }

    public bool ShowsDivider
    {
        set
        {
            if (_showsDivider == value) return;
            _showsDivider = value;
            _divider.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    public void Bind(QueueEntry entry, bool showsDivider, CancellationToken paneToken)
    {
        _entry = entry;
        ShowsDivider = showsDivider;

        var item = entry.Item;
        _playButton.SetNumber(item.Chapter.Id);
        _playButton.Tip(L.F("Play {0}", item.Chapter.DisplayName));

        _title.Text = item.Chapter.DisplayName;
        _arabic.Text = item.Chapter.SecondaryName ?? "";
        _arabic.Visibility = item.Chapter.SecondaryName == null ? Visibility.Collapsed : Visibility.Visible;
        _names.InvalidateMeasure();
        AutomationProperties.SetName(_link, item.Chapter.DisplayName);
        _byline.Bind(item.Recording);
        AutomationProperties.SetName(_more, L.F("Queue actions for {0}", item.Chapter.DisplayName));

        var baseName = item.Chapter.SecondaryName == null
            ? item.Chapter.DisplayName
            : $"{item.Chapter.DisplayName}, {item.Chapter.SecondaryName}";
        AutomationProperties.SetName(this, L.F("{0}, listened", baseName));

        _lengthLoader.Bind(item.AudioUrl, paneToken);
    }

    public void EnsureLength(CancellationToken paneToken) => _lengthLoader.Ensure(paneToken);

    public void Unbind()
    {
        _lengthLoader.Unbind();
        _byline.Unbind();
        _playButton.ResetHover();
        _isHovered = false;
        _isPressed = false;
        UpdateFill();
        _entry = null;
    }

    public void Activate()
    {
        if (_entry is { } e) Services.NowPlaying.PlayPlayed(e.Id);
    }

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && !V.IsInsideButton(e.OriginalSource, this))
        {
            e.Handled = true;
            Activate();
            return;
        }
        if (e.Key == VirtualKey.Space && !V.IsInsideButton(e.OriginalSource, this))
        {
            e.Handled = true;
            Services.NowPlaying.TogglePlay();
            return;
        }
        base.OnKeyDown(e);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new PlayedRowPeer(this);

    private sealed partial class PlayedRowPeer(PlayedQueueRow owner) : FrameworkElementAutomationPeer(owner), IInvokeProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;

        protected override object GetPatternCore(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Invoke ? this : base.GetPatternCore(patternInterface);

        public void Invoke() => owner.Activate();
    }

    private void UpdateFill()
    {
        var style = _isPressed ? V.Style("RowPressedFill")
            : _isHovered ? V.Style("RowHoverFill")
            : null;
        if (!ReferenceEquals(_fill.Style, style)) _fill.Style = style;
    }
}

/// <summary>Recyclable upcoming surah row in the virtualized queue list.</summary>
public sealed partial class QueueRow : Grid, IVirtualRow
{
    private readonly Rectangle _divider = V.RowDivider();
    private readonly FontIcon _playIcon = V.Icon(Glyph.Play, 11, "SecondaryIcon");
    private readonly NumberPlayButton _playButton;
    private readonly TextBlock _title;
    private readonly TextBlock _arabic = V.Arabic("", 13);
    private readonly WholePairPanel _names;
    private readonly LinkButton _link;
    private readonly BylineView _byline = new(11);
    private readonly TextBlock _length = V.Secondary("", 11.5);
    private readonly QueueLengthLoader _lengthLoader;
    private readonly Button _more;
    private QueueEntry? _entry;
    private bool _showsDivider = true;

    public QueueRow()
    {
        MinHeight = 52;
        _lengthLoader = new QueueLengthLoader(_length);
        var grip = V.Icon(Glyph.Grip, 12, "TertiaryIcon");
        grip.Width = 26;
        grip.VerticalAlignment = VerticalAlignment.Center;

        _playButton = new NumberPlayButton(_playIcon, this) { VerticalAlignment = VerticalAlignment.Center };
        _playButton.Click += (_, _) => { if (_entry is { } e) Services.NowPlaying.PlayQueued(e.Id); };

        _names = V.SurahTitle("", null, out _title, 13, 13);
        _title.FontWeight = FontWeights.SemiBold;
        _arabic.TextTrimming = TextTrimming.None;
        _names.Children.Add(_arabic);
        _link = V.Link(_names, () =>
        {
            if (_entry is { } e) Services.Router.OpenRecording(e.Item.Edition, e.Item.Chapter.Id);
        }, "");
        var text = V.VStack(2, _link, _byline);
        text.VerticalAlignment = VerticalAlignment.Center;
        _length.VerticalAlignment = VerticalAlignment.Center;

        var menu = V.Menu(items =>
        {
            if (_entry is not { } entry) return;
            Menus.Recording(items, entry.Item.Recording, () => Services.NowPlaying.PlayQueued(entry.Id), queueInsertion: false);
            var order = Services.NowPlaying.Upcoming.Select(e => e.Id).ToList();
            var index = order.IndexOf(entry.Id);
            items.Add(new MenuFlyoutSeparator());
            items.Add(V.Item(L.T("Move Up"), () => Services.NowPlaying.MoveQueued(entry.Id, order[index - 1]), index > 0));
            items.Add(V.Item(L.T("Move Down"), () => Services.NowPlaying.MoveQueued(entry.Id, order[index + 1]), index >= 0 && index < order.Count - 1));
            items.Add(V.Item(L.T("Remove from Queue"), () => Services.NowPlaying.RemoveQueued(entry.Id)));
        });
        ContextFlyout = menu;
        _more = V.MoreButton(menu, L.T("Queue actions"));
        _more.VerticalAlignment = VerticalAlignment.Center;

        var grid = V.Columns(8, 26, 28, "*", "auto", 28);
        grid.MinHeight = 52;
        grid.Padding = new Thickness(4, 0, 4, 0);
        grid.Add(grip.At(0), _playButton.At(1), text.At(2), _length.At(3), _more.At(4));
        Children.Add(grid);
        Children.Add(_divider);
    }

    public bool ShowsDivider
    {
        set
        {
            if (_showsDivider == value) return;
            _showsDivider = value;
            _divider.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    public void SetSelected(bool selected) { }

    public void Bind(ListViewItem container, QueueEntry entry, bool showsDivider, CancellationToken paneToken)
    {
        _entry = entry;
        ShowsDivider = showsDivider;

        var item = entry.Item;
        _playButton.SetNumber(item.Chapter.Id);
        _playButton.Tip(L.F("Play {0}", item.Chapter.DisplayName));

        _title.Text = item.Chapter.DisplayName;
        _arabic.Text = item.Chapter.SecondaryName ?? "";
        _arabic.Visibility = item.Chapter.SecondaryName == null ? Visibility.Collapsed : Visibility.Visible;
        _names.InvalidateMeasure();
        AutomationProperties.SetName(_link, item.Chapter.DisplayName);
        _byline.Bind(item.Recording);
        AutomationProperties.SetName(_more, L.F("Queue actions for {0}", item.Chapter.DisplayName));
        AutomationProperties.SetName(container, item.Chapter.SecondaryName == null ? item.Chapter.DisplayName : $"{item.Chapter.DisplayName}, {item.Chapter.SecondaryName}");

        _lengthLoader.Bind(item.AudioUrl, paneToken);
    }

    public void EnsureLength(CancellationToken paneToken) => _lengthLoader.Ensure(paneToken);

    public void Unbind()
    {
        _lengthLoader.Unbind();
        _byline.Unbind();
        _entry = null;
    }

    public void Activate(ListViewItem container)
    {
        if (_entry is { } e) Services.NowPlaying.PlayQueued(e.Id);
    }
}
