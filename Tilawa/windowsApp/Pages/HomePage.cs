using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using TilawaWindows.Core;
using TilawaWindows.Ui;

namespace TilawaWindows.Pages;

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
    private readonly ContinueCard _continue = new();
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

    public HomePage()
    {
        _recent = SmallList(L.T("Recently played"), "VirtualHistoryRowTemplate", "HistoryCardItem",
            (container, root, item, _) => ((VirtualHistoryRow)root).Bind(container, (HistoryRowModel)item),
            root => ((VirtualHistoryRow)root).Unbind());
        _recentSection = V.VStack(14, SectionHeading(L.T("Recently played"), L.T("Show History"), Destination.History), _recent);

        _surahs = SmallList(L.T("Surahs"), "VirtualSurahRowTemplate", "CardRowItem",
            (container, root, item, showsDivider) => ((VirtualSurahRow)root).Bind(container, (SurahRowModel)item, showsDivider, _visibleCts.Token),
            root => ((VirtualSurahRow)root).Unbind());
        _surahsSection = V.VStack(10, SubHeading(L.T("Surahs"), _surahCount), _surahs);
        _recitersGrid.RowSpacing = 12;
        _recitersSection = V.VStack(10, SubHeading(L.T("Reciters"), _reciterCount), _recitersGrid);
        _favoritesSection = V.VStack(16,
            SectionHeading(L.T("Favorites"), L.T("Show Favorites"), Destination.Collection(RecitationCollection.FavoritesId)),
            _surahsSection, _recitersSection);

        _gate = new CatalogGate(() =>
        {
            var catalog = Services.Catalog;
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
                _grid = new ReciterGrid();
                _grid.Show(featured);
                featuredBody = _grid;
            }
            _dirty = true;
            if (IsPageVisible) Update();
            return V.Scroller(V.VStack(28, _continue, _recentSection, _favoritesSection, V.VStack(18, heading, featuredBody)),
                new Thickness(32, 24, 32, 32));
        });
        Content = _gate;

        WatchCatalog(() =>
        {
            _recentSignature = _favoritesSignature = "";
            _continue.Invalidate();
            _gate.Update();
            OnDataChanged();
        });
        WatchHistory(OnDataChanged);
        WatchPlayback(OnDataChanged);
        WatchLibrary(OnDataChanged);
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
        Services.Player.Clock.Tick += _continue.UpdatePosition;
    }

    private void DetachTick()
    {
        if (!_tickAttached) return;
        _tickAttached = false;
        Services.Player.Clock.Tick -= _continue.UpdatePosition;
    }

    private void OnDataChanged()
    {
        if (IsPageVisible) Update();
        else _dirty = true;
    }

    private void Update()
    {
        if (!Services.Catalog.IsLoaded) return;
        _dirty = false;
        var (resumable, continuing, earlier) = ContinueCard.Resolve();
        _continue.Show(continuing, resumable);
        ShowRecent(earlier.Take(RecentLimit).ToList());
        ShowFavorites();
        _grid?.Refresh();
    }

    private void ShowRecent(List<Session> recent)
    {
        _recentSection.Visibility = recent.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        var signature = string.Join(";", recent.Select(s => $"{SurahRow.RowKey(s.Recording)}:{s.LastPlayedAtMs}:{s.PositionMs}"));
        if (signature == _recentSignature)
        {
            Refresh(_recent);
            return;
        }
        _recentSignature = signature;
        var catalog = Services.Catalog;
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
                play: isAvailable ? () => HistoryPage.Resume(session) : null,
                remove: Services.History.Remove);
        }).ToList();
    }

    private void ShowFavorites()
    {
        var favorites = Services.UserLibrary.Collection(RecitationCollection.FavoritesId);
        // Newest first, as in Favorites.
        IReadOnlyList<CollectionEntry> items = favorites == null ? [] : CollectionOrder.Display(favorites.Items, favorites: true);
        List<FavoriteReciterInfo> reciters = favorites == null ? [] : favorites.Reciters.Reverse().ToList();
        _favoritesSection.Visibility = items.Count + reciters.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _surahsSection.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        _recitersSection.Visibility = reciters.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        var shownItems = items.Take(SurahLimit).ToList();
        var shownReciters = reciters.Take(ReciterLimit).ToList();
        var signature = string.Join(";", shownItems.Select(i => SurahRow.RowKey(i.Recording))) + "|" +
            string.Join(";", shownReciters.Select(r => $"{r.Provider}:{r.ReciterId}")) + $"|{items.Count}|{reciters.Count}";
        if (signature == _favoritesSignature)
        {
            Refresh(_surahs);
            return;
        }
        _favoritesSignature = signature;
        _surahCount.Text = L.Number(items.Count);
        _reciterCount.Text = L.Number(reciters.Count);

        var catalog = Services.Catalog;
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
                menu: menuItems => Menus.Recording(menuItems, recording, play, RecitationCollection.FavoritesId),
                linksToRecording: true,
                collectionColumns: true,
                showReciter: true);
        }).ToList();

        _recitersGrid.Children.Clear();
        _recitersGrid.RowDefinitions.Clear();
        for (var i = 0; i < shownReciters.Count; i++)
        {
            if (i % 2 == 0) _recitersGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _recitersGrid.Add(CollectionPage.FavoriteReciterTile(shownReciters[i]).At(i % 2, i / 2));
        }
    }

    /// <summary>Plays Favorites from this surah, as the Favorites page does.</summary>
    private static void PlayFavorites(Recording recording)
    {
        if (Services.UserLibrary.Collection(RecitationCollection.FavoritesId) is not { } favorites) return;
        var playable = CollectionOrder.Display(favorites.Items, favorites: true)
            .Select(i => Services.Catalog.Item(i.Recording)).OfType<QueueItem>().ToList();
        var start = playable.FindIndex(i => i.Recording.SameTrack(recording));
        if (start >= 0) Services.NowPlaying.Play(playable, start);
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
    private static VirtualListView SmallList(string name, string template, string containerStyle,
        Action<ListViewItem, UIElement, object, bool> prepare, Action<UIElement> clear)
    {
        var list = new VirtualListView(name, template, containerStyle, prepare, clear);
        ScrollViewer.SetVerticalScrollMode(list, ScrollMode.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        ScrollViewer.SetHorizontalScrollMode(list, ScrollMode.Disabled);
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        return list;
    }

    private static Grid SectionHeading(string title, string seeAllName, Destination destination)
    {
        var seeAll = V.Link(L.T("See All"), () => Services.Router.OpenRoot(destination), 12, "AccentText");
        AutomationProperties.SetName(seeAll, seeAllName);
        seeAll.VerticalAlignment = VerticalAlignment.Bottom;
        seeAll.Margin = new Thickness(0, 0, 0, 4);
        return V.Heading(title, out _, seeAll);
    }

    private static StackPanel SubHeading(string title, TextBlock count)
    {
        var heading = V.Text(title, 14, semibold: true);
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        return V.HStack(8, heading, count);
    }
}

/// <summary>
/// The Continue listening card, shared by Home and History: the surah in the player, live, or a
/// stored session to resume.
/// </summary>
public sealed partial class ContinueCard : ContentControl
{
    private TextBlock? _position;
    private Button? _button;
    private FontIcon? _buttonIcon;
    private TextBlock? _buttonText;
    private Session? _session;
    private bool _isCurrent;
    private bool? _canPause;
    private string _lastPositionText = "";
    private string _signature = "";

    public ContinueCard()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        IsTabStop = false;
        Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// The surah to continue: the one in the player, or with the player empty, as after a relaunch,
    /// the newest unfinished session. It is not history yet, so <c>Earlier</c> leaves it out until
    /// another surah takes its place.
    /// </summary>
    public static (Session? Resumable, Recording? Continuing, List<Session> Earlier) Resolve()
    {
        var nowPlaying = Services.NowPlaying;
        var sessions = Services.History.Sessions;
        var current = nowPlaying.Current?.Recording;
        var resumable = current == null ? sessions.FirstOrDefault(s => Services.Catalog.Item(s.Recording) is { } item && s.ResumePositionMs(item.Edition.Revision) > 0) : null;
        var earlier = sessions.Where(s => s != resumable && !nowPlaying.IsCurrent(s.Recording)).ToList();
        return (resumable, current ?? resumable?.Recording, earlier);
    }

    /// <summary>Rebuilds the card on its next <see cref="Show"/>.</summary>
    public void Invalidate() => _signature = "";

    /// <summary>Shows <paramref name="recording"/>, or hides the card when it is null.</summary>
    public void Show(Recording? recording, Session? resumable)
    {
        var signature = recording == null ? "" :
            $"{SurahRow.RowKey(recording)}|{Services.NowPlaying.Current != null}|{Services.Catalog.Item(recording) != null}";
        if (signature != _signature)
        {
            _signature = signature;
            _lastPositionText = "";
            if (recording == null)
            {
                Content = null;
                Visibility = Visibility.Collapsed;
                _button = null;
                _buttonIcon = null;
                _buttonText = null;
                _session = null;
                _canPause = null;
                return;
            }
            Content = Build(recording, resumable);
            Visibility = Visibility.Visible;
        }
        if (recording == null) return;
        UpdateButton(recording, resumable);
        UpdatePosition(resumable);
    }

    private UIElement Build(Recording recording, Session? session)
    {
        var catalog = Services.Catalog;
        var chapter = catalog.Chapter(recording.ChapterId);
        var item = catalog.Item(recording);
        _session = session;
        _isCurrent = Services.NowPlaying.IsCurrent(recording);
        _canPause = null;

        var names = V.SurahTitle(chapter?.DisplayName ?? L.F("Surah {0}", recording.ChapterId), chapter?.SecondaryName, out var title, 17, 17);
        title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        UIElement titleCell = catalog.Edition(recording) is { } edition
            ? V.Link(names, () => Services.Router.OpenRecording(edition, recording.ChapterId), title.Text)
            : names;
        _position = V.Text("", 12, "AccentText", semibold: true);
        var text = V.VStack(4,
            V.Text(L.T("CONTINUE LISTENING"), 11, "KickerText"),
            V.HStack(10, titleCell, item?.Edition.HasTiming == true ? V.Tag(L.T("Sync"), icon: V.Waveform(10, "AccentPathIcon")) : null),
            V.Byline(recording, showsRiwayah: true, size: 12.5),
            _position);
        text.VerticalAlignment = VerticalAlignment.Center;

        _buttonIcon = V.Icon(Glyph.Play, 12);
        _buttonText = new TextBlock { Text = L.T("Resume") };
        _button = new Button
        {
            Style = V.Style("AccentButtonStyle"),
            Content = V.HStack(8, _buttonIcon, _buttonText),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _button.Click += (_, _) =>
        {
            if (_canPause == true) Services.Player.Pause();
            else if (_isCurrent) Services.Player.Play();
            else if (_session != null) HistoryPage.Resume(_session);
        };
        Action? resume = item == null ? null : () =>
        {
            if (_isCurrent) Services.Player.Play();
            else if (_session != null) HistoryPage.Resume(_session);
        };
        var more = V.MoreButton(V.Menu(items => Menus.Recording(items, recording, resume)), L.T("More actions"));
        more.VerticalAlignment = VerticalAlignment.Center;

        var grid = V.Columns(18, 88, "*", "auto", "auto");
        grid.Padding = new Thickness(18, 16, 14, 16);
        grid.Add(V.SurahTile(recording.ChapterId, 88, 12).At(0), text.At(1), _button.At(2), more.At(3));
        return V.Card(grid);
    }

    private void UpdateButton(Recording continuing, Session? resumable)
    {
        if (_button == null || _buttonIcon == null || _buttonText == null) return;
        _session = resumable;
        _isCurrent = Services.NowPlaying.IsCurrent(continuing);
        var canPause = _isCurrent && Services.Player.IsActive;
        var canResume = Services.Catalog.Item(continuing) != null;
        if (_button.IsEnabled != canResume) _button.IsEnabled = canResume;
        if (_canPause == canPause) return;
        _canPause = canPause;
        _buttonIcon.Glyph = canPause ? Glyph.Pause : Glyph.Play;
        var label = canPause ? L.T("Pause") : L.T("Resume");
        _buttonText.Text = label;
        AutomationProperties.SetName(_button, label);
    }

    /// <summary>"Āyah 12 of 286 · 1:58:20 left", or the time when the recording is untimed.</summary>
    public void UpdatePosition() => UpdatePosition(null);

    private void UpdatePosition(Session? stored)
    {
        if (_position == null || Content == null) return;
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
            stored ??= Services.History.Sessions.FirstOrDefault(s => Services.Catalog.Item(s.Recording) is { } item && s.ResumePositionMs(item.Edition.Revision) > 0);
            if (stored == null) return;
            ayah = stored.Ayah;
            elapsed = stored.PositionMs / 1000.0;
            duration = stored.DurationMs / 1000.0;
            verses = Services.Catalog.Chapter(stored.Recording.ChapterId)?.VersesCount;
            isStopped = true;
        }
        var lead = ayah is int a && verses is int v
            ? L.F("Āyah {0} of {1}", a, v)
            : isStopped ? L.F("Stopped at {0}", Text.ClockTime(elapsed)) : Text.ClockTime(elapsed);
        var formatted = duration > elapsed ? lead + " · " + L.F("{0} left", Text.ClockTime(duration - elapsed)) : lead;
        if (formatted != _lastPositionText)
        {
            _lastPositionText = formatted;
            _position.Text = formatted;
        }
    }
}
