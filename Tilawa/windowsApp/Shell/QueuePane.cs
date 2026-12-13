using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using TilawaWindows.Core;
using TilawaWindows.Playback;
using TilawaWindows.Ui;
using Windows.ApplicationModel.DataTransfer;

namespace TilawaWindows.Shell;

/// <summary>
/// The queue pane beside the page: Now Playing, then the upcoming surahs in playback order.
/// Deferred while collapsed and natively virtualized while open so playing a 114-surah edition
/// creates zero hidden controls and opening the pane realizes only the ~12 visible rows.
/// </summary>
public sealed partial class QueuePane : UserControl, IDisposable
{
    private readonly ContentControl _now = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, IsTabStop = false };
    private ObservableCollection<QueueEntry> _upcoming = [];
    private readonly TextBlock _empty = new() { Style = V.Style("SecondaryText"), FontSize = 13, TextWrapping = TextWrapping.Wrap };
    private readonly Button _clear;
    private readonly TextBlock _upNextCount = V.Secondary("", 11);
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
    private CancellationTokenSource _openCts = new();
    private QueueItem? _shownCurrent;
    private bool _built;
    private bool _dirty = true;
    private NumberPlayButton? _currentPlay;
    private FontIcon? _currentPlayIcon;
    private TextBlock? _currentLength;
    private bool _currentLengthResolved;

    public QueuePane()
    {
        var title = V.Text(L.T("Now Playing"), 14, semibold: true);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        title.Margin = new Thickness(4, 0, 0, 0);
        title.VerticalAlignment = VerticalAlignment.Center;
        _titleBand.Child = title;

        _clear = new Button { Content = V.Text(L.T("Clear"), 12, "AccentText", semibold: true), Style = V.Style("SubtleButton"), Padding = new Thickness(8, 2, 8, 2) };
        _clear.Tip(L.T("Clear upcoming surahs")).Click += (_, _) => Services.NowPlaying.ClearUpcoming();
        AutomationProperties.SetName(_clear, L.T("Clear Upcoming Queue"));
        var upNext = V.Columns(8, "*", "auto");
        var upNextTitle = V.Text(L.T("Up Next"), 13, semibold: true);
        AutomationProperties.SetHeadingLevel(upNextTitle, AutomationHeadingLevel.Level3);
        var upNextHeading = V.HStack(8, upNextTitle, _upNextCount);
        upNextHeading.VerticalAlignment = VerticalAlignment.Center;
        upNext.Add(upNextHeading.At(0), _clear.At(1));
        upNext.Margin = new Thickness(4, 8, 0, 0);
        _empty.Margin = new Thickness(4, 6, 4, 0);

        var header = V.VStack(4, _titleBand, _now, upNext, _empty);
        header.Padding = new Thickness(12, 0, 12, 4);

        _list = new VirtualListView(
            L.T("Up Next"),
            "VirtualQueueRowTemplate",
            "QueueItem",
            (container, root, item, showsDivider) => ((QueueRow)root).Bind(container, (QueueEntry)item, showsDivider, _openCts.Token),
            root => ((QueueRow)root).Unbind(),
            reorderable: true)
        {
            Header = header,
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

        // The pane runs up behind the transparent title bar, as on macOS: its title sits level with
        // the caption buttons and scrolls with the list, which passes under the title bar and fades
        // into it there, as under macOS's toolbar. WinUI's acrylic blurs too heavily to show the
        // rows and cannot fade at its edge, so this is a gradient instead.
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
        if (Services.Router.ShowsQueue) Update();
    }

    /// <summary>The title bar's height, which the band holding the pane's title matches.</summary>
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
        // It deepens over the first few pixels of scroll, so "Now Playing" fades as it leaves.
        scroller.ViewChanged += (_, _) => _titleBarFade.Opacity = Math.Min(1, scroller.VerticalOffset / 16);
    }

    public void Dispose()
    {
        Services.NowPlaying.Changed -= OnNowPlayingChanged;
        Services.Player.Changed -= OnPlayerChanged;
        Services.Router.QueueToggled -= OnQueueToggled;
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
            if (_dirty)
            {
                Update();
            }
            else
            {
                RefreshCurrent();
                if (_shownCurrent != null && _currentLength != null && !_currentLengthResolved)
                    LoadCurrentLength(_shownCurrent, _currentLength, _openCts.Token);
                foreach (var row in _list.RealizedRows)
                    if (row is QueueRow queueRow) queueRow.EnsureLength(_openCts.Token);
            }
        }
        else
        {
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
        var current = nowPlaying.Current;
        if (!_built || !ReferenceEquals(current, _shownCurrent))
        {
            _built = true;
            _shownCurrent = current;
            _currentPlay = null;
            _currentLength = null;
            _currentLengthResolved = false;
            if (current == null)
            {
                _currentPlayIcon = null;
                _now.Content = V.Text(L.T("Not Playing"), 13, "SecondaryText");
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
            var singleAdvance = _upcoming.Count > 0 && upcoming.Count == _upcoming.Count - 1;
            if (singleAdvance)
            {
                for (var i = 0; i < upcoming.Count; i++)
                {
                    if (_upcoming[i + 1].Id != upcoming[i].Id) { singleAdvance = false; break; }
                }
            }
            if (singleAdvance)
            {
                _upcoming.RemoveAt(0);
            }
            else
            {
                _upcoming = new ObservableCollection<QueueEntry>(upcoming);
                _list.ItemsSource = _upcoming;
            }
            _list.RefreshDividers();
        }
        _clear.Visibility = upcoming.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _upNextCount.Text = upcoming.Count > 0 ? L.Number(upcoming.Count) : "";
        _empty.Text = current == null ? L.T("Play a surah or add one from its menu.") : L.T("No upcoming surahs");
        _empty.Visibility = upcoming.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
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
    private readonly Button _more;
    private QueueEntry? _entry;
    private CancellationTokenSource? _lengthCts;
    private int _lengthGeneration;
    private bool _showsDivider = true;
    private bool _lengthResolved;

    public QueueRow()
    {
        MinHeight = 52;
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
        CancelLength();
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

        var url = item.AudioUrl;
        if (SurahLengths.TryGetSeconds(url, out var cached))
        {
            _length.Text = Text.ClockTime(cached);
            _lengthResolved = true;
        }
        else
        {
            _length.Text = "";
            _lengthResolved = false;
            LoadLength(url, ++_lengthGeneration, paneToken);
        }
    }

    public void EnsureLength(CancellationToken paneToken)
    {
        if (_entry is not { } entry || _lengthResolved || _lengthCts != null) return;
        var url = entry.Item.AudioUrl;
        if (SurahLengths.TryGetSeconds(url, out var cached))
        {
            _length.Text = Text.ClockTime(cached);
            _lengthResolved = true;
        }
        else
        {
            LoadLength(url, ++_lengthGeneration, paneToken);
        }
    }

    public void Unbind()
    {
        CancelLength();
        _byline.Unbind();
        _entry = null;
        _lengthResolved = false;
    }

    public void Activate(ListViewItem container)
    {
        if (_entry is { } e) Services.NowPlaying.PlayQueued(e.Id);
    }

    private void CancelLength()
    {
        _lengthGeneration++;
        if (_lengthCts is not { } cts) return;
        _lengthCts = null;
        try { cts.Cancel(); }
        finally { cts.Dispose(); }
    }

    private async void LoadLength(string url, int generation, CancellationToken paneToken)
    {
        var cts = _lengthCts = CancellationTokenSource.CreateLinkedTokenSource(paneToken);
        try
        {
            var seconds = await SurahLengths.SecondsAsync(url, cts.Token);
            if (generation != _lengthGeneration || _entry?.Item.AudioUrl != url || cts.IsCancellationRequested) return;
            _lengthResolved = true;
            _length.Text = seconds is double value ? Text.ClockTime(value) : "";
        }
        catch (Exception) { }
        finally
        {
            if (ReferenceEquals(_lengthCts, cts))
            {
                _lengthCts = null;
                cts.Dispose();
            }
        }
    }
}
