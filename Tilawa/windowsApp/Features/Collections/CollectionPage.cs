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
using Windows.ApplicationModel.DataTransfer;
using TilawaWindows.Components;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;
using TilawaWindows.Platform;
using TilawaWindows.Playback;
using TilawaWindows.Shell;

namespace TilawaWindows.Features.Collections;

/// <summary>
/// Favorites and user collections, natively virtualized and incrementally filtered so
/// typing in search never tears down the hero, reciters, or ListView.
/// </summary>
public sealed partial class CollectionPage : PageView
{
    private readonly string _id;
    private readonly RecordingActions _actions;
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
    private DownloadButton? _download;

    public CollectionPage(string id, RecordingActions actions)
    {
        _id = id;
        _actions = actions;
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
        var headerStack = V.VStack(24, LibraryCatalogNotice(actions.Catalog), _heroHost, _emptyHost, _recitersHost,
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
            (container, root, item, showsDivider) => ((VirtualSurahRow)root).Bind(container, (SurahRowModel)item, actions, showsDivider, _visibleCts.Token, canReorder: CanReorder),
            root => ((VirtualSurahRow)root).Unbind(),
            actions.NowPlaying.TogglePlay,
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
        WatchLibrary(actions.Library, OnDataChanged);
        void NamesChanged()
        {
            _renderedCollection = null;
            _allModels.Clear();
            _reciterTileCache.Clear();
            _shownReciterKeys.Clear();
            OnDataChanged();
        }
        WatchCatalog(actions.Catalog, NamesChanged);
        WatchImports(actions.Imports, NamesChanged);
        WatchPlayback(actions.NowPlaying, () =>
        {
            if (IsPageVisible) RefreshRealized();
            else _playbackDirty = true;
        });
        WatchDownloads(actions.Downloads, () =>
        {
            _download?.Refresh();
            if (IsPageVisible) RefreshRealized();
            else _playbackDirty = true;
        });
        OnDispose(() =>
        {
            CancelVisibleProbes();
            _visibleCts.Dispose();
        });
    }

    private CollectionInfo? Collection => _actions.Library.Collection(_id);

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
        var order = entries.Select(i => SurahRowModel.RowKey(i.Recording)).ToList();
        var now = _shown.Select(m => m.Key).ToList();
        var first = Enumerable.Range(0, now.Count).FirstOrDefault(k => k >= order.Count || order[k] != now[k], -1);
        if (first < 0 || first + 1 >= order.Count || now.Count != order.Count) return;
        var movedDown = now[first] == order[first + 1];
        var from = movedDown ? first : order.IndexOf(now[first]);
        var to = movedDown ? now.IndexOf(order[first]) : first;
        _actions.Library.MoveDisplayedItem(_id, entries[from].Recording, entries[to].Recording);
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
        var playable = items.Select(i => _actions.Catalog.Item(i.Recording)).OfType<QueueItem>().ToList();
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

        var catalog = _actions.Catalog;
        foreach (var entry in items)
        {
            var recording = entry.Recording;
            var addedText = collection.IsFavorites ? Text.Added(entry.AddedAtMs) : null;
            if (previous.TryGetValue(SurahRowModel.RowKey(recording), out var existing) &&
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
                catalog.Title(recording),
                chapter?.SecondaryName,
                item?.AudioUrl,
                play,
                detailText: null,
                createDetail: null,
                menu: menuItems =>
                {
                    _actions.Menu(menuItems, recording, play, _id);
                    var current = Collection;
                    var order = current == null ? [] : CollectionOrder.Display(current.Items, current.IsFavorites).Select(i => i.Recording).ToList();
                    var index = order.FindIndex(r => r.SameTrack(recording));
                    menuItems.Add(new MenuFlyoutSeparator());
                    menuItems.Add(V.Item(L.T("Move Up"), () => _actions.Library.MoveDisplayedItem(_id, recording, order[index - 1]), index > 0));
                    menuItems.Add(V.Item(L.T("Move Down"), () => _actions.Library.MoveDisplayedItem(_id, recording, order[index + 1]), index >= 0 && index < order.Count - 1));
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
                        _reciterTileCache[key] = tile = FavoriteReciterTile.Create(r, _actions);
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
            : _allModels.Where(m => _actions.Catalog.MatchesKey(m.Recording, queryKey, parsedId)).ToList();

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

        var playAll = V.Button(L.T("Play All"), Glyph.Play, () => _actions.NowPlaying.Play(playable), accent: true);
        playAll.IsEnabled = playable.Count > 0;
        // Only what the catalog lists can be saved: an import is a file already.
        var surahs = playable.Where(i => !i.Recording.IsImport).ToList();
        var unavailable = collection.Items.Count(i => !i.Recording.IsImport && _actions.Catalog.Item(i.Recording) == null);
        _download = surahs.Count == 0 ? null
            : new DownloadButton(_actions, L.T("Download this collection"), () => collection.Title, () => surahs, () => unavailable);
        var actions = V.HStack(8, playAll, _download);
        if (!collection.IsFavorites)
        {
            var more = V.MoreButton(V.Menu(items =>
            {
                items.Add(V.Item(L.T("Rename…"), () => _actions.Router.Rename(collection)));
                items.Add(V.Item(L.T("Delete…"), () => _actions.Router.Delete(collection)));
            }), L.T("Rename or delete this collection"));
            actions.Children.Add(more);
        }
        actions.Margin = new Thickness(0, 5, 0, 0);

        var name = V.Text(collection.Title, 28, semibold: true);

        AutomationProperties.SetHeadingLevel(name, AutomationHeadingLevel.Level1);
        var text = V.VStack(9, name, V.Secondary(metadata, 12.5), actions);
        if (!collection.IsFavorites) text.Children.Insert(0, V.Text(L.T("Collection").ToUpper(CultureInfo.CurrentCulture), 11, "KickerText"));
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
        var playable = items.Select(i => _actions.Catalog.Item(i.Recording)).OfType<QueueItem>().ToList();
        var start = playable.FindIndex(i => i.Recording.SameTrack(recording));
        if (start >= 0) _actions.NowPlaying.Play(playable, start);
    }

    private bool Matches(FavoriteReciterInfo favorite, string queryKey) =>
        queryKey.Length == 0 ||
        (_actions.Catalog.Reciter(favorite) is { } reciter
            ? reciter.NameKey.MatchesKey(queryKey) || reciter.ArabicKey.MatchesKey(queryKey)
            : Text.SearchKey(favorite.Name).MatchesKey(queryKey) || (favorite.ArabicName != null && Text.SearchKey(favorite.ArabicName).MatchesKey(queryKey)));
}
