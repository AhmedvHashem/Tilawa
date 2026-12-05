using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using TilawaWindows.Core;
using TilawaWindows.Ui;
using Windows.ApplicationModel.DataTransfer;

namespace TilawaWindows.Pages;

/// <summary>The surah being listened to, then one flat history, newest first and grouped by day.</summary>
public sealed partial class HistoryPage : PageView
{
    private readonly StackPanel _page = V.VStack(24);
    private readonly ContentControl _continue = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, IsTabStop = false };
    private readonly StackPanel _groups = V.VStack(18);
    private readonly ContentControl _empty = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, IsTabStop = false };
    private readonly Button _clear;
    private readonly TextBlock _count;
    private readonly Dictionary<string, HistoryRow> _rows = new();
    private readonly List<ObservableCollection<RowItem>> _groupRows = [];
    private TextBlock? _position;
    private string _continueSignature = "";
    private string _listSignature = "";

    public HistoryPage()
    {
        _clear = V.Button("Clear History", null, ConfirmClear);
        _page.Children.Add(V.Heading("History", out _count, _clear));
        _page.Add(_empty, _continue, _groups);
        Content = V.Scroller(_page, new Thickness(32, 24, 32, 32));
        WatchHistory(Update);
        WatchPlayback(Update);
        WatchCatalog(() => { _rows.Clear(); _listSignature = _continueSignature = ""; Update(); });
        WatchLibrary(() => { foreach (var row in _rows.Values) row.Row.Refresh(); });
        Watch(h => Services.Player.Clock.Tick += h, h => Services.Player.Clock.Tick -= h, UpdatePosition);
        Update();
    }

    public override string Title => "History";

    public override string? SearchPrompt => "Search history";

    protected override void OnQueryChanged()
    {
        _listSignature = _continueSignature = "";
        Update();
    }

    private void Update()
    {
        var nowPlaying = Services.NowPlaying;
        var sessions = Services.History.Sessions;
        var current = nowPlaying.Current?.Recording;
        // With nothing in the player, as after a relaunch, the newest unfinished session is the one to continue.
        var resumable = current == null ? sessions.FirstOrDefault(s => s.HeardFraction < 0.98) : null;
        var continuing = current ?? resumable?.Recording;
        // The surah being continued is not history yet: it joins the list once another takes its place.
        var earlier = sessions.Where(s => s != resumable && !nowPlaying.IsCurrent(s.Recording)).ToList();
        _clear.IsEnabled = sessions.Count > 0;

        var activeKeys = sessions.Select(s => SurahRow.RowKey(s.Recording)).ToHashSet();
        foreach (var gone in _rows.Keys.Where(k => !activeKeys.Contains(k)).ToList()) _rows.Remove(gone);

        if (continuing == null && earlier.Count == 0)
        {
            _count.Text = "";
            _empty.Content ??= V.StateMessage(Glyph.History, "Nothing played yet",
                "Surahs you listen to appear here, newest first, so you can pick up where you stopped.");
            _continue.Content = null;
            ShowGroups([], showEmptyMatches: false);
            return;
        }
        _empty.Content = null;

        var shownContinuing = continuing != null && Matches(continuing) ? continuing : null;
        var isActive = Services.Player.IsActive;
        var signature = shownContinuing == null ? "" :
            $"{SurahRow.RowKey(shownContinuing)}|{current != null}|{isActive}|{Services.Catalog.Item(shownContinuing) != null}";
        if (signature != _continueSignature)
        {
            _continueSignature = signature;
            _continue.Content = shownContinuing == null ? null : ContinueCard(shownContinuing, resumable);
        }
        UpdatePosition(resumable);

        var shown = earlier.Where(s => Matches(s.Recording)).ToList();
        _count.Text = Text.Plural(shown.Count, "session", "sessions");
        ShowGroups(shown, showEmptyMatches: earlier.Count > 0 || shownContinuing == null);
    }

    // Continue listening

    private UIElement ContinueCard(Recording recording, Session? session)
    {
        var catalog = Services.Catalog;
        var chapter = catalog.Chapter(recording.ChapterId);
        var item = catalog.Item(recording);
        var isCurrent = Services.NowPlaying.IsCurrent(recording);
        var canPause = isCurrent && Services.Player.IsActive;
        Action? resume = item == null ? null : () =>
        {
            if (isCurrent) Services.Player.Play();
            else if (session != null) Resume(session);
        };

        var names = V.SurahTitle(chapter?.Name ?? $"Surah {recording.ChapterId}", chapter?.ArabicName, out var title, 17, 17);
        title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        UIElement titleCell = catalog.Edition(recording) is { } edition
            ? V.Link(names, () => Services.Router.OpenRecording(edition, recording.ChapterId), title.Text)
            : names;
        _position = V.Text("", 12, "AccentText", semibold: true);
        var text = V.VStack(4,
            V.Text("CONTINUE LISTENING", 11, "KickerText"),
            V.HStack(10, titleCell, item?.Edition.HasTiming == true ? V.Tag("Sync") : null),
            V.Byline(recording, showsRiwayah: true, size: 12.5),
            _position);
        text.VerticalAlignment = VerticalAlignment.Center;

        var button = V.Button(canPause ? "Pause" : "Resume", canPause ? Glyph.Pause : Glyph.Play,
            canPause ? (Action)Services.Player.Pause : () => resume?.Invoke(), accent: true);
        button.IsEnabled = resume != null;
        button.VerticalAlignment = VerticalAlignment.Center;
        var more = V.MoreButton(V.Menu(items => Menus.Recording(items, recording, resume)), "More actions");
        more.VerticalAlignment = VerticalAlignment.Center;

        var grid = V.Columns(18, 72, "*", "auto", "auto");
        grid.Padding = new Thickness(18, 16, 14, 16);
        grid.Add(V.NumberTile(recording.ChapterId, 72, 30, 8).At(0), text.At(1), button.At(2), more.At(3));
        return V.Card(grid);
    }

    /// <summary>"Āyah 12 of 286 · 1:58:20 left", or the time when the recording is untimed.</summary>
    private void UpdatePosition() => UpdatePosition(null);

    private void UpdatePosition(Session? stored)
    {
        if (_position == null || _continue.Content == null) return;
        var player = Services.Player;
        var current = Services.NowPlaying.Current;
        int? ayah;
        double elapsed, duration;
        int? verses;
        bool isStopped;
        if (current != null)
        {
            ayah = player.Clock.Ayah;
            elapsed = player.Elapsed;
            duration = player.Duration;
            verses = current.Chapter.VersesCount;
            isStopped = false;
        }
        else
        {
            stored ??= Services.History.Sessions.FirstOrDefault(s => s.HeardFraction < 0.98);
            if (stored == null) return;
            ayah = stored.Ayah;
            elapsed = stored.PositionMs / 1000.0;
            duration = stored.DurationMs / 1000.0;
            verses = Services.Catalog.Chapter(stored.Recording.ChapterId)?.VersesCount;
            isStopped = true;
        }
        var parts = new List<string>
        {
            ayah is int a && verses is int v ? $"Āyah {a} of {v}" : isStopped ? $"Stopped at {Text.ClockTime(elapsed)}" : Text.ClockTime(elapsed),
        };
        if (duration > elapsed) parts.Add($"{Text.ClockTime(duration - elapsed)} left");
        _position.Text = string.Join(" · ", parts);
    }

    // History

    private void ShowGroups(List<Session> sessions, bool showEmptyMatches)
    {
        var groups = sessions.GroupBy(s => Text.DayGroup(s.LastPlayedAtMs)).ToList();
        var signature = $"{showEmptyMatches}|" + string.Join(";", groups.Select(g => g.Key + ":" + string.Join(",", g.Select(s => SurahRow.RowKey(s.Recording)))));
        if (signature == _listSignature)
        {
            foreach (var session in sessions)
                if (_rows.TryGetValue(SurahRow.RowKey(session.Recording), out var row)) row.Update(session);
            return;
        }
        _listSignature = signature;

        // Detach the rows from their old lists before they join new ones.
        foreach (var rows in _groupRows) rows.Clear();
        _groupRows.Clear();
        _groups.Children.Clear();
        if (sessions.Count == 0 && showEmptyMatches && Query.Trim().Length > 0)
            _groups.Children.Add(V.Secondary($"No session matches “{Query}”"));
        foreach (var group in groups)
        {
            var rows = new ObservableCollection<RowItem>();
            foreach (var session in group)
            {
                var key = SurahRow.RowKey(session.Recording);
                if (!_rows.TryGetValue(key, out var row)) _rows[key] = row = new HistoryRow(session, Resume);
                row.Update(session);
                rows.Add(row.Row);
            }
            _groupRows.Add(rows);
            var label = V.Text(group.Key, 12, "SecondaryText", semibold: true);
            label.Margin = new Thickness(2, 2, 0, 0);
            AutomationProperties.SetHeadingLevel(label, AutomationHeadingLevel.Level2);
            _groups.Children.Add(V.VStack(6, label, V.Card(RowItem.List(group.Key, rows))));
        }
    }

    private static void Resume(Session session)
    {
        var nowPlaying = Services.NowPlaying;
        if (nowPlaying.IsCurrent(session.Recording)) { Services.Player.Play(); return; }
        if (Services.Catalog.Item(session.Recording) is not { } item) return;
        // The latest saved position, which playback updates every 10 seconds.
        var latest = Services.History.Sessions.FirstOrDefault(s => s.Recording.SameTrack(session.Recording)) ?? session;
        var queue = Services.Catalog.Queue(item.Edition);
        var start = Math.Max(queue.FindIndex(q => q.Chapter.Id == item.Chapter.Id), 0);
        // From the top when heard to completion, or if the edition's audio master changed.
        nowPlaying.Play(queue, start, latest.ResumePositionMs(item.Edition.Revision));
    }

    private bool Matches(Recording recording)
    {
        var catalog = Services.Catalog;
        var chapter = catalog.Chapter(recording.ChapterId);
        return catalog.ReciterName(recording).Matches(Query) ||
            (chapter != null && (chapter.Name.Matches(Query) || chapter.ArabicName.Matches(Query) || chapter.TranslatedName.Matches(Query)));
    }

    private async void ConfirmClear()
    {
        try
        {
            if (await Dialogs.Confirm(XamlRoot, "Clear all listening history?", "Every resume point on this PC is removed.", "Clear History"))
                Services.History.Clear();
        }
        catch (Exception)
        {
            // Window closed while dialog was open.
        }
    }

    /// <summary>A session in the list: its texts change as the history is saved.</summary>
    private sealed class HistoryRow
    {
        private readonly TextBlock _heard = V.Secondary("", 11.5);
        private readonly TextBlock _when = V.Secondary("", 11.5);
        private Session _session;

        public HistoryRow(Session session, Action<Session> resume)
        {
            _session = session;
            var recording = session.Recording;
            var catalog = Services.Catalog;
            var chapter = catalog.Chapter(recording.ChapterId);
            var isAvailable = catalog.Item(recording) != null;
            Action? play = isAvailable ? () => resume(_session) : null;
            var title = chapter?.Name ?? $"Surah {recording.ChapterId}";

            _heard.Width = 78;
            _heard.TextAlignment = TextAlignment.Right;
            _when.Width = 62;
            _when.TextAlignment = TextAlignment.Right;
            _when.VerticalAlignment = VerticalAlignment.Center;
            var remove = V.IconButton(Glyph.Close, "Remove from History", () => Services.History.Remove(_session), 28, 10);
            // The riwayah and heard share sit beside the time, as on the board.
            var detail = V.HStack(12, isAvailable ? V.Tag(recording.RiwayahShortName, accent: false) : V.Secondary("Unavailable", 11.5), _heard);
            detail.HorizontalAlignment = HorizontalAlignment.Right;
            Row = new SurahRow(recording, title, chapter?.ArabicName, null, play, detail,
                items =>
                {
                    Menus.Recording(items, recording, play);
                    items.Add(new MenuFlyoutSeparator());
                    items.Add(V.Item("Remove from History", () => Services.History.Remove(_session)));
                },
                linksToRecording: true,
                trailing: V.HStack(6, _when, remove),
                subtitle: V.Byline(recording),
                timeColumn: false);
        }

        public SurahRow Row { get; }

        public void Update(Session session)
        {
            _session = session;
            _heard.Text = $"{Math.Round(session.HeardFraction * 100)}% heard";
            _when.Text = Text.HistoryTime(session.LastPlayedAtMs);
            AutomationProperties.SetItemStatus(Row, $"{_heard.Text}, {_when.Text}");
        }
    }
}

/// <summary>
/// Favorites and user collections. Favorites lists newest first; a user collection keeps its
/// manual order, which dragging a row or Move Up and Move Down change.
/// </summary>
public sealed partial class CollectionPage : PageView
{
    private readonly string _id;
    private readonly StackPanel _page = V.VStack(24);
    private readonly Dictionary<string, SurahRow> _rows = new();
    private ObservableCollection<RowItem> _shown = [];

    public CollectionPage(string id)
    {
        _id = id;
        Content = V.Scroller(_page, new Thickness(32, 26, 32, 32));
        WatchLibrary(Rebuild);
        WatchCatalog(() => { _rows.Clear(); Rebuild(); });
        WatchPlayback(() => { foreach (var row in _rows.Values) row.Refresh(); });
        Rebuild();
    }

    private CollectionInfo? Collection => Services.UserLibrary.Collection(_id);

    public override string Title => Collection?.Name ?? "Collection";

    public override string? SearchPrompt => Collection?.IsFavorites == true ? "Search favorites" : "Filter in collection";

    protected override void OnQueryChanged() => Rebuild();

    private void Rebuild()
    {
        // The list leaves the page: its rows must leave it first to be reused.
        _shown.Clear();
        _shown = [];
        _page.Children.Clear();
        if (Collection is not { } collection)
        {
            _page.Children.Add(V.StateMessage(Glyph.Folder, "This collection no longer exists"));
            return;
        }

        // Favorites reads newest first; a user collection keeps its own order.
        var items = collection.IsFavorites ? collection.Items.Reverse().ToList() : collection.Items.ToList();
        var playable = items.Select(i => Services.Catalog.Item(i.Recording)).OfType<QueueItem>().ToList();
        _page.Children.Add(Hero(collection, playable));

        if (items.Count == 0 && collection.Reciters.Count == 0)
        {
            _page.Children.Add(collection.IsFavorites
                ? V.StateMessage(Glyph.Heart, "No favorites yet", "Use the heart on any surah or reciter.")
                : V.StateMessage(Glyph.List, "This collection is empty", "Use ⋯ on any surah and choose Add to Collection."));
            return;
        }

        var reciters = collection.Reciters.Reverse().Where(Matches).ToList();
        if (reciters.Count > 0)
        {
            var grid = V.Columns(12, "*", "*");
            grid.RowSpacing = 12;
            for (var i = 0; i < reciters.Count; i++)
            {
                if (i % 2 == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                grid.Add(FavoriteReciterTile(reciters[i]).At(i % 2, i / 2));
            }
            _page.Children.Add(V.VStack(10, V.Section("Reciters", reciters.Count.ToString()), grid));
        }

        if (items.Count > 0)
        {
            _page.Children.Add(List(collection, items));
        }
        else if (reciters.Count == 0 && Query.Trim().Length > 0)
        {
            var noMatch = V.Secondary($"No favorite matches “{Query}”");
            noMatch.HorizontalAlignment = HorizontalAlignment.Center;
            noMatch.Margin = new Thickness(0, 34, 0, 34);
            _page.Children.Add(noMatch);
        }
    }

    private UIElement Hero(CollectionInfo collection, List<QueueItem> playable)
    {
        var tile = collection.IsFavorites
            ? V.OrnamentTile(V.Icon(Glyph.Star, 40, "AccentIcon"), favorites: true)
            : V.OrnamentTile(new TextBlock { Text = "ﷲ", FontSize = 44, Style = V.Style("OrnamentInk") });
        var reciterCount = collection.Items.Select(i => (i.Recording.Provider, i.Recording.ReciterId)).Distinct().Count();
        var metadata = $"{Text.Plural(collection.Items.Count, "recitation", "recitations")} · {Text.Plural(reciterCount, "reciter", "reciters")}";
        if (!collection.IsFavorites && collection.UpdatedAtMs > 0) metadata += $" · updated {Text.Relative(collection.UpdatedAtMs)}";

        var playAll = V.Button("Play All", Glyph.Play, () => Services.NowPlaying.Play(playable), accent: true);
        var shuffle = V.Button("Shuffle", Glyph.Shuffle, () => Services.NowPlaying.Shuffle(playable));
        playAll.IsEnabled = shuffle.IsEnabled = playable.Count > 0;
        var actions = V.HStack(8, playAll, shuffle);
        if (!collection.IsFavorites)
        {
            var more = V.MoreButton(V.Menu(items =>
            {
                items.Add(V.Item("Rename…", () => Services.Router.Rename(collection)));
                items.Add(V.Item("Delete…", () => Services.Router.Delete(collection)));
            }), "Rename or delete this collection");
            actions.Children.Add(more);
        }
        actions.Margin = new Thickness(0, 5, 0, 0);

        var name = V.Text(collection.Name, 28, semibold: true);
        AutomationProperties.SetHeadingLevel(name, AutomationHeadingLevel.Level1);
        var text = V.VStack(9, V.Text(collection.IsFavorites ? "PINNED COLLECTION" : "COLLECTION", 11, "KickerText"),
            name, V.Secondary(metadata, 12.5), actions);
        text.VerticalAlignment = VerticalAlignment.Bottom;
        text.Margin = new Thickness(0, 0, 0, 4);
        var hero = V.Columns(20, "auto", "*");
        hero.Add(tile.At(0), text.At(1));
        return hero;
    }

    private UIElement List(CollectionInfo collection, List<CollectionEntry> items)
    {
        var isManual = !collection.IsFavorites;
        var canReorder = isManual && Query.Trim().Length == 0;
        var validKeys = items.Select(e => RowCacheKey(collection.IsFavorites, e, canReorder)).ToHashSet();
        foreach (var gone in _rows.Keys.Where(k => !validKeys.Contains(k)).ToList()) _rows.Remove(gone);
        foreach (var entry in items.Where(e => Matches(e.Recording)))
        {
            var key = RowCacheKey(collection.IsFavorites, entry, canReorder);
            if (!_rows.TryGetValue(key, out var row)) _rows[key] = row = Row(collection.IsFavorites, entry, canReorder);
            row.Refresh();
            _shown.Add(row);
        }
        var shown = _shown;
        var list = RowItem.List(collection.Name, shown, canReorder);
        list.DragItemsCompleted += (_, e) =>
        {
            if (e.DropResult != DataPackageOperation.Move) return;
            // e.Items holds a row's content, not the row, so find the one move by comparing orders.
            var order = Collection?.Items.Select(i => SurahRow.RowKey(i.Recording)).ToList() ?? [];
            var now = shown.OfType<SurahRow>().Select(r => r.Key).ToList();
            var first = Enumerable.Range(0, now.Count).FirstOrDefault(k => k >= order.Count || order[k] != now[k], -1);
            if (first < 0 || first + 1 >= order.Count || now.Count != order.Count) return;
            var movedDown = now[first] == order[first + 1];
            var from = movedDown ? first : order.IndexOf(now[first]);
            var to = movedDown ? now.IndexOf(order[first]) : first;
            Services.UserLibrary.MoveItem(_id, from, to);
        };
        var noMatch = V.Secondary($"No recitation matches “{Query}”");
        noMatch.HorizontalAlignment = HorizontalAlignment.Center;
        noMatch.Margin = new Thickness(0, 34, 0, 34);
        noMatch.Visibility = _shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var card = V.Card(V.VStack(0,
            SurahRow.Header("Reciter", canReorder, collection.IsFavorites ? "Added" : null, 90), noMatch, list));
        return collection.IsFavorites ? V.VStack(10, V.Section("Recitations", items.Count.ToString()), card) : card;
    }

    private SurahRow Row(bool isFavorites, CollectionEntry entry, bool grip)
    {
        var recording = entry.Recording;
        var catalog = Services.Catalog;
        var chapter = catalog.Chapter(recording.ChapterId);
        var item = catalog.Item(recording);
        Action? play = item == null ? null : () => PlayFrom(recording);
        var byline = V.Byline(recording, size: 12, unavailable: item == null);
        TextBlock? added = null;
        if (isFavorites)
        {
            added = V.Secondary(Text.Added(entry.AddedAtMs), 11.5);
            added.Width = 90;
            added.HorizontalAlignment = HorizontalAlignment.Right;
        }
        return new SurahRow(recording, chapter?.Name ?? $"Surah {recording.ChapterId}", chapter?.ArabicName, item?.AudioUrl, play,
            byline,
            items =>
            {
                Menus.Recording(items, recording, play, _id);
                if (isFavorites) return;
                // The keyboard and Narrator path for reordering; dragging is the pointer one.
                var order = Collection?.Items.Select(i => SurahRow.RowKey(i.Recording)).ToList() ?? [];
                var index = order.IndexOf(SurahRow.RowKey(recording));
                items.Add(new MenuFlyoutSeparator());
                items.Add(V.Item("Move Up", () => Services.UserLibrary.MoveItem(_id, index, index - 1), index > 0));
                items.Add(V.Item("Move Down", () => Services.UserLibrary.MoveItem(_id, index, index + 1), index >= 0 && index < order.Count - 1));
            },
            grip: grip, linksToRecording: true, trailing: added);
    }

    private void PlayFrom(Recording recording)
    {
        if (Collection is not { } collection) return;
        var items = collection.IsFavorites ? collection.Items.Reverse() : collection.Items;
        var playable = items.Select(i => Services.Catalog.Item(i.Recording)).OfType<QueueItem>().ToList();
        var start = playable.FindIndex(i => i.Recording.SameTrack(recording));
        if (start >= 0) Services.NowPlaying.Play(playable, start);
    }

    /// <summary>A favorite reciter: opens their page, and the heart removes them. One that left the catalog keeps its saved name.</summary>
    private static FrameworkElement FavoriteReciterTile(FavoriteReciterInfo favorite)
    {
        var catalog = Services.Catalog;
        var reciter = catalog.Reciter(favorite);
        var name = reciter?.Name ?? favorite.Name;
        var text = V.VStack(3, V.Text(name, 13, semibold: true));
        if (reciter != null)
        {
            text.Children.Add(V.Arabic(reciter.ArabicName, 13));
            text.Children.Add(V.Secondary(string.Join(" · ", catalog.Editions(reciter).Select(e => e.Style).Uniqued()), 11));
        }
        else
        {
            text.Children.Add(V.Secondary("Unavailable", 11));
        }
        text.VerticalAlignment = VerticalAlignment.Center;
        var letter = reciter?.Initial ?? (favorite.Name.Length > 0 ? favorite.Name[..1] : " ");
        var content = V.Columns(12, 48, "*");
        content.Add(V.LetterTile(letter, favorite.ReciterId, 26, 48, 8).At(0), text.At(1));
        content.Margin = new Thickness(0, 0, 36, 0);

        var card = new Button { Style = V.Style("CardButton"), Padding = new Thickness(10), Content = content, IsEnabled = reciter != null };
        card.Named(reciter == null ? $"{favorite.Name}, unavailable" : $"{reciter.Name}, {reciter.ArabicName}");
        if (reciter != null) card.Click += (_, _) => Services.Router.OpenReciter(reciter);
        var heart = V.IconButton(Glyph.HeartFill, "Remove from Favorites", () => Services.UserLibrary.RemoveFavoriteReciter(favorite), 28, 12);
        ((FontIcon)heart.Content).Style = V.Style("AccentIcon");
        AutomationProperties.SetName(heart, $"Remove {name} from Favorites");
        heart.HorizontalAlignment = HorizontalAlignment.Right;
        heart.Margin = new Thickness(0, 0, 8, 0);
        var tile = new Grid();
        tile.Add(card, heart);
        return tile;
    }

    private static string RowCacheKey(bool isFavorites, CollectionEntry entry, bool canReorder) =>
        $"{SurahRow.RowKey(entry.Recording)}|{canReorder}|{(isFavorites ? entry.AddedAtMs : 0)}";

    private bool Matches(Recording recording)
    {
        var catalog = Services.Catalog;
        var chapter = catalog.Chapter(recording.ChapterId);
        return catalog.ReciterName(recording).Matches(Query) ||
            (chapter != null && (chapter.Name.Matches(Query) || chapter.ArabicName.Matches(Query) || chapter.TranslatedName.Matches(Query)));
    }

    private bool Matches(FavoriteReciterInfo favorite) =>
        Services.Catalog.Reciter(favorite) is { } reciter
            ? reciter.Name.Matches(Query) || reciter.ArabicName.Matches(Query)
            : favorite.Name.Matches(Query);
}

/// <summary>Settings › General: the app theme and accent colour, applied at once and kept across launches.</summary>
public sealed partial class SettingsPage : PageView
{
    private readonly List<(AccentChoice Choice, Ellipse Swatch)> _swatches = [];

    public SettingsPage()
    {
        var preferences = Services.Preferences;
        var theme = new ComboBox { MinWidth = 200, ItemsSource = new[] { "System", "Light", "Dark" } };
        theme.SelectedIndex = (int)preferences.Appearance;
        theme.SelectionChanged += (_, _) =>
        {
            if (theme.SelectedIndex >= 0) preferences.Appearance = (AppearanceChoice)theme.SelectedIndex;
        };
        AutomationProperties.SetName(theme, "App theme");

        var accents = new RadioButtons { MaxColumns = 3 };
        foreach (var choice in Enum.GetValues<AccentChoice>())
        {
            var swatch = new Ellipse { Width = 16, Height = 16 };
            _swatches.Add((choice, swatch));
            accents.Items.Add(new RadioButton
            {
                Content = V.HStack(8, swatch, new TextBlock { Text = choice.ToString() }),
                MinWidth = 96,
            }.Named($"{choice} accent"));
        }
        accents.SelectedIndex = (int)preferences.Accent;
        accents.SelectionChanged += (_, _) =>
        {
            if (accents.SelectedIndex >= 0) preferences.Accent = (AccentChoice)accents.SelectedIndex;
        };
        AutomationProperties.SetName(accents, "Accent color");

        // Only a build that can send reports offers the choice.
        UIElement? privacy = null, sharing = null;
        if (Diagnostics.IsAvailable)
        {
            var share = new ToggleSwitch { IsOn = preferences.ShareDiagnostics == true };
            share.Toggled += (_, _) => preferences.ShareDiagnostics = share.IsOn;
            AutomationProperties.SetName(share, "Share crash reports");
            privacy = Spaced(V.Section("Privacy"), 16);
            sharing = SettingRow("\uE9D9", "Share crash reports",
                "Crash reports and anonymous launch counts, with your Windows version. Never what you listen to or search for.", share);
        }

        var page = V.VStack(8,
            V.Heading("Settings", out _),
            Spaced(V.Section("Appearance"), 16),
            SettingRow("", "App theme", "System follows your Windows setting. Light and Dark apply at once.", theme),
            SettingRow("", "Accent color", "Buttons, the selected item and the player. System uses your Windows accent.", accents),
            privacy,
            sharing);
        Content = V.Scroller(page, new Thickness(32, 24, 32, 32));

        ActualThemeChanged += (_, _) => UpdateSwatches();
        Watch(h => ThemeService.SystemColorsChanged += h, h => ThemeService.SystemColorsChanged -= h, UpdateSwatches);
        UpdateSwatches();
    }

    private void UpdateSwatches()
    {
        foreach (var (choice, swatch) in _swatches)
            swatch.Fill = new SolidColorBrush(ThemeService.Swatch(choice, ActualTheme));
    }

    public override string Title => "Settings";

    private static T Spaced<T>(T element, double top) where T : FrameworkElement
    {
        element.Margin = new Thickness(0, top, 0, 4);
        return element;
    }

    /// <summary>A Windows settings card: icon, title and description, then the control.</summary>
    private static UIElement SettingRow(string glyph, string title, string description, FrameworkElement control)
    {
        var grid = V.Columns(16, "auto", "*", "auto");
        grid.Padding = new Thickness(16, 12, 16, 12);
        grid.MinHeight = 68;
        var icon = V.Icon(glyph, 18);
        icon.VerticalAlignment = VerticalAlignment.Center;
        var text = V.VStack(2, V.Text(title, 14), V.Secondary(description));
        text.VerticalAlignment = VerticalAlignment.Center;
        control.VerticalAlignment = VerticalAlignment.Center;
        grid.Add(icon.At(0), text.At(1), control.At(2));
        return V.Card(grid);
    }
}
