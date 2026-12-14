using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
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
using Windows.System;

namespace TilawaWindows.Ui;

/// <summary>A list row that is its own ListView container: Enter and a double-click activate it.</summary>
public abstract partial class RowItem : ListViewItem
{
    private readonly Rectangle _divider = V.RowDivider();
    private bool _showsDivider = true;

    protected RowItem(string style = "RowItem", bool isVirtual = false)
    {
        IsVirtual = isVirtual;
        Style = V.Style(style);
        DoubleTapped += (_, e) =>
        {
            if (V.IsInsideButton(e.OriginalSource, this)) return;
            e.Handled = true;
            Activate();
        };
    }

    internal bool IsVirtual { get; }

    /// <summary>The row's content over its divider.</summary>
    protected Grid Frame { get; } = new();

    protected void SetBody(UIElement body, Thickness? dividerMargin = null)
    {
        if (dividerMargin is { } margin) _divider.Margin = margin;
        Frame.Children.Add(body);
        Frame.Children.Add(_divider);
        Content = Frame;
    }

    /// <summary>The hairline under every row but the last; the list sets it.</summary>
    public bool ShowsDivider
    {
        set
        {
            if (_showsDivider == value) return;
            _showsDivider = value;
            _divider.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    public abstract void Activate();

    /// <summary>
    /// For non-virtual rows that act as their own data item, a drag reorder re-prepares the
    /// moved row and clears its content; restore Frame so it stays visible.
    /// </summary>
    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        if (!IsVirtual && newContent == null && ReferenceEquals(oldContent, Frame))
            DispatcherQueue.Enqueue(() =>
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
        if (V.Ancestor<ListView>(this) is { } list)
            list.SelectedItem = list.ItemFromContainer(this) ?? this;
    }

    /// <summary>A card's list for small lists (editions of a reciter, day groups in history).</summary>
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
            if (e.Key == VirtualKey.Enter && V.Ancestor<RowItem>(e.OriginalSource as DependencyObject) is { } row)
            {
                row.Activate();
                e.Handled = true;
            }
        };
        list.Tag = false; // true while Replace is mutating rows in batch
        Divide(rows);
        rows.CollectionChanged += (_, _) => { if (list.Tag is not true) Divide(rows); };
        // The list keeps no accessibility peer for a dropped row (see OnContentChanged); rebinding rebuilds them all.
        list.DragItemsCompleted += (_, _) => list.DispatcherQueue.Enqueue(() =>
        {
            var selected = list.SelectedItem;
            list.ItemsSource = null;
            list.ItemsSource = rows;
            list.SelectedItem = selected;
        });
        AutomationProperties.SetName(list, name);
        return list;
    }

    /// <summary>Replaces the rows in O(N), suppressing per-add divider updates.</summary>
    public static void Replace(ListView list, ObservableCollection<RowItem> rows, IReadOnlyList<RowItem> next)
    {
        var selected = list.SelectedItem;
        if (rows.SequenceEqual(next)) { Divide(rows); return; }
        list.Tag = true;
        try
        {
            rows.Clear();
            foreach (var row in next) rows.Add(row);
        }
        finally
        {
            list.Tag = false;
        }
        Divide(rows);
        if (selected != null && rows.Contains(selected)) list.SelectedItem = selected;
    }

    private static void Divide(IList<RowItem> rows)
    {
        for (var i = 0; i < rows.Count; i++) rows[i].ShowsDivider = i < rows.Count - 1;
    }
}

/// <summary>Contract implemented by recycled template roots inside <see cref="VirtualListView"/>.</summary>
public interface IVirtualRow
{
    bool ShowsDivider { set; }
    void Activate(ListViewItem container);
    void SetSelected(bool selected);
}

/// <summary>Lightweight recycled ListViewItem container whose ContentTemplateRoot is an <see cref="IVirtualRow"/>.</summary>
public sealed partial class VirtualRowContainer : ListViewItem
{
    public VirtualRowContainer(string style = "RowItem")
    {
        Style = V.Style(style);
        DoubleTapped += (_, e) =>
        {
            if (V.IsInsideButton(e.OriginalSource, this)) return;
            e.Handled = true;
            Activate();
        };
        RegisterPropertyChangedCallback(IsSelectedProperty, (_, _) =>
        {
            if (ContentTemplateRoot is IVirtualRow row) row.SetSelected(IsSelected);
        });
    }

    public void Activate()
    {
        if (ContentTemplateRoot is IVirtualRow row) row.Activate(this);
    }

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

    protected override AutomationPeer OnCreateAutomationPeer() => new VirtualRowPeer(this);

    private sealed partial class VirtualRowPeer(VirtualRowContainer owner) : ListViewItemAutomationPeer(owner), IInvokeProvider
    {
        protected override object GetPatternCore(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Invoke ? this : base.GetPatternCore(patternInterface);

        public void Invoke() => owner.Activate();
    }
}

/// <summary>
/// A natively virtualized ListView using a compiled DataTemplate and ContainerContentChanging.
/// Only visible + 1-viewport cached containers exist in memory regardless of item count.
/// </summary>
public sealed partial class VirtualListView : ListView
{
    private readonly string _containerStyle;
    private readonly Action<ListViewItem, UIElement, object, bool> _prepare;
    private readonly Action<UIElement> _clear;

    public VirtualListView(
        string name,
        string itemTemplateKey,
        string containerStyle,
        Action<ListViewItem, UIElement, object, bool> prepare,
        Action<UIElement> clear,
        bool reorderable = false)
    {
        _containerStyle = containerStyle;
        _prepare = prepare;
        _clear = clear;
        SelectionMode = ListViewSelectionMode.Single;
        CanDragItems = reorderable;
        CanReorderItems = reorderable;
        AllowDrop = reorderable;
        ItemTemplate = (DataTemplate)Application.Current.Resources[itemTemplateKey];
        if (Application.Current.Resources.TryGetValue("CompactVirtualStackPanel", out var panel) && panel is ItemsPanelTemplate template)
            ItemsPanel = template;
        ContainerContentChanging += OnContainerContentChanging;
        KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Enter && V.Ancestor<VirtualRowContainer>(e.OriginalSource as DependencyObject) is { } container)
            {
                container.Activate();
                e.Handled = true;
            }
        };
        AutomationProperties.SetName(this, name);
    }

    public HashSet<UIElement> RealizedRows { get; } = [];

    // Keep the header and the scroll viewer mounted. Replacing ItemsSource or
    // clearing it first makes WinUI go back to the top even for a single edit.
    public void UpdateRows(ObservableCollection<SurahRowModel> rows, IReadOnlyList<SurahRowModel> next)
    {
        var selected = SelectedItem as SurahRowModel;
        CollectionOrder.UpdateRows(rows, next);
        if (selected != null && SelectedItem != selected && rows.Contains(selected)) SelectedItem = selected;
        RefreshDividers();
    }

    public void KeepScrollPosition(Action change)
    {
        var scroll = VisualTreeHelper.GetChildrenCount(this) > 0
            ? ((FrameworkElement)VisualTreeHelper.GetChild(this, 0)).FindName("ScrollViewer") as ScrollViewer
            : null;
        var offset = scroll?.VerticalOffset ?? 0;
        change();
        if (scroll == null || offset == 0) return;
        UpdateLayout();
        var target = Math.Min(offset, scroll.ScrollableHeight);
        if (Math.Abs(scroll.VerticalOffset - target) > 0.5)
            scroll.ChangeView(null, target, null, disableAnimation: true);
    }

    protected override DependencyObject GetContainerForItemOverride() => new VirtualRowContainer(_containerStyle);

    private void OnContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.ItemContainer is not ListViewItem container) return;
        if (args.InRecycleQueue)
        {
            if (container.ContentTemplateRoot is { } recycled)
            {
                RealizedRows.Remove(recycled);
                _clear(recycled);
            }
            return;
        }
        if (container.ContentTemplateRoot is not { } root || args.Item == null) return;
        var count = Items?.Count ?? 0;
        var showsDivider = args.ItemIndex < 0 || args.ItemIndex < count - 1;
        _prepare(container, root, args.Item, showsDivider);
        SetCardEdges(container, args.ItemIndex == 0, !showsDivider);
        RealizedRows.Add(root);
        args.Handled = true;
    }

    public void RefreshDividers()
    {
        var count = Items?.Count ?? 0;
        for (var i = 0; i < count; i++)
        {
            if (ContainerFromIndex(i) is ListViewItem { ContentTemplateRoot: IVirtualRow row } container)
            {
                row.ShowsDivider = i < count - 1;
                SetCardEdges(container, i == 0, i == count - 1);
            }
        }
    }

    /// <summary>
    /// Draw both ends on the rows themselves so recycling, filtering and reordering move the corners too.
    /// </summary>
    private void SetCardEdges(ListViewItem container, bool first, bool last)
    {
        if (_containerStyle != "CardRowItem") return;
        container.BorderThickness = new Thickness(1, first ? 1 : 0, 1, last ? 1 : 0);
        container.CornerRadius = new CornerRadius(first ? 8 : 0, first ? 8 : 0, last ? 8 : 0, last ? 8 : 0);
    }
}

/// <summary>Data model bound into a recycled <see cref="VirtualSurahRow"/>.</summary>
public sealed class SurahRowModel(
    Recording recording,
    string title,
    string? arabic,
    string? audioUrl,
    Action? play,
    string? detailText,
    Func<UIElement>? createDetail,
    Action<IList<MenuFlyoutItemBase>> menu,
    bool linksToRecording = false,
    string? trailingText = null,
    double trailingWidth = 90,
    bool collectionColumns = false,
    bool showReciter = false)
{
    public Recording Recording { get; } = recording;
    public string Key { get; } = SurahRow.RowKey(recording);
    public string Title { get; } = title;
    public string? Arabic { get; } = arabic;
    public string? AudioUrl { get; } = audioUrl;
    public Action? Play { get; } = play;
    public string? DetailText { get; } = detailText;
    public Func<UIElement>? CreateDetail { get; } = createDetail;
    public Action<IList<MenuFlyoutItemBase>> Menu { get; } = menu;
    public bool LinksToRecording { get; } = linksToRecording;
    public string? TrailingText { get; } = trailingText;
    public double TrailingWidth { get; } = trailingWidth;
    public bool CollectionColumns { get; } = collectionColumns;
    public bool ShowReciter { get; } = showReciter;
}

/// <summary>
/// Recyclable virtualized surah row for Edition and Collection lists. Only ~20–28 containers
/// exist in memory regardless of how many surahs are in the list.
/// </summary>
public sealed partial class VirtualSurahRow : Grid, IVirtualRow
{
    private readonly Border _wash = new() { Style = V.Style("CurrentRowBorder"), Visibility = Visibility.Collapsed };
    private readonly Rectangle _bar = new() { Style = V.Style("AccentBar"), Visibility = Visibility.Collapsed };
    private readonly Rectangle _divider = V.RowDivider();
    private readonly Grid _cells;
    private readonly FontIcon _grip = V.Icon(Glyph.Grip, 12, "TertiaryIcon");
    private readonly NumberPlayButton _playButton;
    private readonly FontIcon _playIcon = V.Icon(Glyph.Play, 10);
    private readonly Button _star;
    private readonly FontIcon _starIcon = V.Icon(Glyph.StarOutline, 12);
    private readonly TextBlock _title = V.Text("", 13);
    private readonly TextBlock _arabic = V.Arabic("", 14);
    private readonly LinkButton _titleLink;
    private readonly WholePairPanel _titleStack;
    private readonly ContentControl _titleHost = new() { IsTabStop = false, HorizontalContentAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _detailText = V.Secondary("", 11.5);
    private readonly TextBlock _detailReciterLinkText = V.Secondary("", 12);
    private readonly LinkButton _detailReciterLink;
    private readonly TextBlock _detailReciterArabic = V.Arabic("", 13);
    private readonly WholePairPanel _detailReciterPair;
    private readonly TextBlock _detailReciterPlain = V.Secondary("", 12);
    private readonly ContentControl _detailHost = new() { IsTabStop = false, HorizontalContentAlignment = HorizontalAlignment.Left };
    private readonly Grid _collectionMeta;
    private readonly TextBlock _riwayah = V.Secondary("", 11.5);
    private readonly TextBlock _recordingText = V.Secondary("", 11.5);
    private readonly TextBlock _recordingLinkText = V.Secondary("", 11.5);
    private readonly LinkButton _recordingLink;
    private readonly ContentControl _recordingHost = new() { IsTabStop = false, HorizontalContentAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _verses = V.Secondary("", 11.5);
    private readonly TextBlock _trailingText = V.Secondary("", 11.5);
    private readonly TextBlock _length = V.Secondary("");
    private readonly Button _more;

    private ListViewItem? _container;
    private SurahRowModel? _model;
    private ReciterItem? _detailReciter;
    private EditionItem? _recordingEdition;
    private CancellationTokenSource? _lengthCts;
    private int _lengthGeneration;
    private bool _showsDivider = true;
    private bool _isSelected;
    private bool _wasCurrent;
    private bool _wasCanPause;
    private bool _wasFavorite;
    private bool _wasSelected;
    private bool _hasRefreshed;

    public VirtualSurahRow()
    {
        MinHeight = 44;

        _grip.Tip(L.T("Drag to reorder"));
        _grip.Width = 14;
        _grip.Visibility = Visibility.Collapsed;

        _star = new Button { Style = V.Style("SubtleButton"), Width = 22, Height = 28, Content = _starIcon };
        _star.Click += (_, _) => { if (_model != null) Services.UserLibrary.ToggleFavorite(_model.Recording); };
        var leading = V.HStack(12, _grip, _star);

        _playButton = new NumberPlayButton(_playIcon, this);
        _playButton.Click += (_, _) =>
        {
            if (_model == null) return;
            Select();
            if (Services.NowPlaying.IsCurrent(_model.Recording)) Services.NowPlaying.TogglePlay();
            else _model.Play?.Invoke();
        };

        _titleStack = V.WholePair(_title, _arabic, 8);
        _titleLink = V.Link(V.WholePair(V.Text("", 13), V.Arabic("", 14), 8), () =>
        {
            if (_model != null && Services.Catalog.Edition(_model.Recording) is { } edition)
                Services.Router.OpenRecording(edition, _model.Recording.ChapterId);
        }, "");

        _detailReciterLink = new LinkButton(_detailReciterLinkText, () =>
        {
            if (_detailReciter != null) Services.Router.OpenReciter(_detailReciter);
        }, "");
        _detailReciterPair = V.WholePair(_detailReciterLink, _detailReciterArabic, 6);

        _recordingLink = new LinkButton(_recordingLinkText, () =>
        {
            if (_recordingEdition != null) Services.Router.OpenRecording(_recordingEdition);
        }, "");

        _verses.HorizontalAlignment = HorizontalAlignment.Right;
        _collectionMeta = V.Columns(10, 72, 110, 60);
        _collectionMeta.HorizontalAlignment = HorizontalAlignment.Left;
        _collectionMeta.Add(_riwayah.At(0), _recordingHost.At(1), _verses.At(2));
        foreach (var child in _collectionMeta.Children.OfType<FrameworkElement>()) child.VerticalAlignment = VerticalAlignment.Center;
        _collectionMeta.Visibility = Visibility.Collapsed;

        _trailingText.HorizontalAlignment = HorizontalAlignment.Right;
        _trailingText.TextAlignment = TextAlignment.Right;
        _trailingText.Visibility = Visibility.Collapsed;
        _length.HorizontalAlignment = HorizontalAlignment.Right;

        var flyout = V.Menu(items => _model?.Menu(items));
        ContextFlyout = flyout;
        _more = V.MoreButton(flyout, L.T("More actions"));

        _cells = V.Columns(10, "auto", NumberPlayButton.Size, "*", "*", "auto", 52, "auto", 28);
        _cells.SizeChanged += (_, _) => LayoutCollectionColumns();
        _cells.Padding = new Thickness(14, 6, 14, 6);
        _cells.ColumnDefinitions[2].Width = new GridLength(2, GridUnitType.Star);

        FrameworkElement[] cells =
        [
            leading.At(0),
            _playButton.At(1),
            _titleHost.At(2),
            _detailHost.At(3),
            _collectionMeta.At(4),
            _length.At(5),
            _trailingText.At(6),
            _more.At(7),
        ];
        foreach (var cell in cells)
        {
            cell.VerticalAlignment = VerticalAlignment.Center;
            _cells.Children.Add(cell);
        }

        this.Add(_wash, _bar, _cells, _divider);
    }

    // When the queue narrows the page, the fixed metadata columns would
    // otherwise consume the space for both the surah and reciter names.
    private void LayoutCollectionColumns()
    {
        if (_model is not { CollectionColumns: true } model) return;
        if (_cells.ActualWidth == 0) return;
        var compact = _cells.ActualWidth < 730 + (model.TrailingText == null ? 0 : model.TrailingWidth);
        if (compact == (_cells.RowDefinitions.Count == 2)) return;
        if (compact)
        {
            _cells.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _cells.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
        else _cells.RowDefinitions.Clear();
        foreach (var cell in _cells.Children.OfType<FrameworkElement>())
            if (Grid.GetColumn(cell) is 0 or 1 or 7) Grid.SetRowSpan(cell, compact ? 2 : 1);
        Grid.SetRow(_collectionMeta, compact ? 1 : 0);
        Grid.SetColumn(_collectionMeta, compact ? 2 : 4);
        Grid.SetColumnSpan(_collectionMeta, compact ? 5 : 1);
        _cells.ColumnDefinitions[2].Width = new GridLength(compact ? 1 : 2, GridUnitType.Star);
    }

    public SurahRowModel? Model => _model;

    public void SetReorderable(bool canReorder) =>
        _grip.Visibility = canReorder ? Visibility.Visible : Visibility.Collapsed;

    public bool ShowsDivider
    {
        set
        {
            if (_showsDivider == value) return;
            _showsDivider = value;
            _divider.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    public void SetSelected(bool selected)
    {
        if (_isSelected == selected) return;
        _isSelected = selected;
        Refresh();
    }

    public void Bind(ListViewItem container, SurahRowModel model, bool showsDivider, CancellationToken pageToken, bool canReorder = false)
    {
        CancelLength();
        _container = container;
        _model = model;
        _isSelected = container.IsSelected;
        _hasRefreshed = false;
        ShowsDivider = showsDivider;

        SetReorderable(canReorder);
        _playButton.SetNumber(model.Recording.ChapterId);
        _playButton.IsEnabled = model.Play != null;
        _cells.Opacity = model.Play == null ? 0.5 : 1.0;

        var useLink = model.LinksToRecording && Services.Catalog.Edition(model.Recording) != null;
        if (useLink)
        {
            var stack = (Panel)_titleLink.Content;
            ((TextBlock)stack.Children[0]).Text = model.Title;
            var ar = (TextBlock)stack.Children[1];
            ar.Text = model.Arabic ?? "";
            ar.Visibility = model.Arabic == null ? Visibility.Collapsed : Visibility.Visible;
            AutomationProperties.SetName(_titleLink, model.Title);
            _titleHost.Content = _titleLink;
        }
        else
        {
            _title.Text = model.Title;
            _arabic.Text = model.Arabic ?? "";
            _arabic.Visibility = model.Arabic == null ? Visibility.Collapsed : Visibility.Visible;
            _titleHost.Content = _titleStack;
        }

        var chapter = Services.Catalog.Chapter(model.Recording.ChapterId);
        _cells.ColumnDefinitions[4].Width = model.CollectionColumns ? GridLength.Auto : new GridLength(0);
        _collectionMeta.Visibility = model.CollectionColumns ? Visibility.Visible : Visibility.Collapsed;
        LayoutCollectionColumns();
        if (model.CollectionColumns)
        {
            _riwayah.Text = Services.Catalog.RiwayahShortName(model.Recording);
            _verses.Text = chapter != null ? L.N(chapter.VersesCount, "{0} āyah", "{0} āyāt") : "";
            if (model.Play == null)
            {
                _recordingEdition = null;
                _recordingText.Text = L.T("Unavailable");
                _recordingHost.Content = _recordingText;
            }
            else if (Services.Catalog.Edition(model.Recording) is { } edition)
            {
                _recordingEdition = edition;
                _recordingLinkText.Text = edition.RecordingName;
                AutomationProperties.SetName(_recordingLink, edition.RecordingName);
                _recordingHost.Content = _recordingLink;
            }
            else
            {
                _recordingEdition = null;
                _recordingText.Text = model.Recording.DisplayStyle;
                _recordingHost.Content = _recordingText;
            }
        }
        else
        {
            _recordingEdition = null;
            _riwayah.Text = "";
            _verses.Text = "";
            _recordingHost.Content = null;
        }

        if (model.ShowReciter)
        {
            if (Services.Catalog.Reciter(model.Recording) is { } reciter)
            {
                _detailReciter = reciter;
                _detailReciterLinkText.Text = reciter.DisplayName;
                AutomationProperties.SetName(_detailReciterLink, reciter.DisplayName);
                _detailReciterArabic.Text = reciter.SecondaryName ?? "";
                _detailReciterArabic.Visibility = reciter.SecondaryName == null ? Visibility.Collapsed : Visibility.Visible;
                _detailReciterPair.InvalidateMeasure();
                _detailHost.Content = _detailReciterPair;
            }
            else
            {
                _detailReciter = null;
                _detailReciterPlain.Text = model.Recording.DisplayReciterName;
                _detailHost.Content = _detailReciterPlain;
            }
        }
        else if (model.CreateDetail != null)
        {
            _detailReciter = null;
            _detailHost.Content = model.CreateDetail();
        }
        else
        {
            _detailReciter = null;
            _detailText.Text = model.DetailText ?? "";
            _detailHost.Content = _detailText;
        }

        if (model.TrailingText != null)
        {
            _cells.ColumnDefinitions[6].Width = new GridLength(model.TrailingWidth);
            _trailingText.Width = model.TrailingWidth;
            _trailingText.Text = model.TrailingText;
            _trailingText.Visibility = Visibility.Visible;
        }
        else
        {
            _cells.ColumnDefinitions[6].Width = new GridLength(0);
            _trailingText.Text = "";
            _trailingText.Visibility = Visibility.Collapsed;
        }

        AutomationProperties.SetName(container, model.Arabic == null ? model.Title : $"{model.Title}, {model.Arabic}");
        AutomationProperties.SetName(_more, L.F("More actions for {0}", model.Title));

        Refresh();

        if (model.AudioUrl == null)
        {
            _length.Visibility = Visibility.Collapsed;
            _length.Text = "";
        }
        else
        {
            _length.Visibility = Visibility.Visible;
            if (SurahLengths.TryGetSeconds(model.AudioUrl, out var cached))
            {
                _length.Text = Text.ClockTime(cached);
            }
            else
            {
                _length.Text = "";
                LoadLength(model.AudioUrl, ++_lengthGeneration, pageToken);
            }
        }
    }

    public void Unbind()
    {
        CancelLength();
        _container = null;
        _model = null;
        _detailReciter = null;
        _recordingEdition = null;
        _hasRefreshed = false;
    }

    public void Activate(ListViewItem container)
    {
        if (_model?.Play is not { } play) return;
        Select();
        play();
    }

    private void Select()
    {
        if (V.Ancestor<ListView>(_container ?? (DependencyObject)this) is { } list && _model != null)
            list.SelectedItem = _model;
    }

    public void Refresh()
    {
        if (_model is not { } model) return;
        var isCurrent = Services.NowPlaying.IsCurrent(model.Recording);
        var canPause = isCurrent && Services.Player.IsActive;
        var isFavorite = Services.UserLibrary.IsFavorite(model.Recording);
        var selected = _isSelected;

        if (_hasRefreshed && isCurrent == _wasCurrent && canPause == _wasCanPause &&
            isFavorite == _wasFavorite && selected == _wasSelected)
            return;

        _hasRefreshed = true;
        _wasCurrent = isCurrent;
        _wasCanPause = canPause;
        _wasFavorite = isFavorite;
        _wasSelected = selected;

        _playButton.SetCurrent(isCurrent);
        _playIcon.Glyph = canPause ? Glyph.Pause : Glyph.Play;
        _playIcon.Style = V.Style(isCurrent ? "AccentIcon" : "SecondaryIcon");
        _playButton.Tip(canPause ? L.F("Pause {0}", model.Title) : L.F("Play {0}", model.Title));

        var activeTitle = ReferenceEquals(_titleHost.Content, _titleLink)
            ? (TextBlock)((Panel)_titleLink.Content).Children[0]
            : _title;
        activeTitle.Style = V.Style(isCurrent ? "AccentText" : "PrimaryText");
        activeTitle.FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal;
        _wash.Visibility = isCurrent && !selected ? Visibility.Visible : Visibility.Collapsed;
        _bar.Visibility = isCurrent ? Visibility.Visible : Visibility.Collapsed;

        _starIcon.Glyph = isFavorite ? Glyph.Star : Glyph.StarOutline;
        _starIcon.Style = V.Style(isFavorite ? "AccentIcon" : "TertiaryIcon");
        _star.Tip(isFavorite ? L.F("Remove {0} from Favorites", model.Title) : L.F("Add {0} to Favorites", model.Title));
    }

    private void CancelLength()
    {
        _lengthGeneration++;
        if (_lengthCts is not { } cts) return;
        _lengthCts = null;
        try { cts.Cancel(); }
        finally { cts.Dispose(); }
    }

    private async void LoadLength(string url, int generation, CancellationToken pageToken)
    {
        var cts = _lengthCts = CancellationTokenSource.CreateLinkedTokenSource(pageToken);
        try
        {
            var seconds = await SurahLengths.SecondsAsync(url, cts.Token);
            if (generation != _lengthGeneration || _model?.AudioUrl != url) return;
            _length.Text = seconds is double value ? Text.ClockTime(value) : "";
        }
        catch (Exception)
        {
            // Cancelled, shutdown or detached.
        }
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

/// <summary>Data model bound into a recycled <see cref="VirtualHistoryRow"/>.</summary>
public sealed class HistoryRowModel(
    Session session,
    string? groupHeader,
    bool isFirstInGroup,
    bool isLastInGroup,
    bool isFirstGroup,
    string title,
    string? arabic,
    string riwayah,
    bool isAvailable,
    Action? play,
    Action<Session> remove)
{
    public Session Session { get; set; } = session;
    public string Key { get; } = SurahRow.RowKey(session.Recording);
    public string? GroupHeader { get; } = groupHeader;
    public bool IsFirstInGroup { get; } = isFirstInGroup;
    public bool IsLastInGroup { get; } = isLastInGroup;
    public bool IsFirstGroup { get; } = isFirstGroup;
    public string Title { get; } = title;
    public string? Arabic { get; } = arabic;
    public string Riwayah { get; } = riwayah;
    public bool IsAvailable { get; } = isAvailable;
    public Action? Play { get; } = play;
    public Action<Session> Remove { get; } = remove;
}

/// <summary>
/// Recyclable virtualized history row: optional day-group heading above a card slice with
/// in-slice hover/selection, position/duration progress, and remove action.
/// </summary>
public sealed partial class VirtualHistoryRow : Grid, IVirtualRow
{
    private readonly TextBlock _groupHeader = V.Text("", 12, "SecondaryText", semibold: true);
    private readonly Border _cardSlice = new() { Style = V.Style("CardBorder") };
    private readonly Grid _rowGrid = new() { MinHeight = 52 };
    private readonly Border _fill = new() { IsHitTestVisible = false };
    private readonly Border _wash = new() { Style = V.Style("CurrentRowBorder"), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    private readonly Rectangle _bar = new() { Style = V.Style("AccentBar"), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    private readonly Rectangle _divider = V.RowDivider();
    private readonly Grid _cells;
    private readonly Button _star;
    private readonly FontIcon _starIcon = V.Icon(Glyph.StarOutline, 12);
    private readonly NumberPlayButton _playButton;
    private readonly FontIcon _playIcon = V.Icon(Glyph.Play, 10);
    private readonly TextBlock _title = V.Text("", 13);
    private readonly TextBlock _arabic = V.Arabic("", 14);
    private readonly WholePairPanel _titleStack;
    private readonly TextBlock _titleLinkText = V.Text("", 13);
    private readonly TextBlock _titleLinkArabic = V.Arabic("", 14);
    private readonly WholePairPanel _titleLinkStack;
    private readonly LinkButton _titleLink;
    private readonly ContentControl _titleHost = new() { IsTabStop = false, HorizontalContentAlignment = HorizontalAlignment.Left };
    private readonly BylineView _byline = new(11.5);
    private readonly Border _riwayahTag = V.Tag("", accent: false);
    private readonly TextBlock _riwayahTagText;
    private readonly TextBlock _unavailableText = V.Secondary(L.T("Unavailable"), 11.5);
    private readonly TextBlock _position = V.Secondary("", 11.5);
    private readonly ProgressBar _progress = new()
    {
        Minimum = 0,
        Maximum = 1,
        MinWidth = 116,
        Height = 3,
        FlowDirection = FlowDirection.LeftToRight,
        IsTabStop = false,
    };
    private readonly TextBlock _when = V.Secondary("", 11.5);
    private readonly Button _remove;
    private readonly Button _more;

    private ListViewItem? _container;
    private HistoryRowModel? _model;
    private EditionItem? _titleEdition;
    private int _titleChapterId;
    private bool _showsDivider = true;
    private bool _isHovered;
    private bool _isPressed;
    private bool _isSelected;
    private bool _wasCurrent;
    private bool _wasCanPause;
    private bool _wasFavorite;
    private bool _wasSelected;
    private bool _hasRefreshed;
    private string _lastPositionText = "";
    private string _lastWhenText = "";
    private string _lastStatusText = "";
    private string _lastContainerName = "";
    private string _lastMoreName = "";

    public VirtualHistoryRow()
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        AutomationProperties.SetHeadingLevel(_groupHeader, AutomationHeadingLevel.Level2);
        _groupHeader.Visibility = Visibility.Collapsed;
        Grid.SetRow(_groupHeader, 0);

        _star = new Button { Style = V.Style("SubtleButton"), Width = 22, Height = 28, Content = _starIcon };
        _star.Click += (_, _) => { if (_model != null) Services.UserLibrary.ToggleFavorite(_model.Session.Recording); };

        _playButton = new NumberPlayButton(_playIcon, _rowGrid);
        _playButton.Click += (_, _) =>
        {
            if (_model == null) return;
            Select();
            if (Services.NowPlaying.IsCurrent(_model.Session.Recording)) Services.NowPlaying.TogglePlay();
            else _model.Play?.Invoke();
        };

        _titleStack = V.WholePair(_title, _arabic, 8);
        _titleLinkStack = V.WholePair(_titleLinkText, _titleLinkArabic, 8);
        _titleLink = new LinkButton(_titleLinkStack, () =>
        {
            if (_titleEdition != null) Services.Router.OpenRecording(_titleEdition, _titleChapterId);
        }, "");
        var titleColumn = V.VStack(1, _titleHost, _byline);

        _riwayahTagText = (TextBlock)_riwayahTag.Child;
        _position.FlowDirection = FlowDirection.LeftToRight;
        _position.TextAlignment = TextAlignment.Center;
        AutomationProperties.SetAccessibilityView(_progress, AccessibilityView.Raw);
        var detail = V.HStack(12, _riwayahTag, _unavailableText, V.VStack(3, _position, _progress));
        detail.HorizontalAlignment = HorizontalAlignment.Right;

        _when.Width = 62;
        _when.TextAlignment = TextAlignment.Right;
        _when.VerticalAlignment = VerticalAlignment.Center;
        _remove = V.IconButton(Glyph.Close, L.T("Remove from History"), () =>
        {
            if (_model is { } m) m.Remove(m.Session);
        }, 28, 10);
        var trailing = V.HStack(6, _when, _remove);

        var flyout = V.Menu(items =>
        {
            if (_model is not { } m) return;
            Menus.Recording(items, m.Session.Recording, m.Play);
            items.Add(new MenuFlyoutSeparator());
            items.Add(V.Item(L.T("Remove from History"), () => m.Remove(m.Session)));
        });
        _cardSlice.ContextFlyout = flyout;
        _more = V.MoreButton(flyout, L.T("More actions"));

        _cells = V.Columns(12, "auto", NumberPlayButton.Size, 250, "*", "auto", 28);
        _cells.ColumnDefinitions[2].Width = new GridLength(2, GridUnitType.Star);
        _cells.Padding = new Thickness(14, 6, 14, 6);

        FrameworkElement[] cells =
        [
            _star.At(0),
            _playButton.At(1),
            titleColumn.At(2),
            detail.At(3),
            trailing.At(4),
            _more.At(5),
        ];
        foreach (var cell in cells)
        {
            cell.VerticalAlignment = VerticalAlignment.Center;
            _cells.Children.Add(cell);
        }

        _divider.IsHitTestVisible = false;
        _rowGrid.Add(_fill, _wash, _bar, _cells, _divider);
        _rowGrid.PointerEntered += (_, _) => { _isHovered = true; UpdateFill(); };
        _rowGrid.PointerExited += (_, _) => { _isHovered = false; _isPressed = false; UpdateFill(); };
        _rowGrid.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(_rowGrid).Properties.IsLeftButtonPressed && !V.IsInsideButton(e.OriginalSource, _rowGrid))
            {
                _isPressed = true;
                UpdateFill();
            }
        };
        _rowGrid.PointerReleased += (_, _) => { if (_isPressed) { _isPressed = false; UpdateFill(); } };
        _rowGrid.PointerCaptureLost += (_, _) => { if (_isPressed) { _isPressed = false; UpdateFill(); } };

        _cardSlice.Child = _rowGrid;
        Grid.SetRow(_cardSlice, 1);

        Children.Add(_groupHeader);
        Children.Add(_cardSlice);
    }

    public HistoryRowModel? Model => _model;

    public bool ShowsDivider
    {
        set
        {
            if (_showsDivider == value) return;
            _showsDivider = value;
            _divider.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    public void SetSelected(bool selected)
    {
        if (_isSelected == selected) return;
        _isSelected = selected;
        Refresh();
    }

    public void Bind(ListViewItem container, HistoryRowModel model)
    {
        _container = container;
        _model = model;
        _isSelected = container.IsSelected;
        _hasRefreshed = false;

        if (model.GroupHeader != null)
        {
            if (_groupHeader.Text != model.GroupHeader) _groupHeader.Text = model.GroupHeader;
            var margin = new Thickness(2, model.IsFirstGroup ? 2 : 20, 0, 6);
            if (_groupHeader.Margin != margin) _groupHeader.Margin = margin;
            _groupHeader.Visibility = Visibility.Visible;
        }
        else
        {
            _groupHeader.Visibility = Visibility.Collapsed;
        }

        var topThickness = model.IsFirstInGroup ? 1 : 0;
        var bottomThickness = model.IsLastInGroup ? 1 : 0;
        var borderThickness = new Thickness(1, topThickness, 1, bottomThickness);
        if (_cardSlice.BorderThickness != borderThickness) _cardSlice.BorderThickness = borderThickness;

        var topRadius = model.IsFirstInGroup ? 8 : 0;
        var bottomRadius = model.IsLastInGroup ? 8 : 0;
        var radius = new CornerRadius(topRadius, topRadius, bottomRadius, bottomRadius);
        if (_cardSlice.CornerRadius != radius)
        {
            _cardSlice.CornerRadius = radius;
            _fill.CornerRadius = radius;
            _wash.CornerRadius = radius;
        }
        ShowsDivider = !model.IsLastInGroup;

        var recording = model.Session.Recording;
        _playButton.SetNumber(recording.ChapterId);
        _playButton.IsEnabled = model.Play != null;
        _cells.Opacity = model.Play == null ? 0.5 : 1.0;

        var edition = Services.Catalog.Edition(recording);
        _titleEdition = edition;
        _titleChapterId = recording.ChapterId;
        if (edition != null)
        {
            if (_titleLinkText.Text != model.Title) _titleLinkText.Text = model.Title;
            var arText = model.Arabic ?? "";
            if (_titleLinkArabic.Text != arText) _titleLinkArabic.Text = arText;
            var arVis = model.Arabic == null ? Visibility.Collapsed : Visibility.Visible;
            if (_titleLinkArabic.Visibility != arVis) _titleLinkArabic.Visibility = arVis;
            _titleLinkStack.InvalidateMeasure();
            AutomationProperties.SetName(_titleLink, model.Title);
            _titleHost.Content = _titleLink;
        }
        else
        {
            if (_title.Text != model.Title) _title.Text = model.Title;
            var arText = model.Arabic ?? "";
            if (_arabic.Text != arText) _arabic.Text = arText;
            var arVis = model.Arabic == null ? Visibility.Collapsed : Visibility.Visible;
            if (_arabic.Visibility != arVis) _arabic.Visibility = arVis;
            _titleStack.InvalidateMeasure();
            _titleHost.Content = _titleStack;
        }

        _byline.Bind(recording);

        if (model.IsAvailable)
        {
            if (_riwayahTagText.Text != model.Riwayah) _riwayahTagText.Text = model.Riwayah;
            _riwayahTag.Visibility = Visibility.Visible;
            _unavailableText.Visibility = Visibility.Collapsed;
        }
        else
        {
            _riwayahTag.Visibility = Visibility.Collapsed;
            _unavailableText.Visibility = Visibility.Visible;
        }

        var containerName = model.Arabic == null ? model.Title : $"{model.Title}, {model.Arabic}";
        if (containerName != _lastContainerName)
        {
            _lastContainerName = containerName;
            AutomationProperties.SetName(container, containerName);
        }
        var moreName = L.F("More actions for {0}", model.Title);
        if (moreName != _lastMoreName)
        {
            _lastMoreName = moreName;
            AutomationProperties.SetName(_more, moreName);
        }

        UpdateSession(model.Session);
        Refresh();
    }

    public void Unbind()
    {
        _byline.Unbind();
        _titleEdition = null;
        _container = null;
        _model = null;
        _isHovered = false;
        _isPressed = false;
        _isSelected = false;
        _hasRefreshed = false;
        _lastStatusText = "";
        UpdateFill();
    }

    public void UpdateSession(Session session)
    {
        var progress = session.DurationMs > 0 ? Math.Clamp((double)session.PositionMs / session.DurationMs, 0, 1) : 0;
        if (_progress.Value != progress) _progress.Value = progress;
        var position = $"{Text.ClockTime(session.PositionMs / 1000d)} / {Text.ClockTime(session.DurationMs / 1000d)}";
        var when = Text.HistoryTime(session.LastPlayedAtMs);
        if (position != _lastPositionText)
        {
            _lastPositionText = position;
            _position.Text = position;
        }
        if (when != _lastWhenText)
        {
            _lastWhenText = when;
            _when.Text = when;
        }
        var status = $"{position}, {when}";
        if (status != _lastStatusText)
        {
            _lastStatusText = status;
            if (_container != null) AutomationProperties.SetItemStatus(_container, status);
        }
    }

    public void Activate(ListViewItem container)
    {
        if (_model?.Play is not { } play) return;
        Select();
        play();
    }

    private void Select()
    {
        if (V.Ancestor<ListView>(_container ?? (DependencyObject)this) is { } list && _model != null)
            list.SelectedItem = _model;
    }

    public void Refresh()
    {
        if (_model is not { } model) return;
        var recording = model.Session.Recording;
        var isCurrent = Services.NowPlaying.IsCurrent(recording);
        var canPause = isCurrent && Services.Player.IsActive;
        var isFavorite = Services.UserLibrary.IsFavorite(recording);
        var selected = _isSelected;

        if (_hasRefreshed && isCurrent == _wasCurrent && canPause == _wasCanPause &&
            isFavorite == _wasFavorite && selected == _wasSelected)
            return;

        _hasRefreshed = true;
        _wasCurrent = isCurrent;
        _wasCanPause = canPause;
        _wasFavorite = isFavorite;
        _wasSelected = selected;

        _playButton.SetCurrent(isCurrent);
        _playIcon.Glyph = canPause ? Glyph.Pause : Glyph.Play;
        _playIcon.Style = V.Style(isCurrent ? "AccentIcon" : "SecondaryIcon");
        _playButton.Tip(canPause ? L.F("Pause {0}", model.Title) : L.F("Play {0}", model.Title));

        var activeTitle = ReferenceEquals(_titleHost.Content, _titleLink) ? _titleLinkText : _title;
        activeTitle.Style = V.Style(isCurrent ? "AccentText" : "PrimaryText");
        activeTitle.FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal;
        _wash.Visibility = isCurrent && !selected ? Visibility.Visible : Visibility.Collapsed;
        _bar.Visibility = isCurrent ? Visibility.Visible : Visibility.Collapsed;

        _starIcon.Glyph = isFavorite ? Glyph.Star : Glyph.StarOutline;
        _starIcon.Style = V.Style(isFavorite ? "AccentIcon" : "TertiaryIcon");
        _star.Tip(isFavorite ? L.F("Remove {0} from Favorites", model.Title) : L.F("Add {0} to Favorites", model.Title));

        UpdateFill();
    }

    private void UpdateFill()
    {
        var style = _isSelected ? V.Style("RowSelectedFill")
            : _isPressed ? V.Style("RowPressedFill")
            : _isHovered ? V.Style("RowHoverFill")
            : null;
        if (!ReferenceEquals(_fill.Style, style)) _fill.Style = style;
    }
}

/// <summary>
/// One surah in a non-virtualized list card (History day groups). Its star, play button and menu act directly.
/// </summary>
public sealed partial class SurahRow : RowItem
{
    private readonly Border _wash = new() { Style = V.Style("CurrentRowBorder"), Visibility = Visibility.Collapsed };
    private readonly Rectangle _bar = new() { Style = V.Style("AccentBar"), Visibility = Visibility.Collapsed };
    private readonly Grid _cells;
    private readonly NumberPlayButton _playButton;
    private readonly FontIcon _playIcon;
    private readonly Button _star;
    private readonly FontIcon _starIcon;
    private readonly TextBlock _title;
    private readonly TextBlock _length = V.Secondary("");
    private readonly Action? _play;
    private readonly string _name;
    private readonly string? _audioUrl;
    private bool _lengthRequested;
    private bool _wasCurrent;
    private bool _wasCanPause;
    private bool _wasFavorite;
    private bool _wasSelected;
    private bool _hasRefreshed;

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

        _starIcon = V.Icon(Glyph.StarOutline, 12);
        _star = new Button { Style = V.Style("SubtleButton"), Width = 22, Height = 28, Content = _starIcon };
        _star.Click += (_, _) => Services.UserLibrary.ToggleFavorite(Recording);

        _playIcon = V.Icon(Glyph.Play, 10);
        _playButton = new NumberPlayButton(_playIcon, this) { IsEnabled = play != null };
        _playButton.SetNumber(recording.ChapterId);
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

        var c = grip ? 1 : 0;
        var widths = new List<object>();
        if (grip) widths.Add(14);
        widths.AddRange(new object[] { "auto", NumberPlayButton.Size, 250, "*", "auto" });
        if (timeColumn) widths.Add(52);
        widths.Add(28);
        _cells = V.Columns(12, [.. widths]);
        _cells.Padding = new Thickness(14, 6, 14, 6);
        ShareTitle(_cells, c + 2);
        if (grip) _cells.Add(V.Icon(Glyph.Grip, 12, "TertiaryIcon").Tip(L.T("Drag to reorder")).At(0));
        var cells = new List<FrameworkElement> { _star.At(c), _playButton.At(c + 1), ((FrameworkElement)titleCell).At(c + 2) };
        if (detail is FrameworkElement detailCell) cells.Add(detailCell.At(c + 3));
        if (trailing is FrameworkElement trailingCell) cells.Add(trailingCell.At(c + 4));
        if (timeColumn) cells.Add(_length.At(c + 5));
        cells.Add(V.MoreButton(flyout, L.F("More actions for {0}", title)).At(c + (timeColumn ? 6 : 5)));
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
        if (audioUrl != null)
        {
            EffectiveViewportChanged += (_, args) =>
            {
                if (_lengthRequested || _audioUrl == null || args.BringIntoViewDistanceY > 400) return;
                _lengthRequested = true;
                LoadLength(_audioUrl);
            };
        }
        RegisterPropertyChangedCallback(IsSelectedProperty, (_, _) => Refresh());
        Refresh();
    }

    public Recording Recording { get; }

    private static void ShareTitle(Grid grid, int column)
    {
        grid.ColumnDefinitions[column].Width = new GridLength(2, GridUnitType.Star);
    }

    public static Border Header(string detail, bool grip = false, string? trailing = null, double trailingWidth = 0)
    {
        var c = grip ? 1 : 0;
        var grid = grip
            ? V.Columns(12, 14, 22, NumberPlayButton.Size, 250, "*", "auto", 52, 28)
            : V.Columns(12, 22, NumberPlayButton.Size, 250, "*", "auto", 52, 28);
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
        grid.Add(Label(L.T("Surah")).At(c + 2), Label(detail).At(c + 3), Label(L.T("Time"), right: true).At(c + 5));
        if (trailing != null)
        {
            var label = Label(trailing, right: true);
            label.Width = trailingWidth;
            grid.Add(label.At(c + 4));
        }
        var header = new Border { Style = V.Style("ColumnHeaderBorder"), Child = grid };
        AutomationProperties.SetAccessibilityView(header, AccessibilityView.Raw);
        return header;
    }

    public string Key => RowKey(Recording);

    public static string RowKey(Recording recording) => $"{recording.Provider}/{recording.EditionId}/{recording.ChapterId}";

    public override void Activate()
    {
        if (_play == null) return;
        Select();
        _play();
    }

    public void Refresh()
    {
        var isCurrent = Services.NowPlaying.IsCurrent(Recording);
        var canPause = isCurrent && Services.Player.IsActive;
        var isFavorite = Services.UserLibrary.IsFavorite(Recording);
        var selected = IsSelected;
        if (_hasRefreshed && isCurrent == _wasCurrent && canPause == _wasCanPause &&
            isFavorite == _wasFavorite && selected == _wasSelected)
            return;

        _hasRefreshed = true;
        _wasCurrent = isCurrent;
        _wasCanPause = canPause;
        _wasFavorite = isFavorite;
        _wasSelected = selected;

        _playButton.SetCurrent(isCurrent);
        _playIcon.Glyph = canPause ? Glyph.Pause : Glyph.Play;
        _playIcon.Style = V.Style(isCurrent ? "AccentIcon" : "SecondaryIcon");
        _playButton.Tip(canPause ? L.F("Pause {0}", _name) : L.F("Play {0}", _name));
        _title.Style = V.Style(isCurrent ? "AccentText" : "PrimaryText");
        _title.FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal;
        _wash.Visibility = isCurrent && !selected ? Visibility.Visible : Visibility.Collapsed;
        _bar.Visibility = isCurrent ? Visibility.Visible : Visibility.Collapsed;

        _starIcon.Glyph = isFavorite ? Glyph.Star : Glyph.StarOutline;
        _starIcon.Style = V.Style(isFavorite ? "AccentIcon" : "TertiaryIcon");
        _star.Tip(isFavorite ? L.F("Remove {0} from Favorites", _name) : L.F("Add {0} to Favorites", _name));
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

/// <summary>The shared number slot becomes a direct transport button on hover or keyboard focus.</summary>
public sealed partial class NumberPlayButton : Button
{
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush TransparentBrush = new(Microsoft.UI.Colors.Transparent);
    private readonly FontIcon _icon;
    public const double Size = 34;
    private readonly TextBlock _number;
    private readonly Border _tile;
    private StackPanel? _playing;
    private bool _hovered;

    public NumberPlayButton(FontIcon icon, FrameworkElement row)
    {
        _icon = icon;
        _number = V.Text("", 13, "AccentText");
        Style = V.Style("SubtleButton");
        Width = Height = Size;
        CornerRadius = new CornerRadius(8);
        Padding = new Thickness(0);
        _number.HorizontalAlignment = HorizontalAlignment.Center;
        _number.VerticalAlignment = VerticalAlignment.Center;
        var grid = new Grid();
        // Let the presenter round the available size at fractional display scales.
        // A second fixed-size square can lose its trailing and bottom strokes.
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        _tile = new Border { Style = V.Style("NumberTile"), Margin = new Thickness(1), Child = _number };
        grid.Add(_tile, icon);
        Content = grid;
        if (row is Grid gridRow) gridRow.Background = TransparentBrush;
        row.PointerEntered += (_, _) => { _hovered = true; Refresh(); };
        row.PointerExited += (_, _) => { _hovered = false; Refresh(); };
        row.Unloaded += (_, _) => { _hovered = false; Refresh(); };
        IsEnabledChanged += (_, _) => Refresh();
        GotFocus += (_, _) => Refresh();
        LostFocus += (_, _) => Refresh();
        Refresh();
    }
    public void ResetHover()
    {
        _hovered = false;
        Refresh();
    }
    public void SetCurrent(bool current)
    {
        if (current && _playing == null)
        {
            _playing = V.HStack(2);
            _playing.HorizontalAlignment = HorizontalAlignment.Center;
            _playing.VerticalAlignment = VerticalAlignment.Center;
            foreach (var height in new[] { 6, 11, 8 })
                _playing.Children.Add(new Rectangle
                {
                    Style = V.Style("AccentBar"), Width = 2, Height = height,
                    VerticalAlignment = VerticalAlignment.Bottom,
                });
        }
        _tile.Child = current ? _playing : _number;
    }

    public void SetNumber(int number)
    {
        var text = L.Number(number);
        if (_number.Text != text) _number.Text = text;
        Refresh();
    }
    private void Refresh()
    {
        var show = IsEnabled && (_hovered || FocusState == FocusState.Keyboard);
        var iconVis = show ? Visibility.Visible : Visibility.Collapsed;
        var numberVis = show ? Visibility.Collapsed : Visibility.Visible;
        if (_icon.Visibility != iconVis) _icon.Visibility = iconVis;
        if (_tile.Visibility != numberVis) _tile.Visibility = numberVis;
    }
}
