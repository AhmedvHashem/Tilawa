using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

internal sealed partial class MainWindow
{
    private string Query => Names.SearchKey(CurrentPage.Query.Trim());

    // Persistent Home view widgets.
    private bool homePageBuilt;
    private bool homeDirty = true;
    private readonly Gtk.Box homeBody = Vertical(24);
    private readonly Gtk.Box homeContinue = Vertical();
    private readonly Gtk.Box homeRecent = Vertical(9);
    private readonly Gtk.Box homeFavorites = Vertical(12);
    private readonly Gtk.Box homeFeatured = Vertical(18);
    private readonly List<ReciterCardHolder> homeCards = [];
    private readonly List<HistoryRowHolder> homeHistoryRows = [];
    private readonly List<CollectionRowHolder> homeSurahRows = [];
    private (Gtk.Label Position, Gtk.Button Resume)? homeContinueWidgets;
    private string? homeRecentSignature;
    private string? homeFavoritesSignature;

    // Persistent virtualized Reciters page widgets (reused across filter/search/navigation).
    private bool recitersPageBuilt;
    private bool recitersChipsInitialized;
    private long catalogVersion;
    private (long CatalogVersion, string Query, string? Riwayah, string? Style, bool Timed)? lastReciterFilterState;
    private Gtk.Label? recitersCountLabel;
    private Gtk.Box? recitersFilterSlot;
    private Gtk.Box? recitersContentSlot;
    private Gtk.ScrolledWindow? recitersScroll;
    private Gtk.GridView? recitersGrid;
    private Gtk.StringList? recitersModel;
    private Gtk.Widget? recitersStatusWidget;
    private readonly Dictionary<string, ReciterInfo> reciterByModelKey = [];
    private readonly Dictionary<nint, ReciterCardHolder> realizedReciterCards = [];
    private readonly Stack<ReciterCardHolder> reciterCardPool = [];
    private readonly List<(string? Value, Gtk.ToggleButton Chip)> riwayahChipButtons = [];
    private readonly List<(string? Value, Gtk.ToggleButton Chip)> styleChipButtons = [];
    private Gtk.MenuButton? moreRiwayatButton;
    private Gtk.MenuButton? moreStylesButton;
    private Gtk.ToggleButton? verseSyncChip;
    private Gtk.Button? clearFilterChip;
    private Gtk.ToggleButton? allRiwayatChip;

    private static string ReciterModelKey(ReciterInfo reciter) => $"{reciter.Key.Provider}:{reciter.Key.Id}";

    private void ShowRecitersPage(double initialScroll)
    {
        EnsureRecitersPage();
        if (!library.Loaded)
        {
            ShowRecitersStatus(CatalogStatus());
            return;
        }
        EnsureReciterChips();
        SyncReciterModel();
        var version = ++renderVersion;
        if (recitersScroll?.Vadjustment is { } adj)
        {
            GLib.Functions.IdleAdd(200, () =>
            {
                if (version != renderVersion || destination != Reciters || CurrentRoute != null) return false;
                adj.Value = Math.Clamp(initialScroll, 0, Math.Max(0, adj.Upper - adj.PageSize));
                return false;
            });
        }
    }

    private void EnsureRecitersPage()
    {
        if (recitersPageBuilt) return;
        recitersPageBuilt = true;

        var header = Vertical(18);
        var sectionRow = Horizontal(9);
        var heading = Label(L.T("All Reciters"), "title-3");
        heading.Hexpand = true;
        recitersCountLabel = Label("", "dimmed");
        sectionRow.Append(heading);
        sectionRow.Append(recitersCountLabel);
        header.Append(sectionRow);

        recitersFilterSlot = Vertical();
        recitersFilterSlot.Visible = false;
        header.Append(recitersFilterSlot);

        var headerClamp = Adw.Clamp.New();
        headerClamp.MaximumSize = 1200;
        var paddedHeader = Pad(header, 0, 28);
        paddedHeader.MarginTop = 24;
        paddedHeader.MarginBottom = 10;
        headerClamp.Child = paddedHeader;
        recitersHost.Append(headerClamp);

        recitersContentSlot = Vertical();
        recitersContentSlot.Vexpand = true;
        recitersHost.Append(recitersContentSlot);

        recitersModel = Gtk.StringList.New([]);
        var selection = Gtk.NoSelection.New(recitersModel);
        var factory = Gtk.SignalListItemFactory.New();
        factory.OnSetup += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item) return;
            item.Activatable = false;
            item.Selectable = false;
            item.Focusable = false;
            var card = reciterCardPool.Count > 0 ? reciterCardPool.Pop() : new ReciterCardHolder(this);
            realizedReciterCards[item.Handle.DangerousGetHandle()] = card;
            item.Child = card.Root;
        };
        factory.OnBind += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item) return;
            if (!realizedReciterCards.TryGetValue(item.Handle.DangerousGetHandle(), out var card)) return;
            if (item.GetItem() is Gtk.StringObject keyObj && reciterByModelKey.TryGetValue(keyObj.GetString(), out var reciter))
                card.Bind(reciter);
        };
        factory.OnUnbind += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item) return;
            if (realizedReciterCards.TryGetValue(item.Handle.DangerousGetHandle(), out var card))
                card.Unbind();
        };
        factory.OnTeardown += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item) return;
            if (realizedReciterCards.Remove(item.Handle.DangerousGetHandle(), out var card))
            {
                item.Child = null;
                reciterCardPool.Push(card);
            }
        };

        recitersGrid = Gtk.GridView.New(selection, factory);
        recitersGrid.AddCssClass("tilawa-reciter-grid");
        recitersGrid.MinColumns = 1;
        recitersGrid.MaxColumns = 4;
        recitersGrid.EnableRubberband = false;
        recitersGrid.SingleClickActivate = false;
        recitersGrid.TabBehavior = Gtk.ListTabBehavior.All;
        recitersGrid.MarginStart = 20;
        recitersGrid.MarginEnd = 20;
        recitersGrid.MarginBottom = 20;

        var clampScrollable = Adw.ClampScrollable.New();
        clampScrollable.MaximumSize = 1200;
        clampScrollable.Child = recitersGrid;
        recitersScroll = Scroll(clampScrollable);
        recitersContentSlot.Append(recitersScroll);
    }

    private void ShowRecitersStatus(Gtk.Widget status)
    {
        if (recitersScroll != null) recitersScroll.Visible = false;
        if (recitersContentSlot == null) return;
        if (recitersStatusWidget != null)
        {
            recitersContentSlot.Remove(recitersStatusWidget);
            recitersStatusWidget = null;
        }
        var clamp = Adw.Clamp.New();
        clamp.MaximumSize = 1200;
        clamp.Vexpand = true;
        clamp.Child = Pad(status, 14, 28);
        recitersStatusWidget = clamp;
        recitersContentSlot.Append(clamp);
    }

    private void HideRecitersStatus()
    {
        if (recitersContentSlot != null && recitersStatusWidget != null)
        {
            recitersContentSlot.Remove(recitersStatusWidget);
            recitersStatusWidget = null;
        }
        if (recitersScroll != null) recitersScroll.Visible = true;
    }

    private void EnsureReciterChips()
    {
        if (recitersChipsInitialized || recitersFilterSlot == null) return;
        recitersChipsInitialized = true;
        recitersFilterSlot.Append(BuildFilterChips());
        recitersFilterSlot.Visible = true;
    }

    private void ResetRecitersCatalogState()
    {
        catalogVersion++;
        lastReciterFilterState = null;
        reciterByModelKey.Clear();
        foreach (var reciter in library.Reciters)
            reciterByModelKey[ReciterModelKey(reciter)] = reciter;

        if (recitersFilterSlot != null)
        {
            for (var child = recitersFilterSlot.GetFirstChild(); child != null; child = recitersFilterSlot.GetFirstChild())
                recitersFilterSlot.Remove(child);
            recitersChipsInitialized = false;
            riwayahChipButtons.Clear();
            styleChipButtons.Clear();
            moreRiwayatButton = null;
            moreStylesButton = null;
            verseSyncChip = null;
            clearFilterChip = null;
            allRiwayatChip = null;
        }
    }

    private EditionInfo? CardEdition(CatalogKey key) =>
        destination == Reciters && (riwayah != null || style != null || timed)
            ? library.Editions(key).FirstOrDefault(e =>
                (riwayah == null || e.Riwayah == riwayah)
                && (style == null || e.Style == style)
                && (!timed || e.Timed))
            : library.PreferredEdition(key);

    private void SyncReciterModel()
    {
        if (!library.Loaded || recitersModel == null || recitersCountLabel == null) return;

        var query = Query;
        var filtering = riwayah != null || style != null || timed;
        SyncFilterChipStates(filtering);

        var filterState = (catalogVersion, query, riwayah, style, timed);
        if (lastReciterFilterState == filterState) return;
        lastReciterFilterState = filterState;

        var matches = new List<string>(library.Reciters.Length);
        foreach (var reciter in library.Reciters)
        {
            if (!Names.MatchesPrecomputed(query, reciter.NameKey, reciter.ArabicKey)) continue;
            if (filtering && CardEdition(reciter.Key) == null) continue;
            matches.Add(ReciterModelKey(reciter));
        }

        recitersCountLabel.Label_ = L.F("{0:N0} of {1:N0}", matches.Count, library.Reciters.Length);
        if (recitersFilterSlot != null) recitersFilterSlot.Visible = library.Reciters.Length > 0;

        if (matches.Count == 0)
        {
            recitersModel.Splice(0, recitersModel.GetNItems(), []);
            ShowRecitersStatus(library.Reciters.Length == 0
                ? Status("system-users-symbolic", L.T("No Reciters"), L.T("There are no reciters in the catalog yet."))
                : Status("system-search-symbolic", L.T("No Matching Reciters"), L.T("Try another name or clear the filters."),
                    Button(L.T("Clear Filters"), () => ClearFilters(clearSearch: true))));
            return;
        }

        HideRecitersStatus();
        recitersModel.Splice(0, recitersModel.GetNItems(), [.. matches]);
    }

    private void RefreshRecitersFavorites()
    {
        foreach (var card in realizedReciterCards.Values)
            if (card.IsBound) card.RefreshFavorite();
    }

    private void ShowHomePage(double initialScroll)
    {
        if (!homePageBuilt)
        {
            homePageBuilt = true;
            homeBody.Append(Label(L.T("Home"), "title-1"));
            homeBody.Append(homeContinue);
            homeBody.Append(homeRecent);
            homeBody.Append(homeFavorites);
            homeBody.Append(homeFeatured);
            var clamp = Adw.Clamp.New();
            clamp.MaximumSize = 1200;
            clamp.Child = Pad(homeBody, 24, 28);
            homeHost.Child = clamp;
        }
        RenderHomeListening();
        if (!homeDirty) return;
        homeDirty = false;
        homeCards.Clear();
        for (var child = homeFeatured.GetFirstChild(); child != null; child = homeFeatured.GetFirstChild())
            homeFeatured.Remove(child);
        RenderCatalog(homeFeatured);
        var version = ++renderVersion;
        if (homeHost.Vadjustment is { } adj)
        {
            GLib.Functions.IdleAdd(200, () =>
            {
                if (version != renderVersion || destination != Home || CurrentRoute != null) return false;
                adj.Value = Math.Clamp(initialScroll, 0, Math.Max(0, adj.Upper - adj.PageSize));
                return false;
            });
        }
    }

    private void RefreshHomeFavorites()
    {
        foreach (var card in homeCards)
            if (card.IsBound) card.RefreshFavorite();
        foreach (var row in homeHistoryRows) row.RefreshFavorite();
        foreach (var row in homeSurahRows) row.RefreshFavorite();
    }

    /// <summary>
    /// Home above the featured reciters, as on the phones: Continue Listening, Recently Played, then Favorites
    /// (surahs, then reciters). Each part rebuilds only when what it shows changes.
    /// </summary>
    private void RenderHomeListening()
    {
        if (destination != Home || CurrentRoute != null) return;
        var (continuing, unfinished) = library.Loaded ? ContinueTarget() : default;
        Session[] recent = library.Loaded ? library.Sessions.Where(s => s.Recording.Key != continuing?.Key).Take(3).ToArray() : [];
        var recentSignature = $"{continuing?.Key}|{unfinished?.Position}|{playback.Current?.Id}|"
            + string.Join(";", recent.Select(s => $"{s.Recording.Key}@{s.PlayedAt}:{s.Position}"));
        if (recentSignature != homeRecentSignature)
        {
            homeRecentSignature = recentSignature;
            homeContinueWidgets = continuing == null ? null : RenderContinue(homeContinue, continuing, unfinished);
            homeContinue.Visible = continuing != null;
            Clear(homeRecent);
            homeHistoryRows.Clear();
            homeRecent.Visible = recent.Length > 0;
            if (recent.Length > 0)
            {
                homeRecent.Append(Section(L.T("Recently Played"), SeeAll(L.T("Show History"), () => Switch(History))));
                var rows = Vertical(0);
                for (var i = 0; i < recent.Length; i++)
                {
                    var row = new HistoryRowHolder(this);
                    row.Bind(new HistoryRowItem(recent[i], library.Resolve(recent[i].Recording), null, true, i == 0, i == recent.Length - 1));
                    homeHistoryRows.Add(row);
                    rows.Append(row.Root);
                }
                homeRecent.Append(rows);
            }
        }
        (continuePosition, continueResume) = homeContinueWidgets is { } widgets ? widgets : (null, null);
        UpdateContinueClock();

        var favorites = library.Favorites;
        SavedTrack[] surahs = library.Loaded ? favorites.Items.Reverse().Take(3).ToArray() : [];
        SavedReciter[] reciters = library.Loaded ? favorites.Reciters.Take(4).ToArray() : [];
        var favoritesSignature = string.Join(";", surahs.Select(i => i.Recording.Key)) + "|" + string.Join(";", reciters.Select(r => r.Key))
            + $"|{favorites.Items.Length}|{favorites.Reciters.Length}";
        if (favoritesSignature != homeFavoritesSignature)
        {
            homeFavoritesSignature = favoritesSignature;
            Clear(homeFavorites);
            homeSurahRows.Clear();
            homeFavorites.Visible = surahs.Length + reciters.Length > 0;
            if (homeFavorites.Visible)
                homeFavorites.Append(Section(L.T("Favorites"), SeeAll(L.T("Show Favorites"), () => Switch("collection:" + favorites.Id))));
            if (surahs.Length > 0)
            {
                homeFavorites.Append(Section(L.T("Surahs"), L.Number(favorites.Items.Length), "heading"));
                // Play continues through Favorites, newest first, as on the Favorites page.
                var queue = favorites.Items.Reverse().Select(item => library.Resolve(item.Recording)).OfType<Track>().ToArray();
                var columns = new CollectionColumns(showsAdded: false);
                var rows = Vertical(0);
                for (var i = 0; i < surahs.Length; i++)
                {
                    var track = library.Resolve(surahs[i].Recording);
                    var row = new CollectionRowHolder(this, columns);
                    row.Bind(new CollectionRowItem(favorites.Id, false, surahs[i], i, track, queue,
                        track == null ? -1 : Array.FindIndex(queue, t => t.Recording.Key == track.Recording.Key),
                        null, i == 0, i == surahs.Length - 1), null);
                    homeSurahRows.Add(row);
                    rows.Append(row.Root);
                }
                homeFavorites.Append(rows);
            }
            if (reciters.Length > 0)
            {
                homeFavorites.Append(Section(L.T("Reciters"), L.Number(favorites.Reciters.Length), "heading"));
                homeFavorites.Append(FavoriteReciterList(reciters));
            }
        }
        foreach (var row in homeHistoryRows) row.RefreshPlayback();
        foreach (var row in homeSurahRows) row.RefreshPlayback();

        static void Clear(Gtk.Box box)
        {
            for (var child = box.GetFirstChild(); child != null; child = box.GetFirstChild())
                box.Remove(child);
        }
    }

    private static Gtk.Button SeeAll(string accessibleName, Action action)
    {
        var link = Link(L.T("See All"), action);
        link.AddCssClass("accent");
        link.Valign = Gtk.Align.Center;
        AccessibleName(link, accessibleName);
        return link;
    }

    private void RenderCatalog(Gtk.Box target)
    {
        if (!library.Loaded)
        {
            target.Append(CatalogStatus());
            return;
        }
        var reciters = library.Reciters.Where(reciter => library.Editions(reciter.Key).Any(e => e.Featured)).ToArray();
        target.Append(Section(L.T("Featured Reciters"), L.Number(reciters.Length)));
        if (reciters.Length == 0)
        {
            target.Append(Status("system-users-symbolic", L.T("No Reciters"), L.T("There are no reciters in the catalog yet.")));
            return;
        }
        var cards = Gtk.FlowBox.New();
        cards.AddCssClass("tilawa-reciter-grid");
        cards.SelectionMode = Gtk.SelectionMode.None;
        cards.Homogeneous = true;
        cards.ColumnSpacing = cards.RowSpacing = 16;
        cards.MinChildrenPerLine = 1;
        cards.MaxChildrenPerLine = 4;
        foreach (var reciter in reciters)
        {
            var card = new ReciterCardHolder(this);
            card.Bind(reciter);
            homeCards.Add(card);
            cards.Append(card.Root);
        }
        target.Append(cards);
    }

    /// <summary>
    /// The filter bar as the other apps lay it out at this width: the riwayah chips on one row, then the style
    /// chips, Verse Sync and Clear. A chosen chip takes the accent.
    /// </summary>
    private Gtk.Widget BuildFilterChips()
    {
        var weakMain = new WeakReference<MainWindow>(this);
        var bar = Vertical(8);
        var riwayat = ChipRow();
        AddChips(riwayat, L.T("All riwayat"), L.T("More riwayat"), library.FilterRiwayat, library.MoreRiwayat,
            value => Names.ShortRiwayah(library.RiwayahLabel(value)), library.RiwayahLabel,
            value => riwayah = value, riwayahChipButtons, out moreRiwayatButton, out allRiwayatChip);
        bar.Append(riwayat);

        var others = ChipRow();
        AddChips(others, L.T("All recordings"), L.T("More recordings"), library.FilterStyles, library.MoreStyles,
            library.StyleLabel, library.StyleLabel,
            value => style = value, styleChipButtons, out moreStylesButton, out _);
        var divider = Gtk.Separator.New(Gtk.Orientation.Vertical);
        divider.SetSizeRequest(1, 18);
        divider.Valign = Gtk.Align.Center;
        divider.MarginStart = divider.MarginEnd = 4;
        others.Append(divider);
        var syncLabel = Adw.ButtonContent.New();
        syncLabel.IconName = "tilawa-waveform-symbolic";
        syncLabel.Label = L.T("Verse Sync");
        verseSyncChip = Gtk.ToggleButton.New();
        verseSyncChip.Child = syncLabel;
        verseSyncChip.Active = timed;
        verseSyncChip.TooltipText = L.T("Reciters with ayah timing on at least one recording");
        verseSyncChip.AddCssClass("tilawa-chip");
        verseSyncChip.OnToggled += (sender, _) =>
        {
            if (sender is not Gtk.ToggleButton toggle || !weakMain.TryGetTarget(out var main)) return;
            if (main.restoringPage) return;
            main.timed = toggle.Active;
            main.SyncReciterModel();
        };
        others.Append(verseSyncChip);
        clearFilterChip = Gtk.Button.NewWithLabel(L.T("Clear"));
        clearFilterChip.OnClicked += (_, _) => { if (weakMain.TryGetTarget(out var main)) main.ClearFilters(clearSearch: true); };
        clearFilterChip.AddCssClass("flat");
        clearFilterChip.AddCssClass("tilawa-chip");
        others.Append(clearFilterChip);
        bar.Append(others);
        return bar;

        static Adw.WrapBox ChipRow()
        {
            var row = Adw.WrapBox.New();
            row.ChildSpacing = row.LineSpacing = 6;
            row.Halign = Gtk.Align.Start;
            return row;
        }

        void AddChips(Adw.WrapBox row, string all, string moreName, string[] options, string[] more,
            Func<string, string> label, Func<string, string> fullLabel, Action<string?> choose,
            List<(string? Value, Gtk.ToggleButton Chip)> chipList, out Gtk.MenuButton? moreButton, out Gtk.ToggleButton? allChip)
        {
            allChip = null;
            Gtk.ToggleButton? first = null;
            foreach (var option in options.Prepend(null))
            {
                var text = option == null ? all : label(option);
                var chip = Gtk.ToggleButton.NewWithLabel(text);
                chip.AddCssClass("tilawa-chip");
                if (first == null)
                {
                    first = chip;
                    allChip = chip;
                }
                else chip.SetGroup(first);
                chip.OnToggled += (sender, _) =>
                {
                    if (sender is not Gtk.ToggleButton toggle || !weakMain.TryGetTarget(out var main)) return;
                    if (main.restoringPage || !toggle.Active) return;
                    choose(option);
                    main.SyncReciterModel();
                };
                chipList.Add((option, chip));
                row.Append(chip);
            }
            moreButton = null;
            if (more.Length == 0) return;
            var holder = Horizontal();
            var button = MenuButton(holder, null, moreName, (menu, item) =>
            {
                foreach (var option in more)
                    item(menu, fullLabel(option), () => { choose(option); SyncReciterModel(); });
            });
            button.RemoveCssClass("flat");
            button.AddCssClass("tilawa-chip");
            holder.Append(button);
            row.Append(holder);
            moreButton = button;
        }
    }

    private void SyncFilterChipStates(bool filtering)
    {
        var wasRestoring = restoringPage;
        restoringPage = true;
        try
        {
            foreach (var (value, chip) in riwayahChipButtons)
                if (chip.Active != (value == riwayah)) chip.Active = value == riwayah;
            foreach (var (value, chip) in styleChipButtons)
                if (chip.Active != (value == style)) chip.Active = value == style;
            if (verseSyncChip != null && verseSyncChip.Active != timed) verseSyncChip.Active = timed;
            if (clearFilterChip != null) clearFilterChip.Sensitive = filtering;

            if (moreRiwayatButton != null)
            {
                var chosen = riwayah != null && library.MoreRiwayat.Contains(riwayah);
                moreRiwayatButton.Label = chosen ? library.RiwayahLabel(riwayah!) : L.T("More");
                AccessibleName(moreRiwayatButton, chosen ? library.RiwayahLabel(riwayah!) : L.T("More riwayat"));
                if (chosen) moreRiwayatButton.AddCssClass("tilawa-chosen");
                else moreRiwayatButton.RemoveCssClass("tilawa-chosen");
            }
            if (moreStylesButton != null)
            {
                var chosen = style != null && library.MoreStyles.Contains(style);
                moreStylesButton.Label = chosen ? library.StyleLabel(style!) : L.T("More");
                AccessibleName(moreStylesButton, chosen ? library.StyleLabel(style!) : L.T("More recordings"));
                if (chosen) moreStylesButton.AddCssClass("tilawa-chosen");
                else moreStylesButton.RemoveCssClass("tilawa-chosen");
            }
        }
        finally
        {
            restoringPage = wasRestoring;
        }
    }

    private void ClearFilters(bool clearSearch)
    {
        (riwayah, style, timed) = (null, null, false);
        if (clearSearch) CurrentPage.Query = search.Text_ = "";
        SyncReciterModel();
        allRiwayatChip?.GrabFocus();
    }

    private sealed class ReciterCardHolder
    {
        private sealed class CardState
        {
            public required WeakReference<MainWindow> Owner;
            public ReciterInfo? Current;
        }

        private readonly CardState state;
        private readonly Gtk.Button button;
        private readonly AvatarTile avatar;
        private readonly Gtk.Label name;
        private readonly Gtk.Label arabic;
        private readonly Gtk.Label styles;
        private readonly Gtk.Label syncTag;
        private readonly Gtk.Button favorite;

        public Gtk.Overlay Root { get; }
        public ReciterInfo? Current => state.Current;
        public bool IsBound { get; private set; }

        public ReciterCardHolder(MainWindow owner)
        {
            state = new CardState { Owner = new WeakReference<MainWindow>(owner) };
            Root = Gtk.Overlay.New();
            Root.AddCssClass("tilawa-card");

            button = Gtk.Button.New();
            button.AddCssClass("card");
            button.AddCssClass("tilawa-card");
            button.SetSizeRequest(150, -1);
            var contents = Vertical();
            avatar = new AvatarTile(126, wide: true);
            contents.Append(avatar.Widget);

            var captions = Vertical(4);
            name = Label("", "heading");
            name.MaxWidthChars = 18;
            captions.Append(name);
            arabic = ArabicLabel("");
            arabic.MaxWidthChars = 18;
            captions.Append(arabic);
            var tags = Horizontal(6);
            styles = Label("", "dimmed");
            styles.MaxWidthChars = 9;
            styles.Hexpand = true;
            tags.Append(styles);
            syncTag = Label(L.T("Verse Sync"), "tilawa-sync-tag");
            tags.Append(syncTag);
            captions.Append(tags);
            contents.Append(Pad(captions, 10, 10));
            button.Child = contents;
            var cardState = state;
            button.OnClicked += (_, _) =>
            {
                if (cardState.Current is { } reciter && cardState.Owner.TryGetTarget(out var main))
                    main.OpenReciter(reciter.Key, main.CardEdition(reciter.Key));
            };
            Root.Child = button;

            var controls = Pad(Horizontal(2), 5, 5);
            controls.Halign = Gtk.Align.End;
            controls.Valign = Gtk.Align.Start;
            favorite = Icon("non-starred-symbolic", "", () =>
            {
                if (cardState.Current is { } reciter && cardState.Owner.TryGetTarget(out var main))
                    main.ChangeLibrary(() => main.library.ToggleFavorite(reciter));
            });
            favorite.Valign = Gtk.Align.Center;
            favorite.AddCssClass("circular");
            favorite.AddCssClass("tilawa-card-action");
            controls.Append(favorite);

            ContextMenu(Root, (m, item) =>
            {
                if (cardState.Current is not { } reciter || !cardState.Owner.TryGetTarget(out var main)) return;
                item(m, L.T("Open Reciter"), () => main.OpenReciter(reciter.Key, main.CardEdition(reciter.Key)));
                item(m, main.library.IsFavorite(reciter.Key) ? L.T("Remove from Favorites") : L.T("Add to Favorites"),
                    () => main.ChangeLibrary(() => main.library.ToggleFavorite(reciter)));
                if (main.CardEdition(reciter.Key) is { } preferred && preferred.Available.Count > 0)
                {
                    item(m, preferred.Available.Count == 114 ? L.T("Play Complete Muṣḥaf") : L.T("Play available surahs"), () => main.playback.PlayTracks(main.library.Queue(preferred)));
                    m.Append(L.T("Download"), "context.download"); // A placeholder: no such action, so it shows disabled.
                }
            });
            Root.AddOverlay(controls);
        }

        public void Bind(ReciterInfo reciter)
        {
            state.Current = reciter;
            IsBound = true;
            AccessibleName(button, reciter.DisplayName);
            avatar.Bind(reciter.ArtworkName);
            UpdateLabel(name, reciter.DisplayName);
            var hasSecondary = !string.IsNullOrEmpty(reciter.SecondaryName);
            arabic.Visible = hasSecondary;
            if (hasSecondary) UpdateLabel(arabic, reciter.SecondaryName!);
            if (state.Owner.TryGetTarget(out var main))
            {
                UpdateLabel(styles, main.library.ReciterStyles(reciter.Key));
                syncTag.Visible = main.library.ReciterHasTiming(reciter.Key);
            }
            RefreshFavorite();
        }

        public void Unbind()
        {
            IsBound = false;
            state.Current = null;
        }

        public void RefreshFavorite()
        {
            if (state.Current is not { } reciter || !state.Owner.TryGetTarget(out var main)) return;
            var saved = main.library.IsFavorite(reciter.Key);
            var icon = saved ? "starred-symbolic" : "non-starred-symbolic";
            if (favorite.IconName != icon) favorite.IconName = icon;
            favorite.TooltipText = saved
                ? L.F("Remove from Favorites · {0}", reciter.DisplayName)
                : L.F("Add to Favorites · {0}", reciter.DisplayName);
            if (saved) favorite.AddCssClass("accent");
            else favorite.RemoveCssClass("accent");
        }
    }

    private Adw.WrapBox PlayActions(Track[] tracks)
    {
        var actions = WrapControls();
        var playAll = Button(L.T("Play All"), () => playback.PlayTracks(tracks), suggested: true);
        playAll.Sensitive = tracks.Length > 0;
        actions.Append(playAll);
        actions.Append(DownloadButton());
        return actions;
    }

    private static Adw.WrapBox WrapControls()
    {
        var controls = Adw.WrapBox.New();
        controls.ChildSpacing = 12;
        controls.LineSpacing = 10;
        controls.Halign = Gtk.Align.Start;
        return controls;
    }

    private static Gtk.Widget Hero(Gtk.Widget tile, Gtk.Box details)
    {
        var hero = Horizontal(18);
        details.Hexpand = true;
        hero.Append(tile);
        hero.Append(details);
        return hero;
    }

    private static Gtk.Widget Capability(bool timed) => Label(timed ? L.T("Verse Sync") : L.T("Full Audio"), timed ? "tilawa-sync-tag" : "dimmed");
    private static Gtk.Widget Section(string title, string detail, string style = "title-3") =>
        Section(title, Label(detail, "dimmed"), style);

    private static Gtk.Widget Section(string title, Gtk.Widget trailing, string style = "title-3")
    {
        var row = Horizontal(9);
        var heading = Label(title, style);
        heading.Hexpand = true;
        row.Append(heading);
        row.Append(trailing);
        return row;
    }

    private Gtk.Widget CatalogStatus()
    {
        if (library.Failure != null)
            return Status("network-offline-symbolic", L.T("Catalog Unavailable"), library.Failure, Button(L.T("Retry"), Retry, suggested: true));
        var spinner = Gtk.Spinner.New();
        spinner.Start();
        spinner.Halign = Gtk.Align.Center;
        return Status("system-users-symbolic", L.T("Loading Catalog"), L.T("Connecting to MP3Quran…"), spinner);
    }

    private static Gtk.Widget Unavailable(string description) => Status("dialog-warning-symbolic", L.T("Recording Unavailable"), description);
    private static Gtk.Widget NoMatches(string title) => Status("system-search-symbolic", title, L.T("Try another search."));
    private static bool MatchesChapter(ChapterInfo chapter, string query)
    {
        if (query.Length == 0) return true;
        if (int.TryParse(query, out var number)) return chapter.Id == number;
        return Names.MatchesPrecomputed(query, chapter.NameKey, chapter.ArabicKey, chapter.TranslationKey);
    }
}
