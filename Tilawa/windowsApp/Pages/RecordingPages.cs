using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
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
            Content = V.StateMessage(Glyph.Music, "No recordings available");
            return;
        }

        var name = V.Text(reciter.Name, 28, semibold: true);
        AutomationProperties.SetHeadingLevel(name, AutomationHeadingLevel.Level1);
        var actions = V.HStack(10);
        if (catalog.PreferredEdition(reciter) is { } preferred && catalog.Queue(preferred) is { Count: > 0 } queue)
            actions.Children.Add(V.Button($"Play {queue[0].Chapter.Name}", Glyph.Play, () => Services.NowPlaying.Play(queue), accent: true));
        actions.Children.Add(_heart);

        var details = V.VStack(14, V.VStack(5, name, V.Arabic(reciter.ArabicName, 22)), V.Secondary(Summary(editions)), actions);
        details.Margin = new Thickness(0, 6, 0, 0);
        var hero = V.Columns(24, 168, "*");
        hero.Add(V.LetterTile(reciter.Initial, reciter.Id, 84, 168, 8).At(0), details.At(1));

        var page = V.VStack(30, hero);
        foreach (var group in Groups(editions)) page.Children.Add(Section(group));
        Content = V.Scroller(page, new Thickness(40, 28, 40, 32));
    }

    public override string Title => _reciter.Name;

    private void RefreshHeart()
    {
        var isFavorite = Services.UserLibrary.IsFavorite(_reciter);
        _heartIcon.Glyph = isFavorite ? Glyph.HeartFill : Glyph.Heart;
        _heartIcon.Style = isFavorite ? V.Style("AccentIcon") : null;
        _heart.Tip(isFavorite ? "Remove from Favorites" : "Add to Favorites");
    }

    private static string Summary(IReadOnlyList<EditionItem> editions)
    {
        var riwayat = editions.Select(e => e.RiwayahName).Distinct().Count();
        var timed = editions.Count(e => e.HasTiming);
        var parts = new List<string>
        {
            Text.Plural(editions.Count, "recording edition", "recording editions"),
            Text.Plural(riwayat, "riwayah", "riwayat"),
        };
        if (timed > 0) parts.Add(timed == 1 ? "Verse Sync on 1 edition" : $"Verse Sync on {timed} editions");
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
        var header = V.HStack(8, V.Text(editions[0].RiwayahName, 13, semibold: true), V.Secondary(Text.Plural(editions.Count, "style", "styles")));
        AutomationProperties.SetHeadingLevel((UIElement)header.Children[0], AutomationHeadingLevel.Level2);
        var rows = new ObservableCollection<RowItem>(editions.Select(e => new EditionRow(e)));
        var list = RowItem.List(editions[0].RiwayahName, rows);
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
            var title = V.HStack(7, V.Text(edition.Style, 14, semibold: true), edition.IsFeatured ? V.Tag("FEATURED") : null);
            var line = V.Secondary($"{count} surahs · {(edition.HasTiming ? "Verse Sync verified for this recording" : "continuous audio, no timing map")}", 11);
            var grid = V.Columns(12, "*", "auto", "auto");
            grid.Padding = new Thickness(16, 8, 16, 8);
            var text = V.VStack(2, title, line);
            text.VerticalAlignment = VerticalAlignment.Center;
            var tag = edition.HasTiming ? V.Tag("Verse Sync", icon: V.Waveform(10, "AccentPathIcon")) : V.Tag("Full Audio", accent: false);
            var chevron = V.Icon(Glyph.Chevron, 11, "TertiaryIcon");
            grid.Add(text.At(0), tag.At(1), chevron.At(2));
            SetBody(grid);
            AutomationProperties.SetName(this, $"{edition.Style}, {count} surahs, {(edition.HasTiming ? "Verse Sync" : "Full Audio")}");
            AutomationProperties.SetHelpText(this, "Show the surahs in this edition");
        }

        public override void Activate() => Services.Router.OpenRecording(_edition);
    }
}

/// <summary>Every surah inside one recording edition, in muṣḥaf order.</summary>
public sealed partial class EditionPage : PageView
{
    private readonly EditionItem _edition;
    private readonly List<QueueItem> _queue;
    private readonly List<SurahRow> _rows;
    private readonly ObservableCollection<RowItem> _shown = [];
    private readonly ListView _list;
    private readonly TextBlock _noMatch = V.Secondary("");

    public EditionPage(EditionItem edition)
    {
        _edition = edition;
        var catalog = Services.Catalog;
        _queue = catalog.Queue(edition);
        _rows = _queue.Select((item, index) =>
        {
            Action play = () => Services.NowPlaying.Play(_queue, index);
            return new SurahRow(item.Recording, item.Chapter.Name, item.Chapter.ArabicName, item.AudioUrl, play,
                V.Secondary($"{item.Chapter.VersesCount} āyāt", 11.5),
                items => Menus.Recording(items, item.Recording, play));
        }).ToList();
        _list = RowItem.List($"Surahs in {edition.Style}", _shown);
        _noMatch.HorizontalAlignment = HorizontalAlignment.Center;
        _noMatch.Margin = new Thickness(0, 34, 0, 34);
        Filter();

        var card = V.Card(V.VStack(0, SurahRow.Header("Āyāt"), _noMatch, _list));
        Content = V.Scroller(V.VStack(24, Hero(), card), new Thickness(32, 26, 32, 32));
        WatchPlayback(Refresh);
        WatchLibrary(Refresh);
    }

    public override string Title => $"{_edition.Style} · {_edition.RiwayahShortName}";

    public override string? SearchPrompt => "Find surah";

    protected override void OnQueryChanged() => Filter();

    /// <summary>A link from elsewhere names a surah: select it and bring it into view.</summary>
    public override void OnShown()
    {
        if (Services.Router.TakeEditionLink(_edition) is not { } link) return;
        var row = _rows.FirstOrDefault(r => r.Recording.ChapterId == link.ChapterId);
        if (row == null) return;
        if (!_shown.Contains(row)) ResetQuery();
        _list.SelectedItem = row;
        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
            row.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.5, AnimationDesired = false }));
    }

    private UIElement Hero()
    {
        var catalog = Services.Catalog;
        var arabicStyle = Text.ArabicStyle(_edition.Style);
        var tile = V.OrnamentTile(new TextBlock
        {
            Text = arabicStyle?[..1] ?? "م",
            FontSize = 56,
            Style = V.Style("OrnamentInk"),
        });

        var title = V.HStack(12, V.Text(_edition.Style, 28, semibold: true), arabicStyle == null ? null : V.Arabic(arabicStyle, 24));
        AutomationProperties.SetHeadingLevel((UIElement)title.Children[0], AutomationHeadingLevel.Level1);
        var ayat = _queue.Sum(i => i.Chapter.VersesCount);
        var metadata = V.HStack(0);
        var reciter = catalog.Reciter(_edition);
        if (reciter != null) metadata.Children.Add(V.Link(reciter.Name, () => Services.Router.OpenReciter(reciter), 12.5));
        // The separator leads the text: a TextBlock drops trailing spaces.
        metadata.Children.Add(V.Secondary(
            $"{(reciter != null ? " · " : "")}{_edition.RiwayahName} · {Text.Plural(_queue.Count, "surah", "surahs")} · {Text.Plural(ayat, "āyah", "āyāt")}", 12.5));

        var playAll = V.Button("Play All", Glyph.Play, () => Services.NowPlaying.Play(_queue), accent: true);
        var shuffle = V.Button("Shuffle", Glyph.Shuffle, () => Services.NowPlaying.Shuffle(_queue));
        playAll.IsEnabled = shuffle.IsEnabled = _queue.Count > 0;
        var actions = V.HStack(8, playAll, shuffle, _edition.HasTiming ? V.Pill("Āyah timing verified") : null);
        actions.Margin = new Thickness(0, 5, 0, 0);

        var text = V.VStack(9, V.Text("RECORDING EDITION", 11, "KickerText"), title, metadata, actions);
        text.VerticalAlignment = VerticalAlignment.Bottom;
        text.Margin = new Thickness(0, 0, 0, 4);
        var hero = V.Columns(20, "auto", "*");
        hero.Add(tile.At(0), text.At(1));
        return hero;
    }

    private void Filter()
    {
        var shown = _rows.Where((_, i) => Matches(_queue[i].Chapter)).ToList<RowItem>();
        RowItem.Replace(_list, _shown, shown);
        _noMatch.Text = _queue.Count == 0 ? "No surahs available in this edition" : $"No surah matches “{Query}”";
        _noMatch.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private bool Matches(ChapterItem chapter) =>
        Query.Trim() == chapter.Id.ToString() ||
        chapter.Name.Matches(Query) || chapter.TranslatedName.Matches(Query) || chapter.ArabicName.Matches(Query);

    private void Refresh()
    {
        foreach (var row in _rows) row.Refresh();
    }
}
