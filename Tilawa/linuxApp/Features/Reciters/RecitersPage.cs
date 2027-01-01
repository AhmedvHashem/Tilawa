using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

/// <summary>
/// All reciters in one virtualized grid, reused across filters, search and navigation. The window owns routing and
/// the search text; the page owns its filters, grid and cards.
/// </summary>
internal sealed class RecitersPage : IDisposable
{
    private readonly Catalog catalog;
    private readonly UserLibrary userLibrary;
    private readonly RecitersViewModel viewModel;
    private readonly ReciterCardActions cardActions;
    private readonly Action retry;
    private readonly Action clearSearch;
    private readonly Action collectionsChanged;

    private bool built;
    private bool chipsInitialized;
    private bool syncingChips;
    private bool disposed;
    private long catalogVersion;
    private long showVersion;
    private string query = "";
    private (long CatalogVersion, string Query, string? Riwayah, string? Style, bool Timed)? lastFilterState;
    private Gtk.Label? countLabel;
    private Gtk.Box? filterSlot;
    private Gtk.Box? contentSlot;
    private Gtk.ScrolledWindow? scroll;
    private Gtk.GridView? grid;
    private Gtk.StringList? model;
    private Gtk.Widget? statusWidget;
    private readonly Dictionary<string, ReciterInfo> reciterByModelKey = [];
    private readonly Dictionary<nint, ReciterCard> realizedCards = [];
    private readonly Stack<ReciterCard> cardPool = [];
    private readonly List<(string? Value, Gtk.ToggleButton Chip)> riwayahChipButtons = [];
    private readonly List<(string? Value, Gtk.ToggleButton Chip)> styleChipButtons = [];
    private Gtk.MenuButton? moreRiwayatButton;
    private Gtk.MenuButton? moreStylesButton;
    private Gtk.ToggleButton? verseSyncChip;
    private Gtk.Button? clearFilterChip;
    private Gtk.ToggleButton? allRiwayatChip;

    public Gtk.Box Root { get; } = Vertical();
    public Gtk.Adjustment? ScrollAdjustment => scroll?.Vadjustment;

    /// <param name="openReciter">Routes to a reciter with the card's resolved recording.</param>
    /// <param name="clearSearch">Clears the window's search text for this page.</param>
    public RecitersPage(Catalog catalog, UserLibrary userLibrary, NowPlaying nowPlaying, Action<CatalogKey, EditionInfo?> openReciter,
        Action<Action> changeLibrary, Action retry, Action clearSearch, Action<Gtk.Widget, ReciterInfo> download)
    {
        this.catalog = catalog;
        this.userLibrary = userLibrary;
        this.retry = retry;
        this.clearSearch = clearSearch;
        viewModel = new RecitersViewModel(catalog.MatchingEditions);
        cardActions = new ReciterCardActions(catalog, userLibrary, nowPlaying, CardEdition, openReciter, changeLibrary, download);
        Root.Vexpand = true;
        var weakSelf = new WeakReference<RecitersPage>(this);
        collectionsChanged = () => { if (weakSelf.TryGetTarget(out var self)) self.RefreshFavorites(); };
        userLibrary.CollectionsChanged += collectionsChanged;
    }

    /// <summary>Open and Play use the filtered recording while filters are on, otherwise the reciter's default.</summary>
    private EditionInfo? CardEdition(CatalogKey key) =>
        viewModel.IsFiltering ? viewModel.SelectedEdition(key) : catalog.PreferredEdition(key);

    private static string ModelKey(ReciterInfo reciter) => $"{reciter.Key.Provider}:{reciter.Key.Id}";

    public void Show(string searchText, double initialScroll)
    {
        if (disposed) return;
        query = Text.SearchKey(searchText.Trim());
        EnsureBuilt();
        if (!catalog.Loaded)
        {
            ShowStatus(CatalogStatus(catalog.Failure, retry));
            return;
        }
        EnsureChips();
        Sync();
        var version = ++showVersion;
        if (scroll?.Vadjustment is { } adj)
        {
            GLib.Functions.IdleAdd(200, () =>
            {
                if (disposed || version != showVersion || !Root.GetMapped()) return false;
                adj.Value = Math.Clamp(initialScroll, 0, Math.Max(0, adj.Upper - adj.PageSize));
                return false;
            });
        }
    }

    public void Search(string searchText)
    {
        if (disposed) return;
        query = Text.SearchKey(searchText.Trim());
        Sync();
    }

    /// <summary>Drops filter results and chips built from the previous catalog. The window shows the page again.</summary>
    public void ResetCatalog()
    {
        viewModel.Invalidate();
        catalogVersion++;
        lastFilterState = null;
        reciterByModelKey.Clear();
        foreach (var reciter in catalog.Reciters)
            reciterByModelKey[ModelKey(reciter)] = reciter;

        if (filterSlot != null)
        {
            for (var child = filterSlot.GetFirstChild(); child != null; child = filterSlot.GetFirstChild())
                filterSlot.Remove(child);
            chipsInitialized = false;
            riwayahChipButtons.Clear();
            styleChipButtons.Clear();
            moreRiwayatButton = null;
            moreStylesButton = null;
            verseSyncChip = null;
            clearFilterChip = null;
            allRiwayatChip = null;
        }
    }

    private void RefreshFavorites()
    {
        if (disposed) return;
        foreach (var card in realizedCards.Values)
            if (card.IsBound) card.RefreshFavorite();
    }

    private void EnsureBuilt()
    {
        if (built) return;
        built = true;

        var header = Vertical(18);
        var sectionRow = Horizontal(9);
        var heading = Label(L.T("All Reciters"), "title-3");
        heading.Hexpand = true;
        countLabel = Label("", "dimmed");
        sectionRow.Append(heading);
        sectionRow.Append(countLabel);
        header.Append(sectionRow);

        filterSlot = Vertical();
        filterSlot.Visible = false;
        header.Append(filterSlot);

        var headerClamp = Adw.Clamp.New();
        headerClamp.MaximumSize = 1200;
        var paddedHeader = Pad(header, 0, 28);
        paddedHeader.MarginTop = 24;
        paddedHeader.MarginBottom = 10;
        headerClamp.Child = paddedHeader;
        Root.Append(headerClamp);

        contentSlot = Vertical();
        contentSlot.Vexpand = true;
        Root.Append(contentSlot);

        model = Gtk.StringList.New([]);
        var selection = Gtk.NoSelection.New(model);
        var factory = Gtk.SignalListItemFactory.New();
        var weakSelf = new WeakReference<RecitersPage>(this);
        factory.OnSetup += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item || !weakSelf.TryGetTarget(out var self)) return;
            item.Activatable = false;
            item.Selectable = false;
            item.Focusable = false;
            var card = self.cardPool.Count > 0 ? self.cardPool.Pop() : new ReciterCard(self.cardActions);
            self.realizedCards[item.Handle.DangerousGetHandle()] = card;
            item.Child = card.Root;
        };
        factory.OnBind += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item || !weakSelf.TryGetTarget(out var self)) return;
            if (!self.realizedCards.TryGetValue(item.Handle.DangerousGetHandle(), out var card)) return;
            if (item.GetItem() is Gtk.StringObject keyObj && self.reciterByModelKey.TryGetValue(keyObj.GetString(), out var reciter))
                card.Bind(reciter);
        };
        factory.OnUnbind += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item || !weakSelf.TryGetTarget(out var self)) return;
            if (self.realizedCards.TryGetValue(item.Handle.DangerousGetHandle(), out var card))
                card.Unbind();
        };
        factory.OnTeardown += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item || !weakSelf.TryGetTarget(out var self)) return;
            if (self.realizedCards.Remove(item.Handle.DangerousGetHandle(), out var card))
            {
                item.Child = null;
                if (!self.disposed) self.cardPool.Push(card);
            }
        };

        grid = Gtk.GridView.New(selection, factory);
        grid.AddCssClass("tilawa-reciter-grid");
        grid.MinColumns = 1;
        grid.MaxColumns = 4;
        grid.EnableRubberband = false;
        grid.SingleClickActivate = false;
        grid.TabBehavior = Gtk.ListTabBehavior.All;
        grid.MarginStart = 20;
        grid.MarginEnd = 20;
        grid.MarginBottom = 20;

        var clampScrollable = Adw.ClampScrollable.New();
        clampScrollable.MaximumSize = 1200;
        clampScrollable.Child = grid;
        scroll = Scroll(clampScrollable);
        contentSlot.Append(scroll);
    }

    private void ShowStatus(Gtk.Widget status)
    {
        if (scroll != null) scroll.Visible = false;
        if (contentSlot == null) return;
        if (statusWidget != null)
        {
            contentSlot.Remove(statusWidget);
            statusWidget = null;
        }
        var clamp = Adw.Clamp.New();
        clamp.MaximumSize = 1200;
        clamp.Vexpand = true;
        clamp.Child = Pad(status, 14, 28);
        statusWidget = clamp;
        contentSlot.Append(clamp);
    }

    private void HideStatus()
    {
        if (contentSlot != null && statusWidget != null)
        {
            contentSlot.Remove(statusWidget);
            statusWidget = null;
        }
        if (scroll != null) scroll.Visible = true;
    }

    private void EnsureChips()
    {
        if (chipsInitialized || filterSlot == null) return;
        chipsInitialized = true;
        filterSlot.Append(BuildFilterChips());
        filterSlot.Visible = true;
    }

    private void Sync()
    {
        if (!catalog.Loaded || model == null || countLabel == null) return;

        SyncFilterChipStates(viewModel.IsFiltering);

        var filterState = (catalogVersion, query, viewModel.Riwayah, viewModel.Style, viewModel.SyncOnly);
        if (lastFilterState == filterState) return;
        lastFilterState = filterState;

        var matches = viewModel.Filter(catalog.Reciters, query).Select(ModelKey).ToList();

        countLabel.Label_ = L.F("{0:N0} of {1:N0}", matches.Count, catalog.Reciters.Length);
        if (filterSlot != null) filterSlot.Visible = catalog.Reciters.Length > 0;

        if (matches.Count == 0)
        {
            model.Splice(0, model.GetNItems(), []);
            ShowStatus(catalog.Reciters.Length == 0
                ? Status("system-users-symbolic", L.T("No Reciters"), L.T("There are no reciters in the catalog yet."))
                : Status("system-search-symbolic", L.T("No Matching Reciters"), L.T("Try another name or clear the filters."),
                    Button(L.T("Clear Filters"), ClearFilters)));
            return;
        }

        HideStatus();
        model.Splice(0, model.GetNItems(), [.. matches]);
    }

    /// <summary>
    /// The filter bar as the other apps lay it out at this width: the riwayah chips on one row, then the style
    /// chips, Verse Sync and Clear. A chosen chip takes the accent.
    /// </summary>
    private Gtk.Widget BuildFilterChips()
    {
        var weakSelf = new WeakReference<RecitersPage>(this);
        var bar = Vertical(8);
        var riwayat = ChipRow();
        AddChips(riwayat, L.T("All riwayat"), L.T("More riwayat"), catalog.FilterRiwayat, catalog.MoreRiwayat,
            value => Text.ShortRiwayah(catalog.RiwayahLabel(value)), catalog.RiwayahLabel,
            (page, value) => page.viewModel.Riwayah = value, riwayahChipButtons, out moreRiwayatButton, out allRiwayatChip);
        bar.Append(riwayat);

        var others = ChipRow();
        AddChips(others, L.T("All recordings"), L.T("More recordings"), catalog.FilterStyles, catalog.MoreStyles,
            catalog.StyleLabel, catalog.StyleLabel,
            (page, value) => page.viewModel.Style = value, styleChipButtons, out moreStylesButton, out _);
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
        verseSyncChip.Active = viewModel.SyncOnly;
        verseSyncChip.TooltipText = L.T("Reciters with ayah timing on at least one recording");
        verseSyncChip.AddCssClass("tilawa-chip");
        verseSyncChip.OnToggled += (sender, _) =>
        {
            if (sender is not Gtk.ToggleButton toggle || !weakSelf.TryGetTarget(out var self) || self.syncingChips) return;
            self.viewModel.SyncOnly = toggle.Active;
            self.Sync();
        };
        others.Append(verseSyncChip);
        clearFilterChip = Gtk.Button.NewWithLabel(L.T("Clear"));
        clearFilterChip.OnClicked += (_, _) => { if (weakSelf.TryGetTarget(out var self)) self.ClearFilters(); };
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
            Func<string, string> label, Func<string, string> fullLabel, Action<RecitersPage, string?> choose,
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
                    if (sender is not Gtk.ToggleButton toggle || !weakSelf.TryGetTarget(out var self)) return;
                    if (self.syncingChips || !toggle.Active) return;
                    choose(self, option);
                    self.Sync();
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
                    item(menu, fullLabel(option), () =>
                    {
                        if (!weakSelf.TryGetTarget(out var self)) return;
                        choose(self, option);
                        self.Sync();
                    });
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
        var riwayah = viewModel.Riwayah;
        var style = viewModel.Style;
        var timed = viewModel.SyncOnly;
        var wasSyncing = syncingChips;
        syncingChips = true;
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
                var chosen = riwayah != null && catalog.MoreRiwayat.Contains(riwayah);
                moreRiwayatButton.Label = chosen ? catalog.RiwayahLabel(riwayah!) : L.T("More");
                AccessibleName(moreRiwayatButton, chosen ? catalog.RiwayahLabel(riwayah!) : L.T("More riwayat"));
                if (chosen) moreRiwayatButton.AddCssClass("tilawa-chosen");
                else moreRiwayatButton.RemoveCssClass("tilawa-chosen");
            }
            if (moreStylesButton != null)
            {
                var chosen = style != null && catalog.MoreStyles.Contains(style);
                moreStylesButton.Label = chosen ? catalog.StyleLabel(style!) : L.T("More");
                AccessibleName(moreStylesButton, chosen ? catalog.StyleLabel(style!) : L.T("More recordings"));
                if (chosen) moreStylesButton.AddCssClass("tilawa-chosen");
                else moreStylesButton.RemoveCssClass("tilawa-chosen");
            }
        }
        finally
        {
            syncingChips = wasSyncing;
        }
    }

    private void ClearFilters()
    {
        viewModel.Clear();
        query = "";
        clearSearch();
        Sync();
        allRiwayatChip?.GrabFocus();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        userLibrary.CollectionsChanged -= collectionsChanged;
        cardPool.Clear();
    }
}
