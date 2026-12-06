using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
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
    private readonly ObservableCollection<QueueEntry> _upcoming = [];
    private readonly TextBlock _empty = new() { Style = V.Style("SecondaryText"), FontSize = 13, TextWrapping = TextWrapping.Wrap };
    private readonly Button _clear;
    private readonly TextBlock _upNextCount = V.Secondary("", 11);
    private readonly VirtualListView _list;
    private CancellationTokenSource _openCts = new();
    private QueueItem? _shownCurrent;
    private bool _built;
    private bool _dirty = true;
    private Button? _currentPlay;

    public QueuePane()
    {
        var title = V.Text("Now Playing", 14, semibold: true);
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
        title.Margin = new Thickness(4, 16, 0, 6);

        _clear = new Button { Content = V.Text("Clear", 12, "AccentText", semibold: true), Style = V.Style("SubtleButton"), Padding = new Thickness(8, 2, 8, 2) };
        _clear.Tip("Clear upcoming surahs").Click += (_, _) => Services.NowPlaying.ClearUpcoming();
        AutomationProperties.SetName(_clear, "Clear Upcoming Queue");
        var upNext = V.Columns(8, "*", "auto");
        var upNextTitle = V.Text("Up Next", 13, semibold: true);
        AutomationProperties.SetHeadingLevel(upNextTitle, AutomationHeadingLevel.Level3);
        var upNextHeading = V.HStack(8, upNextTitle, _upNextCount);
        upNextHeading.VerticalAlignment = VerticalAlignment.Center;
        upNext.Add(upNextHeading.At(0), _clear.At(1));
        upNext.Margin = new Thickness(4, 8, 0, 0);
        _empty.Margin = new Thickness(4, 6, 4, 0);

        var header = V.VStack(4, title, _now, upNext, _empty);
        header.Padding = new Thickness(12, 0, 12, 4);

        _list = new VirtualListView(
            "Up Next",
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

        Content = new Border
        {
            Style = V.Style("LayerBorder"),
            Child = _list,
        };
        AutomationProperties.SetName(this, "Queue");
        AutomationProperties.SetLandmarkType(this, AutomationLandmarkType.Custom);
        AutomationProperties.SetLocalizedLandmarkType(this, "Queue");

        Services.NowPlaying.Changed += OnNowPlayingChanged;
        Services.Player.Changed += OnPlayerChanged;
        Services.Router.QueueToggled += OnQueueToggled;
        if (Services.Router.ShowsQueue) Update();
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
            if (_dirty) Update();
            else RefreshCurrent();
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
            if (current == null)
            {
                _now.Content = V.Text("Not Playing", 13, "SecondaryText");
                ((FrameworkElement)_now.Content).Margin = new Thickness(4, 0, 0, 8);
            }
            else
            {
                _currentPlay = new Button { Style = V.Style("SubtleButton"), Width = 26, Height = 28, Content = V.Icon(Glyph.Play, 10, "AccentIcon") };
                _currentPlay.Click += (_, _) => Services.NowPlaying.TogglePlay();
                var track = BuildCurrentTrack(current, _currentPlay, _openCts.Token);
                _now.Content = new Border
                {
                    Style = V.Style("CurrentRowBorder"),
                    CornerRadius = new CornerRadius(4),
                    Margin = new Thickness(0, 0, 0, 8),
                    Child = track,
                };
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
            _upcoming.Clear();
            foreach (var entry in upcoming) _upcoming.Add(entry);
            _list.RefreshDividers();
        }
        _clear.Visibility = upcoming.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _upNextCount.Text = upcoming.Count > 0 ? upcoming.Count.ToString() : "";
        _empty.Text = current == null ? "Play a surah or add one from its menu." : "No upcoming surahs";
        _empty.Visibility = upcoming.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshCurrent()
    {
        if (_currentPlay?.Content is not FontIcon icon) return;
        var canPause = Services.Player.IsActive;
        icon.Glyph = canPause ? Glyph.Pause : Glyph.Play;
        _currentPlay.Tip(canPause ? "Pause" : "Play");
    }

    private static Grid BuildCurrentTrack(QueueItem item, FrameworkElement leading, CancellationToken token)
    {
        var title = V.Text(item.Chapter.Name, 13, semibold: true);
        var names = V.HStack(8, title, V.Arabic(item.Chapter.ArabicName, 13));
        var byline = V.Secondary($"{Services.Catalog.Reciter(item.Recording)?.Name ?? item.Recording.ReciterName} · {item.Recording.Style}", 11);
        byline.TextTrimming = TextTrimming.CharacterEllipsis;
        var text = V.VStack(2,
            V.Link(names, () => Services.Router.OpenRecording(item.Edition, item.Chapter.Id), item.Chapter.Name),
            byline);
        text.VerticalAlignment = VerticalAlignment.Center;
        var length = V.Secondary("", 11.5);
        length.VerticalAlignment = VerticalAlignment.Center;
        LoadStaticLength(length, item.AudioUrl, token);

        var grid = V.Columns(8, 26, 28, "*", "auto", 28);
        grid.MinHeight = 52;
        grid.Padding = new Thickness(4, 0, 4, 0);
        leading.VerticalAlignment = VerticalAlignment.Center;
        var tile = V.NumberTile(item.Chapter.Id, 28, 13, 6);
        tile.VerticalAlignment = VerticalAlignment.Center;
        grid.Add(leading.At(0), tile.At(1), text.At(2), length.At(3));
        return grid;
    }

    private static async void LoadStaticLength(TextBlock target, string url, CancellationToken token)
    {
        if (SurahLengths.TryGetSeconds(url, out var cached))
        {
            target.Text = Text.ClockTime(cached);
            return;
        }
        try
        {
            var seconds = await SurahLengths.SecondsAsync(url, token);
            if (!token.IsCancellationRequested) target.Text = seconds is double value ? Text.ClockTime(value) : "";
        }
        catch (Exception) { }
    }

}

/// <summary>Recyclable upcoming surah row in the virtualized queue list.</summary>
public sealed partial class QueueRow : Grid, IVirtualRow
{
    private readonly Rectangle _divider = new() { Style = V.Style("Hairline"), VerticalAlignment = VerticalAlignment.Bottom };
    private readonly TextBlock _numberText = new() { FontSize = 13, Style = V.Style("OrnamentInk") };
    private readonly TextBlock _title = V.Text("", 13, semibold: true);
    private readonly TextBlock _arabic = V.Arabic("", 13);
    private readonly LinkButton _link;
    private readonly TextBlock _byline = V.Secondary("", 11);
    private readonly TextBlock _length = V.Secondary("", 11.5);
    private readonly Button _more;
    private QueueEntry? _entry;
    private CancellationTokenSource? _lengthCts;
    private int _lengthGeneration;
    private bool _showsDivider = true;

    public QueueRow()
    {
        MinHeight = 52;
        var grip = V.Icon(Glyph.Grip, 12, "TertiaryIcon");
        grip.Width = 26;
        grip.VerticalAlignment = VerticalAlignment.Center;

        var tile = new Border
        {
            Style = V.Style("NumberTileBorder"),
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(6),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _numberText,
        };
        AutomationProperties.SetAccessibilityView(tile, AccessibilityView.Raw);

        var names = V.HStack(8, _title, _arabic);
        _link = V.Link(names, () =>
        {
            if (_entry is { } e) Services.Router.OpenRecording(e.Item.Edition, e.Item.Chapter.Id);
        }, "");
        _byline.TextTrimming = TextTrimming.CharacterEllipsis;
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
            items.Add(V.Item("Move Up", () => Services.NowPlaying.MoveQueued(entry.Id, order[index - 1]), index > 0));
            items.Add(V.Item("Move Down", () => Services.NowPlaying.MoveQueued(entry.Id, order[index + 1]), index >= 0 && index < order.Count - 1));
            items.Add(V.Item("Remove from Queue", () => Services.NowPlaying.RemoveQueued(entry.Id)));
        });
        ContextFlyout = menu;
        _more = V.MoreButton(menu, "Queue actions");
        _more.VerticalAlignment = VerticalAlignment.Center;

        var grid = V.Columns(8, 26, 28, "*", "auto", 28);
        grid.MinHeight = 52;
        grid.Padding = new Thickness(4, 0, 4, 0);
        grid.Add(grip.At(0), tile.At(1), text.At(2), _length.At(3), _more.At(4));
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
        _numberText.Text = Text.ArabicIndic(item.Chapter.Id);
        _title.Text = item.Chapter.Name;
        _arabic.Text = item.Chapter.ArabicName;
        AutomationProperties.SetName(_link, item.Chapter.Name);
        _byline.Text = $"{Services.Catalog.Reciter(item.Recording)?.Name ?? item.Recording.ReciterName} · {item.Recording.Style}";
        AutomationProperties.SetName(_more, $"Queue actions for {item.Chapter.Name}");
        AutomationProperties.SetName(container, $"{item.Chapter.Name}, {item.Chapter.ArabicName}");

        var url = item.AudioUrl;
        if (SurahLengths.TryGetSeconds(url, out var cached))
        {
            _length.Text = Text.ClockTime(cached);
        }
        else
        {
            _length.Text = "";
            LoadLength(url, ++_lengthGeneration, paneToken);
        }
    }

    public void Unbind()
    {
        CancelLength();
        _entry = null;
    }

    public void Activate(ListViewItem container)
    {
        if (_entry is { } e) Services.NowPlaying.PlayQueued(e.Id);
    }

    private void CancelLength()
    {
        _lengthGeneration++;
        if (_lengthCts == null) return;
        try { _lengthCts.Cancel(); }
        finally
        {
            _lengthCts.Dispose();
            _lengthCts = null;
        }
    }

    private async void LoadLength(string url, int generation, CancellationToken paneToken)
    {
        var cts = _lengthCts = CancellationTokenSource.CreateLinkedTokenSource(paneToken);
        try
        {
            var seconds = await SurahLengths.SecondsAsync(url, cts.Token);
            if (generation != _lengthGeneration || _entry?.Item.AudioUrl != url) return;
            _length.Text = seconds is double value ? Text.ClockTime(value) : "";
        }
        catch (Exception) { }
    }
}
