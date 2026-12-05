using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Shapes;
using TilawaWindows.Core;
using TilawaWindows.Playback;
using Windows.System;

namespace TilawaWindows.Ui;

/// <summary>A list row that is its own ListView container: Enter and a double-click activate it.</summary>
public abstract partial class RowItem : ListViewItem
{
    private readonly Rectangle _divider = new() { Style = V.Style("Hairline"), VerticalAlignment = VerticalAlignment.Bottom };

    protected RowItem(string style = "RowItem")
    {
        Style = V.Style(style);
        DoubleTapped += (_, e) =>
        {
            if (V.IsInsideButton(e.OriginalSource, this)) return;
            e.Handled = true;
            Activate();
        };
    }

    /// <summary>The row's content over its divider.</summary>
    protected Grid Frame { get; } = new();

    protected void SetBody(UIElement body)
    {
        Frame.Children.Add(body);
        Frame.Children.Add(_divider);
        Content = Frame;
    }

    /// <summary>The hairline under every row but the last; the list sets it.</summary>
    public bool ShowsDivider { set => _divider.Visibility = value ? Visibility.Visible : Visibility.Collapsed; }

    public abstract void Activate();

    /// <summary>
    /// A row is its own list container, and a drag reorder re-prepares the moved row as if it
    /// held data, which empties it. Its content is always its frame, so put it back.
    /// </summary>
    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        if (newContent == null && ReferenceEquals(oldContent, Frame))
            DispatcherQueue.TryEnqueue(() =>
            {
                ClearValue(ContentTemplateProperty);
                Content = Frame;
            });
    }

    /// <summary>Space plays and pauses from a focused row, as everywhere outside a control; the list would only reselect it.</summary>
    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Space)
        {
            e.Handled = true;
            Services.NowPlaying.TogglePlay();
            return;
        }
        base.OnKeyDown(e);
    }

    /// <summary>Screen readers and UI automation activate the row as Enter does.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new RowPeer(this);

    private sealed partial class RowPeer(RowItem owner) : ListViewItemAutomationPeer(owner), IInvokeProvider
    {
        protected override object GetPatternCore(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Invoke ? this : base.GetPatternCore(patternInterface);

        public void Invoke() => owner.Activate();
    }

    /// <summary>Selects this row in its list, as a click on its play button does.</summary>
    protected void Select()
    {
        if (V.Ancestor<ListView>(this) is { } list) list.SelectedItem = this;
    }

    /// <summary>A card's list: rows don't scroll on their own, the page does.</summary>
    public static ListView List(string name, ObservableCollection<RowItem> rows, bool reorderable = false)
    {
        var list = new ListView
        {
            ItemsSource = rows,
            SelectionMode = ListViewSelectionMode.Single,
            CanDragItems = reorderable,
            CanReorderItems = reorderable,
            AllowDrop = reorderable,
        };
        ScrollViewer.SetVerticalScrollMode(list, ScrollMode.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        list.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Enter && e.OriginalSource is RowItem row)
            {
                row.Activate();
                e.Handled = true;
            }
        };
        rows.CollectionChanged += (_, _) => Divide(rows);
        // The list keeps no accessibility peer for a dropped row (see OnContentChanged); rebinding rebuilds them all.
        list.DragItemsCompleted += (_, _) => list.DispatcherQueue.TryEnqueue(() =>
        {
            var selected = list.SelectedItem;
            list.ItemsSource = null;
            list.ItemsSource = rows;
            list.SelectedItem = selected;
        });
        AutomationProperties.SetName(list, name);
        return list;
    }

    /// <summary>Replaces the rows, keeping the selection.</summary>
    public static void Replace(ListView list, ObservableCollection<RowItem> rows, IReadOnlyList<RowItem> next)
    {
        var selected = list.SelectedItem;
        if (rows.SequenceEqual(next)) { Divide(rows); return; }
        rows.Clear();
        foreach (var row in next) rows.Add(row);
        if (selected != null && rows.Contains(selected)) list.SelectedItem = selected;
    }

    private static void Divide(IList<RowItem> rows)
    {
        for (var i = 0; i < rows.Count; i++) rows[i].ShowsDivider = i < rows.Count - 1;
    }
}

/// <summary>
/// One surah in a list card: edition, collection, Favorites and history lists share it. Its
/// heart, play button and menu act on it directly.
/// </summary>
public sealed partial class SurahRow : RowItem
{
    private readonly Border _wash = new() { Style = V.Style("CurrentRowBorder"), Visibility = Visibility.Collapsed };
    private readonly Rectangle _bar = new() { Style = V.Style("AccentBar"), Visibility = Visibility.Collapsed };
    private readonly Grid _cells;
    private readonly Button _playButton;
    private readonly FontIcon _playIcon;
    private readonly Button _heart;
    private readonly FontIcon _heartIcon;
    private readonly TextBlock _title;
    private readonly FontIcon _bars = V.Icon(Glyph.Playing, 12, "AccentIcon");
    private readonly TextBlock _length = V.Secondary("");
    private readonly Action? _play;
    private readonly string _name;
    private readonly string? _audioUrl;
    private bool _lengthRequested;

    public SurahRow(
        Recording recording, string title, string? arabic, string? audioUrl, Action? play,
        UIElement? detail, Action<IList<MenuFlyoutItemBase>> menu,
        bool grip = false, bool linksToRecording = false, UIElement? trailing = null, UIElement? subtitle = null,
        bool timeColumn = true)
    {
        Recording = recording;
        _play = play;
        _name = title;
        _audioUrl = audioUrl;
        Frame.MinHeight = subtitle == null ? 44 : 52;

        _heartIcon = V.Icon(Glyph.Heart, 12);
        _heart = new Button { Style = V.Style("SubtleButton"), Width = 22, Height = 28, Content = _heartIcon };
        _heart.Click += (_, _) => Services.UserLibrary.ToggleFavorite(Recording);

        _playIcon = V.Icon(Glyph.Play, 10);
        _playButton = new Button { Style = V.Style("SubtleButton"), Width = 26, Height = 28, Content = _playIcon, IsEnabled = play != null };
        _playButton.Click += (_, _) =>
        {
            Select();
            if (Services.NowPlaying.IsCurrent(Recording)) Services.NowPlaying.TogglePlay();
            else _play?.Invoke();
        };

        var names = V.SurahTitle(title, arabic, out _title);
        UIElement titleCell = names;
        if (linksToRecording && Services.Catalog.Edition(recording) is { } edition)
            titleCell = V.Link(names, () => Services.Router.OpenRecording(edition, recording.ChapterId), title);
        if (subtitle != null) titleCell = V.VStack(1, titleCell, subtitle);

        _length.HorizontalAlignment = HorizontalAlignment.Right;
        if (audioUrl == null) _length.Visibility = Visibility.Collapsed;
        var flyout = V.Menu(menu);
        ContextFlyout = flyout;

        // Grip, favorite, play, the surah, its detail, then the trailing columns. The playing
        // mark has a fixed column, so the current row lines up with the rest; a list without
        // lengths, like History, drops both.
        var c = grip ? 1 : 0;
        var widths = new List<object>();
        if (grip) widths.Add(14);
        widths.AddRange(new object[] { "auto", 26, 250, "*", "auto" });
        if (timeColumn) widths.AddRange(new object[] { 14, 52 });
        widths.Add(28);
        _cells = V.Columns(12, [.. widths]);
        _cells.Padding = new Thickness(14, 6, 14, 6);
        ShareTitle(_cells, c + 2);
        if (grip) _cells.Add(V.Icon(Glyph.Grip, 12, "TertiaryIcon").Tip("Drag to reorder").At(0));
        var cells = new List<FrameworkElement> { _heart.At(c), _playButton.At(c + 1), ((FrameworkElement)titleCell).At(c + 2) };
        if (detail is FrameworkElement detailCell) cells.Add(detailCell.At(c + 3));
        if (trailing is FrameworkElement trailingCell) cells.Add(trailingCell.At(c + 4));
        if (timeColumn) cells.Add(_bars.At(c + 5));
        if (timeColumn) cells.Add(_length.At(c + 6));
        cells.Add(V.MoreButton(flyout, $"More actions for {title}").At(c + (timeColumn ? 7 : 5)));
        foreach (var cell in cells)
        {
            cell.VerticalAlignment = VerticalAlignment.Center;
            _cells.Children.Add(cell);
        }
        if (play == null) _cells.Opacity = 0.5;

        var body = new Grid();
        body.Add(_wash, _bar, _cells);
        SetBody(body);
        AutomationProperties.SetName(this, arabic == null ? title : $"{title}, {arabic}");
        EffectiveViewportChanged += (_, args) =>
        {
            // The length is read from the audio file when the row comes near the screen.
            if (_lengthRequested || _audioUrl == null || args.BringIntoViewDistanceY > 400) return;
            _lengthRequested = true;
            LoadLength(_audioUrl);
        };
        RegisterPropertyChangedCallback(IsSelectedProperty, (_, _) => Refresh());
        Refresh();
    }

    public Recording Recording { get; }

    /// <summary>The surah column takes up to 250 px and shares a narrow row with the detail column.</summary>
    private static void ShareTitle(Grid grid, int column)
    {
        grid.ColumnDefinitions[column].Width = new GridLength(1, GridUnitType.Star);
        grid.ColumnDefinitions[column].MaxWidth = 250;
    }

    /// <summary>The column titles above a list of surah rows, laid out on the rows' own columns.</summary>
    public static Border Header(string detail, bool grip = false, string? trailing = null, double trailingWidth = 0)
    {
        var c = grip ? 1 : 0;
        var grid = grip
            ? V.Columns(12, 14, 22, 26, 250, "*", "auto", 14, 52, 28)
            : V.Columns(12, 22, 26, 250, "*", "auto", 14, 52, 28);
        ShareTitle(grid, c + 2);
        static TextBlock Label(string text, bool right = false) => new()
        {
            Text = text,
            Style = V.Style("SecondaryText"),
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left,
        };
        grid.Add(Label("Surah").At(c + 2), Label(detail).At(c + 3), Label("Time", right: true).At(c + 6));
        if (trailing != null)
        {
            var label = Label(trailing, right: true);
            label.Width = trailingWidth;
            grid.Add(label.At(c + 4));
        }
        var header = new Border { Style = V.Style("ColumnHeaderBorder"), Child = grid };
        AutomationProperties.SetAccessibilityView(header, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return header;
    }

    /// <summary>Matches a row to a saved recording across rebuilds.</summary>
    public string Key => RowKey(Recording);

    public static string RowKey(Recording recording) => $"{recording.Provider}/{recording.EditionId}/{recording.ChapterId}";

    public override void Activate()
    {
        if (_play == null) return;
        Select();
        _play();
    }

    /// <summary>Follows the player and Favorites. Only the current row reads the player's state.</summary>
    public void Refresh()
    {
        var isCurrent = Services.NowPlaying.IsCurrent(Recording);
        var canPause = isCurrent && Services.Player.IsActive;
        _playIcon.Glyph = canPause ? Glyph.Pause : Glyph.Play;
        _playIcon.Style = V.Style(isCurrent ? "AccentIcon" : "SecondaryIcon");
        _playButton.Tip(canPause ? $"Pause {_name}" : $"Play {_name}");
        _title.Style = V.Style(isCurrent ? "AccentText" : "PrimaryText");
        _title.FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal;
        _bars.Visibility = isCurrent ? Visibility.Visible : Visibility.Collapsed;
        // Selection draws its own fill and bar, so the current row's wash stands down, as on macOS.
        _wash.Visibility = _bar.Visibility = isCurrent && !IsSelected ? Visibility.Visible : Visibility.Collapsed;

        var isFavorite = Services.UserLibrary.IsFavorite(Recording);
        _heartIcon.Glyph = isFavorite ? Glyph.HeartFill : Glyph.Heart;
        _heartIcon.Style = V.Style(isFavorite ? "AccentIcon" : "TertiaryIcon");
        _heart.Tip(isFavorite ? $"Remove {_name} from Favorites" : $"Add {_name} to Favorites");
    }

    private async void LoadLength(string url)
    {
        try
        {
            var seconds = await SurahLengths.SecondsAsync(url);
            _length.Text = seconds is double value ? Text.ClockTime(value) : "";
            if (seconds == null) _lengthRequested = false;
        }
        catch (Exception)
        {
            _lengthRequested = false;
        }
    }
}
