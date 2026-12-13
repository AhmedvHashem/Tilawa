using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using TilawaWindows.Core;
using TilawaWindows.Ui;

namespace TilawaWindows.Pages;

/// <summary>The landing screen: the curated featured reciters. The whole catalog lives under Reciters.</summary>
public sealed partial class HomePage : PageView
{
    private readonly CatalogGate _gate;
    private ReciterGrid? _grid;
    private bool _libraryDirty;

    public HomePage()
    {
        _gate = new CatalogGate(() =>
        {
            var catalog = Services.Catalog;
            var featured = catalog.Reciters.Where(r => catalog.Editions(r).Any(e => e.IsFeatured)).ToList();
            var heading = V.Heading(L.T("Featured reciters"), out var count);
            count.Text = L.Number(featured.Count);
            if (featured.Count == 0)
            {
                return V.Scroller(V.VStack(18, heading,
                    V.StateMessage(Glyph.Person, L.T("No reciters available"), L.T("No featured reciters are currently in the catalogue."))),
                    new Thickness(32, 24, 32, 32));
            }
            _grid = new ReciterGrid();
            _grid.Show(featured);
            return V.Scroller(V.VStack(18, heading, _grid), new Thickness(32, 24, 32, 32));
        });
        Content = _gate;
        WatchCatalog(_gate.Update);
        WatchLibrary(() =>
        {
            if (IsPageVisible) _grid?.Refresh();
            else _libraryDirty = true;
        });
    }

    public override string Title => L.T("Home");

    public override void OnShown()
    {
        if (_libraryDirty)
        {
            _libraryDirty = false;
            _grid?.Refresh();
        }
    }
}

/// <summary>The whole catalog, with search and filters. Featured reciters keep their order at the top.</summary>
public sealed partial class RecitersPage : PageView
{
    private readonly CatalogGate _gate;
    private readonly ReciterGrid _grid = new();
    private readonly List<(int? Id, ToggleButton Chip)> _riwayahChips = [];
    private readonly List<(string? Style, ToggleButton Chip)> _styleChips = [];
    private MoreChip? _moreRiwayat;
    private MoreChip? _moreStyles;
    private readonly ToggleButton _syncChip = new() { Style = V.Style("FilterChip") };
    private readonly Button _clear;
    private readonly ContentControl _results = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        IsTabStop = false,
    };
    private TextBlock _count = null!;
    private int? _riwayahId;
    private string? _styleFilter;
    private bool _libraryDirty;

    public RecitersPage()
    {
        _clear = new Button { Content = L.T("Clear"), Style = V.Style("SubtleButton"), Padding = new Thickness(10, 4, 10, 4), MinHeight = 28 };
        _clear.Click += (_, _) => Clear();
        _gate = new CatalogGate(Build);
        Content = _gate;
        WatchCatalog(_gate.Update);
        WatchLibrary(() =>
        {
            if (IsPageVisible) _grid.Refresh();
            else _libraryDirty = true;
        });
    }

    public override string Title => L.T("Reciters");

    public override string? SearchPrompt => L.T("Search reciters");

    public override void OnShown()
    {
        if (_libraryDirty)
        {
            _libraryDirty = false;
            _grid.Refresh();
        }
    }

    protected override void OnQueryChanged() => Filter();

    private bool IsFiltering => _riwayahId != null || _styleFilter != null || _syncChip.IsChecked == true;

    private UIElement Build()
    {
        var heading = V.Heading(L.T("All reciters"), out _count);

        var riwayat = new WrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6 };
        foreach (var (id, label) in Services.Catalog.TopRiwayat.Prepend(((int?)null, L.T("All riwayat"))))
        {
            var chip = Chip(label, () => { _riwayahId = id; Filter(); });
            _riwayahChips.Add((id, chip));
            riwayat.Children.Add(chip);
        }
        var moreRiwayat = Services.Catalog.MoreRiwayat;
        if (moreRiwayat.Count > 0)
        {
            _moreRiwayat = new MoreChip(moreRiwayat.Select(r => r.Label).ToList(), L.T("More riwayat"), i => { _riwayahId = moreRiwayat[i].Id; Filter(); });
            riwayat.Children.Add(_moreRiwayat.Chip);
        }
        AutomationProperties.SetName(riwayat, L.T("Riwayah"));

        var styles = new WrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6 };
        foreach (var (style, label) in Services.Catalog.TopStyles.Prepend(((string?)null, L.T("All recordings"))))
        {
            var chip = Chip(label, () => { _styleFilter = style; Filter(); });
            _styleChips.Add((style, chip));
            styles.Children.Add(chip);
        }
        var moreStyles = Services.Catalog.MoreStyles;
        if (moreStyles.Count > 0)
        {
            _moreStyles = new MoreChip(moreStyles.Select(s => s.Label).ToList(), L.T("More recordings"), i => { _styleFilter = moreStyles[i].Style; Filter(); });
            styles.Children.Add(_moreStyles.Chip);
        }
        AutomationProperties.SetName(styles, L.T("Recitation style"));

        _syncChip.Content = V.HStack(6, V.Waveform(10), new TextBlock { Text = L.T("Verse Sync") });
        _syncChip.Tip(L.T("Reciters with ayah timing on at least one recording"));
        _syncChip.Click += (_, _) => Filter();

        var divider1 = new Rectangle { Width = 1, Height = 18, Style = V.Style("Hairline") };
        var divider2 = new Rectangle { Width = 1, Height = 18, Style = V.Style("Hairline") };
        var others = new WrapPanel { HorizontalSpacing = 10, VerticalSpacing = 8 };
        others.Children.Add(styles);
        others.Children.Add(divider2);
        others.Children.Add(_syncChip);
        others.Children.Add(_clear);
        var filters = V.HStack(10, riwayat, divider1, others);
        // One row when both groups fit; otherwise the riwayah chips get a row of their own and both rows wrap as
        // needed. A chosen More choice widens its chip, so the groups' sizes count as well as the page's.
        void Fit()
        {
            var wide = riwayat.NaturalWidth + 21 + others.NaturalWidth <= ActualWidth - 64;
            var orientation = wide ? Orientation.Horizontal : Orientation.Vertical;
            if (filters.Orientation != orientation) filters.Orientation = orientation;
            var d1 = wide ? Visibility.Visible : Visibility.Collapsed;
            if (divider1.Visibility != d1) divider1.Visibility = d1;
            var d2 = ActualWidth >= 600 ? Visibility.Visible : Visibility.Collapsed;
            if (divider2.Visibility != d2) divider2.Visibility = d2;
        }
        SizeChanged += (_, _) => Fit();
        riwayat.SizeChanged += (_, _) => Fit();
        others.SizeChanged += (_, _) => Fit();

        Filter();
        return V.Scroller(V.VStack(18, heading, filters, _results), new Thickness(32, 24, 32, 32));
    }

    private static ToggleButton Chip(string label, Action select)
    {
        var chip = new ToggleButton { Style = V.Style("FilterChip"), Content = label };
        chip.Click += (_, _) => select();
        return chip;
    }

    /// <summary>The chip after a group's chips: it opens a menu of the rarer choices and takes the chosen one's name.</summary>
    private sealed class MoreChip
    {
        public readonly ToggleButton Chip = new() { Style = V.Style("FilterChip") };
        private readonly TextBlock _text = new();
        private readonly List<RadioMenuFlyoutItem> _items = [];
        private readonly List<string> _labels;
        private readonly string _name;
        private int _chosen = -1;

        /// <param name="name">What a screen reader calls the chip until a choice gives it a name, since both groups' chips read More.</param>
        public MoreChip(List<string> labels, string name, Action<int> select)
        {
            _labels = labels;
            _name = name;
            Chip.Content = V.HStack(6, _text, V.Icon(Glyph.ChevronDown, 10));
            var menu = new MenuFlyout();
            var group = Guid.NewGuid().ToString();
            for (var i = 0; i < labels.Count; i++)
            {
                var index = i;
                var item = new RadioMenuFlyoutItem { Text = labels[i], GroupName = group };
                item.Click += (_, _) => select(index);
                _items.Add(item);
                menu.Items.Add(item);
            }
            // The toggle shows whether a choice from the menu is active, so a click opens the menu instead of toggling.
            Chip.Click += (_, _) =>
            {
                Chip.IsChecked = _chosen >= 0;
                menu.ShowAt(Chip, new FlyoutShowOptions { Placement = FlyoutPlacementMode.BottomEdgeAlignedLeft });
            };
            Show(-1);
        }

        public void Show(int chosen)
        {
            _chosen = chosen;
            for (var i = 0; i < _items.Count; i++) _items[i].IsChecked = i == chosen;
            _text.Text = chosen >= 0 ? _labels[chosen] : L.T("More");
            Chip.IsChecked = chosen >= 0;
            AutomationProperties.SetName(Chip, chosen >= 0 ? _labels[chosen] : _name);
        }
    }

    private void Filter()
    {
        if (!Services.Catalog.IsLoaded || _count == null) return;
        foreach (var (id, chip) in _riwayahChips) chip.IsChecked = id == _riwayahId;
        foreach (var (style, chip) in _styleChips) chip.IsChecked = style == _styleFilter;
        _moreRiwayat?.Show(FindIndex(Services.Catalog.MoreRiwayat, r => r.Id == _riwayahId));
        _moreStyles?.Show(FindIndex(Services.Catalog.MoreStyles, s => s.Style == _styleFilter));
        _clear.IsEnabled = IsFiltering;

        var catalog = Services.Catalog;
        var trimmed = Query.Trim();
        var queryKey = trimmed.Length > 0 ? Text.SearchKey(trimmed) : "";
        var filtering = IsFiltering;
        var riwayahFilter = _riwayahId?.ToString(CultureInfo.InvariantCulture);
        var syncOnly = _syncChip.IsChecked == true;
        List<ReciterItem> matches;
        if (queryKey.Length == 0 && !filtering)
        {
            matches = catalog.Reciters as List<ReciterItem> ?? catalog.Reciters.ToList();
        }
        else
        {
            matches = new List<ReciterItem>(catalog.Reciters.Count);
            foreach (var reciter in catalog.Reciters)
            {
                if (Matches(reciter, queryKey, filtering, riwayahFilter, syncOnly)) matches.Add(reciter);
            }
        }
        _count.Text = L.F("{0} of {1}", matches.Count, catalog.Reciters.Count);
        if (catalog.Reciters.Count == 0)
        {
            _results.Content = V.StateMessage(Glyph.Person, L.T("No reciters available"), L.T("The catalogue currently lists no reciters."));
            return;
        }
        if (matches.Count == 0)
        {
            _results.Content = V.StateMessage(Glyph.Search, L.T("No reciters match"), L.T("Try another name, or clear the filters."),
                L.T("Clear Filters"), Clear);
            return;
        }
        _grid.Show(matches, filtering ? r => MatchingEdition(r, riwayahFilter, syncOnly) : null);
        _results.Content = _grid;
    }

    private static int FindIndex<T>(IReadOnlyList<T> items, Func<T, bool> predicate)
    {
        for (var i = 0; i < items.Count; i++)
            if (predicate(items[i])) return i;
        return -1;
    }

    private void Clear()
    {
        _riwayahId = null;
        _styleFilter = null;
        _syncChip.IsChecked = false;
        if (Query.Length > 0) ResetQuery();
        else Filter();
    }

    /// <summary>Filters combine: a reciter matches when one edition satisfies all of them.</summary>
    private bool Matches(ReciterItem reciter, string queryKey, bool filtering, string? riwayahFilter, bool syncOnly)
    {
        if (queryKey.Length > 0 && !reciter.NameKey.MatchesKey(queryKey) && !reciter.ArabicKey.MatchesKey(queryKey))
            return false;
        return !filtering || MatchingEdition(reciter, riwayahFilter, syncOnly) != null;
    }

    private EditionItem? MatchingEdition(ReciterItem reciter, string? riwayahFilter, bool syncOnly) =>
        Services.Catalog.Editions(reciter).FirstOrDefault(e => Text.Rules.MatchesEdition(
            e.RiwayahIdKey, e.Style, e.HasTiming, riwayahFilter, _styleFilter, syncOnly));
}

/// <summary>Virtualized reciter cards using ItemsRepeater element recycling (~16–24 realized cards instead of 244).</summary>
public sealed partial class ReciterGrid : UserControl
{
    private readonly ReciterCardFactory _factory = new();
    private readonly ItemsRepeater _repeater;

    public ReciterGrid()
    {
        _repeater = new ItemsRepeater
        {
            ItemTemplate = _factory,
            VerticalCacheLength = 0.5,
            Layout = new UniformGridLayout
            {
                MinItemWidth = 200,
                MinColumnSpacing = 16,
                MinRowSpacing = 16,
                ItemsStretch = UniformGridLayoutItemsStretch.Fill,
            },
        };
        Content = _repeater;
        IsTabStop = false;
    }

    public void Show(IReadOnlyList<ReciterItem> reciters, Func<ReciterItem, EditionItem?>? selection = null)
    {
        _factory.Selection = selection;
        _repeater.ItemsSource = reciters;
    }

    public void Refresh()
    {
        foreach (var card in _factory.ActiveCards) card.Refresh();
    }
}

internal sealed partial class ReciterCardFactory : IElementFactory
{
    public Func<ReciterItem, EditionItem?>? Selection { get; set; }
    private readonly Stack<ReciterCard> _pool = [];

    public HashSet<ReciterCard> ActiveCards { get; } = [];

    public UIElement GetElement(ElementFactoryGetArgs args)
    {
        var card = _pool.Count > 0 ? _pool.Pop() : new ReciterCard();
        if (args.Data is ReciterItem reciter) card.Bind(reciter, Selection?.Invoke(reciter));
        ActiveCards.Add(card);
        return card;
    }

    public void RecycleElement(ElementFactoryRecycleArgs args)
    {
        if (args.Element is ReciterCard card)
        {
            ActiveCards.Remove(card);
            card.Reset();
            _pool.Push(card);
        }
    }
}

/// <summary>A recyclable reciter card: opens their page. The heart shows on hover and stays while they are a favorite.</summary>
public sealed partial class ReciterCard : Grid
{
    private readonly Border _tile;
    private readonly TextBlock _tileLetter;
    private readonly TextBlock _nameText = V.Text("", 13.5, semibold: true);
    private readonly TextBlock _arabicText = V.Arabic("", 14);
    private readonly TextBlock _stylesText = V.Secondary("", 11);
    private readonly Border _syncTag = V.Tag(L.T("Sync"));
    private readonly Button _cardButton;
    private readonly Button _heart;
    private readonly FontIcon _heartIcon = V.Icon(Glyph.Heart, 13);
    private ReciterItem? _reciter;
    private bool _isHovered;
    private bool _hasFocus;
    private bool _wasFavorite;
    private bool _wasVisible;
    private bool _hasRefreshed;

    public ReciterCard()
    {
        _tileLetter = new TextBlock { Style = V.Style("ReciterTileInk") };
        _tile = new Border
        {
            Style = V.Style("ReciterTileBorder"),
            Height = 150,
            CornerRadius = new CornerRadius(7, 7, 0, 0),
            Padding = new Thickness(14, 10, 14, 10),
            Child = new Viewbox
            {
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                Child = _tileLetter,
            },
        };
        V.ApplyArtworkBackdrop(_tile, withHairlineBorder: false);
        AutomationProperties.SetAccessibilityView(_tile, AccessibilityView.Raw);

        _stylesText.TextTrimming = TextTrimming.CharacterEllipsis;
        _stylesText.VerticalAlignment = VerticalAlignment.Center;
        var meta = V.Columns(6, "auto", "auto");
        meta.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
        meta.HorizontalAlignment = HorizontalAlignment.Left;
        meta.Add(_stylesText.At(0), _syncTag.At(1));
        var info = V.VStack(3, _nameText, _arabicText, meta);
        info.Padding = new Thickness(12, 11, 12, 12);

        _cardButton = new Button
        {
            Style = V.Style("CardButton"),
            Content = V.VStack(0, _tile, new Rectangle { Style = V.Style("Hairline") }, info),
        };
        _cardButton.Click += (_, _) =>
        {
            if (_selected != null) Services.Router.OpenRecording(_selected);
            else if (_reciter != null) Services.Router.OpenReciter(_reciter);
        };

        _heart = new Button
        {
            Style = V.Style("HeartButton"),
            Content = _heartIcon,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(8),
        };
        _heart.Click += (_, _) => { if (_reciter != null) Services.UserLibrary.ToggleFavorite(_reciter); };

        Children.Add(_cardButton);
        Children.Add(_heart);
        PointerEntered += (_, _) => { _isHovered = true; Refresh(); };
        PointerExited += (_, _) => { _isHovered = false; Refresh(); };
        GotFocus += (_, _) => { _hasFocus = true; Refresh(); };
        LostFocus += (_, _) =>
        {
            var focused = XamlRoot != null ? FocusManager.GetFocusedElement(XamlRoot) as DependencyObject : null;
            _hasFocus = focused != null && (ReferenceEquals(focused, this) || ReferenceEquals(V.Ancestor<ReciterCard>(focused), this));
            Refresh();
        };
        ContextFlyout = V.Menu(items =>
        {
            if (_reciter is not { } reciter) return;
            var library = Services.UserLibrary;
            items.Add(V.Item(library.IsFavorite(reciter) ? L.T("Remove from Favorites") : L.T("Add to Favorites"),
                () => library.ToggleFavorite(reciter)));
            if ((_selected ?? Services.Catalog.PreferredEdition(reciter)) is { } edition && edition.AvailableSurahs.Count > 0)
            {
                items.Add(new MenuFlyoutSeparator());
                items.Add(V.Item(edition.AvailableSurahs.Count == 114 ? L.T("Play Complete Muṣḥaf") : L.T("Play available surahs"), () => Services.NowPlaying.Play(Services.Catalog.Queue(edition))));
                items.Add(V.Item(L.T("Shuffle Surahs"), () => Services.NowPlaying.Shuffle(Services.Catalog.Queue(edition))));
            }
        });
    }

    private EditionItem? _selected;
    private string? _shownArtwork;
    private string? _shownName;
    private string? _shownArabic;
    private string? _shownStyles;
    private bool? _shownHasSync;
    private string? _shownCardName;
    private string? _shownCardHelp;
    private bool? _shownHeartVisible;
    private bool? _shownHeartFavorite;
    private string? _shownHeartTip;
    private string? _shownHeartName;
    private Style? _shownHeartIconStyle;

    public void Bind(ReciterItem reciter, EditionItem? selected)
    {
        _selected = selected;
        _reciter = reciter;
        _isHovered = false;
        _hasFocus = false;
        _hasRefreshed = false;

        var catalog = Services.Catalog;
        var styles = catalog.Styles(reciter);
        var hasSync = catalog.HasSync(reciter);

        if (_shownArtwork != reciter.ArtworkName)
        {
            _shownArtwork = reciter.ArtworkName;
            V.BindReciterArtwork(_tileLetter, reciter.ArtworkName, 54);
        }

        var displayName = reciter.DisplayName;
        if (_shownName != displayName)
        {
            _shownName = displayName;
            _nameText.Text = displayName;
        }
        var secondary = reciter.SecondaryName ?? "";
        if (_shownArabic != secondary)
        {
            _shownArabic = secondary;
            _arabicText.Text = secondary;
            _arabicText.Visibility = reciter.SecondaryName == null ? Visibility.Collapsed : Visibility.Visible;
        }
        if (_shownStyles != styles)
        {
            _shownStyles = styles;
            _stylesText.Text = styles;
        }
        // Hidden, not collapsed: the tag is taller than the styles line, and UniformGridLayout
        // centres a taller card in its cell, which knocks the row out of line.
        if (_shownHasSync != hasSync)
        {
            _shownHasSync = hasSync;
            _syncTag.Opacity = hasSync ? 1 : 0;
            AutomationProperties.SetAccessibilityView(_syncTag, hasSync ? AccessibilityView.Content : AccessibilityView.Raw);
        }

        var cardName = reciter.SecondaryName == null ? displayName : $"{displayName}, {reciter.SecondaryName}";
        if (_shownCardName != cardName)
        {
            _shownCardName = cardName;
            _cardButton.Named(cardName);
        }
        var helpText = hasSync
            ? L.F("{0}, Verse Sync. Shows riwayat and recording styles", styles)
            : L.F("{0}. Shows riwayat and recording styles", styles);
        if (_shownCardHelp != helpText)
        {
            _shownCardHelp = helpText;
            AutomationProperties.SetHelpText(_cardButton, helpText);
        }

        Refresh();
    }

    public void Reset()
    {
        _reciter = null;
        _selected = null;
        _isHovered = false;
        _hasFocus = false;
        _hasRefreshed = false;
    }

    public void Refresh()
    {
        if (_reciter is not { } reciter) return;
        var isFavorite = Services.UserLibrary.IsFavorite(reciter);
        var visible = _isHovered || _hasFocus || isFavorite;
        if (_hasRefreshed && isFavorite == _wasFavorite && visible == _wasVisible) return;

        _hasRefreshed = true;
        _wasFavorite = isFavorite;
        _wasVisible = visible;

        if (_shownHeartVisible != visible)
        {
            _shownHeartVisible = visible;
            _heart.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }
        if (_shownHeartFavorite != isFavorite)
        {
            _shownHeartFavorite = isFavorite;
            _heartIcon.Glyph = isFavorite ? Glyph.HeartFill : Glyph.Heart;
            var style = isFavorite ? V.Style("AccentIcon") : null;
            if (!ReferenceEquals(_shownHeartIconStyle, style))
            {
                _shownHeartIconStyle = style;
                _heartIcon.Style = style;
            }
            var tip = isFavorite ? L.T("Remove from Favorites") : L.T("Add to Favorites");
            if (_shownHeartTip != tip)
            {
                _shownHeartTip = tip;
                ToolTipService.SetToolTip(_heart, tip);
            }
        }
        var heartName = isFavorite ? L.F("Remove {0} from Favorites", reciter.DisplayName) : L.F("Add {0} to Favorites", reciter.DisplayName);
        if (_shownHeartName != heartName)
        {
            _shownHeartName = heartName;
            AutomationProperties.SetName(_heart, heartName);
        }
    }
}
