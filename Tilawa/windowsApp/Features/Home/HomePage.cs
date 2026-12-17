using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using TilawaWindows.Components;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;
using TilawaWindows.Platform;
using TilawaWindows.Playback;
using TilawaWindows.Shell;

namespace TilawaWindows.Features.Home;

/// <summary>
/// The landing screen, as on the phones: Continue listening, Recently played, Favorites (surahs,
/// then reciters), then the curated featured reciters. With nothing played or starred yet, the
/// featured reciters are all of Home.
/// </summary>
public sealed partial class HomePage : PageView
{
    private const int RecentLimit = 3;
    private const int SurahLimit = 3;
    private const int ReciterLimit = 4;

    private readonly CatalogGate _gate;
    private readonly RecordingActions _actions;
    private readonly ListeningHistory _history;
    private readonly ContinueCard _continue;
    private readonly StackPanel _recentSection;
    private readonly VirtualListView _recent;
    private readonly StackPanel _favoritesSection;
    private readonly StackPanel _surahsSection;
    private readonly TextBlock _surahCount = V.Secondary("");
    private readonly VirtualListView _surahs;
    private readonly StackPanel _recitersSection;
    private readonly TextBlock _reciterCount = V.Secondary("");
    private readonly Grid _recitersGrid = V.Columns(12, "*", "*");
    private ReciterGrid? _grid;
    private CancellationTokenSource _visibleCts = new();
    private string _recentSignature = "";
    private string _favoritesSignature = "";
    private bool _dirty = true;
    private bool _tickAttached;

    public HomePage(RecordingActions actions, ListeningHistory history, Func<ReciterGrid> createGrid)
    {
        _actions = actions;
        _history = history;
        _continue = new ContinueCard(actions, history);
        _recent = SmallList(L.T("Recently played"), "VirtualHistoryRowTemplate", "HistoryCardItem",
            (container, root, item, _) => ((VirtualHistoryRow)root).Bind(container, (HistoryRowModel)item, actions),
            root => ((VirtualHistoryRow)root).Unbind());
        _recentSection = V.VStack(14, SectionHeading(L.T("Recently played"), L.T("Show History"), Destination.History), _recent);

        _surahs = SmallList(L.T("Surahs"), "VirtualSurahRowTemplate", "CardRowItem",
            (container, root, item, showsDivider) => ((VirtualSurahRow)root).Bind(container, (SurahRowModel)item, actions, showsDivider, _visibleCts.Token),
            root => ((VirtualSurahRow)root).Unbind());
        _surahsSection = V.VStack(10, SubHeading(L.T("Surahs"), _surahCount), _surahs);
        _recitersGrid.RowSpacing = 12;
        _recitersSection = V.VStack(10, SubHeading(L.T("Reciters"), _reciterCount), _recitersGrid);
        _favoritesSection = V.VStack(16,
            SectionHeading(L.T("Favorites"), L.T("Show Favorites"), Destination.Collection(RecitationCollection.FavoritesId)),
            _surahsSection, _recitersSection);

        _gate = new CatalogGate(_actions.Catalog, () =>
        {
            var catalog = _actions.Catalog;
            var featured = catalog.Reciters.Where(r => catalog.Editions(r).Any(e => e.IsFeatured)).ToList();
            var heading = V.Heading(L.T("Featured reciters"), out var count);
            count.Text = L.Number(featured.Count);
            UIElement featuredBody;
            if (featured.Count == 0)
            {
                featuredBody = V.StateMessage(Glyph.Person, L.T("No reciters available"), L.T("No featured reciters are currently in the catalogue."));
            }
            else
            {
                _grid = createGrid();
                _grid.Show(featured);
                featuredBody = _grid;
            }
            _dirty = true;
            if (IsPageVisible) Update();
            return V.Scroller(V.VStack(28, _continue, _recentSection, _favoritesSection, V.VStack(18, heading, featuredBody)),
                new Thickness(32, 24, 32, 32));
        });
        Content = _gate;

        WatchCatalog(actions.Catalog, () =>
        {
            _recentSignature = _favoritesSignature = "";
            _continue.Invalidate();
            _gate.Update();
            OnDataChanged();
        });
        WatchHistory(history, OnDataChanged);
        WatchPlayback(actions.NowPlaying, OnDataChanged);
        WatchLibrary(actions.Library, OnDataChanged);
        OnDispose(() =>
        {
            DetachTick();
            try { _visibleCts.Cancel(); } catch (ObjectDisposedException) { }
            _visibleCts.Dispose();
        });
    }

    public override string Title => L.T("Home");

    public override void OnShown()
    {
        if (_visibleCts.IsCancellationRequested)
        {
            _visibleCts.Dispose();
            _visibleCts = new CancellationTokenSource();
        }
        AttachTick();
        if (_dirty) Update();
        else _continue.UpdatePosition();
    }

    public override void OnHidden()
    {
        DetachTick();
        try { _visibleCts.Cancel(); } catch (ObjectDisposedException) { }
    }

    private void AttachTick()
    {
        if (_tickAttached) return;
        _tickAttached = true;
        _actions.NowPlaying.Player.Clock.Tick += _continue.UpdatePosition;
    }

    private void DetachTick()
    {
        if (!_tickAttached) return;
        _tickAttached = false;
        _actions.NowPlaying.Player.Clock.Tick -= _continue.UpdatePosition;
    }

    private void OnDataChanged()
    {
        if (IsPageVisible) Update();
        else _dirty = true;
    }

    private void Update()
    {
        if (!_actions.Catalog.IsLoaded) return;
        _dirty = false;
        var (resumable, continuing, earlier) = _continue.Resolve();
        _continue.Show(continuing, resumable);
        ShowRecent(earlier.Take(RecentLimit).ToList());
        ShowFavorites();
        _grid?.Refresh();
    }

    private void ShowRecent(List<Session> recent)
    {
        _recentSection.Visibility = recent.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var signature = string.Join(";", recent.Select(s => $"{SurahRowModel.RowKey(s.Recording)}:{s.LastPlayedAtMs}:{s.PositionMs}"));
        if (signature == _recentSignature)
        {
            Refresh(_recent);
            return;
        }
        _recentSignature = signature;
        var catalog = _actions.Catalog;
        _recent.ItemsSource = recent.Select((session, i) =>
        {
            var recording = session.Recording;
            var chapter = catalog.Chapter(recording.ChapterId);
            var isAvailable = catalog.Item(recording) != null;
            return new HistoryRowModel(
                session,
                groupHeader: null,
                isFirstInGroup: i == 0,
                isLastInGroup: i == recent.Count - 1,
                isFirstGroup: true,
                title: chapter?.DisplayName ?? L.F("Surah {0}", recording.ChapterId),
                arabic: chapter?.SecondaryName,
                riwayah: isAvailable ? catalog.RiwayahShortName(recording) : "",
                isAvailable: isAvailable,
                play: isAvailable ? () => _actions.NowPlaying.Resume(_actions.Catalog, session) : null,
                remove: _history.Remove);
        }).ToList();
    }

    private void ShowFavorites()
    {
        var favorites = _actions.Library.Collection(RecitationCollection.FavoritesId);
        // Newest first, as in Favorites.
        IReadOnlyList<CollectionEntry> items = favorites == null ? [] : CollectionOrder.Display(favorites.Items, favorites: true);
        List<FavoriteReciterInfo> reciters = favorites == null ? [] : favorites.Reciters.Reverse().ToList();
        _favoritesSection.Visibility = items.Count + reciters.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _surahsSection.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _recitersSection.Visibility = reciters.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        var shownItems = items.Take(SurahLimit).ToList();
        var shownReciters = reciters.Take(ReciterLimit).ToList();
        var signature = string.Join(";", shownItems.Select(i => SurahRowModel.RowKey(i.Recording))) + "|" +
            string.Join(";", shownReciters.Select(r => $"{r.Provider}:{r.ReciterId}")) + $"|{items.Count}|{reciters.Count}";
        if (signature == _favoritesSignature)
        {
            Refresh(_surahs);
            return;
        }
        _favoritesSignature = signature;
        _surahCount.Text = L.Number(items.Count);
        _reciterCount.Text = L.Number(reciters.Count);

        var catalog = _actions.Catalog;
        _surahs.ItemsSource = shownItems.Select(entry =>
        {
            var recording = entry.Recording;
            var chapter = catalog.Chapter(recording.ChapterId);
            var item = catalog.Item(recording);
            Action? play = item == null ? null : () => PlayFavorites(recording);
            return new SurahRowModel(
                recording,
                chapter?.DisplayName ?? L.F("Surah {0}", recording.ChapterId),
                chapter?.SecondaryName,
                item?.AudioUrl,
                play,
                detailText: null,
                createDetail: null,
                menu: menuItems => _actions.Menu(menuItems, recording, play, RecitationCollection.FavoritesId),
                linksToRecording: true,
                collectionColumns: true,
                showReciter: true);
        }).ToList();

        _recitersGrid.Children.Clear();
        _recitersGrid.RowDefinitions.Clear();
        for (var i = 0; i < shownReciters.Count; i++)
        {
            if (i % 2 == 0) _recitersGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _recitersGrid.Add(FavoriteReciterTile.Create(shownReciters[i], _actions).At(i % 2, i / 2));
        }
    }

    /// <summary>Plays Favorites from this surah, as the Favorites page does.</summary>
    private void PlayFavorites(Recording recording)
    {
        if (_actions.Library.Collection(RecitationCollection.FavoritesId) is not { } favorites) return;
        var playable = CollectionOrder.Display(favorites.Items, favorites: true)
            .Select(i => _actions.Catalog.Item(i.Recording)).OfType<QueueItem>().ToList();
        var start = playable.FindIndex(i => i.Recording.SameTrack(recording));
        if (start >= 0) _actions.NowPlaying.Play(playable, start);
    }

    private static void Refresh(VirtualListView list)
    {
        foreach (var row in list.RealizedRows)
        {
            if (row is VirtualSurahRow surahRow) surahRow.Refresh();
            else if (row is VirtualHistoryRow historyRow) historyRow.Refresh();
        }
    }

    /// <summary>A few rows inside the page's own scroller, so the list never scrolls by itself.</summary>
    private VirtualListView SmallList(string name, string template, string containerStyle,
        Action<ListViewItem, UIElement, object, bool> prepare, Action<UIElement> clear)
    {
        var list = new VirtualListView(name, template, containerStyle, (container, root, item, showsDivider) =>
        {
            // Home already supplies the page inset used by the full-page row styles.
            container.Margin = new Thickness(0);
            prepare(container, root, item, showsDivider);
        }, clear, _actions.NowPlaying.TogglePlay);
        ScrollViewer.SetVerticalScrollMode(list, ScrollMode.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        ScrollViewer.SetHorizontalScrollMode(list, ScrollMode.Disabled);
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        return list;
    }

    private Grid SectionHeading(string title, string seeAllName, Destination destination)
    {
        var seeAll = V.Link(L.T("See All"), () => _actions.Router.OpenRoot(destination), 12, "AccentText");
        AutomationProperties.SetName(seeAll, seeAllName);
        seeAll.VerticalAlignment = VerticalAlignment.Bottom;
        seeAll.Margin = new Thickness(0, 0, 0, 4);
        return V.Heading(title, out _, seeAll);
    }

    private static StackPanel SubHeading(string title, TextBlock count)
    {
        var heading = V.Text(title, 14, semibold: true);
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        count.VerticalAlignment = VerticalAlignment.Center;
        return V.HStack(8, heading, count);
    }
}
