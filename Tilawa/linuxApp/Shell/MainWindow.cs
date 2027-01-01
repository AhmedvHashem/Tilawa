using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

/// <summary>
/// The window: sidebar, header, search, page stack, queue and player. It routes between the pages, which it creates
/// once with their inputs and callbacks, and passes them the app's changes while they show.
/// </summary>
internal sealed class MainWindow
{
    private readonly CancellationTokenSource lifetime = new();
    private readonly Adw.Application application;
    private readonly AppDependencies library;
    private readonly NowPlaying nowPlaying;
    private readonly AppRouter router = new();
    private readonly SurahLengths lengths;
    private readonly RecordingActions actions;
    private readonly Mpris? mpris;
    private readonly Updates? updates;
    private readonly Adw.ApplicationWindow window;
    private readonly Adw.Banner updateBanner = Adw.Banner.New("");
    private readonly Adw.NavigationSplitView navigation = Adw.NavigationSplitView.New();
    private readonly Adw.OverlaySplitView queueSplit = Adw.OverlaySplitView.New();
    // The queue and the reader share the split's side panel, one at a time.
    private readonly Gtk.Stack panels = Gtk.Stack.New();
    private readonly Gtk.Box sidebar = Vertical(3);
    private readonly Gtk.Box main = Vertical();
    private readonly Gtk.Stack pageStack = Gtk.Stack.New();
    private readonly Gtk.Box reciterHost = Vertical();
    private readonly Gtk.Box collectionHeader = Horizontal();
    private readonly Gtk.SearchBar searchBar = Gtk.SearchBar.New();
    private readonly Gtk.SearchEntry search = Gtk.SearchEntry.New();
    private readonly Adw.WindowTitle title = Adw.WindowTitle.New(L.T("Home"), "");
    private readonly Gtk.Button back;
    private readonly Gtk.Button destinations;
    private readonly Gtk.Button searchButton;
    private readonly Gtk.Button queueButton;
    private readonly Gtk.Button readerButton;
    private readonly Gtk.Button clearHistory;
    private readonly Dictionary<string, Gtk.ListBoxRow> sidebarRows = [];
    private readonly List<Gtk.ListBox> sidebarLists = [];
    private Gio.SimpleAction? previousSurahAction, nextSurahAction, previousAyahAction, nextAyahAction;
    private Gtk.Label? favoritesCountLabel;
    private Gtk.Label? downloadsCountLabel;
    private Gtk.Box? userCollectionsSidebarSlot;
    private readonly HomePage homePage;
    private readonly RecitersPage recitersPage;
    private readonly HistoryPage historyPage;
    private readonly CollectionPage collectionPage;
    private readonly DownloadsPage downloadsPage;
    private readonly ImportsPage importsPage;
    private Gtk.Label? importsCountLabel;
    private string importsShown = "";
    // Surah rows outlive a reciter page, so opening the next reciter binds rows instead of building them.
    private readonly Stack<ReciterSurahRow> reciterRows = [];
    private readonly PlayerBar playerBar;
    private readonly QueuePane queue;
    private readonly ReaderPane reader;
    private readonly SettingsDialog settings;
    private bool restoringPage;
    private bool queueSidebarOpen;
    private int? pendingChapter;
    private ReciterDetailPage? reciterPage;
    private long renderVersion;
    private uint durationProbeTimer;
    private UpdateState announcedUpdate;

    public bool RestartRequested { get; private set; }

    public MainWindow(Adw.Application application, AppDependencies app)
    {
        this.application = application;
        library = app;
        nowPlaying = app.NowPlaying;
        window = Adw.ApplicationWindow.New(application);
        window.Title = "Tilawa";
        window.SetDefaultSize(1200, 780);
        window.SetSizeRequest(442, 420);
        Gtk.IconTheme.GetForDisplay(window.GetDisplay()).AddSearchPath(Path.Combine(AppContext.BaseDirectory, "icons"));
        window.IconName = "com.hashem.Tilawa";

        var css = Gtk.CssProvider.New();
        css.LoadFromResource("/com/hashem/Tilawa/layout.css");
        Gtk.StyleContext.AddProviderForDisplay(window.GetDisplay(), css, 600);
        lengths = new SurahLengths(nowPlaying, library.Downloads);
        actions = new RecordingActions(library.Catalog, library.UserLibrary, library.History, nowPlaying, lengths, key => OpenReciter(key),
            (key, chapter) => OpenEdition(key, chapter), recording => NameCollection(adding: recording), ChangeLibrary, ScheduleDurationProbe,
            library.Downloads, library.Imports, () => settings!.Present(), Switch, Retry, window);
        Action<Gtk.Widget, ReciterInfo> downloadReciter = (anchor, reciter) => DownloadControls.ShowReciterPopover(anchor, reciter, actions);
        var cardActions = new ReciterCardActions(library.Catalog, library.UserLibrary, nowPlaying, library.Catalog.PreferredEdition,
            (key, edition) => OpenReciter(key, edition), ChangeLibrary, downloadReciter);
        homePage = new HomePage(actions, cardActions, Switch, Retry);
        recitersPage = new RecitersPage(library.Catalog, library.UserLibrary, nowPlaying, (key, edition) => OpenReciter(key, edition), ChangeLibrary, Retry,
            () => router.Page.Query = search.Text_ = "", downloadReciter);
        historyPage = new HistoryPage(actions, () => Switch(AppRouter.Reciters), Retry);
        collectionPage = new CollectionPage(actions, Retry);
        downloadsPage = new DownloadsPage(actions);
        importsPage = new ImportsPage(actions, () =>
        {
            router.Page.Query = search.Text_ = "";
            importsPage!.Show("");
        });
        queue = new QueuePane(actions, () => PanelOpen("queue"));
        reader = new ReaderPane(nowPlaying, ChangeLibrary);
        playerBar = new PlayerBar(actions, window.Announce);
        settings = new SettingsDialog(window, playerBar.AccentProbe, () =>
        {
            playerBar.Redraw();
            reader.Redraw();
            mpris?.RefreshArtwork();
        }, ChangeLibrary, library, Switch);
        library.Announced += text => window.Announce(text, Gtk.AccessibleAnnouncementPriority.Medium);
        library.Downloads.Changed += () =>
        {
            if (downloadsCountLabel != null) UpdateLabel(downloadsCountLabel, L.Number(library.Downloads.SavedCount));
        };

        var sidebarHeader = Adw.HeaderBar.New();
        sidebarHeader.TitleWidget = Adw.WindowTitle.New("Tilawa", "");
        sidebarHeader.ShowEndTitleButtons = false;
        var mainMenu = MenuButton(sidebarHeader, "open-menu-symbolic", L.T("Main Menu"), (menu, item) =>
        {
            item(menu, L.T("Import from YouTube…"), () => ImportDialogs.Ask(actions));
            item(menu, L.T("Preferences"), settings.Present);
            item(menu, L.T("Keyboard Shortcuts"), ShowShortcuts);
            item(menu, L.T("Quit"), application.Quit);
        });
        sidebarHeader.PackStart(mainMenu);
        var sidebarView = Adw.ToolbarView.New();
        sidebarView.AddTopBar(sidebarHeader);
        sidebarView.Content = Scroll(Pad(sidebar, 6, 8));
        navigation.Sidebar = Adw.NavigationPage.New(sidebarView, L.T("Library"));
        navigation.MinSidebarWidth = 190;
        navigation.MaxSidebarWidth = 240;
        navigation.SidebarWidthFraction = 0.2;

        var header = Adw.HeaderBar.New();
        header.ShowStartTitleButtons = false;
        header.ShowBackButton = false;
        header.TitleWidget = title;
        back = Icon("go-previous-symbolic", L.T("Back"), Back);
        destinations = Icon("sidebar-show-symbolic", L.T("Show Library"), () => navigation.ShowContent = false);
        searchButton = Icon("system-search-symbolic", L.T("Search"), ToggleSearch);
        queueButton = Icon("tilawa-queue-symbolic", L.T("Show Queue"), () => TogglePanel("queue"));
        readerButton = Icon("tilawa-reader-symbolic", L.T("Show Reader"), () => TogglePanel("reader"));
        clearHistory = Icon("edit-clear-all-symbolic", L.T("Clear History"), ConfirmClearHistory);
        header.PackStart(destinations);
        header.PackStart(back);
        header.PackEnd(queueButton);
        header.PackEnd(readerButton);
        header.PackEnd(searchButton);
        header.PackEnd(clearHistory);
        header.PackEnd(collectionHeader);

        search.SearchDelay = 125;
        search.Hexpand = true;
        searchBar.Child = search;
        searchBar.ShowCloseButton = true;
        searchBar.ConnectEntry(search);
        searchBar.OnNotify += (_, props) =>
        {
            if (props.Pspec.GetName() != "search-mode-enabled" || restoringPage) return;
            router.Page.Search = searchBar.SearchModeEnabled;
        };
        search.OnSearchChanged += (_, _) =>
        {
            var query = search.Text_ ?? "";
            if (!restoringPage && router.Searchable && router.Page.Query != query)
            {
                router.Page.Query = query;
                if (router.At(AppRouter.Reciters)) recitersPage.Search(query);
                else if (reciterPage != null) reciterPage.Search(query);
                else if (router.At(AppRouter.History)) historyPage.Search(query);
                else if (router.At(AppRouter.Imports)) importsPage.Show(query);
                else if (router.IsCollection && router.Current == null) collectionPage.Show(router.CollectionId, query, keepScroll: false);
            }
        };
        search.OnStopSearch += (_, _) => searchBar.SearchModeEnabled = false;

        reciterHost.Vexpand = true;

        pageStack.TransitionType = Gtk.StackTransitionType.None;
        pageStack.Hhomogeneous = false;
        pageStack.Vhomogeneous = false;
        pageStack.Vexpand = true;
        pageStack.AddNamed(homePage.Root, "home");
        pageStack.AddNamed(recitersPage.Root, "reciters");
        pageStack.AddNamed(historyPage.Root, "history");
        pageStack.AddNamed(collectionPage.Root, "collection");
        pageStack.AddNamed(downloadsPage.Root, "downloads");
        pageStack.AddNamed(importsPage.Root, "imports");
        pageStack.AddNamed(reciterHost, "reciter");

        updateBanner.Revealed = false;
        updateBanner.ButtonStyle = Adw.BannerButtonStyle.Suggested;
        updateBanner.OnButtonClicked += (_, _) => HandleUpdateAction();
        main.Append(updateBanner);
        main.Append(searchBar);
        main.Append(pageStack);

        var contentView = Adw.ToolbarView.New();
        contentView.AddTopBar(header);
        contentView.Content = main;

        queueSplit.Content = contentView;
        panels.AddNamed(queue.Root, "queue");
        panels.AddNamed(reader.Root, "reader");
        queueSplit.Sidebar = panels;
        queueSplit.SidebarPosition = Gtk.PackType.End;
        queueSplit.MinSidebarWidth = 270;
        queueSplit.MaxSidebarWidth = 376;
        queueSplit.SidebarWidthFraction = 0.31;
        queueSplit.ShowSidebar = false;
        queueSplit.OnNotify += (_, props) =>
        {
            if (props.Pspec.GetName() == "show-sidebar") SyncPanels();
        };
        SyncPanels();
        navigation.Content = Adw.NavigationPage.New(queueSplit, "Tilawa");
        navigation.ShowContent = true;
        var root = Adw.ToolbarView.New();
        root.Content = navigation;
        root.AddBottomBar(playerBar.Root);
        window.Content = root;

        var breakpoint = Adw.Breakpoint.New(Adw.BreakpointCondition.Parse("max-width: 790px")!);
        using var yes = new GObject.Value(true);
        breakpoint.AddSetter(navigation, "collapsed", yes);
        breakpoint.AddSetter(queueSplit, "collapsed", yes);
        breakpoint.AddSetter(destinations, "visible", yes);
        var queueBreakpoint = Adw.Breakpoint.New(Adw.BreakpointCondition.Parse("min-width: 791px and max-width: 1030px")!);
        queueBreakpoint.AddSetter(queueSplit, "collapsed", yes);
        window.AddBreakpoint(breakpoint);
        window.AddBreakpoint(queueBreakpoint);
        destinations.Visible = false;

        RegisterCommand(application, "menu", "F10", () =>
        {
            if (navigation.Collapsed) navigation.ShowContent = false;
            mainMenu.Popup();
        });
        RegisterCommand(application, "preferences", "<Primary>comma", settings.Present);
        RegisterCommand(application, "new-collection", "<Primary>n", () => NameCollection());
        RegisterCommand(application, "search", "<Primary>f", ToggleSearch);
        RegisterCommand(application, "back", "<Alt>Left", Back);
        RegisterCommand(application, "queue", "<Primary>j", () => TogglePanel("queue"));
        Gtk.Widget[] areas = [sidebarView, main, panels, playerBar.Root];
        RegisterCommand(application, "next-area", "F6", () => FocusArea(areas, 1));
        RegisterCommand(application, "previous-area", "<Shift>F6", () => FocusArea(areas, -1));
        RegisterCommand(application, "quit", "<Primary>q", application.Quit);
        previousSurahAction = RegisterCommand(application, "previous-surah", null, nowPlaying.PreviousSurah);
        nextSurahAction = RegisterCommand(application, "next-surah", null, nowPlaying.NextSurah);
        previousAyahAction = RegisterCommand(application, "previous-ayah", null, nowPlaying.PreviousAyah);
        nextAyahAction = RegisterCommand(application, "next-ayah", null, nowPlaying.NextAyah);
        SyncTransportActions();
        var keys = Gtk.EventControllerKey.New();
        keys.OnKeyPressed += (_, args) =>
        {
            if (args.Keyval != 0x20 || (args.State & (Gdk.ModifierType.ControlMask | Gdk.ModifierType.AltMask)) != 0
                || Typing || window.FocusWidget is Gtk.Button or Gtk.Range or Gtk.ListBoxRow) return false;
            nowPlaying.Toggle();
            return true;
        };
        window.AddController(keys);
        // Escape in the reader closes it and returns to the button that opened it.
        var readerKeys = Gtk.EventControllerKey.New();
        readerKeys.OnKeyPressed += (_, args) =>
        {
            if (args.Keyval != 0xff1b) return false;
            TogglePanel("reader");
            readerButton.GrabFocus();
            return true;
        };
        reader.Root.AddController(readerKeys);
        // Ctrl+←/→ move by surah and Ctrl+Shift+←/→ by āyah, as ⌘←/→ and ⌥⌘←/→ do on macOS; GNOME keeps
        // Ctrl+Alt+←/→ for workspaces. They are not accelerators, which would take word movement from text
        // fields. The window takes them before its lists and scrolled windows do.
        var transportKeys = Gtk.EventControllerKey.New();
        transportKeys.PropagationPhase = Gtk.PropagationPhase.Capture;
        transportKeys.OnKeyPressed += (_, args) =>
        {
            var modifiers = args.State & (Gdk.ModifierType.ControlMask | Gdk.ModifierType.ShiftMask
                | Gdk.ModifierType.AltMask | Gdk.ModifierType.SuperMask);
            if (args.Keyval is not (0xff51 or 0xff53) || (modifiers & ~Gdk.ModifierType.ShiftMask) != Gdk.ModifierType.ControlMask
                || Typing) return false;
            var forward = args.Keyval == 0xff53;
            var command = modifiers.HasFlag(Gdk.ModifierType.ShiftMask)
                ? forward ? "next-ayah" : "previous-ayah"
                : forward ? "next-surah" : "previous-surah";
            if (!application.GetActionEnabled(command)) return false;
            application.ActivateAction(command, null);
            return true;
        };
        window.AddController(transportKeys);

        // The last session opens paused once both the catalog and the imports can name it.
        void RestoreLast()
        {
            if (library.Catalog.Loaded && library.Imports.IsLoaded && !nowPlaying.CanPlay && nowPlaying.Current == null
                && library.History.Sessions.FirstOrDefault(s => library.Catalog.Resolve(s.Recording) is { } item
                    && library.History.ResumePosition(s, item) > 0) is { } last
                && library.Catalog.Resolve(last.Recording) is { } track)
                actions.Restore(track, last);
        }
        // Home, History and collections name what they hold from the catalog and the imports.
        void ShowLists()
        {
            homePage.ResetCatalog();
            historyPage.MarkDirty();
            collectionPage.MarkDirty();
            if (router.Current != null) return;
            if (router.Destination == AppRouter.Home) homePage.Show(ActiveScrollAdjustment?.Value ?? 0);
            else if (router.Destination == AppRouter.History) historyPage.Show(router.Page.Query, keepScroll: true);
            else if (router.IsCollection) collectionPage.Show(router.CollectionId, router.Page.Query, keepScroll: true);
        }
        library.Imports.Changed += () =>
        {
            var imports = library.Imports;
            if (importsCountLabel != null) UpdateLabel(importsCountLabel, L.Number(imports.Recordings.Count));
            RestoreLast();
            // A job's stages change nothing the other lists show.
            var shown = string.Join('|', imports.Recordings.Select(r => $"{r.Id}/{r.Title}/{r.Reciter}/{imports.Missing.Contains(r.Id)}"));
            if (shown == importsShown) return;
            importsShown = shown;
            ShowLists();
            queue.Render();
        };
        library.Catalog.Changed += () =>
        {
            RestoreLast();
            recitersPage.ResetCatalog();
            ShowLists();
            if (router.Current != null) RenderPage();
            else if (router.Destination == AppRouter.Reciters) recitersPage.Show(router.Page.Query, ActiveScrollAdjustment?.Value ?? 0);
            if (library.Catalog.Loaded) window.Announce(L.T("Reciter catalog loaded."), Gtk.AccessibleAnnouncementPriority.Medium);
            else if (library.Catalog.Failure is { } failure) window.Announce(L.F("Catalog unavailable. {0}", failure), Gtk.AccessibleAnnouncementPriority.Medium);
        };
        library.UserLibrary.CollectionsChanged += () =>
        {
            collectionPage.MarkDirty();
            if (router.IsCollection && library.UserLibrary.Collections.All(c => c.Id != router.CollectionId))
            {
                Switch(AppRouter.Home);
                RefreshSidebarCollections();
            }
            else
            {
                RememberScroll();
                RefreshSidebarCollections();
                RenderHomeListening();
                homePage.RefreshFavorites();
                historyPage.RefreshFavorites();
                downloadsPage.RefreshFavorites();
                importsPage.RefreshFavorites();
                if (router.IsCollection && router.Current == null) collectionPage.RefreshContents();
            }
        };
        library.History.SessionsChanged += () =>
        {
            historyPage.SessionsChanged(showing: router.At(AppRouter.History));
            clearHistory.Sensitive = library.History.HasSessions;
            RenderHomeListening();
        };
        // While audio plays, closing hides the window so listening continues, as on macOS.
        // Launching Tilawa again or MPRIS Raise presents it; Quit ends it.
        window.OnCloseRequest += (_, _) =>
        {
            if (!nowPlaying.Player.WantsPlayback) return false;
            window.SetVisible(false);
            return true;
        };
        nowPlaying.Changed += PlaybackChanged;
        lengths.Changed += () =>
        {
            reciterPage?.RefreshDurations();
            collectionPage.RefreshDurations();
            queue.RefreshDurations();
            ProbeVisibleDurations();
        };
        mpris = Mpris.Connect(nowPlaying, Present, application.Quit);
        updates = Updates.Connect(lifetime.Token);
        if (updates != null) updates.Changed += SyncUpdateBanner;
        _ = library.Catalog.Load(lifetime.Token);
        InitSidebar();
        RenderPage();
    }

    public void Present() => window.Present();

    public void AskToShare() => settings.AskToShare();

    private Gtk.Adjustment? ActiveScrollAdjustment => router.Current != null
        ? reciterPage?.Scroll.Vadjustment
        : router.Destination switch
        {
            AppRouter.Home => homePage.Root.Vadjustment,
            AppRouter.Reciters => recitersPage.ScrollAdjustment,
            AppRouter.History => historyPage.Root.Vadjustment,
            AppRouter.Downloads => downloadsPage.Root.Vadjustment,
            AppRouter.Imports => importsPage.Root.Vadjustment,
            _ when router.IsCollection => collectionPage.Root.Vadjustment,
            _ => null,
        };
    private string DestinationName => router.Destination switch
    {
        AppRouter.Home => L.T("Home"),
        AppRouter.Reciters => L.T("Reciters"),
        AppRouter.History => L.T("History"),
        AppRouter.Downloads => L.T("Downloads"),
        AppRouter.Imports => L.T("Imports"),
        _ => library.UserLibrary.Collections.FirstOrDefault(c => c.Id == router.CollectionId)?.Title ?? L.T("Collection")
    };

    private void RememberScroll()
    {
        if (ActiveScrollAdjustment is { } adj) router.Page.Scroll = adj.Value;
    }

    private void Switch(string target)
    {
        if (router.At(target))
        {
            navigation.ShowContent = true;
            return;
        }
        RememberScroll();
        router.Select(target);
        pendingChapter = null;
        navigation.ShowContent = true;
        SelectSidebarRow();
        RenderPage();
    }

    private void OpenReciter(CatalogKey key, EditionInfo? edition = null, int? chapter = null)
    {
        RememberScroll();
        if (router.Push(key) && edition == null)
        {
            router.Page.Edition = null;
            router.Page.Query = "";
            router.Page.Scroll = 0;
        }
        pendingChapter = null;
        if (edition != null)
        {
            var page = router.Page;
            if (page.Edition != edition.Key) page.Scroll = 0;
            page.Edition = edition.Key;
            if (chapter is { } id && edition.Available.Contains(id) && library.Catalog.Chapter(id) is { } target)
            {
                pendingChapter = id;
                if (!MatchesChapter(target, Text.SearchKey(page.Query.Trim()))) page.Query = "";
            }
        }
        navigation.ShowContent = true;
        RenderPage();
    }

    private void OpenEdition(CatalogKey key, int? chapter = null)
    {
        if (library.Catalog.Edition(key) is { } edition) OpenReciter(edition.Reciter, edition, chapter);
    }

    private void RenderReciterRoute(double initialScroll = 0)
    {
        if (router.Current is not { } route) return;
        var reciter = library.Catalog.Reciter(route.Key);
        if (reciter == null)
        {
            var clamp = Adw.Clamp.New();
            clamp.MaximumSize = 1200;
            clamp.Child = Pad(library.Catalog.Loaded ? Unavailable(L.T("This reciter is no longer in the catalog."))
                : CatalogStatus(library.Catalog.Failure, Retry), 24, 28);
            reciterHost.Append(Scroll(clamp));
            return;
        }

        var chapter = pendingChapter;
        pendingChapter = null;
        var page = router.Page;
        var detail = reciterPage = new ReciterDetailPage(reciter, page.Edition, actions, reciterRows, edition => page.Edition = edition);
        reciterHost.Append(detail.Scroll);
        var targetPos = detail.Search(page.Query, chapter, fillAtOnce: chapter != null || initialScroll > 0);
        var version = ++renderVersion;
        if (targetPos != null || initialScroll > 0)
        {
            GLib.Functions.IdleAdd(200, () =>
            {
                if (version != renderVersion || !ReferenceEquals(reciterPage, detail)) return false;
                if (targetPos is { } pos) detail.ScrollToPosition(pos);
                else detail.SetScrollPosition(initialScroll);
                return false;
            });
        }
    }

    private void Back()
    {
        if (router.Current == null)
        {
            if (navigation.Collapsed) navigation.ShowContent = false;
            return;
        }
        RememberScroll();
        router.Back();
        pendingChapter = null;
        RenderPage();
    }

    private void ToggleSearch()
    {
        if (!router.Searchable) return;
        searchBar.SearchModeEnabled = !searchBar.SearchModeEnabled;
        if (searchBar.SearchModeEnabled) search.GrabFocus();
    }

    private bool PanelOpen(string panel) => queueSplit.ShowSidebar && panels.VisibleChildName == panel;

    /// <summary>Opens the queue or the reader in the side panel, in place of the other, or closes it.</summary>
    private void TogglePanel(string panel)
    {
        var open = PanelOpen(panel);
        panels.VisibleChildName = panel;
        queueSplit.ShowSidebar = !open;
        SyncPanels();
    }

    private void SyncPanels()
    {
        var queueOpen = PanelOpen("queue");
        var readerOpen = PanelOpen("reader");
        queueButton.TooltipText = queueOpen ? L.T("Hide Queue") : L.T("Show Queue");
        readerButton.TooltipText = readerOpen ? L.T("Hide Reader") : L.T("Show Reader");
        // An icon alone has no name for a screen reader; the tooltip is only its description.
        AccessibleName(queueButton, queueButton.TooltipText!);
        AccessibleName(readerButton, readerButton.TooltipText!);
        // Only a recording the core has verified text for opens the reader; an open one can always close.
        readerButton.Sensitive = readerOpen || nowPlaying.Reader != null;
        if (queueOpen && !queueSidebarOpen) queue.Render(anchorOnOpen: true);
        queueSidebarOpen = queueOpen;
    }

    private void InitSidebar()
    {
        var navSidebarList = Gtk.ListBox.New();
        navSidebarList.AddCssClass("navigation-sidebar");
        navSidebarList.SelectionMode = Gtk.SelectionMode.Single;
        navSidebarList.ActivateOnSingleClick = true;
        AddSidebarRow(navSidebarList, AppRouter.Home, L.T("Home"), "go-home-symbolic");
        AddSidebarRow(navSidebarList, AppRouter.Reciters, L.T("Reciters"), "system-users-symbolic");
        AddSidebarRow(navSidebarList, AppRouter.History, L.T("History"), "document-open-recent-symbolic");
        sidebar.Append(navSidebarList);
        sidebarLists.Add(navSidebarList);

        var label = Label(L.T("Library"), "caption-heading");
        label.Hexpand = true;
        var heading = Horizontal(6);
        heading.Append(label);
        heading.Append(Icon("list-add-symbolic", L.T("New Collection"), () => NameCollection()));
        sidebar.Append(Pad(heading, 4, 10));

        var favoritesSidebarList = Gtk.ListBox.New();
        favoritesSidebarList.AddCssClass("navigation-sidebar");
        favoritesSidebarList.SelectionMode = Gtk.SelectionMode.Single;
        favoritesSidebarList.ActivateOnSingleClick = true;
        favoritesCountLabel = AddSidebarRow(favoritesSidebarList, AppRouter.Collection(library.UserLibrary.Favorites.Id), L.T("Favorites"), "starred-symbolic",
            library.UserLibrary.Favorites.Items.Length + library.UserLibrary.Favorites.Reciters.Length);
        downloadsCountLabel = AddSidebarRow(favoritesSidebarList, AppRouter.Downloads, L.T("Downloads"), "folder-download-symbolic",
            library.Downloads.SavedCount);
        importsCountLabel = AddSidebarRow(favoritesSidebarList, AppRouter.Imports, L.T("Imports"), "folder-music-symbolic",
            library.Imports.Recordings.Count);
        sidebar.Append(favoritesSidebarList);
        sidebarLists.Add(favoritesSidebarList);

        userCollectionsSidebarSlot = Vertical();
        sidebar.Append(userCollectionsSidebarSlot);
        RefreshSidebarCollections();
    }

    private Gtk.Label? AddSidebarRow(Gtk.ListBox container, string id, string name, string icon, int? count = null, int? userIndex = null)
    {
        var row = Gtk.ListBoxRow.New();
        AccessibleName(row, name);
        var line = Pad(Horizontal(8), 6, 6);
        var image = Gtk.Image.NewFromIconName(icon);
        if (userIndex.HasValue) image.AddCssClass("accent");
        line.Append(image);
        var title = Label(name);
        title.Hexpand = true;
        line.Append(title);
        Gtk.Label? countLabel = null;
        if (count != null)
        {
            countLabel = Label(L.Number(count.Value), "dimmed");
            line.Append(countLabel);
        }
        if (userIndex is { } index)
        {
            var collectionId = AppRouter.CollectionIdOf(id)!;
            var menu = MenuButton(row, "view-more-symbolic", L.F("Actions for {0}", name), (m, add) =>
            {
                add(m, L.T("Rename…"), () => { if (library.UserLibrary.Collections.FirstOrDefault(c => c.Id == collectionId) is { } col) NameCollection(col); });
                add(m, L.T("Delete…"), () => { if (library.UserLibrary.Collections.FirstOrDefault(c => c.Id == collectionId) is { } col) ConfirmDeleteCollection(col); });
                if (index > 0) add(m, L.T("Move Up"), () => ChangeLibrary(() => library.UserLibrary.MoveCollection(collectionId, index - 1)));
                if (index < library.UserLibrary.Collections.Length - 2) add(m, L.T("Move Down"), () => ChangeLibrary(() => library.UserLibrary.MoveCollection(collectionId, index + 1)));
            });
            line.Append(menu);
            Context(row, menu);
            DragRow(container, row, "collections", id, from => ChangeLibrary(() => library.UserLibrary.MoveCollection(AppRouter.CollectionIdOf(from)!, index)));
        }
        row.Child = line;
        SetRowAction(row, () => Switch(id));
        container.Append(row);
        sidebarRows[id] = row;
        return countLabel;
    }

    private void RefreshSidebarCollections()
    {
        if (favoritesCountLabel != null)
            UpdateLabel(favoritesCountLabel, L.Number(library.UserLibrary.Favorites.Items.Length + library.UserLibrary.Favorites.Reciters.Length));
        if (userCollectionsSidebarSlot == null) return;

        foreach (var key in sidebarRows.Keys.Where(k => AppRouter.CollectionIdOf(k) is { } id && id != library.UserLibrary.Favorites.Id).ToArray())
            sidebarRows.Remove(key);
        if (sidebarLists.Count > 2) sidebarLists.RemoveRange(2, sidebarLists.Count - 2);
        RemoveAll(userCollectionsSidebarSlot);

        if (library.UserLibrary.Collections.Length > 1)
        {
            userCollectionsSidebarSlot.Append(Pad(Gtk.Separator.New(Gtk.Orientation.Horizontal), 4, 8));
            var users = Gtk.ListBox.New();
            users.AddCssClass("navigation-sidebar");
            users.SelectionMode = Gtk.SelectionMode.Single;
            users.ActivateOnSingleClick = true;
            foreach (var (collection, index) in library.UserLibrary.Collections.Skip(1).Select((c, i) => (c, i)))
                AddSidebarRow(users, AppRouter.Collection(collection.Id), collection.Name, "view-list-symbolic", collection.Items.Length, index);
            userCollectionsSidebarSlot.Append(users);
            sidebarLists.Add(users);
        }
        SelectSidebarRow();
    }

    private void SelectSidebarRow()
    {
        sidebarRows.TryGetValue(router.Destination, out var activeRow);
        foreach (var list in sidebarLists)
        {
            if (activeRow != null && ReferenceEquals(activeRow.Parent, list)) list.SelectRow(activeRow);
            else list.UnselectAll();
        }
    }

    private void RenderPage()
    {
        var route = router.Current;
        title.Title = route == null ? DestinationName : "";
        back.Visible = route != null;
        searchButton.Visible = router.Searchable;
        clearHistory.Visible = router.At(AppRouter.History);
        collectionHeader.Visible = false;
        RemoveAll(collectionHeader);
        if (route == null && router.IsCollection && library.UserLibrary.Collections.FirstOrDefault(c => c.Id == router.CollectionId && !c.IsFavorites) is { } collection)
        {
            var menu = MenuButton(collectionHeader, "view-more-symbolic", L.T("Collection Actions"), (model, item) =>
            {
                item(model, L.T("Rename…"), () => NameCollection(collection));
                item(model, L.T("Delete…"), () => ConfirmDeleteCollection(collection));
            });
            collectionHeader.Append(menu);
            collectionHeader.Visible = true;
        }
        var page = router.Page;
        restoringPage = true;
        search.PlaceholderText = route != null ? L.T("Search surahs…") : router.Destination switch
        {
            AppRouter.Reciters => L.T("Search reciters…"),
            AppRouter.History => L.T("Search history…"),
            AppRouter.Imports => L.T("Search imports…"),
            _ => L.T("Filter collection…")
        };
        search.Text_ = page.Query;
        searchBar.SearchModeEnabled = router.Searchable && page.Search;
        restoringPage = false;
        clearHistory.Sensitive = library.History.HasSessions;

        // GTK hands the focus of a page that goes away to the next control, which is the side panel's first
        // button when one is open, and Space would press that instead of playing. Nothing has the focus until
        // the listener moves it.
        if (window.FocusWidget?.IsAncestor(pageStack) == true) window.SetFocus(null);
        ClearTransientBody();
        if (route != null)
        {
            pageStack.VisibleChildName = "reciter";
            RenderReciterRoute(page.Scroll);
        }
        else if (router.Destination == AppRouter.Home)
        {
            pageStack.VisibleChildName = "home";
            homePage.Show(page.Scroll);
        }
        else if (router.Destination == AppRouter.Reciters)
        {
            pageStack.VisibleChildName = "reciters";
            recitersPage.Show(page.Query, page.Scroll);
        }
        else if (router.Destination == AppRouter.History)
        {
            pageStack.VisibleChildName = "history";
            historyPage.Show(page.Query, keepScroll: false, page.Scroll);
        }
        else if (router.IsDownloads)
        {
            pageStack.VisibleChildName = "downloads";
            downloadsPage.Show();
        }
        else if (router.Destination == AppRouter.Imports)
        {
            pageStack.VisibleChildName = "imports";
            importsPage.Show(page.Query);
        }
        else
        {
            pageStack.VisibleChildName = "collection";
            collectionPage.Show(router.CollectionId, page.Query, keepScroll: false, page.Scroll);
        }
    }

    private void ClearTransientBody()
    {
        CancelDurationProbe();
        reciterPage?.Dispose();
        reciterPage = null;
        RemoveAll(reciterHost);
    }

    private void RenderHomeListening()
    {
        if (router.At(AppRouter.Home)) homePage.RenderListening();
    }

    private void PlaybackChanged()
    {
        SyncTransportActions();
        SyncPanels();
        historyPage.RefreshPlayback();
        collectionPage.RefreshPlayback();
        downloadsPage.RefreshPlayback();
        RenderHomeListening();
    }


    private void Retry() => _ = library.Catalog.Load(lifetime.Token);

    private void ChangeLibrary(Action change)
    {
        try { change(); }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            Adw.AlertDialog.New(L.T("Library could not be updated"), L.T("Check available disk space and try again.")).WithClose().Present(window);
        }
    }

    private void NameCollection(Collection? existing = null, Recording? adding = null)
    {
        var dialog = Adw.AlertDialog.New(existing == null ? L.T("New Collection") : L.T("Rename Collection"), "");
        var entry = Gtk.Entry.New();
        entry.PlaceholderText = L.T("Collection Name");
        entry.TooltipText = L.T("Collection Name");
        entry.Text_ = existing?.Name ?? "";
        entry.ActivatesDefault = true;
        dialog.ExtraChild = entry;
        dialog.AddResponse("cancel", L.T("Cancel"));
        dialog.AddResponse("save", existing == null ? L.T("Create") : L.T("Rename"));
        dialog.SetResponseAppearance("save", Adw.ResponseAppearance.Suggested);
        dialog.SetResponseEnabled("save", entry.Text_.Trim().Length > 0);
        dialog.DefaultResponse = "save";
        dialog.CloseResponse = "cancel";
        var weakDialog = new WeakReference<Adw.AlertDialog>(dialog);
        var weakEntry = new WeakReference<Gtk.Entry>(entry);
        entry.OnChanged += (sender, _) =>
        {
            if (weakDialog.TryGetTarget(out var targetDialog))
                targetDialog.SetResponseEnabled("save", (sender.Text_ ?? "").Trim().Length > 0);
        };
        dialog.OnResponse += (_, args) =>
        {
            if (args.Response != "save") return;
            var text = weakEntry.TryGetTarget(out var targetEntry) ? targetEntry.Text_ ?? "" : "";
            ChangeLibrary(() =>
            {
                if (existing != null) library.UserLibrary.RenameCollection(existing.Id, text);
                else if (library.UserLibrary.CreateCollection(text, adding) is { } id && adding == null) Switch(AppRouter.Collection(id));
            });
        };
        dialog.Present(window);
        entry.GrabFocus();
        if (existing != null) entry.SelectRegion(0, -1);
    }

    private void Confirm(string title, string description, string verb, Action action)
    {
        var dialog = Adw.AlertDialog.New(title, description);
        dialog.AddResponse("cancel", L.T("Cancel"));
        dialog.AddResponse("confirm", verb);
        dialog.SetResponseAppearance("confirm", Adw.ResponseAppearance.Destructive);
        dialog.DefaultResponse = dialog.CloseResponse = "cancel";
        dialog.OnResponse += (_, args) => { if (args.Response == "confirm") ChangeLibrary(action); };
        dialog.Present(window);
    }

    private void ConfirmClearHistory() => Confirm(L.T("Clear History?"), L.T("Listening history and saved resume positions will be removed."),
        L.T("Clear History"), () => { library.History.ClearHistory(); historyPage.Sync(keepScroll: true); });

    private void ConfirmDeleteCollection(Collection collection) => Confirm(L.F("Delete “{0}”?", collection.Name),
        L.T("This removes the collection from your library."), L.T("Delete"), () => library.UserLibrary.DeleteCollection(collection.Id));

    private bool Typing => window.FocusWidget is Gtk.Editable or Gtk.TextView
        || window.FocusWidget?.GetAncestor(Gtk.Entry.GetGType()) != null;

    private void SyncTransportActions()
    {
        previousSurahAction?.SetEnabled(nowPlaying.CanPreviousSurah);
        nextSurahAction?.SetEnabled(nowPlaying.CanNextSurah);
        previousAyahAction?.SetEnabled(nowPlaying.HasTiming);
        nextAyahAction?.SetEnabled(nowPlaying.HasTiming);
    }

    private void FocusArea(Gtk.Widget[] areas, int direction)
    {
        var focus = window.FocusWidget;
        var index = Array.FindIndex(areas, area => focus == area || focus?.IsAncestor(area) == true);
        if (index < 0) index = direction > 0 ? areas.Length - 1 : 0;
        for (var step = 1; step <= areas.Length; step++)
        {
            var area = areas[(index + direction * step + areas.Length) % areas.Length];
            if (area.GetMapped() && area.ChildFocus(Gtk.DirectionType.TabForward)) return;
        }
    }

    private void ShowShortcuts()
    {
        (string Keys, string Action)[] shortcuts =
        [
            ("F6 / Shift+F6", L.T("Cycle Focus Between Areas")), ("F10", L.T("Main Menu")), ("Ctrl+,", L.T("Preferences")),
            ("Ctrl+F", L.T("Search")), ("Ctrl+J", L.T("Queue")), ("Ctrl+N", L.T("New Collection")), ("Alt+←", L.T("Back")),
            (L.T("Space"), L.T("Play or Pause")), ("Ctrl+←", L.T("Previous Surah")), ("Ctrl+→", L.T("Next Surah")),
            ("Ctrl+Shift+←", L.T("Previous Āyah")), ("Ctrl+Shift+→", L.T("Next Āyah")), (L.T("Enter"), L.T("Activate Row")),
        ];
        Adw.AlertDialog.New(L.T("Keyboard Shortcuts"), string.Join("\n", shortcuts.Select(s => $"{s.Keys}   {s.Action}")))
            .WithClose().Present(window);
    }

    private static Gio.SimpleAction RegisterCommand(Adw.Application application, string name, string? accelerator, Action invoke)
    {
        var action = Gio.SimpleAction.New(name, null);
        action.OnActivate += (_, _) => invoke();
        application.AddAction(action);
        if (accelerator != null) application.SetAccelsForAction("app." + name, [accelerator]);
        return action;
    }

    private void SyncUpdateBanner()
    {
        if (updates == null || updates.State == UpdateState.None)
        {
            updateBanner.Revealed = false;
            announcedUpdate = UpdateState.None;
            return;
        }
        updateBanner.Title = updates.Message ?? L.T("A new version of Tilawa is available.");
        switch (updates.State)
        {
            case UpdateState.Available:
            case UpdateState.SoftwareUpdateAvailable:
                updateBanner.ButtonLabel = L.T("Update");
                updateBanner.ButtonStyle = Adw.BannerButtonStyle.Suggested;
                break;
            case UpdateState.DownloadAvailable:
                updateBanner.ButtonLabel = L.T("Download");
                updateBanner.ButtonStyle = Adw.BannerButtonStyle.Suggested;
                break;
            case UpdateState.Installing:
                updateBanner.ButtonLabel = "";
                updateBanner.ButtonStyle = Adw.BannerButtonStyle.Default;
                break;
            case UpdateState.ReadyToRestart:
                updateBanner.ButtonLabel = L.T("Restart");
                updateBanner.ButtonStyle = Adw.BannerButtonStyle.Suggested;
                break;
            case UpdateState.Failed:
                updateBanner.ButtonLabel = L.T("Dismiss");
                updateBanner.ButtonStyle = Adw.BannerButtonStyle.Default;
                break;
        }
        updateBanner.Revealed = true;
        if (announcedUpdate != updates.State && updates.State is UpdateState.Available or UpdateState.SoftwareUpdateAvailable or UpdateState.DownloadAvailable or UpdateState.ReadyToRestart or UpdateState.Failed)
        {
            announcedUpdate = updates.State;
            window.Announce(updateBanner.Title, Gtk.AccessibleAnnouncementPriority.Medium);
        }
    }

    private void HandleUpdateAction()
    {
        if (updates == null) return;
        switch (updates.State)
        {
            case UpdateState.Available:
                _ = updates.InstallUpdateAsync();
                break;
            case UpdateState.SoftwareUpdateAvailable:
                if (!updates.TryLaunchSoftwareUpdater() && updates.DownloadUrl is { } fallbackUrl)
                    _ = OpenUpdateDownloadAsync(fallbackUrl);
                break;
            case UpdateState.DownloadAvailable:
                if (updates.DownloadUrl is { } url) _ = OpenUpdateDownloadAsync(url);
                break;
            case UpdateState.ReadyToRestart:
                RestartRequested = true;
                application.Quit();
                break;
            case UpdateState.Failed:
                updates.Dismiss();
                break;
        }
    }

    private async Task OpenUpdateDownloadAsync(string url)
    {
        try
        {
            if (await Gtk.UriLauncher.New(url).LaunchAsync(window))
                updates?.Dismiss();
        }
        catch (Exception error)
        {
            Diagnostics.Log($"Could not open update page: {error.Message}");
        }
    }

    private void ScheduleDurationProbe()
    {
        if (lifetime.IsCancellationRequested) return;
        CancelDurationProbe();
        durationProbeTimer = GLib.Functions.TimeoutAdd(0, 120, () =>
        {
            durationProbeTimer = 0;
            ProbeVisibleDurations();
            return false;
        });
    }

    private void CancelDurationProbe()
    {
        if (durationProbeTimer == 0) return;
        GLib.Source.Remove(durationProbeTimer);
        durationProbeTimer = 0;
    }

    /// <summary>Reads the lengths of the surahs in view: on the page that shows, then in the queue.</summary>
    private void ProbeVisibleDurations()
    {
        if (lifetime.IsCancellationRequested || lengths.Busy) return;
        if (router.Current != null && reciterPage != null)
        {
            if (!ProbeVisible(reciterPage.RealizedProbeTargets(), reciterPage.Scroll)) return;
        }
        else if (router.IsCollection && router.Current == null)
        {
            if (!ProbeVisible(collectionPage.ProbeTargets(), collectionPage.Root)) return;
        }
        else if (router.IsDownloads && router.Current == null)
        {
            if (!ProbeVisible(downloadsPage.ProbeTargets(), downloadsPage.Root)) return;
        }
        if (PanelOpen("queue") && queue.Viewport is { } viewport) ProbeVisible(queue.ProbeTargets(), viewport);
    }

    /// <summary>Returns false once two reads are running.</summary>
    private bool ProbeVisible(IEnumerable<(Gtk.Widget Row, Gtk.Label Label, QueueItem Track)> rows, Gtk.ScrolledWindow viewport)
    {
        foreach (var (row, label, track) in rows)
        {
            if (!row.GetMapped() || !row.ComputeBounds(viewport, out var bounds)) continue;
            using (bounds)
            {
                if (bounds!.GetY() + bounds.GetHeight() < 0 || bounds.GetY() > viewport.GetHeight()) continue;
            }
            if (lengths.Time(track) is { Length: > 0 } known) UpdateLabel(label, known);
            else if (lengths.Probe(track) && lengths.Busy) return false;
        }
        return true;
    }

    public void Shutdown()
    {
        lifetime.Cancel();
        settings.Dispose();
        if (updates != null)
        {
            updates.Changed -= SyncUpdateBanner;
            updates.Dispose();
        }
        mpris?.Dispose();
        ClearTransientBody();
        lengths.Dispose();
        recitersPage.Dispose();
        queue.Dispose();
        reader.Dispose();
        playerBar.Dispose();
        historyPage.Dispose();
        collectionPage.Dispose();
        downloadsPage.Dispose();
        importsPage.Dispose();
        nowPlaying.Dispose();
        lifetime.Dispose();
    }
}
