using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using TilawaWindows.Components;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;
using TilawaWindows.Platform;
using TilawaWindows.Shell;

namespace TilawaWindows.Features.Reciters;

/// <summary>The whole catalog, with search and filters. Featured reciters keep their order at the top.</summary>
public sealed partial class RecitersPage : PageView
{
    private readonly CatalogGate _gate;
    private readonly ReciterGrid _grid;
    private readonly RecitersViewModel _model;
    private readonly Catalog _catalog;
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

    public RecitersPage(Catalog catalog, UserLibrary library, ReciterGrid grid)
    {
        _catalog = catalog;
        _grid = grid;
        _model = new RecitersViewModel(catalog.MatchingEditions);
        _clear = new Button { Content = L.T("Clear"), Style = V.Style("SubtleButton"), Padding = new Thickness(10, 4, 10, 4), MinHeight = 28 };
        _clear.Click += (_, _) => Clear();
        _gate = new CatalogGate(catalog, Build);
        Content = _gate;
        Watch(h => catalog.Changed += h, h => catalog.Changed -= h, _gate.Update);
        Watch(h => library.Changed += h, h => library.Changed -= h, () =>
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
        foreach (var (id, label) in _catalog.TopRiwayat.Prepend(((int?)null, L.T("All riwayat"))))
        {
            var chip = Chip(label, () => { _riwayahId = id; Filter(); });
            _riwayahChips.Add((id, chip));
            riwayat.Children.Add(chip);
        }
        var moreRiwayat = _catalog.MoreRiwayat;
        if (moreRiwayat.Count > 0)
        {
            _moreRiwayat = new MoreChip(moreRiwayat.Select(r => r.Label).ToList(), L.T("More riwayat"), i => { _riwayahId = moreRiwayat[i].Id; Filter(); });
            riwayat.Children.Add(_moreRiwayat.Chip);
        }
        AutomationProperties.SetName(riwayat, L.T("Riwayah"));

        var styles = new WrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6 };
        foreach (var (style, label) in _catalog.TopStyles.Prepend(((string?)null, L.T("All recordings"))))
        {
            var chip = Chip(label, () => { _styleFilter = style; Filter(); });
            _styleChips.Add((style, chip));
            styles.Children.Add(chip);
        }
        var moreStyles = _catalog.MoreStyles;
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
        if (!_catalog.IsLoaded || _count == null) return;
        foreach (var (id, chip) in _riwayahChips) chip.IsChecked = id == _riwayahId;
        foreach (var (style, chip) in _styleChips) chip.IsChecked = style == _styleFilter;
        _moreRiwayat?.Show(FindIndex(_catalog.MoreRiwayat, r => r.Id == _riwayahId));
        _moreStyles?.Show(FindIndex(_catalog.MoreStyles, s => s.Style == _styleFilter));
        _clear.IsEnabled = IsFiltering;

        var catalog = _catalog;
        var matches = _model.Filter(catalog.Reciters, Query, _riwayahId, _styleFilter, _syncChip.IsChecked == true);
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
        _grid.Show(matches, IsFiltering ? _model.SelectedEdition : null);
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
}
