using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using TilawaWindows.Core;
using TilawaWindows.Ui;

namespace TilawaWindows.Pages;

/// <summary>One reciter's recording editions, grouped by riwayah and then style.</summary>
public sealed partial class ReciterPage : PageView
{
    private readonly ReciterItem _reciter;
    private readonly Button _heart = new() { Style = V.Style("HeartButton"), Width = 32, Height = 32 };
    private readonly FontIcon _heartIcon = V.Icon(Glyph.Heart, 13);

    public ReciterPage(ReciterItem reciter)
    {
        _reciter = reciter;
        var catalog = Services.Catalog;
        var editions = catalog.Editions(reciter);
        _heart.Content = _heartIcon;
        _heart.Click += (_, _) => Services.UserLibrary.ToggleFavorite(reciter);
        WatchLibrary(RefreshHeart);
        RefreshHeart();
        if (editions.Count == 0)
        {
            Content = V.StateMessage(Glyph.Music, L.T("No recordings available"));
            return;
        }

        var name = V.Text(reciter.DisplayName, 28, semibold: true);
        AutomationProperties.SetHeadingLevel(name, AutomationHeadingLevel.Level1);
        var actions = V.HStack(10);
        if (catalog.PreferredEdition(reciter) is { } preferred && catalog.Queue(preferred) is { Count: > 0 } queue)
            actions.Children.Add(V.Button(L.F("Play {0}", queue[0].Chapter.DisplayName), Glyph.Play, () => Services.NowPlaying.Play(queue), accent: true));
        actions.Children.Add(_heart);

        var details = V.VStack(14, V.VStack(5, name, reciter.SecondaryName == null ? null : V.Arabic(reciter.SecondaryName, 22)), V.Secondary(Summary(editions)), actions);
        details.Margin = new Thickness(0, 6, 0, 0);
        var hero = V.Columns(24, 168, "*");
        hero.Add(V.ReciterTile(reciter.ArtworkName, 56, 168, 8).At(0), details.At(1));

        var page = V.VStack(30, hero);
        foreach (var group in Groups(editions)) page.Children.Add(Section(group));
        Content = V.Scroller(page, new Thickness(40, 28, 40, 32));
    }

    public override string Title => _reciter.DisplayName;

    private void RefreshHeart()
    {
        var isFavorite = Services.UserLibrary.IsFavorite(_reciter);
        _heartIcon.Glyph = isFavorite ? Glyph.HeartFill : Glyph.Heart;
        _heartIcon.Style = isFavorite ? V.Style("AccentIcon") : null;
        _heart.Tip(isFavorite ? L.T("Remove from Favorites") : L.T("Add to Favorites"));
    }

    private static string Summary(IReadOnlyList<EditionItem> editions)
    {
        var riwayat = editions.Select(e => e.RiwayahName).Distinct().Count();
        var timed = editions.Count(e => e.HasTiming);
        var parts = new List<string>
        {
            L.N(editions.Count, "{0} recording edition", "{0} recording editions"),
            L.N(riwayat, "{0} riwayah", "{0} riwayat"),
        };
        if (timed > 0) parts.Add(L.N(timed, "Verse Sync on {0} edition", "Verse Sync on {0} editions"));
        return string.Join(" · ", parts);
    }

    /// <summary>Ḥafṣ first, then the riwayat with the most styles; featured editions lead each group.</summary>
    private static IEnumerable<List<EditionItem>> Groups(IReadOnlyList<EditionItem> editions) =>
        editions.GroupBy(e => e.RiwayahName)
            .Select(g => g.OrderByDescending(e => e.IsFeatured).ThenByDescending(e => e.AvailableSurahs.Count).ToList())
            .OrderByDescending(g => g[0].RiwayahId == 1)
            .ThenByDescending(g => g.Count)
            .ThenBy(g => g[0].RiwayahName, StringComparer.Ordinal);

    private static UIElement Section(List<EditionItem> editions)
    {
        var header = V.HStack(8, V.Text(editions[0].RiwayahDisplayName, 13, semibold: true), V.Secondary(L.N(editions.Count, "{0} style", "{0} styles")));
        AutomationProperties.SetHeadingLevel((UIElement)header.Children[0], AutomationHeadingLevel.Level2);
        var rows = new ObservableCollection<RowItem>(editions.Select(e => new EditionRow(e)));
        var list = RowItem.List(editions[0].RiwayahDisplayName, rows);
        list.SelectionMode = ListViewSelectionMode.None;
        list.IsItemClickEnabled = true;
        // A click reports the row's content, not the row.
        list.ItemClick += (_, e) => rows.FirstOrDefault(r => ReferenceEquals(r, e.ClickedItem) || ReferenceEquals(r.Content, e.ClickedItem))?.Activate();
        return V.VStack(10, header, V.Card(list));
    }

    private sealed partial class EditionRow : RowItem
    {
        private readonly EditionItem _edition;

        public EditionRow(EditionItem edition)
        {
            _edition = edition;
            Frame.MinHeight = 58;
            var count = edition.AvailableSurahs.Count;
            var title = V.HStack(7, V.Text(edition.DisplayStyle, 14, semibold: true), edition.IsFeatured ? V.Tag(L.T("FEATURED")) : null);
            var line = V.Secondary(edition.HasTiming
                ? L.N(count, "{0} surah · Verse Sync verified for this recording", "{0} surahs · Verse Sync verified for this recording")
                : L.N(count, "{0} surah · continuous audio, no timing map", "{0} surahs · continuous audio, no timing map"), 11);
            var grid = V.Columns(12, "*", "auto", "auto");
            grid.Padding = new Thickness(16, 8, 16, 8);
            var text = V.VStack(2, title, line);
            text.VerticalAlignment = VerticalAlignment.Center;
            var tag = edition.HasTiming ? V.Tag(L.T("Verse Sync"), icon: V.Waveform(10, "AccentPathIcon")) : V.Tag(L.T("Full Audio"), accent: false);
            var chevron = V.Icon(Glyph.Chevron, 11, "TertiaryIcon");
            chevron.MirroredWhenRightToLeft = true;
            grid.Add(text.At(0), tag.At(1), chevron.At(2));
            SetBody(grid);
            AutomationProperties.SetName(this, edition.HasTiming
                ? L.N(count, "{1}, {0} surah, Verse Sync", "{1}, {0} surahs, Verse Sync", edition.DisplayStyle)
                : L.N(count, "{1}, {0} surah, Full Audio", "{1}, {0} surahs, Full Audio", edition.DisplayStyle));
            AutomationProperties.SetHelpText(this, L.T("Show the surahs in this edition"));
        }

        public override void Activate() => Services.Router.OpenRecording(_edition);
    }
}

/// <summary>Every surah inside one recording edition, natively virtualized in muṣḥaf order.</summary>
public sealed partial class EditionPage : PageView
{
    private readonly EditionItem _edition;
    private readonly List<QueueItem> _queue;
    private readonly List<SurahRowModel> _models;
    private readonly VirtualListView _list;
    private readonly TextBlock _noMatch = V.Secondary("");
    private CancellationTokenSource _visibleCts = new();
    private bool _refreshDirty;

    public EditionPage(EditionItem edition)
    {
        _edition = edition;
        var catalog = Services.Catalog;
        _queue = catalog.Queue(edition);
        _models = new List<SurahRowModel>(_queue.Count);
        for (var i = 0; i < _queue.Count; i++)
        {
            var index = i;
            var item = _queue[i];
            Action play = () => Services.NowPlaying.Play(_queue, index);
            _models.Add(new SurahRowModel(
                item.Recording,
                item.Chapter.DisplayName,
                item.Chapter.SecondaryName,
                item.AudioUrl,
                play,
                detailText: L.N(item.Chapter.VersesCount, "{0} āyah", "{0} āyāt"),

                createDetail: null,
                menu: items => Menus.Recording(items, item.Recording, play)));
        }

        _noMatch.HorizontalAlignment = HorizontalAlignment.Center;
        _noMatch.Margin = new Thickness(0, 34, 0, 34);

        var headerCard = new Border
        {
            Style = V.Style("CardHeaderBorder"),
            Child = V.VStack(0, SurahRow.Header(L.T("Āyāt")), _noMatch),
        };
        var header = new Border
        {
            Padding = new Thickness(32, 26, 32, 0),
            Child = V.VStack(24, Hero(), headerCard),
        };
        var footer = new Border
        {
            // Space under the card only: the last row draws the card's bottom edge (VirtualListView.CloseCard).
            Height = 32,
        };

        _list = new VirtualListView(
            L.F("Surahs in {0}", edition.DisplayStyle),
            "VirtualSurahRowTemplate",
            "CardRowItem",
            (container, root, item, showsDivider) => ((VirtualSurahRow)root).Bind(container, (SurahRowModel)item, showsDivider, _visibleCts.Token),
            root => ((VirtualSurahRow)root).Unbind())
        {
            Header = header,
            Footer = footer,
        };
        ScrollViewer.SetHorizontalScrollMode(_list, ScrollMode.Disabled);
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);

        Filter();
        Content = _list;
        WatchPlayback(OnStateChanged);
        WatchLibrary(OnStateChanged);
        OnDispose(CancelVisibleProbes);
    }

    public override string Title => $"{_edition.DisplayStyle} · {_edition.RiwayahShortName}";

    public override string? SearchPrompt => L.T("Find surah");

    protected override void OnQueryChanged() => Filter();

    public override void OnHidden()
    {
        CancelVisibleProbes();
    }

    /// <summary>Refreshes realized rows if needed and reveals any linked surah.</summary>
    public override void OnShown()
    {
        if (_visibleCts.IsCancellationRequested)
        {
            _visibleCts.Dispose();
            _visibleCts = new CancellationTokenSource();
        }
        if (_refreshDirty)
        {
            _refreshDirty = false;
            RefreshRealized();
        }
        if (Services.Router.TakeEditionLink(_edition) is not { } link) return;
        var model = _models.FirstOrDefault(m => m.Recording.ChapterId == link.ChapterId);
        if (model == null) return;
        if (_list.ItemsSource is IList<SurahRowModel> current && !current.Contains(model)) ResetQuery();
        _list.SelectedItem = model;
        DispatcherQueue.Enqueue(DispatcherQueuePriority.Low, () =>
            _list.ScrollIntoView(model, ScrollIntoViewAlignment.Default));
    }

    private void CancelVisibleProbes()
    {
        try { _visibleCts.Cancel(); } catch (ObjectDisposedException) { }
    }

    private UIElement Hero()
    {
        var catalog = Services.Catalog;
        var reciter = catalog.Reciter(_edition);
        // The style's Arabic name beside it; none in the Arabic interface.
        var arabicStyle = L.IsArabic ? null : _edition.ArabicStyle;
        FrameworkElement tile = reciter != null
            ? V.ReciterTile(reciter.ArtworkName, 52, size: 148, radius: 14)
            : V.OrnamentTile(new TextBlock
            {
                Text = _edition.ArabicStyle.Length > 0 ? _edition.ArabicStyle[..1] : "م",
                FontSize = 56,
                Style = V.Style("OrnamentInk"),
            });

        var title = V.HStack(12, V.Text(_edition.DisplayStyle, 28, semibold: true), arabicStyle == null ? null : V.Arabic(arabicStyle, 24));
        AutomationProperties.SetHeadingLevel((UIElement)title.Children[0], AutomationHeadingLevel.Level1);
        var ayat = _queue.Sum(i => i.Chapter.VersesCount);
        var metadata = V.HStack(0);
        if (reciter != null) metadata.Children.Add(V.Link(reciter.DisplayName, () => Services.Router.OpenReciter(reciter), 12.5));
        // The separator leads the text: a TextBlock drops trailing spaces.
        metadata.Children.Add(V.Secondary(
            (reciter != null ? " · " : "") + string.Join(" · ", _edition.RiwayahDisplayName,
                L.N(_queue.Count, "{0} surah", "{0} surahs"), L.N(ayat, "{0} āyah", "{0} āyāt")), 12.5));


        var playAll = V.Button(L.T("Play All"), Glyph.Play, () => Services.NowPlaying.Play(_queue), accent: true);
        var shuffle = V.Button(L.T("Shuffle"), Glyph.Shuffle, () => Services.NowPlaying.Shuffle(_queue));
        playAll.IsEnabled = shuffle.IsEnabled = _queue.Count > 0;
        var actions = V.HStack(8, playAll, shuffle, _edition.HasTiming ? V.Pill(L.T("Āyah timing verified")) : null);
        actions.Margin = new Thickness(0, 5, 0, 0);

        var text = V.VStack(9, V.Text(L.T("RECORDING EDITION"), 11, "KickerText"), title, metadata, actions);
        text.VerticalAlignment = VerticalAlignment.Bottom;
        text.Margin = new Thickness(0, 0, 0, 4);
        var hero = V.Columns(20, "auto", "*");
        hero.Add(tile.At(0), text.At(1));
        return hero;
    }

    private void Filter()
    {
        var selected = _list.SelectedItem as SurahRowModel;
        var trimmed = Query.Trim();
        List<SurahRowModel> shown;
        if (trimmed.Length == 0)
        {
            shown = _models;
        }
        else
        {
            shown = new List<SurahRowModel>(_models.Count);
            var hasNumber = int.TryParse(trimmed.AsciiDigits(), out var number);
            for (var i = 0; i < _models.Count; i++)
            {
                var chapter = _queue[i].Chapter;
                if ((hasNumber && chapter.Id == number) ||
                    chapter.Name.MatchesTrimmed(trimmed) ||
                    chapter.TranslatedName.MatchesTrimmed(trimmed) ||
                    chapter.ArabicName.MatchesTrimmed(trimmed))
                {
                    shown.Add(_models[i]);
                }
            }
        }
        _list.ItemsSource = shown;
        if (selected != null && shown.Contains(selected)) _list.SelectedItem = selected;
        _noMatch.Text = _queue.Count == 0 ? L.T("No surahs available in this edition") : L.F("No surah matches “{0}”", Query);
        _noMatch.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnStateChanged()
    {
        if (IsPageVisible) RefreshRealized();
        else _refreshDirty = true;
    }

    private void RefreshRealized()
    {
        foreach (var row in _list.RealizedRows)
            if (row is VirtualSurahRow surahRow) surahRow.Refresh();
    }
}
