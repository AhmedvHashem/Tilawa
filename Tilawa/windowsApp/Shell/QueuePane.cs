using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using TilawaWindows.Core;
using TilawaWindows.Playback;
using TilawaWindows.Ui;
using Windows.ApplicationModel.DataTransfer;

namespace TilawaWindows.Shell;

/// <summary>
/// The queue pane beside the page: Now Playing, then the upcoming surahs in playback order.
/// Upcoming rows reorder by dragging or with Move Up and Move Down.
/// </summary>
public sealed partial class QueuePane : UserControl, IDisposable
{
    private readonly ContentControl _now = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, IsTabStop = false };
    private readonly ObservableCollection<RowItem> _rows = [];
    private readonly Dictionary<Guid, QueueRow> _cache = new();
    private readonly TextBlock _empty = new() { Style = V.Style("SecondaryText"), FontSize = 13, TextWrapping = TextWrapping.Wrap };
    private readonly Button _clear;
    private readonly TextBlock _upNextCount = V.Secondary("", 11);
    private readonly ListView _list;
    private QueueItem? _shownCurrent;
    private bool _built;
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

        _list = RowItem.List("Up Next", _rows, reorderable: true);
        _list.DragItemsCompleted += (_, e) =>
        {
            if (e.DropResult == DataPackageOperation.Move)
                Services.NowPlaying.ReorderUpcoming(_rows.OfType<QueueRow>().Select(r => r.Id).ToList());
        };

        var stack = V.VStack(4, title, _now, upNext, _empty, _list);
        stack.Padding = new Thickness(12, 0, 12, 12);
        Content = new Border
        {
            Style = V.Style("LayerBorder"),
            Child = new ScrollViewer { Content = stack, HorizontalScrollMode = ScrollMode.Disabled },
        };
        AutomationProperties.SetName(this, "Queue");
        AutomationProperties.SetLandmarkType(this, AutomationLandmarkType.Custom);
        AutomationProperties.SetLocalizedLandmarkType(this, "Queue");

        Services.NowPlaying.Changed += Update;
        Services.Player.Changed += RefreshCurrent;
        Update();
    }

    public void Dispose()
    {
        Services.NowPlaying.Changed -= Update;
        Services.Player.Changed -= RefreshCurrent;
    }

    private void Update()
    {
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
                var track = QueueRow.Track(current, _currentPlay, null);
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
        foreach (var gone in _cache.Keys.Except(upcoming.Select(e => e.Id)).ToList()) _cache.Remove(gone);
        RowItem.Replace(_list, _rows,
            upcoming.Select(entry => (RowItem)(_cache.TryGetValue(entry.Id, out var row) ? row : _cache[entry.Id] = new QueueRow(entry))).ToList());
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

    /// <summary>An upcoming surah: a double-click or Enter plays it, and its menu moves or removes it.</summary>
    private sealed partial class QueueRow : RowItem
    {
        public QueueRow(QueueEntry entry) : base("QueueItem")
        {
            Id = entry.Id;
            var item = entry.Item;
            var grip = V.Icon(Glyph.Grip, 12, "TertiaryIcon");
            grip.Width = 26;
            var menu = V.Menu(items =>
            {
                Menus.Recording(items, item.Recording, Activate, queueInsertion: false);
                var order = Services.NowPlaying.Upcoming.Select(e => e.Id).ToList();
                var index = order.IndexOf(Id);
                items.Add(new MenuFlyoutSeparator());
                items.Add(V.Item("Move Up", () => Services.NowPlaying.MoveQueued(Id, order[index - 1]), index > 0));
                items.Add(V.Item("Move Down", () => Services.NowPlaying.MoveQueued(Id, order[index + 1]), index >= 0 && index < order.Count - 1));
                items.Add(V.Item("Remove from Queue", () => Services.NowPlaying.RemoveQueued(Id)));
            });
            ContextFlyout = menu;
            SetBody(Track(item, grip, V.MoreButton(menu, $"Queue actions for {item.Chapter.Name}")));
            AutomationProperties.SetName(this, $"{item.Chapter.Name}, {item.Chapter.ArabicName}");
        }

        public Guid Id { get; }

        public override void Activate() => Services.NowPlaying.PlayQueued(Id);

        /// <summary>Play button or grip, number, the surah over its byline, its length, then the menu.</summary>
        public static Grid Track(QueueItem item, FrameworkElement leading, FrameworkElement? trailing)
        {
            var title = V.Text(item.Chapter.Name, 13, semibold: true);
            var names = V.HStack(8, title, V.Arabic(item.Chapter.ArabicName, 13));
            // Plain trimmed text: the pane is narrow, and the menu has Go to Reciter and Go to Recording.
            var byline = V.Secondary($"{Services.Catalog.Reciter(item.Recording)?.Name ?? item.Recording.ReciterName} · {item.Recording.Style}", 11);
            byline.TextTrimming = TextTrimming.CharacterEllipsis;
            var text = V.VStack(2,
                V.Link(names, () => Services.Router.OpenRecording(item.Edition, item.Chapter.Id), item.Chapter.Name),
                byline);
            text.VerticalAlignment = VerticalAlignment.Center;
            var length = V.Secondary("", 11.5);
            length.VerticalAlignment = VerticalAlignment.Center;
            LoadLength(length, item.AudioUrl);

            var grid = V.Columns(8, 26, 28, "*", "auto", 28);
            grid.MinHeight = 52;
            grid.Padding = new Thickness(4, 0, 4, 0);
            leading.VerticalAlignment = VerticalAlignment.Center;
            var tile = V.NumberTile(item.Chapter.Id, 28, 13, 6);
            tile.VerticalAlignment = VerticalAlignment.Center;
            grid.Add(leading.At(0), tile.At(1), text.At(2), length.At(3));
            if (trailing != null)
            {
                trailing.VerticalAlignment = VerticalAlignment.Center;
                grid.Add(trailing.At(4));
            }
            return grid;
        }

        private static async void LoadLength(TextBlock target, string url)
        {
            try
            {
                var seconds = await SurahLengths.SecondsAsync(url);
                target.Text = seconds is double value ? Text.ClockTime(value) : "";
            }
            catch (Exception)
            {
                // Shutdown or detached text block.
            }
        }
    }
}
