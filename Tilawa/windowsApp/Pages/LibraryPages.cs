using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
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
    private readonly ContentControl _continue = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, IsTabStop = false, Visibility = Visibility.Collapsed };
    private readonly ContentControl _empty = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, IsTabStop = false, Visibility = Visibility.Collapsed };
    private readonly TextBlock _noMatch = V.Secondary("");
    private readonly Border _header;
    private readonly Border _footer = new() { Height = 32, Visibility = Visibility.Collapsed };
    private readonly Button _clear;
    private readonly TextBlock _count;
    private readonly VirtualListView _list;
    private List<HistoryRowModel> _models = [];
    private TextBlock? _position;
    private Button? _continueButton;
    private FontIcon? _continueButtonIcon;
    private TextBlock? _continueButtonText;
    private Session? _continueSession;
    private bool _continueIsCurrent;
    private bool? _continueCanPause;
    private string _lastPositionText = "";
    private string _continueSignature = "";
    private string _listSignature = "";
    private bool _tickAttached;
    private bool _dirty = true;
    private bool _libraryDirty;

    public HistoryPage()
    {
        _clear = V.Button(L.T("Clear History"), null, ConfirmClear);
        _noMatch.Visibility = Visibility.Collapsed;
        _header = new Border
        {
            Padding = new Thickness(32, 24, 32, 0),
            Child = V.VStack(24, V.Heading(L.T("History"), out _count, _clear), LibraryCatalogNotice(), _empty, _continue, _noMatch),
        };
        _list = new VirtualListView(
            L.T("History"),
            "VirtualHistoryRowTemplate",
            "HistoryCardItem",
            (container, root, item, _) => ((VirtualHistoryRow)root).Bind(container, (HistoryRowModel)item),
            root => ((VirtualHistoryRow)root).Unbind())
        {
            Header = _header,
            Footer = _footer,
        };
        ScrollViewer.SetHorizontalScrollMode(_list, ScrollMode.Disabled);
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        Content = _list;

        WatchHistory(OnDataChanged);
        WatchPlayback(OnDataChanged);
        WatchCatalog(() => { _listSignature = _continueSignature = ""; OnDataChanged(); });
        WatchLibrary(() =>
        {
            if (IsPageVisible) RefreshRealized();
            else _libraryDirty = true;
        });
        OnDispose(DetachTick);
    }

    public override string Title => L.T("History");

    public override string? SearchPrompt => L.T("Search history");

    public override void OnShown()
    {
        AttachTick();
        if (_dirty)
        {
            _dirty = false;
            _libraryDirty = false;
            Update();
        }
        else
        {
            if (_libraryDirty)
            {
                _libraryDirty = false;
                RefreshRealized();
            }
            UpdatePosition();
        }
    }

    public override void OnHidden()
    {
        DetachTick();
    }

    private void AttachTick()
    {
        if (_tickAttached) return;
        _tickAttached = true;
        Services.Player.Clock.Tick += UpdatePosition;
    }

    private void DetachTick()
    {
        if (!_tickAttached) return;
        _tickAttached = false;
        Services.Player.Clock.Tick -= UpdatePosition;
    }

    private void OnDataChanged()
    {
        if (IsPageVisible) Update();
        else _dirty = true;
    }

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
        var resumable = current == null ? sessions.FirstOrDefault(s => Services.Catalog.Item(s.Recording) is { } item && s.ResumePositionMs(item.Edition.Revision) > 0) : null;
        var continuing = current ?? resumable?.Recording;
        // The surah being continued is not history yet: it joins the list once another takes its place.
        var earlier = sessions.Where(s => s != resumable && !nowPlaying.IsCurrent(s.Recording)).ToList();
        _clear.IsEnabled = sessions.Count > 0;

        if (continuing == null && earlier.Count == 0)
        {
            _count.Text = "";
            _empty.Content ??= V.StateMessage(Glyph.History, L.T("Nothing listened to yet"),
                L.T("Surahs you listen to appear here, newest first, so you can pick up where you stopped."));
            _empty.Visibility = Visibility.Visible;
            ClearContinueCard();
            ShowList([], showEmptyMatches: false);
            return;
        }
        _empty.Content = null;
        _empty.Visibility = Visibility.Collapsed;

        var trimmed = Query.Trim();
        var queryKey = trimmed.Length > 0 ? Text.SearchKey(trimmed) : "";
        int? parsedId = queryKey.Length > 0 && int.TryParse(queryKey, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;

        var shownContinuing = continuing != null && Services.Catalog.MatchesKey(continuing, queryKey, parsedId) ? continuing : null;
        var signature = shownContinuing == null ? "" :
            $"{SurahRow.RowKey(shownContinuing)}|{current != null}|{Services.Catalog.Item(shownContinuing) != null}";
        if (signature != _continueSignature)
        {
            _continueSignature = signature;
            _lastPositionText = "";
            if (shownContinuing == null)
            {
                ClearContinueCard();
            }
            else
            {
                _continue.Content = ContinueCard(shownContinuing, resumable);
                _continue.Visibility = Visibility.Visible;
            }
        }
        UpdateContinueButton(shownContinuing, resumable);
        UpdatePosition(resumable);

        var shown = queryKey.Length == 0
            ? earlier
            : earlier.Where(s => Services.Catalog.MatchesKey(s.Recording, queryKey, parsedId)).ToList();
        _count.Text = L.N(shown.Count, "{0} session", "{0} sessions");
        ShowList(shown, showEmptyMatches: earlier.Count > 0 || shownContinuing == null);
    }

    private void ClearContinueCard()
    {
        _continue.Content = null;
        _continue.Visibility = Visibility.Collapsed;
        _continueSignature = "";
        _continueButton = null;
        _continueButtonIcon = null;
        _continueButtonText = null;
        _continueSession = null;
        _continueCanPause = null;
    }

    // Continue listening

    private UIElement ContinueCard(Recording recording, Session? session)
    {
        var catalog = Services.Catalog;
        var chapter = catalog.Chapter(recording.ChapterId);
        var item = catalog.Item(recording);
        _continueSession = session;
        _continueIsCurrent = Services.NowPlaying.IsCurrent(recording);
        _continueCanPause = null;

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

        _continueButtonIcon = V.Icon(Glyph.Play, 12);
        _continueButtonText = new TextBlock { Text = L.T("Resume") };
        _continueButton = new Button
        {
            Style = V.Style("AccentButtonStyle"),
            Content = V.HStack(8, _continueButtonIcon, _continueButtonText),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _continueButton.Click += (_, _) =>
        {
            if (_continueCanPause == true) Services.Player.Pause();
            else if (_continueIsCurrent) Services.Player.Play();
            else if (_continueSession != null) Resume(_continueSession);
        };
        Action? resume = item == null ? null : () =>
        {
            if (_continueIsCurrent) Services.Player.Play();
            else if (_continueSession != null) Resume(_continueSession);
        };
        var more = V.MoreButton(V.Menu(items => Menus.Recording(items, recording, resume)), L.T("More actions"));
        more.VerticalAlignment = VerticalAlignment.Center;

        var grid = V.Columns(18, 88, "*", "auto", "auto");
        grid.Padding = new Thickness(18, 16, 14, 16);
        grid.Add(V.SurahTile(recording.ChapterId, 88, 12).At(0), text.At(1), _continueButton.At(2), more.At(3));
        return V.Card(grid);
    }

    private void UpdateContinueButton(Recording? continuing, Session? resumable)
    {
        if (continuing == null || _continueButton == null || _continueButtonIcon == null || _continueButtonText == null) return;
        _continueSession = resumable;
        _continueIsCurrent = Services.NowPlaying.IsCurrent(continuing);
        var canPause = _continueIsCurrent && Services.Player.IsActive;
        var canResume = Services.Catalog.Item(continuing) != null;
        if (_continueButton.IsEnabled != canResume) _continueButton.IsEnabled = canResume;
        if (_continueCanPause == canPause) return;
        _continueCanPause = canPause;
        _continueButtonIcon.Glyph = canPause ? Glyph.Pause : Glyph.Play;
        var label = canPause ? L.T("Pause") : L.T("Resume");
        _continueButtonText.Text = label;
        AutomationProperties.SetName(_continueButton, label);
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

    // History

    private void ShowList(List<Session> sessions, bool showEmptyMatches)
    {
        var groups = sessions.GroupBy(s => Text.DayGroup(s.LastPlayedAtMs)).ToList();
        var signature = $"{showEmptyMatches}|" + string.Join(";", groups.Select(g => g.Key + ":" + string.Join(",", g.Select(s => SurahRow.RowKey(s.Recording)))));

        var showNoMatch = sessions.Count == 0 && showEmptyMatches && Query.Trim().Length > 0;
        if (showNoMatch) _noMatch.Text = L.F("No session matches “{0}”", Query);
        _noMatch.Visibility = showNoMatch ? Visibility.Visible : Visibility.Collapsed;
        _header.Padding = new Thickness(32, 24, 32, sessions.Count > 0 ? 24 : 0);
        _footer.Visibility = sessions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        if (signature == _listSignature)
        {
            var index = 0;
            foreach (var group in groups)
                foreach (var session in group)
                    if (index < _models.Count) _models[index++].Session = session;
            RefreshRealized();
            return;
        }
        _listSignature = signature;

        var catalog = Services.Catalog;
        var nextModels = new List<HistoryRowModel>(sessions.Count);
        for (var gIndex = 0; gIndex < groups.Count; gIndex++)
        {
            var group = groups[gIndex];
            var items = group.ToList();
            for (var i = 0; i < items.Count; i++)
            {
                var session = items[i];
                var recording = session.Recording;
                var chapter = catalog.Chapter(recording.ChapterId);
                var isAvailable = catalog.Item(recording) != null;
                var title = chapter?.DisplayName ?? L.F("Surah {0}", recording.ChapterId);
                var riwayah = isAvailable ? catalog.RiwayahShortName(recording) : "";
                Action? play = isAvailable ? () => Resume(session) : null;
                nextModels.Add(new HistoryRowModel(
                    session,
                    groupHeader: i == 0 ? group.Key : null,
                    isFirstInGroup: i == 0,
                    isLastInGroup: i == items.Count - 1,
                    isFirstGroup: gIndex == 0,
                    title: title,
                    arabic: chapter?.SecondaryName,
                    riwayah: riwayah,
                    isAvailable: isAvailable,
                    play: play,
                    remove: Services.History.Remove));
            }
        }

        var selectedKey = (_list.SelectedItem as HistoryRowModel)?.Key;
        _models = nextModels;
        _list.ItemsSource = _models;
        if (selectedKey != null && _models.FirstOrDefault(m => m.Key == selectedKey) is { } keep)
            _list.SelectedItem = keep;
    }

    private void RefreshRealized()
    {
        foreach (var row in _list.RealizedRows)
        {
            if (row is VirtualHistoryRow historyRow && historyRow.Model is { } model)
            {
                historyRow.UpdateSession(model.Session);
                historyRow.Refresh();
            }
        }
    }

    private static void Resume(Session session)
    {
        var nowPlaying = Services.NowPlaying;
        if (nowPlaying.IsCurrent(session.Recording)) { Services.Player.Play(); return; }
        if (Services.Catalog.Item(session.Recording) is not { } item) return;
        var latest = Services.History.Sessions.FirstOrDefault(s => s.Recording.SameTrack(session.Recording)) ?? session;
        var queue = Services.Catalog.Queue(item.Edition);
        var start = Math.Max(queue.FindIndex(q => q.Chapter.Id == item.Chapter.Id), 0);
        nowPlaying.Play(queue, start, latest.ResumePositionMs(item.Edition.Revision));
    }

    private async void ConfirmClear()
    {
        try
        {
            if (await Dialogs.Confirm(XamlRoot, L.T("Clear all listening history?"), L.T("Every resume point on this PC is removed."), L.T("Clear History")))
                Services.History.Clear();
        }
        catch (Exception)
        {
            // Window closed while dialog was open.
        }
    }
}

/// <summary>
/// Favorites and user collections, natively virtualized and incrementally filtered so
/// typing in search never tears down the hero, reciters, or ListView.
/// </summary>
public sealed partial class CollectionPage : PageView
{
    private readonly string _id;
    private readonly bool _isFavorites;
    private readonly ContentControl _heroHost = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, IsTabStop = false };
    private readonly ContentControl _emptyHost = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, IsTabStop = false };
    private readonly ContentControl _recitersHost = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, IsTabStop = false };
    private readonly ContentControl _recitationsSectionHost = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, IsTabStop = false };
    private readonly TextBlock _recitersCount = V.Secondary("");
    private readonly Grid _recitersGrid = V.Columns(12, "*", "*");
    private readonly StackPanel _recitersPanel;
    private readonly Dictionary<(string Provider, int ReciterId), FrameworkElement> _reciterTileCache = new();
    private readonly List<(string Provider, int ReciterId)> _shownReciterKeys = [];
    private readonly Border _tableHeaderCard;
    private readonly TextBlock _noMatch = V.Secondary("");
    private readonly Border _footer;
    private readonly ObservableCollection<SurahRowModel> _shown = [];
    private CollectionInfo? _renderedCollection;
    private readonly VirtualListView _list;
    private readonly List<SurahRowModel> _allModels = [];
    private CancellationTokenSource _visibleCts = new();
    private bool _dirty = true;
    private bool _playbackDirty;

    public CollectionPage(string id)
    {
        _id = id;
        _isFavorites = id == RecitationCollection.FavoritesId;
        var recitersHeading = V.Text(L.T("Reciters"), 14, semibold: true);
        AutomationProperties.SetHeadingLevel(recitersHeading, AutomationHeadingLevel.Level2);
        _recitersGrid.RowSpacing = 12;
        _recitersPanel = V.VStack(10, V.HStack(8, recitersHeading, _recitersCount), _recitersGrid);

        _noMatch.HorizontalAlignment = HorizontalAlignment.Center;
        _noMatch.Margin = new Thickness(0, 34, 0, 34);

        _tableHeaderCard = new Border
        {
            Style = V.Style("CardBorder"),
            Child = _noMatch,
        };
        var headerStack = V.VStack(24, LibraryCatalogNotice(), _heroHost, _emptyHost, _recitersHost,
            V.VStack(10, _recitationsSectionHost, _tableHeaderCard));
        var header = new Border
        {
            Padding = new Thickness(32, 26, 32, 10),
            Child = headerStack,
        };
        _footer = new Border
        {
            // Space under the card only: the last row draws the card's bottom edge (VirtualListView.SetCardEdges).
            Height = 32,
        };

        _list = new VirtualListView(
            Collection?.Title ?? L.T("Collection"),
            "VirtualSurahRowTemplate",
            "CardRowItem",
            (container, root, item, showsDivider) => ((VirtualSurahRow)root).Bind(container, (SurahRowModel)item, showsDivider, _visibleCts.Token, canReorder: CanReorder),
            root => ((VirtualSurahRow)root).Unbind(),
            reorderable: true)
        {
            Header = header,
            Footer = _footer,
            ItemsSource = _shown,
        };
        ScrollViewer.SetHorizontalScrollMode(_list, ScrollMode.Disabled);
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        _list.DragItemsCompleted += OnDragCompleted;

        Content = _list;
        WatchLibrary(OnDataChanged);
        WatchCatalog(() =>
        {
            _renderedCollection = null;
            _allModels.Clear();
            _reciterTileCache.Clear();
            _shownReciterKeys.Clear();
            OnDataChanged();
        });
        WatchPlayback(() =>
        {
            if (IsPageVisible) RefreshRealized();
            else _playbackDirty = true;
        });
        OnDispose(() =>
        {
            CancelVisibleProbes();
            _visibleCts.Dispose();
        });
    }

    private CollectionInfo? Collection => Services.UserLibrary.Collection(_id);

    public override string Title => Collection?.Title ?? L.T("Collection");

    public override string? SearchPrompt => _isFavorites ? L.T("Search favorites") : L.T("Filter in collection");

    public override void OnShown()
    {
        if (_visibleCts.IsCancellationRequested)
        {
            _visibleCts.Dispose();
            _visibleCts = new CancellationTokenSource();
        }
        if (_dirty)
        {
            _dirty = false;
            _playbackDirty = false;
            RebuildAll();
        }
        else if (_playbackDirty)
        {
            _playbackDirty = false;
            RefreshRealized();
        }
    }

    public override void OnHidden()
    {
        CancelVisibleProbes();
    }

    private void CancelVisibleProbes()
    {
        try { _visibleCts.Cancel(); } catch (ObjectDisposedException) { }
    }

    private void OnDataChanged()
    {
        if (IsPageVisible) _list.KeepScrollPosition(RebuildAll);
        else _dirty = true;
    }

    protected override void OnQueryChanged()
    {
        if (Collection is { } collection) ApplyFilter(collection);
    }

    private void OnDragCompleted(ListViewBase sender, DragItemsCompletedEventArgs e)
    {
        if (e.DropResult != DataPackageOperation.Move || !CanReorder || Collection is not { } collection) return;
        var entries = CollectionOrder.Display(collection.Items, collection.IsFavorites);
        var order = entries.Select(i => SurahRow.RowKey(i.Recording)).ToList();
        var now = _shown.Select(m => m.Key).ToList();
        var first = Enumerable.Range(0, now.Count).FirstOrDefault(k => k >= order.Count || order[k] != now[k], -1);
        if (first < 0 || first + 1 >= order.Count || now.Count != order.Count) return;
        var movedDown = now[first] == order[first + 1];
        var from = movedDown ? first : order.IndexOf(now[first]);
        var to = movedDown ? now.IndexOf(order[first]) : first;
        Services.UserLibrary.MoveDisplayedItem(_id, entries[from].Recording, entries[to].Recording);
        _list.RefreshDividers();
    }

    private void RebuildAll()
    {
        // A star may have changed in another collection. Only its visible
        // controls need refreshing when this collection is unchanged.
        if (_renderedCollection != null && ReferenceEquals(Collection, _renderedCollection))
        {
            RefreshRealized();
            return;
        }
        _renderedCollection = Collection;
        var previous = _allModels.ToDictionary(m => m.Key);
        _allModels.Clear();
        if (Collection is not { } collection)
        {
            _heroHost.Content = null;
            _recitersHost.Content = null;
            _recitersHost.Visibility = Visibility.Collapsed;
            _recitationsSectionHost.Content = null;
            _tableHeaderCard.Visibility = Visibility.Collapsed;
            _footer.Visibility = Visibility.Collapsed;
            _shown.Clear();
            _emptyHost.Content = V.StateMessage(Glyph.Folder, L.T("This collection no longer exists"));
            return;
        }

        AutomationProperties.SetName(_list, collection.Title);
        var items = CollectionOrder.Display(collection.Items, collection.IsFavorites).ToList();
        var playable = items.Select(i => Services.Catalog.Item(i.Recording)).OfType<QueueItem>().ToList();
        _heroHost.Content = Hero(collection, playable);

        if (items.Count == 0 && collection.Reciters.Count == 0)
        {
            _emptyHost.Content = collection.IsFavorites
                ? V.StateMessage(Glyph.StarOutline, L.T("No favorites yet"), L.T("Use the star on any surah or reciter."))
                : V.StateMessage(Glyph.List, L.T("This collection is empty"), L.T("Use ⋯ on any surah and choose Add to Collection."));
            _recitersHost.Content = null;
            _recitersHost.Visibility = Visibility.Collapsed;
            _recitationsSectionHost.Content = null;
            _tableHeaderCard.Visibility = Visibility.Collapsed;
            _footer.Visibility = Visibility.Collapsed;
            _shown.Clear();
            return;
        }
        _emptyHost.Content = null;

        var catalog = Services.Catalog;
        foreach (var entry in items)
        {
            var recording = entry.Recording;
            var addedText = collection.IsFavorites ? Text.Added(entry.AddedAtMs) : null;
            if (previous.TryGetValue(SurahRow.RowKey(recording), out var existing) &&
                existing.Recording == recording && existing.TrailingText == addedText)
            {
                _allModels.Add(existing);
                continue;
            }
            var chapter = catalog.Chapter(recording.ChapterId);
            var item = catalog.Item(recording);
            Action? play = item == null ? null : () => PlayFrom(recording);
            _allModels.Add(new SurahRowModel(
                recording,
                chapter?.DisplayName ?? L.F("Surah {0}", recording.ChapterId),
                chapter?.SecondaryName,
                item?.AudioUrl,
                play,
                detailText: null,
                createDetail: null,
                menu: menuItems =>
                {
                    Menus.Recording(menuItems, recording, play, _id);
                    var current = Collection;
                    var order = current == null ? [] : CollectionOrder.Display(current.Items, current.IsFavorites).Select(i => i.Recording).ToList();
                    var index = order.FindIndex(r => r.SameTrack(recording));
                    menuItems.Add(new MenuFlyoutSeparator());
                    menuItems.Add(V.Item(L.T("Move Up"), () => Services.UserLibrary.MoveDisplayedItem(_id, recording, order[index - 1]), index > 0));
                    menuItems.Add(V.Item(L.T("Move Down"), () => Services.UserLibrary.MoveDisplayedItem(_id, recording, order[index + 1]), index >= 0 && index < order.Count - 1));
                },
                linksToRecording: true,
                trailingText: addedText,
                collectionColumns: true,
                showReciter: true));
        }

        _recitationsSectionHost.Content = collection.IsFavorites && items.Count > 0
            ? V.Section(L.T("Recitations"), L.Number(items.Count))
            : null;
        _recitationsSectionHost.Visibility = _recitationsSectionHost.Content != null ? Visibility.Visible : Visibility.Collapsed;

        ApplyFilter(collection);
    }

    private bool CanReorder => string.IsNullOrWhiteSpace(Query);

    private void ApplyFilter(CollectionInfo collection)
    {
        var trimmed = Query.Trim();
        var queryKey = trimmed.Length > 0 ? Text.SearchKey(trimmed) : "";
        int? parsedId = queryKey.Length > 0 && int.TryParse(queryKey, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;

        var reciters = collection.Reciters.Reverse().Where(r => Matches(r, queryKey)).ToList();
        if (reciters.Count > 0)
        {
            var sameKeys = reciters.Count == _shownReciterKeys.Count;
            if (sameKeys)
            {
                for (var i = 0; i < reciters.Count; i++)
                {
                    var key = (reciters[i].Provider, reciters[i].ReciterId);
                    if (_shownReciterKeys[i] != key) { sameKeys = false; break; }
                }
            }
            if (!sameKeys || _recitersHost.Content == null)
            {
                _shownReciterKeys.Clear();
                _recitersGrid.Children.Clear();
                _recitersGrid.RowDefinitions.Clear();
                _recitersCount.Text = L.Number(reciters.Count);
                for (var i = 0; i < reciters.Count; i++)
                {
                    var r = reciters[i];
                    var key = (r.Provider, r.ReciterId);
                    _shownReciterKeys.Add(key);
                    if (i % 2 == 0) _recitersGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    if (!_reciterTileCache.TryGetValue(key, out var tile))
                        _reciterTileCache[key] = tile = FavoriteReciterTile(r);
                    _recitersGrid.Add(tile.At(i % 2, i / 2));
                }
                _recitersHost.Content = _recitersPanel;
            }
            _recitersHost.Visibility = Visibility.Visible;
        }
        else
        {
            _shownReciterKeys.Clear();
            _recitersGrid.Children.Clear();
            _recitersGrid.RowDefinitions.Clear();
            _recitersHost.Content = null;
            _recitersHost.Visibility = Visibility.Collapsed;
        }

        if (_allModels.Count == 0)
        {
            _shown.Clear();
            _tableHeaderCard.Visibility = Visibility.Collapsed;
            _footer.Visibility = Visibility.Collapsed;
            if (reciters.Count == 0 && trimmed.Length > 0)
            {
                var noMatch = V.Secondary(L.F("No favorite matches “{0}”", Query));
                noMatch.HorizontalAlignment = HorizontalAlignment.Center;
                noMatch.Margin = new Thickness(0, 34, 0, 34);
                _emptyHost.Content = noMatch;
            }
            else if (collection.Items.Count > 0 || collection.Reciters.Count > 0)
            {
                _emptyHost.Content = null;
            }
            return;
        }

        _emptyHost.Content = null;
        _list.CanDragItems = _list.CanReorderItems = _list.AllowDrop = CanReorder;

        var filtered = queryKey.Length == 0
            ? _allModels
            : _allModels.Where(m => Services.Catalog.MatchesKey(m.Recording, queryKey, parsedId)).ToList();

        _list.UpdateRows(_shown, filtered);
        foreach (var row in _list.RealizedRows.OfType<VirtualSurahRow>())
        {
            row.SetReorderable(CanReorder);
            row.Refresh();
        }

        _noMatch.Text = L.F("No recitation matches “{0}”", Query);
        _tableHeaderCard.Visibility = filtered.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        _footer.Visibility = Visibility.Visible;
    }

    private void RefreshRealized()
    {
        foreach (var row in _list.RealizedRows)
            if (row is VirtualSurahRow surahRow) surahRow.Refresh();
    }

    private UIElement Hero(CollectionInfo collection, List<QueueItem> playable)
    {
        var tile = collection.IsFavorites
            ? V.OrnamentTile(V.Icon(Glyph.Star, 40, "AccentIcon"), favorites: true)
            : V.OrnamentTile(V.Icon(Glyph.List, 40, "AccentIcon"));
        var reciterCount = collection.Items.Select(i => (i.Recording.Provider, i.Recording.ReciterId)).Distinct().Count();
        var metadata = L.N(collection.Items.Count, "{0} recitation", "{0} recitations") + " · " + L.N(reciterCount, "{0} reciter", "{0} reciters");
        if (!collection.IsFavorites && collection.UpdatedAtMs > 0) metadata += " · " + Text.Updated(collection.UpdatedAtMs);

        var playAll = V.Button(L.T("Play All"), Glyph.Play, () => Services.NowPlaying.Play(playable), accent: true);
        var shuffle = V.Button(L.T("Shuffle"), Glyph.Shuffle, () => Services.NowPlaying.Shuffle(playable));
        playAll.IsEnabled = shuffle.IsEnabled = playable.Count > 0;
        var actions = V.HStack(8, playAll, shuffle);
        if (!collection.IsFavorites)
        {
            var more = V.MoreButton(V.Menu(items =>
            {
                items.Add(V.Item(L.T("Rename…"), () => Services.Router.Rename(collection)));
                items.Add(V.Item(L.T("Delete…"), () => Services.Router.Delete(collection)));
            }), L.T("Rename or delete this collection"));
            actions.Children.Add(more);
        }
        actions.Margin = new Thickness(0, 5, 0, 0);

        var name = V.Text(collection.Title, 28, semibold: true);

        AutomationProperties.SetHeadingLevel(name, AutomationHeadingLevel.Level1);
        var text = V.VStack(9, V.Text(collection.IsFavorites ? L.T("Pinned collection").ToUpper(CultureInfo.CurrentCulture) : L.T("Collection").ToUpper(CultureInfo.CurrentCulture), 11, "KickerText"),
            name, V.Secondary(metadata, 12.5), actions);
        text.VerticalAlignment = VerticalAlignment.Bottom;
        text.Margin = new Thickness(0, 0, 0, 4);
        var hero = V.Columns(20, "auto", "*");
        hero.Add(tile.At(0), text.At(1));
        return hero;
    }

    private void PlayFrom(Recording recording)
    {
        if (Collection is not { } collection) return;
        var items = CollectionOrder.Display(collection.Items, collection.IsFavorites);
        var playable = items.Select(i => Services.Catalog.Item(i.Recording)).OfType<QueueItem>().ToList();
        var start = playable.FindIndex(i => i.Recording.SameTrack(recording));
        if (start >= 0) Services.NowPlaying.Play(playable, start);
    }

    /// <summary>A favorite reciter: opens their page, and the star removes them. One that left the catalog keeps its saved name.</summary>
    private static FrameworkElement FavoriteReciterTile(FavoriteReciterInfo favorite)
    {
        var catalog = Services.Catalog;
        var reciter = catalog.Reciter(favorite);
        var name = reciter?.DisplayName ?? favorite.DisplayName;
        var text = V.VStack(3, V.Text(name, 13, semibold: true));
        if (reciter != null)
        {
            if (reciter.SecondaryName != null) text.Children.Add(V.Arabic(reciter.SecondaryName, 13));
            text.Children.Add(V.Secondary(catalog.Styles(reciter), 11));
        }
        else
        {
            text.Children.Add(V.Secondary(L.T("Unavailable"), 11));
        }
        text.VerticalAlignment = VerticalAlignment.Center;
        var artwork = reciter?.ArtworkName ?? favorite.TileArtwork;
        var content = V.Columns(12, 48, "*");
        content.Add(V.ReciterTile(artwork, 20, 48, 8).At(0), text.At(1));
        content.Margin = new Thickness(0, 0, 36, 0);

        var card = new Button { Style = V.Style("CardButton"), Padding = new Thickness(10), Content = content, IsEnabled = reciter != null };
        card.Named(reciter == null ? L.F("{0}, unavailable", name) : reciter.SecondaryName == null ? name : $"{name}, {reciter.SecondaryName}");
        if (reciter != null) card.Click += (_, _) => Services.Router.OpenReciter(reciter);
        var star = V.IconButton(Glyph.Star, L.T("Remove from Favorites"), () => Services.UserLibrary.RemoveFavoriteReciter(favorite), 28, 12);
        ((FontIcon)star.Content).Style = V.Style("AccentIcon");
        AutomationProperties.SetName(star, L.F("Remove {0} from Favorites", name));
        star.HorizontalAlignment = HorizontalAlignment.Right;
        star.Margin = new Thickness(0, 0, 8, 0);
        var tile = new Grid();
        tile.Add(card, star);
        return tile;
    }

    private static bool Matches(FavoriteReciterInfo favorite, string queryKey) =>
        queryKey.Length == 0 ||
        (Services.Catalog.Reciter(favorite) is { } reciter
            ? reciter.NameKey.MatchesKey(queryKey) || reciter.ArabicKey.MatchesKey(queryKey)
            : Text.SearchKey(favorite.Name).MatchesKey(queryKey) || (favorite.ArabicName != null && Text.SearchKey(favorite.ArabicName).MatchesKey(queryKey)));
}

/// <summary>
/// Settings › General: the app theme and accent colour, applied at once and kept across launches,
/// and the interface language, which applies when Tilawa next opens.
/// </summary>
public sealed partial class SettingsPage : PageView
{
    private static readonly string? LaunchedLanguage = Services.Preferences.Language;
    private static readonly string?[] Languages = [null, "en", "ar"];
    private static readonly SolidColorBrush GreenLightBrush = new(ThemeService.Swatch(AccentChoice.Green, ElementTheme.Light));
    private static readonly SolidColorBrush GreenDarkBrush = new(ThemeService.Swatch(AccentChoice.Green, ElementTheme.Dark));
    private static readonly SolidColorBrush GoldLightBrush = new(ThemeService.Swatch(AccentChoice.Gold, ElementTheme.Light));
    private static readonly SolidColorBrush GoldDarkBrush = new(ThemeService.Swatch(AccentChoice.Gold, ElementTheme.Dark));
    private readonly SolidColorBrush _systemSwatchBrush = new();
    private readonly List<(AccentChoice Choice, Ellipse Swatch)> _swatches = [];
    private readonly TextBlock? _updateDescription;
    private readonly Button? _updateAction;

    public SettingsPage()
    {
        var preferences = Services.Preferences;
        var theme = new ComboBox { MinWidth = 200, ItemsSource = new[] { L.T("System"), L.T("Light"), L.T("Dark") } };
        theme.SelectedIndex = (int)preferences.Appearance;
        theme.SelectionChanged += (_, _) =>
        {
            if (theme.SelectedIndex >= 0) preferences.Appearance = (AppearanceChoice)theme.SelectedIndex;
        };
        AutomationProperties.SetName(theme, L.T("App theme"));

        var accents = new RadioButtons { MaxColumns = 3 };
        foreach (var choice in Enum.GetValues<AccentChoice>())
        {
            var swatch = new Ellipse { Width = 16, Height = 16 };
            _swatches.Add((choice, swatch));
            var name = choice switch { AccentChoice.Green => L.T("Green"), AccentChoice.Gold => L.T("Gold"), _ => L.T("System") };
            accents.Items.Add(new RadioButton
            {
                Content = V.HStack(8, swatch, new TextBlock { Text = name }),
                MinWidth = 96,
            }.Named(L.F("{0} accent", name)));

        }
        accents.SelectedIndex = (int)preferences.Accent;
        accents.SelectionChanged += (_, _) =>
        {
            if (accents.SelectedIndex >= 0) preferences.Accent = (AccentChoice)accents.SelectedIndex;
        };
        AutomationProperties.SetName(accents, L.T("Accent color"));

        // Each language is named in itself.
        var language = new ComboBox { MinWidth = 200, ItemsSource = new[] { L.T("System"), "English", "العربية" } };
        language.SelectedIndex = Array.IndexOf(Languages, preferences.Language);
        AutomationProperties.SetName(language, L.T("Language"));
        var restart = new InfoBar
        {
            Message = L.T("Tilawa changes language when it opens again."),
            IsClosable = false,
            ActionButton = new Button { Content = L.T("Restart Now") },
        };
        ((Button)restart.ActionButton).Click += (_, _) =>
        {
            Services.SaveBeforeExit();
            // Restart returns only when it fails.
            Microsoft.Windows.AppLifecycle.AppInstance.Restart("");
            Shell.TrayIcon.Show();
        };
        language.SelectionChanged += (_, _) =>
        {
            if (language.SelectedIndex < 0) return;
            preferences.Language = Languages[language.SelectedIndex];
            restart.IsOpen = preferences.Language != LaunchedLanguage;
        };

        // Velopack Setup.exe installs and Microsoft Store builds expose update controls.
        UIElement? updatesHeading = null, autoUpdates = null, checkUpdates = null;
        if (Services.Updates.IsAvailable)
        {
            var auto = new ToggleSwitch { IsOn = preferences.AutoCheckUpdates };
            auto.Toggled += (_, _) => preferences.AutoCheckUpdates = auto.IsOn;
            AutomationProperties.SetName(auto, L.T("Check for updates automatically"));

            _updateAction = new Button();
            _updateAction.Click += (_, _) =>
            {
                var updates = Services.Updates;
                if (updates.State is UpdateState.Available or UpdateState.ReadyToRestart) _ = updates.ApplyUpdateAsync();
                else _ = updates.CheckAsync(userInitiated: true, Services.ShutdownToken);
            };
            updatesHeading = Spaced(V.Section(L.T("Updates")), 16);
            autoUpdates = SettingRow("\uE895", L.T("Check for updates automatically"),
                L.T("Check on launch and show a banner when a new version is ready."), auto);
            checkUpdates = SettingRow("\uE777", L.T("App updates"), "", _updateAction, out _updateDescription);
        }

        // Only a build that can send reports offers the choice.
        UIElement? privacy = null, sharing = null;
        if (Diagnostics.IsAvailable)
        {
            var share = new ToggleSwitch { IsOn = preferences.ShareDiagnostics == true };
            share.Toggled += (_, _) => preferences.ShareDiagnostics = share.IsOn;
            AutomationProperties.SetName(share, L.T("Share crash reports"));
            privacy = Spaced(V.Section(L.T("Privacy")), 16);
            sharing = SettingRow("\uE9D9", L.T("Share crash reports"),
                L.T("Crash reports and anonymous launch counts, with your Windows version. Never what you listen to or search for."), share);
        }

        var page = V.VStack(8,
            V.Heading(L.T("Settings"), out _),
            Spaced(V.Section(L.T("Appearance")), 16),
            SettingRow("", L.T("App theme"), L.T("System follows your Windows setting. Light and Dark apply at once."), theme),
            SettingRow("", L.T("Accent color"), L.T("Buttons, the selected item and the player. System uses your Windows accent."), accents),
            Spaced(V.Section(L.T("Language")), 16),
            SettingRow("\uF2B7", L.T("Language"), L.T("System follows your Windows display language."), language),
            restart,
            updatesHeading,
            autoUpdates,
            checkUpdates,
            privacy,
            sharing);
        Content = V.Scroller(page, new Thickness(32, 24, 32, 32));

        ActualThemeChanged += (_, _) => UpdateSwatches();
        Watch(h => ThemeService.SystemColorsChanged += h, h => ThemeService.SystemColorsChanged -= h, UpdateSwatches);
        if (Services.Updates.IsAvailable)
        {
            Watch(h => Services.Updates.Changed += h, h => Services.Updates.Changed -= h, UpdateStatusRow);
            UpdateStatusRow();
        }
        UpdateSwatches();
    }

    private void UpdateStatusRow()
    {
        if (_updateDescription == null || _updateAction == null) return;
        var updates = Services.Updates;
        var version = updates.CurrentVersion is { Length: > 0 } v ? L.F("Version {0}", v) : L.T("Installed package");
        _updateDescription.Text = updates.StatusMessage ?? version;
        _updateAction.IsEnabled = updates.State is not (UpdateState.Checking or UpdateState.Downloading);
        _updateAction.Content = updates.State switch
        {
            UpdateState.Checking => L.T("Checking…"),
            UpdateState.Downloading => L.T("Downloading…"),
            UpdateState.ReadyToRestart => L.T("Restart Now"),
            UpdateState.Available => L.T("Install update"),
            _ => L.T("Check for updates"),
        };
        AutomationProperties.SetName(_updateAction, _updateAction.Content?.ToString() ?? L.T("Check for updates"));
    }

    private void UpdateSwatches()
    {
        var dark = ActualTheme == ElementTheme.Dark;
        foreach (var (choice, swatch) in _swatches)
        {
            SolidColorBrush brush;
            if (choice == AccentChoice.Green) brush = dark ? GreenDarkBrush : GreenLightBrush;
            else if (choice == AccentChoice.Gold) brush = dark ? GoldDarkBrush : GoldLightBrush;
            else
            {
                var color = ThemeService.Swatch(choice, ActualTheme);
                if (_systemSwatchBrush.Color != color) _systemSwatchBrush.Color = color;
                brush = _systemSwatchBrush;
            }
            if (!ReferenceEquals(swatch.Fill, brush)) swatch.Fill = brush;
        }
    }

    public override string Title => L.T("Settings");

    private static T Spaced<T>(T element, double top) where T : FrameworkElement
    {
        element.Margin = new Thickness(0, top, 0, 4);
        return element;
    }

    /// <summary>A Windows settings card: icon, title and description, then the control.</summary>
    private static UIElement SettingRow(string glyph, string title, string description, FrameworkElement control) =>
        SettingRow(glyph, title, description, control, out _);

    private static UIElement SettingRow(string glyph, string title, string description, FrameworkElement control, out TextBlock descriptionBlock)
    {
        var grid = V.Columns(16, "auto", "*", "auto");
        grid.Padding = new Thickness(16, 12, 16, 12);
        grid.MinHeight = 68;
        var icon = V.Icon(glyph, 18);
        icon.VerticalAlignment = VerticalAlignment.Center;
        descriptionBlock = V.Secondary(description);
        var text = V.VStack(2, V.Text(title, 14), descriptionBlock);
        text.VerticalAlignment = VerticalAlignment.Center;
        control.VerticalAlignment = VerticalAlignment.Center;
        grid.Add(icon.At(0), text.At(1), control.At(2));
        return V.Card(grid);
    }
}
