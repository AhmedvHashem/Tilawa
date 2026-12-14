using System.Globalization;
using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

internal sealed partial class MainWindow
{
    private sealed record HistoryRowItem(
        Session Session,
        Track? Track,
        string? GroupHeading,
        bool IsFirstGroup,
        bool IsFirstInGroup,
        bool IsLastInGroup);

    private sealed record CollectionRowItem(
        string CollectionId,
        bool Reorderable,
        SavedTrack Item,
        int DisplayRowIndex,
        Track? Track,
        Track[] Queue,
        int PlayableIndex,
        string? AddedText,
        bool IsFirst,
        bool IsLast);

    private Guid? continueIdentity;
    private Gtk.Label? continuePosition;
    private Gtk.Button? continueResume;
    private Gtk.Label? activeContinuePosition;
    private Gtk.Button? activeContinueResume;
    private Collection? renderedCollection;

    // Persistent virtualized History view widgets.
    private bool historyViewBuilt;
    private bool historyDirty = true;
    private string? lastHistoryQuery;
    private readonly Gtk.Box historyHeaderRoot = Vertical(18);
    private readonly Gtk.Box historyOfflineSlot = Vertical();
    private readonly Gtk.Box historyEmptySlot = Vertical();
    private Gtk.Label? historyCountLabel;
    private Gtk.StringList? historyModel;
    private Gtk.SingleSelection? historySelection;
    private Gtk.ListView? historyListView;
    private HistoryRowItem[] historyItems = [];
    private readonly Dictionary<nint, HistoryRowHolder> realizedHistoryRows = [];
    private readonly Stack<HistoryRowHolder> historyRowPool = [];
    private Gtk.ListItem? boundHistoryHeaderItem;

    // Persistent virtualized Collection view widgets.
    private bool collectionViewBuilt;
    private bool collectionDirty = true;
    private (string Id, string Query)? lastCollectionState;
    private readonly Gtk.Box collectionHeaderRoot = Vertical(18);
    private CollectionColumns? collectionColumns;
    private Gtk.StringList? collectionModel;
    private Gtk.SingleSelection? collectionSelection;
    private Gtk.ListView? collectionListView;
    private int collectionFillVersion;
    private CollectionRowItem[] collectionItems = [];
    private readonly Dictionary<nint, CollectionRowHolder> realizedCollectionRows = [];
    private readonly Stack<CollectionRowHolder> collectionRowPool = [];
    private Gtk.ListItem? boundCollectionHeaderItem;

    private void EnsureHistoryView()
    {
        if (historyViewBuilt) return;
        historyViewBuilt = true;

        historyHost.SetPolicy(Gtk.PolicyType.Never, Gtk.PolicyType.Automatic);
        historyHost.Vexpand = true;

        historyHeaderRoot.Append(Label(L.T("History"), "title-1"));
        historyOfflineSlot.Visible = false;
        historyHeaderRoot.Append(historyOfflineSlot);
        continueSlot.Visible = false;
        historyHeaderRoot.Append(continueSlot);

        var section = Horizontal(9);
        var heading = Label(L.T("Recently Listened"), "title-3");
        heading.Hexpand = true;
        historyCountLabel = Label("", "dimmed");
        section.Append(heading);
        section.Append(historyCountLabel);
        historyHeaderRoot.Append(section);

        historyEmptySlot.Visible = false;
        historyHeaderRoot.Append(historyEmptySlot);

        historyModel = Gtk.StringList.New(["__header__"]);
        historySelection = Gtk.SingleSelection.New(historyModel);
        historySelection.Autoselect = false;
        historySelection.CanUnselect = true;

        var weakMain = new WeakReference<MainWindow>(this);
        var factory = Gtk.SignalListItemFactory.New();
        factory.OnSetup += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item) return;
            item.Activatable = false;
            item.Selectable = false;
            item.Focusable = false;
        };
        factory.OnBind += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item || !weakMain.TryGetTarget(out var main)) return;
            if (item.GetItem() is not Gtk.StringObject keyObj) return;
            var key = keyObj.GetString();
            var handle = item.Handle.DangerousGetHandle();
            if (key == "__header__")
            {
                item.Activatable = false;
                item.Selectable = false;
                item.Focusable = false;
                if (main.realizedHistoryRows.Remove(handle, out var oldHolder))
                {
                    oldHolder.Unbind();
                    main.historyRowPool.Push(oldHolder);
                }
                if (main.boundHistoryHeaderItem != null && !ReferenceEquals(main.boundHistoryHeaderItem, item))
                    main.boundHistoryHeaderItem.Child = null;
                main.boundHistoryHeaderItem = item;
                item.Child = main.historyHeaderRoot;
                return;
            }

            if (!int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var rowIndex)
                || (uint)rowIndex >= (uint)main.historyItems.Length)
                return;

            var rowItem = main.historyItems[rowIndex];
            item.Activatable = rowItem.Track != null;
            item.Selectable = true;
            item.Focusable = true;
            if (ReferenceEquals(main.boundHistoryHeaderItem, item))
            {
                main.boundHistoryHeaderItem = null;
                item.Child = null;
            }
            if (!main.realizedHistoryRows.TryGetValue(handle, out var holder))
            {
                holder = main.historyRowPool.Count > 0 ? main.historyRowPool.Pop() : new HistoryRowHolder(main);
                main.realizedHistoryRows[handle] = holder;
            }
            if (!ReferenceEquals(item.Child, holder.Root)) item.Child = holder.Root;
            holder.Bind(rowItem);
        };
        factory.OnUnbind += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item || !weakMain.TryGetTarget(out var main)) return;
            if (ReferenceEquals(main.boundHistoryHeaderItem, item))
            {
                main.boundHistoryHeaderItem = null;
                item.Child = null;
                return;
            }
            if (main.realizedHistoryRows.TryGetValue(item.Handle.DangerousGetHandle(), out var holder))
                holder.Unbind();
        };
        factory.OnTeardown += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item || !weakMain.TryGetTarget(out var main)) return;
            if (ReferenceEquals(main.boundHistoryHeaderItem, item)) main.boundHistoryHeaderItem = null;
            if (main.realizedHistoryRows.Remove(item.Handle.DangerousGetHandle(), out var holder))
            {
                holder.Unbind();
                item.Child = null;
                main.historyRowPool.Push(holder);
            }
            else
            {
                item.Child = null;
            }
        };

        historyListView = Gtk.ListView.New(historySelection, factory);
        historyListView.AddCssClass("tilawa-virtual-page");
        historyListView.SingleClickActivate = false;
        historyListView.OnActivate += (_, args) =>
        {
            if (!weakMain.TryGetTarget(out var main)) return;
            if (args.Position == 0 || args.Position - 1 >= (uint)main.historyItems.Length) return;
            var rowItem = main.historyItems[args.Position - 1];
            if (rowItem.Track is { } track) main.Resume(track, rowItem.Session);
        };

        var clamp = Adw.ClampScrollable.New();
        clamp.MaximumSize = 1200;
        clamp.Child = historyListView;
        historyHost.Child = clamp;
    }

    private void ShowHistoryPage(bool keepScroll, double initialScroll = 0)
    {
        EnsureHistoryView();
        clearHistory.Sensitive = library.HasSessions;
        var query = Query;
        if (historyDirty || lastHistoryQuery != query || continueIdentity != playback.Current?.Id)
        {
            SyncHistoryView(keepScroll, initialScroll);
            return;
        }
        if (continueSlot.Visible)
        {
            continueIdentity = playback.Current?.Id;
            continuePosition = activeContinuePosition;
            continueResume = activeContinueResume;
            UpdateContinueClock();
        }
        RefreshHistoryFavorites();
        RefreshHistoryPlayback();
    }

    private void SyncHistoryView(bool keepScroll, double initialScroll = 0)
    {
        EnsureHistoryView();
        historyDirty = false;
        var query = Query;
        lastHistoryQuery = query;
        PopulateOfflineBanner(historyOfflineSlot);

        var (continuing, unfinished) = ContinueTarget();
        continueIdentity = playback.Current?.Id;
        var earlier = library.Sessions.Where(s => s.Recording.Key != continuing?.Key).ToArray();
        var shown = earlier.Where(s => MatchesRecording(s.Recording, query)).ToArray();
        var showContinue = continuing != null && MatchesRecording(continuing, query);

        if (showContinue)
        {
            (activeContinuePosition, activeContinueResume) = RenderContinue(continueSlot, continuing!, unfinished);
            continuePosition = activeContinuePosition;
            continueResume = activeContinueResume;
            UpdateContinueClock();
            continueSlot.Visible = true;
        }
        else
        {
            for (var child = continueSlot.GetFirstChild(); child != null; child = continueSlot.GetFirstChild())
                continueSlot.Remove(child);
            continueSlot.Visible = false;
            continueIdentity = null;
            continuePosition = activeContinuePosition = null;
            continueResume = activeContinueResume = null;
        }

        if (historyCountLabel != null)
            UpdateLabel(historyCountLabel, L.N(shown.Length, "{0} session", "{0} sessions"));

        for (var child = historyEmptySlot.GetFirstChild(); child != null; child = historyEmptySlot.GetFirstChild())
            historyEmptySlot.Remove(child);
        if (shown.Length == 0 && !showContinue)
        {
            historyEmptySlot.Visible = true;
            historyEmptySlot.Append(library.Sessions.Length == 0 && continuing == null
                ? Status("document-open-recent-symbolic", L.T("No Listening History"), L.T("Surahs you listen to and resume positions appear here."),
                    Button(L.T("Browse Reciters"), () => Switch(Reciters)))
                : NoMatches(L.T("No Matching Sessions")));
        }
        else
        {
            historyEmptySlot.Visible = false;
        }

        var items = new List<HistoryRowItem>(shown.Length);
        var groupIndex = 0;
        foreach (var group in shown.GroupBy(s => HistoryGroup(s.PlayedAt)))
        {
            var groupEntries = group.ToArray();
            for (var i = 0; i < groupEntries.Length; i++)
            {
                var session = groupEntries[i];
                items.Add(new HistoryRowItem(
                    session,
                    library.Resolve(session.Recording),
                    i == 0 ? group.Key : null,
                    groupIndex == 0,
                    i == 0,
                    i == groupEntries.Length - 1));
            }
            groupIndex++;
        }

        historyItems = [.. items];
        historyHeaderRoot.MarginBottom = historyItems.Length > 0 ? 18 : 0;
        var keys = new string[historyItems.Length];
        for (var i = 0; i < keys.Length; i++) keys[i] = i.ToString(CultureInfo.InvariantCulture);
        historyModel?.Splice(1, historyModel.GetNItems() - 1, keys);
        clearHistory.Sensitive = library.HasSessions;

        if (!keepScroll && historyHost.Vadjustment is { } adj && Math.Abs(adj.Value - initialScroll) > 0.5)
        {
            var version = ++renderVersion;
            GLib.Functions.IdleAdd(200, () =>
            {
                if (version != renderVersion || destination != History || CurrentRoute != null) return false;
                adj.Value = Math.Clamp(initialScroll, 0, Math.Max(0, adj.Upper - adj.PageSize));
                return false;
            });
        }
    }

    private Gtk.ListBox FavoriteReciterList(IEnumerable<SavedReciter> favorites)
    {
        var weakMain = new WeakReference<MainWindow>(this);
        var reciterList = List(false);
        reciterList.ActivateOnSingleClick = true;
        foreach (var favorite in favorites)
        {
            var reciter = library.Reciter(favorite.Key);
            var row = Row(reciter?.DisplayName ?? favorite.DisplayName,
                reciter == null ? AvailabilityLabel : library.ReciterStyles(reciter.Key));
            row.AddPrefix(Avatar(reciter?.ArtworkName ?? favorite.ArtworkName, 38));
            row.Activatable = reciter != null;
            row.OnActivated += (_, _) =>
            {
                if (reciter != null && weakMain.TryGetTarget(out var main)) main.OpenReciter(reciter.Key);
            };
            var favKey = favorite.Key;
            row.AddSuffix(Icon("starred-symbolic", L.F("Remove from Favorites · {0}", reciter?.DisplayName ?? favorite.DisplayName),
                () => { if (weakMain.TryGetTarget(out var main)) main.ChangeLibrary(() => main.library.RemoveFavorite(favKey)); }));
            reciterList.Append(row);
        }
        return reciterList;
    }

    private void RefreshHistoryFavorites()
    {
        foreach (var holder in realizedHistoryRows.Values)
            holder.RefreshFavorite();
    }

    private void RefreshHistoryPlayback()
    {
        foreach (var holder in realizedHistoryRows.Values)
            holder.RefreshPlayback();
    }

    /// <summary>
    /// The surah to continue: the one in the player, or with the player empty, the newest unfinished session.
    /// </summary>
    private (Recording? Continuing, Session? Unfinished) ContinueTarget()
    {
        var current = playback.Current?.Track.Recording;
        var unfinished = current == null ? library.Sessions.FirstOrDefault(s =>
            library.Resolve(s.Recording) is { } track && library.ResumePosition(s, track) > 0) : null;
        return (current ?? unfinished?.Recording, unfinished);
    }

    /// <summary>Fills <paramref name="slot"/> with the Continue Listening card, for History or Home.</summary>
    private (Gtk.Label Position, Gtk.Button Resume) RenderContinue(Gtk.Box slot, Recording recording, Session? session)
    {
        for (var child = slot.GetFirstChild(); child != null; child = slot.GetFirstChild())
            slot.Remove(child);
        slot.Spacing = 9;
        slot.Append(Label(L.T("Continue Listening"), "title-3"));
        var card = Horizontal(12);
        card.AddCssClass("card");
        var content = Pad(Horizontal(12), 14, 14);
        content.Hexpand = true;
        var details = Vertical(4);
        details.Hexpand = true;
        var titleRow = Horizontal(10);
        titleRow.Append(SurahNames(recording, library.Chapter(recording.ChapterId), editionRow: false, queueRow: false, showCredits: false));
        var track = library.Resolve(recording);
        if (track?.Edition.Timed == true)
        {
            var sync = Label(L.T("Verse Sync"), "tilawa-sync-tag");
            sync.Valign = Gtk.Align.Center;
            titleRow.Append(sync);
        }
        details.Append(titleRow);
        var credits = Horizontal(4);
        credits.Append(ReciterLink(recording));
        credits.Append(Label($"· {library.RiwayahShortName(recording)} ·", "dimmed"));
        credits.Append(EditionLink(recording, library.StyleName(recording), recording.ChapterId));
        details.Append(credits);
        var position = Label("", "dimmed", wrap: true);
        details.Append(position);
        var weakMain = new WeakReference<MainWindow>(this);
        Action? play = track == null ? null : () =>
        {
            if (!weakMain.TryGetTarget(out var main)) return;
            if (main.playback.IsCurrent(recording)) main.playback.Play();
            else if (session != null) main.Resume(track, session);
            else
            {
                var q = main.library.Queue(track.Edition);
                var idx = Array.FindIndex(q, i => i.Chapter.Id == track.Chapter.Id);
                if (idx >= 0) main.playback.PlayTracks(q, idx);
            }
        };
        var resume = Button(L.T("Resume"), () =>
        {
            if (!weakMain.TryGetTarget(out var main)) return;
            if (main.playback.IsCurrent(recording)) main.playback.Toggle();
            else play?.Invoke();
        }, suggested: true);
        resume.Valign = Gtk.Align.Center;
        resume.Sensitive = play != null;
        if (track == null) resume.TooltipText = AvailabilityLabel;
        content.Append(SurahTile(recording.ChapterId, 84));
        content.Append(details);
        content.Append(resume);
        var menu = MenuButton(card, "view-more-symbolic", L.F("Actions for {0}", ChapterName(recording)),
            (model, add) =>
            {
                if (weakMain.TryGetTarget(out var main))
                    main.PopulateRecordingActions(model, add, recording, play);
            });
        content.Append(menu);
        Context(card, menu);
        card.Append(content);
        slot.Append(card);
        if (session != null)
        {
            var stopped = ResumeText(session.Ayah, session.Position, session.Duration, library.Chapter(recording.ChapterId)?.Ayahs ?? 0, stopped: true);
            position.Label_ = track == null ? $"{AvailabilityLabel} · {stopped}" : stopped;
        }
        return (position, resume);
    }

    private void Resume(Track track, Session session)
    {
        if (playback.IsCurrent(track.Recording)) { playback.Play(); return; }
        var tracks = library.Queue(track.Edition);
        playback.PlayTracks(tracks, Array.FindIndex(tracks, item => item.Chapter.Id == track.Chapter.Id),
            library.ResumePosition(session, track));
    }

    private void UpdateContinueClock()
    {
        if ((destination != History && destination != Home) || CurrentRoute != null) return;
        if (continuePosition == null || continueResume == null || playback.Current == null) return;
        UpdateLabel(continuePosition, ResumeText(playback.Ayah, playback.Position, playback.Duration, playback.Current.Track.Chapter.Ayahs));
        continueResume.Label = playback.WantsPlayback ? L.T("Pause") : L.T("Resume");
        continueResume.Sensitive = playback.State != PlaybackState.Failed || playback.Retryable;
    }

    private static string ResumeText(int? ayah, long position, long duration, int total, bool stopped = false)
    {
        var reached = ayah is { } number
            ? L.F("Āyah {0} of {1}", number, total)
            : stopped ? L.F("Stopped at {0}", Names.Time(position)) : Names.Time(position);
        return duration > position ? reached + " · " + L.F("{0} remaining", Names.Time(duration - position)) : reached;
    }

    private static string HistoryGroup(long playedAt)
    {
        var date = Names.LocalDate(playedAt).Date;
        var days = (DateTime.Today - date).Days;
        return days switch
        {
            0 => L.T("Today"),
            1 => L.T("Yesterday"),
            <= 6 => L.T("Last 7 Days"),
            _ => L.Digits(date.ToString("MMMM yyyy"))
        };
    }

    private void EnsureCollectionView()
    {
        if (collectionViewBuilt) return;
        collectionViewBuilt = true;

        collectionHost.SetPolicy(Gtk.PolicyType.Never, Gtk.PolicyType.Automatic);
        collectionHost.Vexpand = true;
        var weakMain = new WeakReference<MainWindow>(this);
        if (collectionHost.Vadjustment is { } vadj)
            vadj.OnValueChanged += (_, _) => { if (weakMain.TryGetTarget(out var main)) main.ScheduleDurationProbe(); };

        collectionColumns = new CollectionColumns(showsAdded: true);
        collectionModel = Gtk.StringList.New(["__header__"]);
        collectionSelection = Gtk.SingleSelection.New(collectionModel);
        collectionSelection.Autoselect = false;
        collectionSelection.CanUnselect = true;

        var factory = Gtk.SignalListItemFactory.New();
        factory.OnSetup += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item) return;
            item.Activatable = false;
            item.Selectable = false;
            item.Focusable = false;
        };
        factory.OnBind += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item || !weakMain.TryGetTarget(out var main)) return;
            if (item.GetItem() is not Gtk.StringObject keyObj) return;
            var key = keyObj.GetString();
            var handle = item.Handle.DangerousGetHandle();
            if (key == "__header__")
            {
                item.Activatable = false;
                item.Selectable = false;
                item.Focusable = false;
                if (main.realizedCollectionRows.Remove(handle, out var oldHolder))
                {
                    oldHolder.Unbind();
                    main.collectionRowPool.Push(oldHolder);
                }
                if (main.boundCollectionHeaderItem != null && !ReferenceEquals(main.boundCollectionHeaderItem, item))
                    main.boundCollectionHeaderItem.Child = null;
                main.boundCollectionHeaderItem = item;
                item.Child = main.collectionHeaderRoot;
                return;
            }

            if (!int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var rowIndex)
                || (uint)rowIndex >= (uint)main.collectionItems.Length)
                return;

            var rowItem = main.collectionItems[rowIndex];
            item.Selectable = true;
            item.Focusable = true;
            if (ReferenceEquals(main.boundCollectionHeaderItem, item))
            {
                main.boundCollectionHeaderItem = null;
                item.Child = null;
            }
            if (!main.realizedCollectionRows.TryGetValue(handle, out var holder))
            {
                holder = main.collectionRowPool.Count > 0 ? main.collectionRowPool.Pop() : new CollectionRowHolder(main, main.collectionColumns!);
                main.realizedCollectionRows[handle] = holder;
            }
            if (!ReferenceEquals(item.Child, holder.Root)) item.Child = holder.Root;
            holder.Bind(rowItem, item);
        };
        factory.OnUnbind += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item || !weakMain.TryGetTarget(out var main)) return;
            if (ReferenceEquals(main.boundCollectionHeaderItem, item))
            {
                main.boundCollectionHeaderItem = null;
                item.Child = null;
                return;
            }
            if (main.realizedCollectionRows.TryGetValue(item.Handle.DangerousGetHandle(), out var holder))
                holder.Unbind();
        };
        factory.OnTeardown += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item || !weakMain.TryGetTarget(out var main)) return;
            if (ReferenceEquals(main.boundCollectionHeaderItem, item)) main.boundCollectionHeaderItem = null;
            if (main.realizedCollectionRows.Remove(item.Handle.DangerousGetHandle(), out var holder))
            {
                holder.Unbind();
                item.Child = null;
                main.collectionRowPool.Push(holder);
            }
            else
            {
                item.Child = null;
            }
        };

        collectionListView = Gtk.ListView.New(collectionSelection, factory);
        collectionListView.AddCssClass("tilawa-virtual-page");
        collectionListView.SingleClickActivate = false;
        collectionListView.OnActivate += (_, args) =>
        {
            if (!weakMain.TryGetTarget(out var main)) return;
            if (args.Position == 0 || args.Position - 1 >= (uint)main.collectionItems.Length) return;
            var rowItem = main.collectionItems[args.Position - 1];
            if (rowItem.Track != null && rowItem.PlayableIndex >= 0)
                main.playback.PlayTracks(rowItem.Queue, rowItem.PlayableIndex);
        };

        var clamp = Adw.ClampScrollable.New();
        clamp.MaximumSize = 1200;
        clamp.Child = collectionListView;
        collectionHost.Child = clamp;
    }

    private void RenderCollectionView(bool keepScroll, double initialScroll = 0)
    {
        EnsureCollectionView();
        var state = (CollectionId, Query);
        if (!collectionDirty && lastCollectionState == state)
        {
            RefreshCollectionPlayback();
            return;
        }
        var updating = keepScroll && lastCollectionState == state;
        var selected = collectionSelection?.GetSelected() ?? uint.MaxValue;
        var selection = updating && selected > 0 && selected <= collectionItems.Length
            ? collectionItems[selected - 1].Item.Recording : null;
        var fill = ++collectionFillVersion;
        collectionDirty = false;
        lastCollectionState = state;
        for (var child = collectionHeaderRoot.GetFirstChild(); child != null; child = collectionHeaderRoot.GetFirstChild())
            collectionHeaderRoot.Remove(child);

        var collection = renderedCollection = library.Collections.FirstOrDefault(c => c.Id == CollectionId);
        if (collection == null)
        {
            collectionHeaderRoot.MarginBottom = 0;
            collectionHeaderRoot.Append(Status("view-list-symbolic", L.T("Collection Unavailable"), L.T("This collection has been removed.")));
            collectionItems = [];
            collectionModel?.Splice(1, collectionModel.GetNItems() - 1, []);
            return;
        }

        PopulateOfflineBanner(collectionHeaderRoot);
        var ordered = collection.IsFavorites ? collection.Items.Reverse() : collection.Items;
        var tracks = ordered.Select(item => library.Resolve(item.Recording)).OfType<Track>().ToArray();
        var details = Vertical(6);
        details.Append(Label(collection.IsFavorites ? L.T("Pinned Collection") : L.T("Collection"), "caption-heading"));
        details.Append(Label(collection.Title, "title-1", wrap: true));

        var reciters = collection.Items.Select(i => i.Recording.Reciter).Distinct().Count();
        details.Append(Label(L.N(collection.Items.Length, "{0} recitation", "{0} recitations") + " · " + L.N(reciters, "{0} reciter", "{0} reciters")
            + (!collection.IsFavorites ? " · " + L.F("Updated {0}", Names.RelativeDate(collection.UpdatedAt)) : ""), "dimmed", wrap: true));

        var actions = PlayActions(tracks);
        details.Append(actions);
        var cover = Gtk.Image.NewFromIconName(collection.IsFavorites ? "starred-symbolic" : "view-list-symbolic");
        cover.PixelSize = 40;
        cover.SetSizeRequest(102, 102);
        cover.Valign = Gtk.Align.Center;
        cover.AddCssClass("tilawa-ornament-tile");
        collectionHeaderRoot.Append(Hero(cover, details));

        var query = Query;
        var favorites = collection.Reciters.Where(saved => library.Reciter(saved.Key) is { } reciter
            ? Names.MatchesPrecomputed(query, reciter.NameKey, reciter.ArabicKey)
            : Names.Matches(query, saved.Name, saved.Arabic ?? "")).ToArray();
        if (favorites.Length > 0)
        {
            collectionHeaderRoot.Append(Section(L.T("Reciters"), L.Number(favorites.Length)));
            collectionHeaderRoot.Append(FavoriteReciterList(favorites));
        }

        var shown = ordered.Where(item => MatchesRecording(item.Recording, query)).ToList();
        if (collection.Items.Length == 0 && collection.Reciters.Length == 0)
        {
            collectionHeaderRoot.MarginBottom = 0;
            collectionHeaderRoot.Append(collection.IsFavorites
                ? Status("non-starred-symbolic", L.T("No Favorites Yet"), L.T("Add a surah or reciter to keep it here."))
                : Status("view-list-symbolic", L.T("This Collection Is Empty"), L.T("Choose Add to Collection from a surah’s actions menu.")));
            collectionItems = [];
            collectionModel?.Splice(1, collectionModel.GetNItems() - 1, []);
            return;
        }
        if (collection.Items.Length == 0)
        {
            collectionHeaderRoot.MarginBottom = 0;
            if (favorites.Length == 0) collectionHeaderRoot.Append(NoMatches(L.T("No Matching Reciters")));
            collectionItems = [];
            collectionModel?.Splice(1, collectionModel.GetNItems() - 1, []);
            return;
        }
        collectionHeaderRoot.Append(Section(L.T("Recitations"), L.Number(shown.Count)));
        if (shown.Count == 0)
        {
            collectionHeaderRoot.MarginBottom = 0;
            if (favorites.Length == 0) collectionHeaderRoot.Append(NoMatches(L.T("No Matching Recitations")));
            collectionItems = [];
            collectionModel?.Splice(1, collectionModel.GetNItems() - 1, []);
            return;
        }

        var playableByKey = new Dictionary<(CatalogKey Edition, int Chapter), (Track Track, int Index)>(tracks.Length);
        for (var i = 0; i < tracks.Length; i++) playableByKey.TryAdd(tracks[i].Recording.Key, (tracks[i], i));

        var reorderable = query.Length == 0;
        var built = new CollectionRowItem[shown.Count];
        for (var i = 0; i < shown.Count; i++)
        {
            var item = shown[i];
            var hasPlayable = playableByKey.TryGetValue(item.Recording.Key, out var playable);
            built[i] = new CollectionRowItem(
                collection.Id,
                reorderable,
                item,
                i,
                hasPlayable ? playable.Track : null,
                tracks,
                hasPlayable ? playable.Index : -1,
                collection.IsFavorites ? Names.RelativeDate(item.AddedAt) : null,
                i == 0,
                i == shown.Count - 1);
        }

        collectionItems = built;
        collectionHeaderRoot.MarginBottom = 18;
        var keys = new string[built.Length];
        for (var i = 0; i < keys.Length; i++) keys[i] = i.ToString(CultureInfo.InvariantCulture);
        if (collectionModel != null && collectionListView != null)
        {
            if (updating)
            {
                // The model stores display positions, not recordings. Keep those
                // positions alive so GTK retains its scroll anchor and focus.
                var count = (int)collectionModel.GetNItems() - 1;
                if (count > built.Length)
                    collectionModel.Splice((uint)built.Length + 1, (uint)(count - built.Length), []);
                else if (count < built.Length)
                    collectionModel.Splice((uint)count + 1, 0, keys[count..]);
                foreach (var holder in realizedCollectionRows.Values)
                    holder.Update(built);
                var index = selection == null ? -1 : Array.FindIndex(built, row => row.Item.Recording.Key == selection.Key);
                if (index >= 0) collectionSelection?.SetSelected((uint)index + 1);
                else collectionSelection?.UnselectAll();
            }
            else if (!keepScroll && initialScroll > 0.5)
                collectionModel.Splice(1, collectionModel.GetNItems() - 1, keys);
            else SpliceScreenfulFirst(collectionListView, collectionModel, 1, keys, () => fill == collectionFillVersion);
        }

        if (!updating)
        {
            collectionSelection?.UnselectAll();
            if (!keepScroll && collectionHost.Vadjustment is { } adj && Math.Abs(adj.Value - initialScroll) > 0.5)
            {
                var version = ++renderVersion;
                var expectedId = collection.Id;
                GLib.Functions.IdleAdd(200, () =>
                {
                    if (version != renderVersion || !IsCollection || CollectionId != expectedId || CurrentRoute != null) return false;
                    adj.Value = Math.Clamp(initialScroll, 0, Math.Max(0, adj.Upper - adj.PageSize));
                    return false;
                });
            }
        }
        ScheduleDurationProbe();
    }

    private void MoveCollectionRecording(string collectionId, Recording from, Recording to) =>
        ChangeLibrary(() => library.MoveRecordingItem(collectionId, from, to));

    private void RefreshCollectionContents()
    {
        var current = library.Collections.FirstOrDefault(c => c.Id == CollectionId);
        if (current != null && renderedCollection is { } previous && previous.Id == current.Id
            && previous.Name == current.Name && previous.UpdatedAt == current.UpdatedAt
            && previous.Items.SequenceEqual(current.Items) && previous.Reciters.SequenceEqual(current.Reciters))
        {
            collectionDirty = false;
            foreach (var holder in realizedCollectionRows.Values) holder.RefreshFavorite();
            return;
        }
        RenderCollectionView(keepScroll: true);
    }

    private void RefreshCollectionPlayback()
    {
        foreach (var holder in realizedCollectionRows.Values)
            holder.RefreshPlayback();
    }

    private void PopulateOfflineBanner(Gtk.Box container)
    {
        for (var child = container.GetFirstChild(); child != null; child = container.GetFirstChild())
        {
            if (container == historyOfflineSlot) container.Remove(child);
            else break;
        }
        if (container == historyOfflineSlot) container.Visible = library.Failure != null;
        if (library.Failure == null) return;
        var banner = Adw.Banner.New(L.T("Offline · The catalog could not be reached"));
        banner.ButtonLabel = L.T("Retry");
        banner.Revealed = true;
        var weakMain = new WeakReference<MainWindow>(this);
        banner.OnButtonClicked += (_, _) => { if (weakMain.TryGetTarget(out var main)) main.Retry(); };
        container.Append(banner);
    }

    private sealed class HistoryRowHolder
    {
        private sealed class RowState
        {
            public required WeakReference<MainWindow> Owner;
            public HistoryRowItem? Item;
        }

        private readonly RowState state;
        private readonly Gtk.Label groupHeading;
        private readonly Gtk.Box cardBox;
        private readonly Gtk.Button favorite;
        private readonly Gtk.Label numberTile;
        private readonly Gtk.Button playButton;
        private readonly LinkOrLabel titleLink;
        private readonly SecondaryNameView secondaryName;
        private readonly LinkOrLabel reciterLink;
        private readonly Gtk.Label riwayahLabel;
        private readonly LinkOrLabel editionLink;
        private readonly Gtk.Label progressTime;
        private readonly Gtk.ProgressBar progressBar;
        private readonly Gtk.Label availabilityLabel;
        private readonly Gtk.Label detailLabel;
        private readonly Gtk.Button removeButton;
        private readonly Gtk.MenuButton menu;

        public Gtk.Box Root { get; } = Vertical(0);

        public HistoryRowHolder(MainWindow owner)
        {
            state = new RowState { Owner = new WeakReference<MainWindow>(owner) };
            var rowState = state;

            groupHeading = Label("", "heading");
            groupHeading.MarginBottom = 8;
            Root.Append(groupHeading);

            cardBox = Vertical(0);
            cardBox.AddCssClass("tilawa-boxed-row");
            var line = Pad(Horizontal(8), 4, 7);

            favorite = Icon("non-starred-symbolic", "", () =>
            {
                if (rowState.Item is { } item && rowState.Owner.TryGetTarget(out var main))
                    main.ChangeLibrary(() => main.library.ToggleFavorite(item.Session.Recording));
            });
            line.Append(favorite);

            numberTile = NumberTile(1);
            playButton = Icon("media-playback-start-symbolic", "", () =>
            {
                if (rowState.Item is not { } item || !rowState.Owner.TryGetTarget(out var main)) return;
                if (main.playback.IsCurrent(item.Session.Recording)) main.playback.Toggle();
                else if (item.Track is { } track) main.Resume(track, item.Session);
            });
            playButton.Valign = Gtk.Align.Fill;
            var transport = Gtk.Overlay.New();
            transport.AddCssClass("tilawa-profile-transport");
            transport.Valign = Gtk.Align.Center;
            transport.Child = numberTile;
            transport.AddOverlay(PlayingBars());
            transport.AddOverlay(playButton);
            line.Append(transport);

            var names = Vertical(1);
            names.Hexpand = true;
            names.Valign = Gtk.Align.Center;

            var titleRow = Horizontal(6);
            titleLink = new LinkOrLabel("heading", "tilawa-row-title");
            titleRow.Append(titleLink.Root);
            secondaryName = new SecondaryNameView();
            titleRow.Append(secondaryName.Widget);
            names.Append(titleRow);

            var credits = Horizontal(4);
            reciterLink = new LinkOrLabel("dimmed");
            credits.Append(reciterLink.Root);
            credits.Append(Label("·", "dimmed"));
            riwayahLabel = Label("", "dimmed");
            credits.Append(riwayahLabel);
            credits.Append(Label("·", "dimmed"));
            editionLink = new LinkOrLabel("heading");
            credits.Append(editionLink.Root);
            names.Append(credits);
            line.Append(names);

            var progress = Vertical(3);
            progress.Valign = Gtk.Align.Center;
            progressTime = Label("");
            progressTime.SetDirection(Gtk.TextDirection.Ltr);
            progressTime.Halign = Gtk.Align.Center;
            progress.Append(progressTime);
            progressBar = Gtk.ProgressBar.New();
            progressBar.SetDirection(Gtk.TextDirection.Ltr);
            progress.Append(progressBar);
            line.Append(progress);

            var data = Vertical(2);
            data.Valign = Gtk.Align.Center;
            availabilityLabel = Label("", "dimmed");
            data.Append(availabilityLabel);
            detailLabel = Label("", "dimmed");
            detailLabel.MaxWidthChars = 24;
            data.Append(detailLabel);
            line.Append(data);

            removeButton = Icon("window-close-symbolic", "", () =>
            {
                if (rowState.Item is { } item && rowState.Owner.TryGetTarget(out var main))
                    main.ChangeLibrary(() => main.library.RemoveSession(item.Session.Recording));
            });
            line.Append(removeButton);

            menu = MenuButton(cardBox, "view-more-symbolic", "", (model, add) =>
            {
                if (rowState.Item is not { } item || !rowState.Owner.TryGetTarget(out var main)) return;
                var recording = item.Session.Recording;
                var transportMenu = Gio.Menu.New();
                if (item.Track is { } track)
                {
                    add(transportMenu, L.T("Play"), () => main.Resume(track, item.Session));
                    add(transportMenu, L.T("Play Next"), () => main.playback.Enqueue(track, next: true));
                    add(transportMenu, L.T("Add to Queue"), () => main.playback.Enqueue(track, next: false));
                }
                model.AppendSection(null, transportMenu);

                var links = Gio.Menu.New();
                if (main.library.Reciter(recording.Reciter) != null) add(links, L.T("Go to Reciter"), () => main.OpenReciter(recording.Reciter));
                if (main.library.Edition(recording.Edition) != null) add(links, L.T("Go to Recording"), () => main.OpenEdition(recording.Edition, recording.ChapterId));
                model.AppendSection(null, links);

                var libraryMenu = Gio.Menu.New();
                add(libraryMenu, main.library.IsFavorite(recording) ? L.T("Remove from Favorites") : L.T("Add to Favorites"),
                    () => main.ChangeLibrary(() => main.library.ToggleFavorite(recording)));
                var addMenu = Gio.Menu.New();
                foreach (var collection in main.library.Collections.Where(c => !c.IsFavorites))
                    if (collection.Items.Any(i => i.Recording.Key == recording.Key)) addMenu.Append(collection.Name, null);
                    else add(addMenu, collection.Name, () => main.ChangeLibrary(() => main.library.AddToCollection(collection.Id, recording)));
                add(addMenu, L.T("New Collection…"), () => main.NameCollection(adding: recording));
                libraryMenu.AppendSubmenu(L.T("Add to Collection"), addMenu);
                model.AppendSection(null, libraryMenu);

                var context = Gio.Menu.New();
                add(context, L.T("Remove from History"), () => main.ChangeLibrary(() => main.library.RemoveSession(recording)));
                model.AppendSection(null, context);
            });
            line.Append(menu);
            Context(cardBox, menu);
            cardBox.Append(line);
            Root.Append(cardBox);
        }

        public void Bind(HistoryRowItem item)
        {
            state.Item = item;
            if (!state.Owner.TryGetTarget(out var main)) return;

            var hasHeading = item.GroupHeading != null;
            if (groupHeading.Visible != hasHeading) groupHeading.Visible = hasHeading;
            if (hasHeading)
            {
                groupHeading.MarginTop = item.IsFirstGroup ? 0 : 12;
                UpdateLabel(groupHeading, item.GroupHeading!);
            }

            if (item.IsFirstInGroup) cardBox.AddCssClass("first");
            else cardBox.RemoveCssClass("first");
            if (item.IsLastInGroup) cardBox.AddCssClass("last");
            else cardBox.RemoveCssClass("last");
            if (item.Track != null) cardBox.AddCssClass("tilawa-profile-surah");
            else cardBox.RemoveCssClass("tilawa-profile-surah");

            var session = item.Session;
            var recording = session.Recording;
            var chapter = main.library.Chapter(recording.ChapterId);
            var name = main.ChapterName(recording);
            var metadata = Names.ContextualTime(session.PlayedAt);
            var position = $"{Names.Time(session.Position)} / {Names.Time(session.Duration)}";
            var description = $"{name}, {position}, {metadata}";
            AccessibleName(cardBox, item.Track == null ? $"{description}, {main.AvailabilityLabel}" : description);

            playButton.Sensitive = item.Track != null;
            SetTileText(numberTile, L.Number(recording.ChapterId));

            var editionAction = main.library.Edition(recording.Edition) != null
                ? () =>
                {
                    if (state.Owner.TryGetTarget(out var m) && state.Item is { } current)
                        m.OpenEdition(current.Session.Recording.Edition, current.Session.Recording.ChapterId);
                }
            : (Action?)null;
            titleLink.Bind(name, editionAction);
            secondaryName.Bind(chapter?.SecondaryName);

            var reciterInfo = main.library.Reciter(recording.Reciter);
            var reciterAction = reciterInfo != null
                ? () =>
                {
                    if (state.Owner.TryGetTarget(out var m) && state.Item is { } current)
                        m.OpenReciter(current.Session.Recording.Reciter);
                }
            : (Action?)null;
            reciterLink.Bind(reciterInfo?.DisplayName ?? recording.DisplayReciterName, reciterAction);
            UpdateLabel(riwayahLabel, main.library.RiwayahShortName(recording));
            editionLink.Bind(main.RecordingDisplayName(recording), editionAction);

            UpdateLabel(progressTime, position);
            progressBar.Fraction = session.Duration > 0 ? Math.Clamp((double)session.Position / session.Duration, 0, 1) : 0;
            AccessibleName(progressBar, $"{name}, {position}");

            var unavailable = item.Track == null;
            if (availabilityLabel.Visible != unavailable) availabilityLabel.Visible = unavailable;
            if (unavailable) UpdateLabel(availabilityLabel, main.AvailabilityLabel);
            UpdateLabel(detailLabel, metadata);
            detailLabel.TooltipText = metadata;

            var removeTip = L.F("Remove {0} from History", name);
            removeButton.TooltipText = removeTip;
            AccessibleName(removeButton, removeTip);

            menu.TooltipText = L.F("Actions for {0}", name);
            AccessibleName(menu, menu.TooltipText);

            RefreshFavorite();
            RefreshPlayback();
        }

        public void Unbind()
        {
            state.Item = null;
        }

        public void RefreshFavorite()
        {
            if (state.Item is not { } item || !state.Owner.TryGetTarget(out var main)) return;
            UpdateFavoriteButton(favorite, main.library.IsFavorite(item.Session.Recording));
        }

        public void RefreshPlayback()
        {
            if (state.Item is not { } item || !state.Owner.TryGetTarget(out var main)) return;
            var current = main.playback.IsCurrent(item.Session.Recording);
            var marked = cardBox.HasCssClass("tilawa-now-playing");
            if (current && !marked) cardBox.AddCssClass("tilawa-now-playing");
            else if (!current && marked) cardBox.RemoveCssClass("tilawa-now-playing");
            SetTransport(playButton, current && main.playback.WantsPlayback, main.ChapterName(item.Session.Recording));
        }
    }

    private sealed class CollectionRowHolder
    {
        private sealed class RowState
        {
            public required WeakReference<MainWindow> Owner;
            public CollectionRowItem? Item;
        }

        private readonly RowState state;
        private readonly Gtk.Image grip;
        private readonly Gtk.Button favorite;
        private readonly Gtk.Label numberTile;
        private readonly Gtk.Button playButton;
        private readonly LinkOrLabel titleLink;
        private readonly SecondaryNameView secondaryName;
        private readonly LinkOrLabel reciterLink;
        private readonly Gtk.Label riwayahLabel;
        private readonly LinkOrLabel recordingLink;
        private readonly Gtk.Label ayatLabel;
        private readonly Gtk.Label addedLabel;
        private readonly Gtk.MenuButton menu;

        public Gtk.Box Root { get; }
        public Gtk.Label DurationLabel { get; }
        public Track? Track => state.Item?.Track;

        public CollectionRowHolder(MainWindow owner, CollectionColumns columns)
        {
            state = new RowState { Owner = new WeakReference<MainWindow>(owner) };
            var rowState = state;
            Root = Vertical(0);
            Root.AddCssClass("tilawa-boxed-row");

            var line = Pad(Horizontal(6), 4, 7);
            grip = Gtk.Image.NewFromIconName("list-drag-handle-symbolic");
            grip.TooltipText = L.T("Drag to reorder");
            grip.AddCssClass("dimmed");
            line.Append(grip);

            favorite = Icon("non-starred-symbolic", "", () =>
            {
                if (rowState.Item is { } item && rowState.Owner.TryGetTarget(out var main))
                    main.ChangeLibrary(() => main.library.ToggleFavorite(item.Item.Recording));
            });
            line.Append(favorite);

            numberTile = NumberTile(1);
            playButton = Icon("media-playback-start-symbolic", "", () =>
            {
                if (rowState.Item is not { } item || !rowState.Owner.TryGetTarget(out var main)) return;
                if (main.playback.IsCurrent(item.Item.Recording)) main.playback.Toggle();
                else if (item.PlayableIndex >= 0) main.playback.PlayTracks(item.Queue, item.PlayableIndex);
            });
            playButton.Valign = Gtk.Align.Fill;
            var transport = Gtk.Overlay.New();
            transport.AddCssClass("tilawa-profile-transport");
            transport.Valign = Gtk.Align.Center;
            transport.Child = numberTile;
            transport.AddOverlay(PlayingBars());
            transport.AddOverlay(playButton);
            line.Append(transport);

            var names = Vertical(1);
            names.Hexpand = true;
            names.Valign = Gtk.Align.Center;
            var titleRow = Horizontal(6);
            titleLink = new LinkOrLabel("heading", "tilawa-row-title");
            titleRow.Append(titleLink.Root);
            secondaryName = new SecondaryNameView();
            titleRow.Append(secondaryName.Widget);
            names.Append(titleRow);
            columns.Surah.AddWidget(names);
            line.Append(names);

            var reciterCell = Horizontal(0);
            reciterCell.Valign = Gtk.Align.Center;
            reciterLink = new LinkOrLabel("dimmed");
            reciterCell.Append(reciterLink.Root);
            columns.Reciter.AddWidget(reciterCell);
            line.Append(reciterCell);

            riwayahLabel = Label("", "dimmed");
            riwayahLabel.Valign = Gtk.Align.Center;
            columns.Riwayah.AddWidget(riwayahLabel);
            line.Append(riwayahLabel);

            var recCell = Horizontal(0);
            recCell.Valign = Gtk.Align.Center;
            recordingLink = new LinkOrLabel("dimmed");
            recCell.Append(recordingLink.Root);
            columns.Recording.AddWidget(recCell);
            line.Append(recCell);

            ayatLabel = Label("", "dimmed");
            ayatLabel.Xalign = 1;
            ayatLabel.Ellipsize = Pango.EllipsizeMode.None;
            ayatLabel.Valign = Gtk.Align.Center;
            columns.Ayat.AddWidget(ayatLabel);
            line.Append(ayatLabel);

            DurationLabel = Label("", "tilawa-duration");
            DurationLabel.Xalign = 1;
            DurationLabel.Ellipsize = Pango.EllipsizeMode.None;
            DurationLabel.Valign = Gtk.Align.Center;
            columns.Time.AddWidget(DurationLabel);
            line.Append(DurationLabel);

            addedLabel = Label("", "dimmed");
            addedLabel.Xalign = 1;
            addedLabel.Ellipsize = Pango.EllipsizeMode.None;
            addedLabel.MarginStart = 6;
            addedLabel.Valign = Gtk.Align.Center;
            columns.Added?.AddWidget(addedLabel);
            line.Append(addedLabel);

            menu = MenuButton(Root, "view-more-symbolic", "", (model, add) =>
            {
                if (rowState.Item is not { } item || !rowState.Owner.TryGetTarget(out var main)) return;
                var recording = item.Item.Recording;
                var transportMenu = Gio.Menu.New();
                if (item.PlayableIndex >= 0)
                    add(transportMenu, L.T("Play"), () => main.playback.PlayTracks(item.Queue, item.PlayableIndex));
                if ((item.Track ?? main.library.Resolve(recording)) is { } playable)
                {
                    add(transportMenu, L.T("Play Next"), () => main.playback.Enqueue(playable, next: true));
                    add(transportMenu, L.T("Add to Queue"), () => main.playback.Enqueue(playable, next: false));
                }
                model.AppendSection(null, transportMenu);

                var links = Gio.Menu.New();
                if (main.library.Reciter(recording.Reciter) != null) add(links, L.T("Go to Reciter"), () => main.OpenReciter(recording.Reciter));
                if (main.library.Edition(recording.Edition) != null) add(links, L.T("Go to Recording"), () => main.OpenEdition(recording.Edition, recording.ChapterId));
                model.AppendSection(null, links);

                var libraryMenu = Gio.Menu.New();
                add(libraryMenu, main.library.IsFavorite(recording) ? L.T("Remove from Favorites") : L.T("Add to Favorites"),
                    () => main.ChangeLibrary(() => main.library.ToggleFavorite(recording)));
                var addMenu = Gio.Menu.New();
                foreach (var collection in main.library.Collections.Where(c => !c.IsFavorites))
                    if (collection.Items.Any(i => i.Recording.Key == recording.Key)) addMenu.Append(collection.Name, null);
                    else add(addMenu, collection.Name, () => main.ChangeLibrary(() => main.library.AddToCollection(collection.Id, recording)));
                add(addMenu, L.T("New Collection…"), () => main.NameCollection(adding: recording));
                libraryMenu.AppendSubmenu(L.T("Add to Collection"), addMenu);
                model.AppendSection(null, libraryMenu);

                var context = Gio.Menu.New();
                if (main.library.Collections.FirstOrDefault(c => c.Id == item.CollectionId) is { } latest)
                {
                    var fullOrder = (latest.IsFavorites ? latest.Items.Reverse() : latest.Items).ToArray();
                    var displayIndex = Array.FindIndex(fullOrder, i => i.Recording.Key == recording.Key);
                    if (displayIndex > 0)
                        add(context, L.T("Move Up"), () => main.MoveCollectionRecording(item.CollectionId, recording, fullOrder[displayIndex - 1].Recording));
                    if (displayIndex >= 0 && displayIndex < fullOrder.Length - 1)
                        add(context, L.T("Move Down"), () => main.MoveCollectionRecording(item.CollectionId, recording, fullOrder[displayIndex + 1].Recording));
                }
                add(context, L.T("Remove from Collection"), () => main.ChangeLibrary(() => main.library.RemoveFromCollection(item.CollectionId, recording)));
                model.AppendSection(null, context);
            });
            line.Append(menu);
            Context(Root, menu);

            DragItem(Root, "collection-items",
                () => rowState.Item is { Reorderable: true } d ? CollectionDragKey(d.CollectionId, d.Item.Recording) : null,
                (source, _) =>
                {
                    if (rowState.Item is not { Reorderable: true } target || !rowState.Owner.TryGetTarget(out var main)) return;
                    var prefix = target.CollectionId + ":";
                    if (!source.StartsWith(prefix, StringComparison.Ordinal)) return;
                    var itemKey = source[prefix.Length..];
                    var latest = main.library.Collections.FirstOrDefault(c => c.Id == target.CollectionId);
                    var from = latest?.Items.FirstOrDefault(i => RecordingDragKey(i.Recording) == itemKey);
                    if (from != null) main.MoveCollectionRecording(target.CollectionId, from.Recording, target.Item.Recording);
                },
                () =>
                {
                    if (rowState.Item is { } item && rowState.Owner.TryGetTarget(out var main))
                        main.collectionSelection?.SetSelected((uint)(item.DisplayRowIndex + 1));
                });

            Root.Append(line);
        }

        private static string RecordingDragKey(Recording recording) =>
            $"{recording.Edition.Provider}/{recording.Edition.Id}/{recording.ChapterId}";

        private static string CollectionDragKey(string collectionId, Recording recording) =>
            $"{collectionId}:{RecordingDragKey(recording)}";

        private Gtk.ListItem? boundItem;

        public void Update(CollectionRowItem[] rows)
        {
            if (boundItem == null || state.Item is not { } old || old.DisplayRowIndex >= rows.Length) return;
            var row = rows[old.DisplayRowIndex];
            if (row == (old with { Queue = row.Queue, PlayableIndex = row.PlayableIndex }))
            {
                state.Item = row;
                RefreshFavorite();
                return;
            }
            Bind(row, boundItem);
        }

        /// <summary>Home's rows have no <paramref name="container"/>; they sit in a plain box.</summary>
        public void Bind(CollectionRowItem item, Gtk.ListItem? container)
        {
            boundItem = container;
            if (container != null) container.Activatable = item.Track != null;
            state.Item = item;
            if (!state.Owner.TryGetTarget(out var main)) return;

            if (item.IsFirst) Root.AddCssClass("first");
            else Root.RemoveCssClass("first");
            if (item.IsLast) Root.AddCssClass("last");
            else Root.RemoveCssClass("last");
            if (item.Track != null) Root.AddCssClass("tilawa-profile-surah");
            else Root.RemoveCssClass("tilawa-profile-surah");

            if (grip.Visible != item.Reorderable) grip.Visible = item.Reorderable;
            var recording = item.Item.Recording;
            var chapter = main.library.Chapter(recording.ChapterId);
            var name = main.ChapterName(recording);
            var metadata = item.AddedText ?? "";
            var description = metadata.Length == 0 ? name : $"{name}, {metadata}";
            AccessibleName(Root, item.Track == null ? $"{description}, {main.AvailabilityLabel}" : description);

            playButton.Sensitive = item.Track != null;
            SetTileText(numberTile, L.Number(recording.ChapterId));

            var editionAction = main.library.Edition(recording.Edition) != null
                ? () =>
                {
                    if (state.Owner.TryGetTarget(out var m) && state.Item is { } current)
                        m.OpenEdition(current.Item.Recording.Edition, current.Item.Recording.ChapterId);
                }
            : (Action?)null;
            titleLink.Bind(name, editionAction);
            var widthChars = Math.Min(name.Length, 10);
            titleLink.LinkLabel.WidthChars = widthChars;
            titleLink.FallbackLabel.WidthChars = widthChars;
            secondaryName.Bind(chapter?.SecondaryName);

            var reciterInfo = main.library.Reciter(recording.Reciter);
            var reciterAction = reciterInfo != null
                ? () =>
                {
                    if (state.Owner.TryGetTarget(out var m) && state.Item is { } current)
                        m.OpenReciter(current.Item.Recording.Reciter);
                }
            : (Action?)null;
            reciterLink.Bind(reciterInfo?.DisplayName ?? recording.DisplayReciterName, reciterAction);
            UpdateLabel(riwayahLabel, main.library.RiwayahShortName(recording));

            var hasPlayable = item.Track != null;
            recordingLink.Bind(hasPlayable ? main.RecordingDisplayName(recording) : main.AvailabilityLabel,
                hasPlayable ? editionAction : null);

            UpdateLabel(ayatLabel, chapter != null ? L.N(chapter.Ayahs, "{0} āyah", "{0} āyāt") : "");

            var durationText = item.Track is { } track && main.durations.TryGetValue(DurationKey(track), out var known) && known > 0
                ? Names.Time(known) : "";
            UpdateLabel(DurationLabel, durationText);

            if (addedLabel.Visible != (item.AddedText != null)) addedLabel.Visible = item.AddedText != null;
            if (item.AddedText != null) UpdateLabel(addedLabel, item.AddedText);

            menu.TooltipText = L.F("Actions for {0}", name);
            AccessibleName(menu, menu.TooltipText);

            RefreshFavorite();
            RefreshPlayback();
        }

        public void Unbind()
        {
            boundItem = null;
            state.Item = null;
        }

        public void RefreshFavorite()
        {
            if (state.Item is not { } item || !state.Owner.TryGetTarget(out var main)) return;
            UpdateFavoriteButton(favorite, main.library.IsFavorite(item.Item.Recording));
        }

        public void RefreshPlayback()
        {
            if (state.Item is not { } item || !state.Owner.TryGetTarget(out var main)) return;
            var current = main.playback.IsCurrent(item.Item.Recording);
            var marked = Root.HasCssClass("tilawa-now-playing");
            if (current && !marked) Root.AddCssClass("tilawa-now-playing");
            else if (!current && marked) Root.RemoveCssClass("tilawa-now-playing");
            SetTransport(playButton, current && main.playback.WantsPlayback, main.ChapterName(item.Item.Recording));
        }
    }

    private string AvailabilityLabel => library.Loaded ? L.T("Unavailable") : library.Loading ? L.T("Waiting for catalog") : L.T("Offline");

    private bool MatchesRecording(Recording recording, string query)
    {
        if (query.Length == 0) return true;
        if (library.Reciter(recording.Reciter) is { } reciter)
        {
            if (Names.MatchesPrecomputed(query, reciter.NameKey, reciter.ArabicKey)) return true;
        }
        else if (Names.Matches(query, recording.ReciterName, recording.ReciterArabicName ?? "")) return true;

        if (Names.Matches(query, recording.Style, recording.Riwayah, recording.ArabicStyle ?? "", recording.ArabicRiwayah ?? "")) return true;
        return library.Chapter(recording.ChapterId) is { } chapter && MatchesChapter(chapter, query);
    }

    private string ChapterName(Recording recording) => library.Chapter(recording.ChapterId)?.DisplayName ?? L.F("Surah {0}", recording.ChapterId);

    private Gtk.Widget ReciterLink(Recording recording, bool withArabic = false)
    {
        var reciter = library.Reciter(recording.Reciter);
        return reciter == null ? Label(recording.DisplayReciterName, "dimmed")
            : Link(reciter.DisplayName, () => OpenReciter(reciter.Key), withArabic ? reciter.SecondaryName : null);
    }

    private Gtk.Widget EditionLink(Recording recording, string label, int? chapter = null, string? arabic = null) =>
        library.Edition(recording.Edition) != null
            ? Link(label, () => OpenEdition(recording.Edition, chapter), arabic)
            : Label(label, "heading");

}
