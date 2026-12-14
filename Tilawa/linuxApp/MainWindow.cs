using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

internal sealed partial class MainWindow
{
    private const string Home = "home";
    private const string Reciters = "reciters";
    private const string History = "history";

    private sealed record Route(CatalogKey Key);
    private sealed class Page
    {
        public string Query = "";
        public bool Search;
        public double Scroll;
        public CatalogKey? Edition;
    }

    private readonly CancellationTokenSource lifetime = new();
    private readonly Adw.Application application;
    private readonly Library library = new();
    private readonly Playback playback;
    private readonly Mpris? mpris;
    private readonly Updates? updates;
    private readonly Adw.ApplicationWindow window;
    private readonly Adw.Banner updateBanner = Adw.Banner.New("");
    private readonly Adw.NavigationSplitView navigation = Adw.NavigationSplitView.New();
    private readonly Adw.OverlaySplitView queuePane = Adw.OverlaySplitView.New();
    private readonly Gtk.Box sidebar = Vertical(3);
    private readonly Gtk.Box main = Vertical();
    private readonly Gtk.Stack pageStack = Gtk.Stack.New();
    private readonly Gtk.ScrolledWindow homeHost = Gtk.ScrolledWindow.New();
    private readonly Gtk.Box recitersHost = Vertical();
    private readonly Gtk.ScrolledWindow historyHost = Gtk.ScrolledWindow.New();
    private readonly Gtk.ScrolledWindow collectionHost = Gtk.ScrolledWindow.New();
    private readonly Gtk.Box reciterHost = Vertical();
    private readonly Gtk.Box queueBody = Vertical();
    private readonly Gtk.Box collectionHeader = Horizontal();
    private readonly Gtk.Box continueSlot = Vertical();
    private readonly Gtk.SearchBar searchBar = Gtk.SearchBar.New();
    private readonly Gtk.SearchEntry search = Gtk.SearchEntry.New();
    private readonly Adw.WindowTitle title = Adw.WindowTitle.New(L.T("Home"), "");
    private readonly Gtk.Button back;
    private readonly Gtk.Button destinations;
    private readonly Gtk.Button searchButton;
    private readonly Gtk.Button queueButton;
    private readonly Gtk.Button clearHistory;
    private readonly Dictionary<string, List<Route>> paths = [];
    private readonly Dictionary<(string, Route?), Page> pages = [];
    private readonly Dictionary<string, Gtk.ListBoxRow> sidebarRows = [];
    private readonly List<Gtk.ListBox> sidebarLists = [];
    private Gtk.ListBox? navSidebarList;
    private Gio.SimpleAction? previousSurahAction, nextSurahAction, previousAyahAction, nextAyahAction;
    private Gtk.ListBox? favoritesSidebarList;
    private Gtk.Label? favoritesCountLabel;
    private Gtk.Box? userCollectionsSidebarSlot;
    private Preferences preferences;
    private readonly string? launchedLanguage;
    private string destination = Home;
    private string? riwayah;
    private string? style;
    private bool timed;
    private bool restoringPage;
    private bool askedToShare;
    private bool queueSidebarOpen;
    private int? pendingChapter;
    private ReciterProfile? reciterProfile;
    private long renderVersion;
    private UpdateState announcedUpdate;
    private GObject.SignalHandler<GObject.Object, GObject.Object.NotifySignalArgs>? styleManagerNotifyHandler;
    private GObject.SignalHandler<Gtk.Widget>? accentProbeMapHandler;

    public bool RestartRequested { get; private set; }

    public MainWindow(Adw.Application application)
    {
        this.application = application;
        playback = new Playback(library);
        window = Adw.ApplicationWindow.New(application);
        window.Title = "Tilawa";
        window.SetDefaultSize(1200, 780);
        window.SetSizeRequest(442, 420);
        Gtk.IconTheme.GetForDisplay(window.GetDisplay()).AddSearchPath(Path.Combine(AppContext.BaseDirectory, "icons"));
        window.IconName = "com.hashem.Tilawa";

        var css = Gtk.CssProvider.New();
        css.LoadFromResource("/com/hashem/Tilawa/layout.css");
        Gtk.StyleContext.AddProviderForDisplay(window.GetDisplay(), css, 600);
        preferences = PreferencesStore.Read();
        launchedLanguage = preferences.Language;
        ApplyPreferences();
        Diagnostics.Apply(preferences.ShareDiagnostics == true);

        var sidebarHeader = Adw.HeaderBar.New();
        sidebarHeader.TitleWidget = Adw.WindowTitle.New("Tilawa", "");
        sidebarHeader.ShowEndTitleButtons = false;
        var mainMenu = MenuButton(sidebarHeader, "open-menu-symbolic", L.T("Main Menu"), (menu, item) =>
        {
            item(menu, L.T("Preferences"), OpenPreferences);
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
        queueButton = Icon("tilawa-queue-symbolic", L.T("Show Queue"), ToggleQueue);
        clearHistory = Icon("edit-clear-all-symbolic", L.T("Clear History"), ConfirmClearHistory);
        header.PackStart(destinations);
        header.PackStart(back);
        header.PackEnd(queueButton);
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
            CurrentPage.Search = searchBar.SearchModeEnabled;
        };
        search.OnSearchChanged += (_, _) =>
        {
            var query = search.Text_ ?? "";
            if (!restoringPage && Searchable && CurrentPage.Query != query)
            {
                CurrentPage.Query = query;
                if (IsRecitersGridActive) SyncReciterModel();
                else if (reciterProfile != null) reciterProfile.Filter();
                else if (destination == History && CurrentRoute == null) SyncHistoryView(keepScroll: false);
                else if (IsCollection && CurrentRoute == null) RenderCollectionView(keepScroll: false);
            }
        };
        search.OnStopSearch += (_, _) => searchBar.SearchModeEnabled = false;

        homeHost.SetPolicy(Gtk.PolicyType.Never, Gtk.PolicyType.Automatic);
        homeHost.Vexpand = true;
        recitersHost.Vexpand = true;
        historyHost.Vexpand = true;
        collectionHost.Vexpand = true;
        reciterHost.Vexpand = true;

        pageStack.TransitionType = Gtk.StackTransitionType.None;
        pageStack.Hhomogeneous = false;
        pageStack.Vhomogeneous = false;
        pageStack.Vexpand = true;
        pageStack.AddNamed(homeHost, "home");
        pageStack.AddNamed(recitersHost, "reciters");
        pageStack.AddNamed(historyHost, "history");
        pageStack.AddNamed(collectionHost, "collection");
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

        var queueHeader = Adw.HeaderBar.New();
        queueHeader.ShowTitle = false;
        queueHeader.ShowBackButton = false;
        queueHeader.ShowStartTitleButtons = false;
        var queueView = Adw.ToolbarView.New();
        queueView.AddTopBar(queueHeader);
        queueView.Content = queueBody;

        queuePane.Content = contentView;
        queuePane.Sidebar = queueView;
        queuePane.SidebarPosition = Gtk.PackType.End;
        queuePane.MinSidebarWidth = 270;
        queuePane.MaxSidebarWidth = 376;
        queuePane.SidebarWidthFraction = 0.31;
        queuePane.ShowSidebar = false;
        queuePane.OnNotify += (_, props) =>
        {
            if (props.Pspec.GetName() != "show-sidebar") return;
            var open = queuePane.ShowSidebar;
            queueButton.TooltipText = open ? L.T("Hide Queue") : L.T("Show Queue");
            if (open && !queueSidebarOpen)
            {
                queueSidebarOpen = true;
                RenderQueue(anchorOnOpen: true);
            }
            else if (!open)
            {
                queueSidebarOpen = false;
            }
        };
        navigation.Content = Adw.NavigationPage.New(queuePane, "Tilawa");
        navigation.ShowContent = true;
        var root = Adw.ToolbarView.New();
        root.Content = navigation;
        var player = BuildPlayer();
        root.AddBottomBar(player);
        window.Content = root;

        var weakMainWindow = new WeakReference<MainWindow>(this);
        accentProbeMapHandler = (_, _) =>
        {
            if (weakMainWindow.TryGetTarget(out var mainWindow)) mainWindow.RefreshAccentFromTheme();
        };
        window.OnMap += (_, _) =>
        {
            if (weakMainWindow.TryGetTarget(out var mainWindow)) mainWindow.RefreshAccentFromTheme();
        };
        lens.AccentProbe.OnMap += accentProbeMapHandler;
        styleManagerNotifyHandler = (_, args) =>
        {
            var prop = args.Pspec.GetName();
            if (prop is "accent-color" or "dark" or "color-scheme" && weakMainWindow.TryGetTarget(out var mainWindow))
                mainWindow.RefreshAccentFromTheme();
        };
        Adw.StyleManager.GetDefault().OnNotify += styleManagerNotifyHandler;

        var breakpoint = Adw.Breakpoint.New(Adw.BreakpointCondition.Parse("max-width: 790px")!);
        using var yes = new GObject.Value(true);
        breakpoint.AddSetter(navigation, "collapsed", yes);
        breakpoint.AddSetter(queuePane, "collapsed", yes);
        breakpoint.AddSetter(destinations, "visible", yes);
        var queueBreakpoint = Adw.Breakpoint.New(Adw.BreakpointCondition.Parse("min-width: 791px and max-width: 1030px")!);
        queueBreakpoint.AddSetter(queuePane, "collapsed", yes);
        window.AddBreakpoint(breakpoint);
        window.AddBreakpoint(queueBreakpoint);
        destinations.Visible = false;

        RegisterCommand(application, "menu", "F10", () =>
        {
            if (navigation.Collapsed) navigation.ShowContent = false;
            mainMenu.Popup();
        });
        RegisterCommand(application, "preferences", "<Primary>comma", OpenPreferences);
        RegisterCommand(application, "new-collection", "<Primary>n", () => NameCollection());
        RegisterCommand(application, "search", "<Primary>f", ToggleSearch);
        RegisterCommand(application, "back", "<Alt>Left", Back);
        RegisterCommand(application, "queue", "<Primary>j", ToggleQueue);
        Gtk.Widget[] areas = [sidebarView, main, queueView, player];
        RegisterCommand(application, "next-area", "F6", () => FocusArea(areas, 1));
        RegisterCommand(application, "previous-area", "<Shift>F6", () => FocusArea(areas, -1));
        RegisterCommand(application, "quit", "<Primary>q", application.Quit);
        previousSurahAction = RegisterCommand(application, "previous-surah", null, playback.PreviousSurah);
        nextSurahAction = RegisterCommand(application, "next-surah", null, playback.NextSurah);
        previousAyahAction = RegisterCommand(application, "previous-ayah", null, playback.PreviousAyah);
        nextAyahAction = RegisterCommand(application, "next-ayah", null, playback.NextAyah);
        SyncTransportActions();
        var keys = Gtk.EventControllerKey.New();
        keys.OnKeyPressed += (_, args) =>
        {
            if (args.Keyval != 0x20 || (args.State & (Gdk.ModifierType.ControlMask | Gdk.ModifierType.AltMask)) != 0
                || Typing || window.FocusWidget is Gtk.Button or Gtk.Range or Gtk.ListBoxRow) return false;
            playback.Toggle();
            return true;
        };
        window.AddController(keys);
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

        library.CatalogChanged += () =>
        {
            ResetRecitersCatalogState();
            homeDirty = true;
            homeRecentSignature = homeFavoritesSignature = null;
            historyDirty = true;
            collectionDirty = true;
            if (CurrentRoute != null) RenderPage();
            else if (destination == Home) ShowHomePage(ActiveScrollAdjustment?.Value ?? 0);
            else if (destination == Reciters) ShowRecitersPage(ActiveScrollAdjustment?.Value ?? 0);
            else if (destination == History) ShowHistoryPage(keepScroll: true);
            else if (IsCollection) RenderCollectionView(keepScroll: true);
            if (library.Loaded) window.Announce(L.T("Reciter catalog loaded."), Gtk.AccessibleAnnouncementPriority.Medium);
            else if (library.Failure is { } failure) window.Announce(L.F("Catalog unavailable. {0}", failure), Gtk.AccessibleAnnouncementPriority.Medium);
        };
        library.CollectionsChanged += () =>
        {
            collectionDirty = true;
            if (IsCollection && library.Collections.All(c => c.Id != CollectionId))
            {
                Switch(Home);
                RefreshSidebarCollections();
            }
            else
            {
                RememberScroll();
                RefreshSidebarCollections();
                RenderHomeListening();
                RefreshHomeFavorites();
                RefreshRecitersFavorites();
                reciterProfile?.RefreshFavorite();
                RefreshHistoryFavorites();
                if (IsCollection && CurrentRoute == null) RefreshCollectionContents();
            }
        };
        library.SessionsChanged += () =>
        {
            historyDirty = true;
            clearHistory.Sensitive = library.HasSessions;
            RenderHomeListening();
        };
        // While audio plays, closing hides the window so listening continues, as on macOS.
        // Launching Tilawa again or MPRIS Raise presents it; Quit ends it.
        window.OnCloseRequest += (_, _) =>
        {
            if (!playback.WantsPlayback) return false;
            window.SetVisible(false);
            return true;
        };
        playback.Changed += PlaybackChanged;
        playback.ClockChanged += UpdatePlayerClock;
        mpris = Mpris.Connect(playback, Present, application.Quit);
        updates = Updates.Connect(lifetime.Token);
        if (updates != null) updates.Changed += SyncUpdateBanner;
        _ = library.Load(lifetime.Token);
        InitSidebar();
        RenderPage();
    }

    public void Present() => window.Present();

    private bool IsCollection => destination.StartsWith("collection:", StringComparison.Ordinal);
    private bool IsRecitersGridActive => destination == Reciters && CurrentRoute == null;
    private Gtk.Adjustment? ActiveScrollAdjustment => CurrentRoute != null
        ? reciterProfile?.Scroll.Vadjustment
        : destination switch
        {
            Home => homeHost.Vadjustment,
            Reciters => recitersScroll?.Vadjustment,
            History => historyHost.Vadjustment,
            _ when IsCollection => collectionHost.Vadjustment,
            _ => null,
        };
    private string CollectionId => destination["collection:".Length..];
    private List<Route> PathForDestination => paths.TryGetValue(destination, out var path) ? path : paths[destination] = [];
    private Route? CurrentRoute => PathForDestination.LastOrDefault();
    private Page CurrentPage => pages.TryGetValue((destination, CurrentRoute), out var page)
        ? page : pages[(destination, CurrentRoute)] = new Page();
    private bool Searchable => CurrentRoute != null || destination is Reciters or History || IsCollection;
    private string DestinationName => destination switch
    {
        Home => L.T("Home"),
        Reciters => L.T("Reciters"),
        History => L.T("History"),
        _ => library.Collections.FirstOrDefault(c => c.Id == CollectionId)?.Title ?? L.T("Collection")

    };

    private void RememberScroll()
    {
        if (ActiveScrollAdjustment is { } adj) CurrentPage.Scroll = adj.Value;
    }

    private void Switch(string target)
    {
        if (destination == target)
        {
            if (CurrentRoute == null)
            {
                navigation.ShowContent = true;
                return;
            }
            RememberScroll();
            PathForDestination.Clear();
            pendingChapter = null;
            navigation.ShowContent = true;
            SelectSidebarRow();
            RenderPage();
            return;
        }
        RememberScroll();
        destination = target;
        pendingChapter = null;
        navigation.ShowContent = true;
        SelectSidebarRow();
        RenderPage();
    }

    private void OpenReciter(CatalogKey key, EditionInfo? edition = null, int? chapter = null)
    {
        RememberScroll();
        var route = new Route(key);
        var path = PathForDestination;
        var existing = path.LastIndexOf(route);
        if (existing >= 0) path.RemoveRange(existing + 1, path.Count - existing - 1);
        else
        {
            path.Add(route);
            if (edition == null)
            {
                CurrentPage.Edition = null;
                CurrentPage.Query = "";
                CurrentPage.Scroll = 0;
            }
        }
        pendingChapter = null;
        if (edition != null)
        {
            if (CurrentPage.Edition != edition.Key) CurrentPage.Scroll = 0;
            CurrentPage.Edition = edition.Key;
            if (chapter is { } id && edition.Available.Contains(id) && library.Chapter(id) is { } target)
            {
                pendingChapter = id;
                if (!MatchesChapter(target, Query)) CurrentPage.Query = "";
            }
        }
        navigation.ShowContent = true;
        RenderPage();
    }

    private void OpenEdition(CatalogKey key, int? chapter = null)
    {
        if (library.Edition(key) is { } edition) OpenReciter(edition.Reciter, edition, chapter);
    }

    private void Back()
    {
        var path = PathForDestination;
        if (path.Count == 0)
        {
            if (navigation.Collapsed) navigation.ShowContent = false;
            return;
        }
        RememberScroll();
        path.RemoveAt(path.Count - 1);
        pendingChapter = null;
        RenderPage();
    }

    private void ToggleSearch()
    {
        if (!Searchable) return;
        searchBar.SearchModeEnabled = !searchBar.SearchModeEnabled;
        if (searchBar.SearchModeEnabled) search.GrabFocus();
    }

    private void ToggleQueue() => queuePane.ShowSidebar = !queuePane.ShowSidebar;

    private void InitSidebar()
    {
        navSidebarList = Gtk.ListBox.New();
        navSidebarList.AddCssClass("navigation-sidebar");
        navSidebarList.SelectionMode = Gtk.SelectionMode.Single;
        navSidebarList.ActivateOnSingleClick = true;
        AddSidebarRow(navSidebarList, Home, L.T("Home"), "go-home-symbolic");
        AddSidebarRow(navSidebarList, Reciters, L.T("Reciters"), "system-users-symbolic");
        AddSidebarRow(navSidebarList, History, L.T("History"), "document-open-recent-symbolic");
        sidebar.Append(navSidebarList);
        sidebarLists.Add(navSidebarList);

        var label = Label(L.T("Library"), "caption-heading");
        label.Hexpand = true;
        var heading = Horizontal(6);
        heading.Append(label);
        heading.Append(Icon("list-add-symbolic", L.T("New Collection"), () => NameCollection()));
        sidebar.Append(Pad(heading, 4, 10));

        favoritesSidebarList = Gtk.ListBox.New();
        favoritesSidebarList.AddCssClass("navigation-sidebar");
        favoritesSidebarList.SelectionMode = Gtk.SelectionMode.Single;
        favoritesSidebarList.ActivateOnSingleClick = true;
        favoritesCountLabel = AddSidebarRow(favoritesSidebarList, "collection:" + library.Favorites.Id, L.T("Favorites"), "starred-symbolic",
            library.Favorites.Items.Length + library.Favorites.Reciters.Length);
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
        line.Append(Gtk.Image.NewFromIconName(icon));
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
            var menu = MenuButton(row, "view-more-symbolic", L.F("Actions for {0}", name), (m, add) =>
            {
                add(m, L.T("Rename…"), () => { if (library.Collections.FirstOrDefault(c => "collection:" + c.Id == id) is { } col) NameCollection(col); });
                add(m, L.T("Delete…"), () => { if (library.Collections.FirstOrDefault(c => "collection:" + c.Id == id) is { } col) ConfirmDeleteCollection(col); });
                if (index > 0) add(m, L.T("Move Up"), () => ChangeLibrary(() => library.MoveCollection(id["collection:".Length..], index - 1)));
                if (index < library.Collections.Length - 2) add(m, L.T("Move Down"), () => ChangeLibrary(() => library.MoveCollection(id["collection:".Length..], index + 1)));
            });
            line.Append(menu);
            Context(row, menu);
            DragRow(container, row, "collections", id, from => ChangeLibrary(() => library.MoveCollection(from["collection:".Length..], index)));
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
            UpdateLabel(favoritesCountLabel, L.Number(library.Favorites.Items.Length + library.Favorites.Reciters.Length));
        if (userCollectionsSidebarSlot == null) return;

        foreach (var key in sidebarRows.Keys.Where(k => k.StartsWith("collection:", StringComparison.Ordinal) && k != "collection:" + library.Favorites.Id).ToArray())
            sidebarRows.Remove(key);
        if (sidebarLists.Count > 2) sidebarLists.RemoveRange(2, sidebarLists.Count - 2);
        for (var child = userCollectionsSidebarSlot.GetFirstChild(); child != null; child = userCollectionsSidebarSlot.GetFirstChild())
            userCollectionsSidebarSlot.Remove(child);

        if (library.Collections.Length > 1)
        {
            userCollectionsSidebarSlot.Append(Pad(Gtk.Separator.New(Gtk.Orientation.Horizontal), 4, 8));
            var users = Gtk.ListBox.New();
            users.AddCssClass("navigation-sidebar");
            users.SelectionMode = Gtk.SelectionMode.Single;
            users.ActivateOnSingleClick = true;
            foreach (var (collection, index) in library.Collections.Skip(1).Select((c, i) => (c, i)))
                AddSidebarRow(users, "collection:" + collection.Id, collection.Name, "view-list-symbolic", collection.Items.Length, index);
            userCollectionsSidebarSlot.Append(users);
            sidebarLists.Add(users);
        }
        SelectSidebarRow();
    }

    private void SelectSidebarRow()
    {
        sidebarRows.TryGetValue(destination, out var activeRow);
        foreach (var list in sidebarLists)
        {
            if (activeRow != null && ReferenceEquals(activeRow.Parent, list)) list.SelectRow(activeRow);
            else list.UnselectAll();
        }
    }

    private void RenderPage()
    {
        var route = CurrentRoute;
        title.Title = route == null ? DestinationName : "";
        back.Visible = route != null;
        searchButton.Visible = Searchable;
        clearHistory.Visible = route == null && destination == History;
        collectionHeader.Visible = false;
        for (var child = collectionHeader.GetFirstChild(); child != null; child = collectionHeader.GetFirstChild()) collectionHeader.Remove(child);
        if (route == null && IsCollection && library.Collections.FirstOrDefault(c => c.Id == CollectionId && !c.IsFavorites) is { } collection)
        {
            var actions = MenuButton(collectionHeader, "view-more-symbolic", L.T("Collection Actions"), (menu, item) =>
            {
                item(menu, L.T("Rename…"), () => NameCollection(collection));
                item(menu, L.T("Delete…"), () => ConfirmDeleteCollection(collection));
            });
            collectionHeader.Append(actions);
            collectionHeader.Visible = true;
        }
        restoringPage = true;
        search.PlaceholderText = route != null ? L.T("Search surahs…") : destination switch
        {
            Reciters => L.T("Search reciters…"),
            History => L.T("Search history…"),
            _ => L.T("Filter collection…")
        };
        search.Text_ = CurrentPage.Query;
        searchBar.SearchModeEnabled = Searchable && CurrentPage.Search;
        restoringPage = false;
        clearHistory.Sensitive = library.HasSessions;

        ClearTransientBody();
        if (route != null)
        {
            pageStack.VisibleChildName = "reciter";
            RenderReciterRoute(CurrentPage.Scroll);
        }
        else if (destination == Home)
        {
            pageStack.VisibleChildName = "home";
            ShowHomePage(CurrentPage.Scroll);
        }
        else if (destination == Reciters)
        {
            pageStack.VisibleChildName = "reciters";
            ShowRecitersPage(CurrentPage.Scroll);
        }
        else if (destination == History)
        {
            pageStack.VisibleChildName = "history";
            ShowHistoryPage(false, CurrentPage.Scroll);
        }
        else
        {
            pageStack.VisibleChildName = "collection";
            RenderCollectionView(false, CurrentPage.Scroll);
        }
    }

    private void ClearTransientBody()
    {
        StopPageDurationProbes();
        continueIdentity = null;
        continuePosition = null;
        continueResume = null;
        if (reciterProfile != null)
        {
            reciterProfile.Dispose();
            reciterProfile = null;
        }
        for (var child = reciterHost.GetFirstChild(); child != null; child = reciterHost.GetFirstChild())
            reciterHost.Remove(child);
    }

    private void Retry() => _ = library.Load(lifetime.Token);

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
                if (existing != null) library.RenameCollection(existing.Id, text);
                else if (library.CreateCollection(text, adding) is { } id && adding == null) Switch("collection:" + id);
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
        L.T("Clear History"), () => { library.ClearHistory(); SyncHistoryView(keepScroll: true); });

    private void ConfirmDeleteCollection(Collection collection) => Confirm(L.F("Delete “{0}”?", collection.Name),

        L.T("This removes the collection from your library."), L.T("Delete"), () => library.DeleteCollection(collection.Id));

    private void OpenPreferences()
    {
        var dialog = Adw.PreferencesDialog.New();
        dialog.Title = L.T("Preferences");
        var page = Adw.PreferencesPage.New();
        page.Title = L.T("General");
        page.IconName = "preferences-system-symbolic";
        page.Add(LanguagePreference());
        var group = Adw.PreferencesGroup.New();
        group.Title = L.T("Appearance");
        AddPreference(L.T("Style"), [L.T("System"), L.T("Light"), L.T("Dark")], preferences.Appearance, choice => preferences with { Appearance = choice });
        AddPreference(L.T("Accent Color"), [L.T("System"), L.T("Green"), L.T("Gold")], preferences.Accent, choice => preferences with { Accent = choice });
        page.Add(group);
        // Only a build that can send reports offers the choice.
        if (Diagnostics.IsAvailable)
        {
            var privacy = Adw.PreferencesGroup.New();
            privacy.Title = L.T("Privacy");
            var share = Adw.SwitchRow.New();
            share.Title = L.T("Share Crash Reports");
            share.Subtitle = L.T("Crash reports and anonymous launch counts, with your distribution and version. Never what you listen to or search for.");
            share.Active = preferences.ShareDiagnostics == true;
            share.OnNotify += (sender, args) =>
            {
                if (args.Pspec.GetName() == "active" && sender is Adw.SwitchRow switchRow) SetSharing(switchRow.Active);
            };
            privacy.Add(share);
            page.Add(privacy);
        }
        dialog.Add(page);
        dialog.Present(window);

        void AddPreference(string name, string[] options, uint initial, Func<uint, Preferences> update)
        {
            var row = Adw.ComboRow.New();
            row.Title = name;
            row.Model = Gtk.StringList.New(options);
            row.Selected = initial;
            row.OnNotify += (sender, args) =>
            {
                if (args.Pspec.GetName() != "selected" || sender is not Adw.ComboRow combo) return;
                preferences = update(combo.Selected);
                ApplyPreferences();
                SavePreferences();
            };
            group.Add(row);
        }
    }

    /// <summary>The interface language, which applies when Tilawa next opens.</summary>
    private Adw.PreferencesGroup LanguagePreference()
    {
        var group = Adw.PreferencesGroup.New();
        var row = Adw.ComboRow.New();
        row.Title = L.T("Language");
        // Each language is named in itself.
        row.Model = Gtk.StringList.New([L.T("System"), "English", "العربية"]);
        row.Selected = (uint)Array.IndexOf(PreferencesStore.Languages, preferences.Language);
        row.OnNotify += (sender, args) =>
        {
            if (args.Pspec.GetName() != "selected" || sender is not Adw.ComboRow combo) return;
            preferences = preferences with { Language = PreferencesStore.Languages[combo.Selected] };
            combo.Subtitle = preferences.Language == launchedLanguage ? "" : L.T("Tilawa changes language when it opens again.");
            SavePreferences();
        };
        group.Add(row);
        return group;
    }

    /// <summary>Asked once, on the first launch of a build that can send reports.</summary>
    public void AskToShare()
    {
        if (askedToShare || !Diagnostics.IsAvailable || preferences.ShareDiagnostics != null) return;
        askedToShare = true;
        var dialog = Adw.AlertDialog.New(L.T("Share Crash Reports?"), Diagnostics.ConsentMessage);
        dialog.AddResponse("decline", L.T("Don’t Share"));
        dialog.AddResponse("share", L.T("Share"));
        dialog.CloseResponse = "decline";
        dialog.OnResponse += (_, args) => SetSharing(args.Response == "share");
        dialog.Present(window);
    }

    private void SetSharing(bool sharing)
    {
        if (preferences.ShareDiagnostics == sharing) return;
        preferences = preferences with { ShareDiagnostics = sharing };
        Diagnostics.Apply(sharing);
        SavePreferences();
    }

    private void SavePreferences() => ChangeLibrary(() => PreferencesStore.Write(preferences));

    private void ApplyPreferences()
    {
        Adw.StyleManager.GetDefault().ColorScheme = preferences.Appearance switch
        {
            1 => Adw.ColorScheme.ForceLight,
            2 => Adw.ColorScheme.ForceDark,
            _ => Adw.ColorScheme.Default
        };
        window.RemoveCssClass("tilawa-accent-green");
        window.RemoveCssClass("tilawa-accent-gold");
        if (preferences.Accent > 0) window.AddCssClass(preferences.Accent == 1 ? "tilawa-accent-green" : "tilawa-accent-gold");
        SurahArtwork.ActiveAccentRgb = preferences.Accent switch
        {
            1 => 0x3FBF8Fu,
            2 => 0xD8B463u,
            _ => ResolveSystemAccentRgb(),
        };
        lens?.ForceRedraw();
        mpris?.RefreshArtwork();
    }

    private void RefreshAccentFromTheme()
    {
        if (preferences.Accent != 0) return;
        var next = ResolveSystemAccentRgb();
        if (next == SurahArtwork.ActiveAccentRgb) return;
        SurahArtwork.ActiveAccentRgb = next;
        lens?.ForceRedraw();
        mpris?.RefreshArtwork();
    }

    private uint ResolveSystemAccentRgb()
    {
        if (lens?.AccentProbe is { } probe && probe.GetMapped())
        {
            SurahArtwork.GetWidgetColor(probe.Handle.DangerousGetHandle(), out var c);
            return PackRgb(c.Red, c.Green, c.Blue) ?? 0x3584E4u;
        }
        try
        {
            using var accent = Adw.StyleManager.GetDefault().GetAccentColorRgba();
            return PackRgb(accent.Red, accent.Green, accent.Blue) ?? 0x3584E4u;
        }
        catch
        {
            return 0x3584E4u;
        }
    }

    private static uint? PackRgb(float red, float green, float blue)
    {
        var r = (uint)Math.Clamp((int)MathF.Round(red * 255f), 0, 255);
        var g = (uint)Math.Clamp((int)MathF.Round(green * 255f), 0, 255);
        var b = (uint)Math.Clamp((int)MathF.Round(blue * 255f), 0, 255);
        return r != 0 || g != 0 || b != 0 ? (r << 16) | (g << 8) | b : null;
    }

    private bool Typing => window.FocusWidget is Gtk.Editable or Gtk.TextView
        || window.FocusWidget?.GetAncestor(Gtk.Entry.GetGType()) != null;

    private void SyncTransportActions()
    {
        previousSurahAction?.SetEnabled(playback.CanPreviousSurah);
        nextSurahAction?.SetEnabled(playback.CanNextSurah);
        previousAyahAction?.SetEnabled(playback.HasTiming);
        nextAyahAction?.SetEnabled(playback.HasTiming);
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

    public void Shutdown()
    {
        lifetime.Cancel();
        if (styleManagerNotifyHandler != null)
        {
            Adw.StyleManager.GetDefault().OnNotify -= styleManagerNotifyHandler;
            styleManagerNotifyHandler = null;
        }
        if (accentProbeMapHandler != null)
        {
            lens.AccentProbe.OnMap -= accentProbeMapHandler;
            accentProbeMapHandler = null;
        }
        if (updates != null)
        {
            updates.Changed -= SyncUpdateBanner;
            updates.Dispose();
        }
        mpris?.Dispose();
        ClearTransientBody();
        StopDurationProbes();
        reciterCardPool.Clear();
        queueAnchorVersion++;
        boundQueueStaticItems.Clear();
        realizedQueueRows.Clear();
        queueRowPool.Clear();
        historyRowPool.Clear();
        collectionRowPool.Clear();
        playback.Dispose();
        lifetime.Dispose();
    }

    public ValueTask DisposeLibraryAsync() => library.DisposeAsync();
}
