using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

internal sealed partial class MainWindow
{
    private Gtk.ListBoxRow? chapterToReveal;
    private readonly List<(Gtk.ListBoxRow Row, Gtk.Button Play, Recording Recording)> rowPlayers = [];
    private string Query => Names.SearchKey(CurrentPage.Query.Trim());

    // Persistent virtualized Reciters page widgets (reused across filter/search/navigation).
    private bool recitersPageBuilt;
    private bool recitersChipsInitialized;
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

    private void SyncReciterModel()
    {
        if (!library.Loaded || recitersModel == null || recitersCountLabel == null) return;

        var query = Query;
        var filtering = riwayah != null || style != null || timed;
        SyncFilterChipStates(filtering);

        var matches = new List<string>(library.Reciters.Length);
        foreach (var reciter in library.Reciters)
        {
            if (!Names.MatchesPrecomputed(query, reciter.NameKey, reciter.ArabicKey)) continue;
            if (filtering)
            {
                var ok = false;
                foreach (var e in library.Editions(reciter.Key))
                {
                    if ((riwayah == null || e.Riwayah == riwayah) && (style == null || e.Style == style) && (!timed || e.Timed))
                    {
                        ok = true;
                        break;
                    }
                }
                if (!ok) continue;
            }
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

    private void RenderCatalog(bool featured)
    {
        if (featured) body.Append(Label(L.T("Home"), "title-1"));
        if (!library.Loaded)
        {
            body.Append(CatalogStatus());
            return;
        }
        var reciters = library.Reciters.Where(reciter => library.Editions(reciter.Key).Any(e => e.Featured)).ToArray();
        body.Append(Section(L.T("Featured Reciters"), L.Number(reciters.Length)));
        if (reciters.Length == 0)
        {
            body.Append(Status("system-users-symbolic", L.T("No Reciters"), L.T("There are no reciters in the catalog yet.")));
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
            cards.Append(card.Root);
        }
        body.Append(cards);
    }

    /// <summary>
    /// The filter bar as the other apps lay it out at this width: the riwayah chips on one row, then the style
    /// chips, Verse Sync and Clear. A chosen chip takes the accent.
    /// </summary>
    private Gtk.Widget BuildFilterChips()
    {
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
        verseSyncChip.TooltipText = L.T("Only reciters with verified ayah timing");
        verseSyncChip.AddCssClass("tilawa-chip");
        verseSyncChip.OnToggled += (_, _) =>
        {
            if (restoringPage) return;
            timed = verseSyncChip.Active;
            SyncReciterModel();
        };
        others.Append(verseSyncChip);
        clearFilterChip = Gtk.Button.NewWithLabel(L.T("Clear"));
        clearFilterChip.OnClicked += (_, _) => ClearFilters(clearSearch: false);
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
                chip.OnToggled += (_, _) =>
                {
                    if (restoringPage || !chip.Active) return;
                    choose(option);
                    SyncReciterModel();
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
        private readonly MainWindow owner;
        private readonly Gtk.Button button;
        private readonly AvatarTile avatar;
        private readonly Gtk.Label name;
        private readonly Gtk.Label arabic;
        private readonly Gtk.Label styles;
        private readonly Gtk.Label syncTag;
        private readonly Gtk.Button favorite;
        private readonly Gtk.MenuButton menu;

        public Gtk.Overlay Root { get; }
        public ReciterInfo? Current { get; private set; }
        public bool IsBound { get; private set; }

        public ReciterCardHolder(MainWindow owner)
        {
            this.owner = owner;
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
            button.OnClicked += (_, _) => { if (Current != null) owner.OpenReciter(Current.Key); };
            Root.Child = button;

            var controls = Pad(Horizontal(2), 5, 5);
            controls.Halign = Gtk.Align.End;
            controls.Valign = Gtk.Align.Start;
            favorite = Icon("tilawa-heart-symbolic", "", () =>
            {
                if (Current != null) owner.ChangeLibrary(() => owner.library.ToggleFavorite(Current));
            });
            favorite.Valign = Gtk.Align.Center;
            favorite.AddCssClass("circular");
            favorite.AddCssClass("tilawa-card-action");
            controls.Append(favorite);

            menu = MenuButton(Root, "view-more-symbolic", "", (m, item) =>
            {
                if (Current is not { } reciter) return;
                item(m, L.T("Open Reciter"), () => owner.OpenReciter(reciter.Key));
                item(m, owner.library.IsFavorite(reciter.Key) ? L.T("Remove from Favorites") : L.T("Add to Favorites"),
                    () => owner.ChangeLibrary(() => owner.library.ToggleFavorite(reciter)));
                if (owner.library.PreferredEdition(reciter.Key) is { } preferred)
                {
                    item(m, L.T("Play Complete Muṣḥaf"), () => owner.playback.PlayTracks(owner.library.Queue(preferred)));
                    item(m, L.T("Shuffle Surahs"), () => owner.playback.Shuffle(owner.library.Queue(preferred)));
                }
            });
            menu.AddCssClass("tilawa-card-action");
            menu.AddCssClass("circular");
            controls.Append(menu);
            Root.AddOverlay(controls);
            Context(Root, menu);
        }

        public void Bind(ReciterInfo reciter)
        {
            Current = reciter;
            IsBound = true;
            AccessibleName(button, reciter.DisplayName);
            avatar.Bind(reciter.ArtworkName);
            UpdateLabel(name, reciter.DisplayName);
            var hasSecondary = !string.IsNullOrEmpty(reciter.SecondaryName);
            arabic.Visible = hasSecondary;
            if (hasSecondary) UpdateLabel(arabic, reciter.SecondaryName!);
            UpdateLabel(styles, owner.library.ReciterStyles(reciter.Key));
            syncTag.Visible = owner.library.ReciterHasTiming(reciter.Key);
            menu.TooltipText = L.F("Actions for {0}", reciter.DisplayName);
            RefreshFavorite();
        }

        public void Unbind()
        {
            IsBound = false;
            Current = null;
        }

        public void RefreshFavorite()
        {
            if (Current is not { } reciter) return;
            var saved = owner.library.IsFavorite(reciter.Key);
            var icon = saved ? "tilawa-heart-filled-symbolic" : "tilawa-heart-symbolic";
            if (favorite.IconName != icon) favorite.IconName = icon;
            favorite.TooltipText = saved
                ? L.F("Remove from Favorites · {0}", reciter.DisplayName)
                : L.F("Add to Favorites · {0}", reciter.DisplayName);
            if (saved) favorite.AddCssClass("accent");
            else favorite.RemoveCssClass("accent");
        }
    }

    private Gtk.Button FavoriteButton(ReciterInfo reciter)
    {
        var saved = library.IsFavorite(reciter.Key);
        var button = Icon(saved ? "tilawa-heart-filled-symbolic" : "tilawa-heart-symbolic",
            saved ? L.F("Remove from Favorites · {0}", reciter.DisplayName) : L.F("Add to Favorites · {0}", reciter.DisplayName),
            () => ChangeLibrary(() => library.ToggleFavorite(reciter)));
        button.Valign = Gtk.Align.Center;
        button.AddCssClass("circular");
        if (saved) button.AddCssClass("accent");
        return button;
    }

    private void RenderReciter(ReciterInfo? reciter)
    {
        if (reciter == null)
        {
            body.Append(library.Loaded ? Unavailable(L.T("This reciter is no longer in the catalog.")) : CatalogStatus());
            return;
        }
        var editions = library.Editions(reciter.Key).ToArray();
        var groups = editions.GroupBy(e => e.Riwayah).ToArray();
        var timedCount = editions.Count(e => e.Timed);
        var details = Vertical(6);
        details.Append(Label(reciter.DisplayName, "title-1", wrap: true));
        if (!string.IsNullOrEmpty(reciter.SecondaryName)) details.Append(ArabicLabel(reciter.SecondaryName, "title-3"));
        details.Append(Label(L.N(editions.Length, "{0} edition", "{0} editions") + " · " + L.N(groups.Length, "{0} riwayah", "{0} riwayat")
            + (timedCount > 0 ? " · " + L.N(timedCount, "Verse Sync in {0} edition", "Verse Sync in {0} editions") : ""), "dimmed", wrap: true));
        var actions = Horizontal(6);
        var preferred = library.PreferredEdition(reciter.Key);
        var play = Button(L.T("Play"), () => { if (preferred != null) playback.PlayTracks(library.Queue(preferred)); }, suggested: true);
        play.Sensitive = preferred != null;
        actions.Append(play);
        actions.Append(FavoriteButton(reciter));
        details.Append(actions);
        body.Append(Hero(Avatar(reciter, 102), details));

        if (editions.Length == 0)
            body.Append(Status("audio-x-generic-symbolic", L.T("No Recording Editions"), L.T("This reciter has no available recording editions.")));
        foreach (var group in groups)
        {
            body.Append(Section(group.First().DisplayRiwayah, L.N(group.Count(), "{0} style", "{0} styles")));
            var list = List(false);
            foreach (var edition in group.OrderByDescending(e => e.Featured).ThenBy(e => e.Style, StringComparer.CurrentCulture))
            {
                var row = Row(edition.DisplayStyle, edition.Timed
                    ? L.N(edition.Available.Count, "{0} surah · Follow the verified āyah timing", "{0} surahs · Follow the verified āyah timing")
                    : L.N(edition.Available.Count, "{0} surah · Continuous audio, no timing map", "{0} surahs · Continuous audio, no timing map"));
                if (edition.Featured) row.AddSuffix(Label(L.T("Featured"), "caption-heading"));
                row.AddSuffix(Capability(edition.Timed));
                row.AddSuffix(Gtk.Image.NewFromIconName("go-next-symbolic"));
                row.Activatable = true;
                row.OnActivated += (_, _) => OpenEdition(edition.Key);
                list.Append(row);
            }
            list.ActivateOnSingleClick = true;
            body.Append(list);
        }
    }

    private void RenderEdition(EditionInfo? edition)
    {
        if (edition == null)
        {
            body.Append(library.Loaded ? Unavailable(L.T("This recording is no longer in the catalog.")) : CatalogStatus());
            return;
        }
        var tracks = library.Queue(edition);
        var details = Vertical(6);
        details.Append(Label(L.T("Recording Edition"), "caption-heading"));
        var headings = Horizontal(12);
        headings.Append(Label(edition.DisplayStyle, "title-1", wrap: true));
        // The style's Arabic name beside it; none in the Arabic interface.
        if (!L.IsArabic) headings.Append(ArabicLabel(edition.ArabicStyle, "title-3"));
        details.Append(headings);
        details.Append(Label(string.Join(" · ", library.Reciter(edition.Reciter)?.DisplayName, edition.DisplayRiwayah,
                L.N(tracks.Length, "{0} surah", "{0} surahs"), L.N(tracks.Sum(t => t.Chapter.Ayahs), "{0} āyah", "{0} āyāt")),
            "dimmed", wrap: true));
        var actions = PlayActions(tracks);
        if (edition.Timed) actions.Append(Label(L.T("Verse Sync"), "tilawa-ayah-pill"));
        details.Append(actions);
        var reciter = library.Reciter(edition.Reciter);
        Gtk.Widget heroTile = reciter != null
            ? Avatar(reciter, 102)
            : Tile(edition.ArabicStyle.Length > 0 ? edition.ArabicStyle[..1] : "م", 102, 102, "tilawa-avatar", "tilawa-ornament-tile");
        body.Append(Hero(heroTile, details));

        var query = Query;
        var shown = new List<(Track Track, int Index)>(tracks.Length);
        for (var i = 0; i < tracks.Length; i++)
            if (MatchesChapter(tracks[i].Chapter, query)) shown.Add((tracks[i], i));
        if (shown.Count == 0)
        {
            body.Append(tracks.Length == 0 ? Unavailable(L.T("This edition has no available surahs.")) : NoMatches(L.T("No Matching Surahs")));
            return;
        }
        body.Append(Section(L.T("Surahs"), L.Number(shown.Count)));
        var list = List();
        foreach (var (track, index) in shown)
        {
            var recording = track.Recording;
            var row = SurahRow(recording, track.Chapter,
                L.N(track.Chapter.Ayahs, "{0} āyah", "{0} āyāt"),
                () => PlayOrToggle(recording, () => playback.PlayTracks(tracks, index)), editionRow: true, resolvedTrack: track);
            list.Append(row);
            if (selectedChapter == track.Chapter.Id)
            {
                list.SelectRow(row);
                chapterToReveal = row;
            }
        }
        body.Append(list);
    }

    private Adw.WrapBox PlayActions(Track[] tracks)
    {
        var actions = WrapControls();
        var playAll = Button(L.T("Play All"), () => playback.PlayTracks(tracks), suggested: true);
        var shuffle = Button(L.T("Shuffle"), () => playback.Shuffle(tracks));
        playAll.Sensitive = shuffle.Sensitive = tracks.Length > 0;
        actions.Append(playAll);
        actions.Append(shuffle);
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
    private static Gtk.Widget Section(string title, string detail)
    {
        var row = Horizontal(9);
        var heading = Label(title, "title-3");
        heading.Hexpand = true;
        row.Append(heading);
        row.Append(Label(detail, "dimmed"));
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
        var allDigits = true;
        var parsed = 0;
        foreach (var c in query)
        {
            var digit = char.GetNumericValue(c);
            if (!char.IsDigit(c) || digit < 0 || digit > 9)
            {
                allDigits = false;
                break;
            }
            parsed = parsed * 10 + (int)digit;
            if (parsed > 999) { allDigits = false; break; }
        }
        if (allDigits) return chapter.Id == parsed;
        return Names.MatchesPrecomputed(query, chapter.NameKey, chapter.ArabicKey, chapter.TranslationKey);
    }
}
