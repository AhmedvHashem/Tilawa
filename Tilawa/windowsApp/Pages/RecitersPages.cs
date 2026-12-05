using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Shapes;
using TilawaWindows.Core;
using TilawaWindows.Ui;

namespace TilawaWindows.Pages;

/// <summary>The landing screen: the curated featured reciters. The whole catalog lives under Reciters.</summary>
public sealed partial class HomePage : PageView
{
    private readonly CatalogGate _gate;
    private ReciterGrid? _grid;

    public HomePage()
    {
        _gate = new CatalogGate(() =>
        {
            var catalog = Services.Catalog;
            var featured = catalog.Reciters.Where(r => catalog.Editions(r).Any(e => e.IsFeatured)).ToList();
            var heading = V.Heading("Featured reciters", out var count);
            count.Text = featured.Count.ToString();
            if (featured.Count == 0)
            {
                return V.Scroller(V.VStack(18, heading,
                    V.StateMessage(Glyph.Person, "No reciters available", "No featured reciters are currently in the catalogue.")),
                    new Thickness(32, 24, 32, 32));
            }
            _grid = new ReciterGrid();
            _grid.Show(featured);
            return V.Scroller(V.VStack(18, heading, _grid), new Thickness(32, 24, 32, 32));
        });
        Content = _gate;
        WatchCatalog(_gate.Update);
        WatchLibrary(() => _grid?.Refresh());
    }

    public override string Title => "Home";
}

/// <summary>The whole catalog, with search and filters. Featured reciters keep their order at the top.</summary>
public sealed partial class RecitersPage : PageView
{
    private readonly CatalogGate _gate;
    private readonly ReciterGrid _grid = new();
    private readonly List<(int? Id, ToggleButton Chip)> _riwayahChips = [];
    private readonly List<(string? Style, ToggleButton Chip)> _styleChips = [];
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

    public RecitersPage()
    {
        _clear = new Button { Content = "Clear", Style = V.Style("SubtleButton"), Padding = new Thickness(10, 4, 10, 4), MinHeight = 28 };
        _clear.Click += (_, _) => Clear();
        _gate = new CatalogGate(Build);
        Content = _gate;
        WatchCatalog(_gate.Update);
        WatchLibrary(_grid.Refresh);
    }

    public override string Title => "Reciters";

    public override string? SearchPrompt => "Search reciters";

    protected override void OnQueryChanged() => Filter();

    private bool IsFiltering => _riwayahId != null || _styleFilter != null || _syncChip.IsChecked == true;

    private UIElement Build()
    {
        var heading = V.Heading("All reciters", out _count);

        var riwayat = new WrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6 };
        foreach (var (id, label) in RiwayahOptions().Prepend((null, "All riwayat")))
        {
            var chip = Chip(label, () => { _riwayahId = id; Filter(); });
            _riwayahChips.Add((id, chip));
            riwayat.Children.Add(chip);
        }
        AutomationProperties.SetName(riwayat, "Riwayah");

        var styles = new WrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6 };
        foreach (var style in TopValues(3, e => e.Style).Cast<string?>().Prepend(null))
        {
            var chip = Chip(style ?? "All recordings", () => { _styleFilter = style; Filter(); });
            _styleChips.Add((style, chip));
            styles.Children.Add(chip);
        }
        AutomationProperties.SetName(styles, "Recitation style");

        _syncChip.Content = V.HStack(6, V.Waveform(10), new TextBlock { Text = "Verse Sync" });
        _syncChip.Tip("Only reciters with verified ayah timing");
        _syncChip.Click += (_, _) => Filter();

        var divider1 = new Rectangle { Width = 1, Height = 18, Style = V.Style("Hairline") };
        var divider2 = new Rectangle { Width = 1, Height = 18, Style = V.Style("Hairline") };
        var others = new WrapPanel { HorizontalSpacing = 10, VerticalSpacing = 8 };
        others.Children.Add(styles);
        others.Children.Add(divider2);
        others.Children.Add(_syncChip);
        others.Children.Add(_clear);
        var filters = V.HStack(10, riwayat, divider1, others);
        // One row when it fits; otherwise the riwayah chips get a row of their own and both rows wrap as needed.
        SizeChanged += (_, _) =>
        {
            var wide = ActualWidth >= 1000;
            filters.Orientation = wide ? Orientation.Horizontal : Orientation.Vertical;
            divider1.Visibility = wide ? Visibility.Visible : Visibility.Collapsed;
            divider2.Visibility = ActualWidth >= 600 ? Visibility.Visible : Visibility.Collapsed;
        };

        Filter();
        return V.Scroller(V.VStack(18, heading, filters, _results), new Thickness(32, 24, 32, 32));
    }

    private static ToggleButton Chip(string label, Action select)
    {
        var chip = new ToggleButton { Style = V.Style("FilterChip"), Content = label };
        chip.Click += (_, _) => select();
        return chip;
    }

    private void Filter()
    {
        if (!Services.Catalog.IsLoaded || _count == null) return;
        foreach (var (id, chip) in _riwayahChips) chip.IsChecked = id == _riwayahId;
        foreach (var (style, chip) in _styleChips) chip.IsChecked = style == _styleFilter;
        _clear.IsEnabled = IsFiltering;

        var catalog = Services.Catalog;
        var matches = catalog.Reciters.Where(Matches).ToList();
        _count.Text = $"{matches.Count} of {catalog.Reciters.Count}";
        if (catalog.Reciters.Count == 0)
        {
            _results.Content = V.StateMessage(Glyph.Person, "No reciters available", "The catalogue currently lists no reciters.");
            return;
        }
        if (matches.Count == 0)
        {
            _results.Content = V.StateMessage(Glyph.Search, "No reciters match", "Try another name, or clear the filters.",
                "Clear Filters", Clear);
            return;
        }
        _grid.Show(matches);
        _results.Content = _grid;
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
    private bool Matches(ReciterItem reciter)
    {
        if (!reciter.Name.Matches(Query) && !reciter.ArabicName.Matches(Query)) return false;
        if (!IsFiltering) return true;
        var syncOnly = _syncChip.IsChecked == true;
        return Services.Catalog.Editions(reciter).Any(e =>
            (_riwayahId == null || e.RiwayahId == _riwayahId) &&
            (_styleFilter == null || e.Style == _styleFilter) &&
            (!syncOnly || e.HasTiming));
    }

    /// <summary>The four riwayat most reciters record in.</summary>
    private static IEnumerable<(int?, string)> RiwayahOptions()
    {
        // shortcut: top four as chips, like the design; a menu if users need the long tail.
        var editions = Services.Catalog.AllEditions;
        return TopValues(4, e => e.RiwayahId)
            .Select(id => (id, editions.First(e => e.RiwayahId == id).RiwayahShortName));
    }

    /// <summary>The most common values across reciters, counting each reciter once. Ties break by value.</summary>
    private static List<T> TopValues<T>(int limit, Func<EditionItem, T> key) =>
        Services.Catalog.EditionsByReciter
            .SelectMany(editions => editions.Select(key).OfType<T>().Distinct())
            .GroupBy(value => value!)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key!.ToString(), StringComparer.Ordinal)
            .Take(limit)
            .Select(group => group.Key)
            .ToList();
}

/// <summary>Reciter cards, four across at the default window width.</summary>
public sealed partial class ReciterGrid : UserControl
{
    private readonly ItemsRepeater _repeater = new()
    {
        Layout = new UniformGridLayout
        {
            MinItemWidth = 200,
            MinColumnSpacing = 16,
            MinRowSpacing = 16,
            ItemsStretch = UniformGridLayoutItemsStretch.Fill,
        },
    };
    private readonly Dictionary<ReciterItem, ReciterCard> _cards = new();

    public ReciterGrid()
    {
        Content = _repeater;
        IsTabStop = false;
    }

    public void Show(IReadOnlyList<ReciterItem> reciters)
    {
        _repeater.ItemsSource = reciters.Select(r => _cards.TryGetValue(r, out var card) ? card : _cards[r] = new ReciterCard(r)).ToList();
    }

    public void Refresh()
    {
        foreach (var card in _cards.Values) card.Refresh();
    }
}

/// <summary>A reciter's card: opens their page. The heart shows on hover and stays while they are a favorite.</summary>
public sealed partial class ReciterCard : Grid
{
    private readonly ReciterItem _reciter;
    private readonly Button _heart;
    private readonly FontIcon _heartIcon = V.Icon(Glyph.Heart, 13);
    private bool _isHovered;
    private bool _hasFocus;

    public ReciterCard(ReciterItem reciter)
    {
        _reciter = reciter;
        var catalog = Services.Catalog;
        var styles = catalog.Styles(reciter);
        var hasSync = catalog.Editions(reciter).Any(e => e.HasTiming);

        var tile = V.LetterTile(reciter.Initial, reciter.Id, 58);
        tile.Height = 150;
        tile.CornerRadius = new CornerRadius(7, 7, 0, 0);
        // The styles trim before the Sync tag does.
        var stylesText = V.Secondary(styles, 11);
        stylesText.TextTrimming = TextTrimming.CharacterEllipsis;
        stylesText.VerticalAlignment = VerticalAlignment.Center;
        var meta = V.Columns(6, "auto", "auto");
        meta.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
        meta.HorizontalAlignment = HorizontalAlignment.Left;
        meta.Add(stylesText.At(0));
        if (hasSync) meta.Add(V.Tag("Sync").At(1));
        var info = V.VStack(3,
            V.Text(reciter.Name, 13.5, semibold: true),
            V.Arabic(reciter.ArabicName, 14),
            meta);
        info.Padding = new Thickness(12, 11, 12, 12);

        var card = new Button
        {
            Style = V.Style("CardButton"),
            Content = V.VStack(0, tile, new Rectangle { Style = V.Style("Hairline") }, info),
        };
        card.Named($"{reciter.Name}, {reciter.ArabicName}").Click += (_, _) => Services.Router.OpenReciter(reciter);
        AutomationProperties.SetHelpText(card, hasSync ? $"{styles}, Verse Sync. Shows riwayat and recording styles" : $"{styles}. Shows riwayat and recording styles");

        _heart = new Button
        {
            Style = V.Style("HeartButton"),
            Content = _heartIcon,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(8),
        };
        _heart.Click += (_, _) => Services.UserLibrary.ToggleFavorite(reciter);

        Children.Add(card);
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
            var library = Services.UserLibrary;
            items.Add(V.Item(library.IsFavorite(reciter) ? "Remove from Favorites" : "Add to Favorites",
                () => library.ToggleFavorite(reciter)));
            if (Services.Catalog.PreferredEdition(reciter) is { } edition)
            {
                items.Add(new MenuFlyoutSeparator());
                items.Add(V.Item("Play Complete Muṣḥaf", () => Services.NowPlaying.Play(Services.Catalog.Queue(edition))));
                items.Add(V.Item("Shuffle Surahs", () => Services.NowPlaying.Shuffle(Services.Catalog.Queue(edition))));
            }
        });
        Refresh();
    }

    public void Refresh()
    {
        var isFavorite = Services.UserLibrary.IsFavorite(_reciter);
        _heart.Visibility = _isHovered || _hasFocus || isFavorite ? Visibility.Visible : Visibility.Collapsed;
        _heartIcon.Glyph = isFavorite ? Glyph.HeartFill : Glyph.Heart;
        _heartIcon.Style = isFavorite ? V.Style("AccentIcon") : null;
        _heart.Tip(isFavorite ? "Remove from Favorites" : "Add to Favorites");
        AutomationProperties.SetName(_heart, isFavorite ? $"Remove {_reciter.Name} from Favorites" : $"Add {_reciter.Name} to Favorites");
    }
}
