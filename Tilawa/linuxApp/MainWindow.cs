using System.Text.Json;
using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

internal sealed partial class MainWindow
{
    private const string Home = "home";
    private const string Reciters = "reciters";
    private const string History = "history";

    private sealed record Route(bool IsEdition, CatalogKey Key);
    private sealed class Page
    {
        public string Query = "";
        public bool Search;
        public double Scroll;
    }
    private sealed record Preferences(uint Appearance = 0, uint Accent = 0, bool? ShareDiagnostics = null);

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
    private readonly Gtk.Box body = Vertical(18);
    private readonly Gtk.Box queueBody = Vertical();
    private readonly Gtk.Box collectionHeader = Horizontal();
    private readonly Gtk.Box continueSlot = Vertical();
    private readonly Gtk.SearchBar searchBar = Gtk.SearchBar.New();
    private readonly Gtk.SearchEntry search = Gtk.SearchEntry.New();
    private readonly Gtk.ScrolledWindow scroll;
    private readonly Gtk.Adjustment scrollPosition;
    private readonly Adw.WindowTitle title = Adw.WindowTitle.New("Home", "");
    private readonly Gtk.Button back;
    private readonly Gtk.Button destinations;
    private readonly Gtk.Button searchButton;
    private readonly Gtk.Button queueButton;
    private readonly Gtk.Button clearHistory;
    private readonly Dictionary<string, List<Route>> paths = [];
    private readonly Dictionary<(string, Route?), Page> pages = [];
    private readonly string preferencesPath;
    private Preferences preferences;
    private string destination = Home;
    private string? riwayah;
    private string? style;
    private bool timed;
    private bool restoringPage;
    private bool askedToShare;
    private int? selectedChapter;
    private long renderVersion;
    private UpdateState announcedUpdate;

    public bool RestartRequested { get; private set; }

    public MainWindow(Adw.Application application)
    {
        this.application = application;
        playback = new Playback(library);
        window = Adw.ApplicationWindow.New(application);
        window.Title = "Tilawa";
        var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
        if (string.IsNullOrWhiteSpace(config) || !Path.IsPathFullyQualified(config))
            config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        preferencesPath = Path.Combine(config, "tilawa", "preferences.json");
        window.SetDefaultSize(1200, 780);
        window.SetSizeRequest(442, 420);
        Gtk.IconTheme.GetForDisplay(window.GetDisplay()).AddSearchPath(Path.Combine(AppContext.BaseDirectory, "icons"));
        window.IconName = "com.hashem.Tilawa";

        var css = Gtk.CssProvider.New();
        css.LoadFromResource("/com/hashem/Tilawa/layout.css");
        Gtk.StyleContext.AddProviderForDisplay(window.GetDisplay(), css, 600);
        preferences = ReadPreferences();
        ApplyPreferences();
        Diagnostics.Apply(preferences.ShareDiagnostics == true);

        var sidebarHeader = Adw.HeaderBar.New();
        sidebarHeader.TitleWidget = Adw.WindowTitle.New("Tilawa", "");
        sidebarHeader.ShowEndTitleButtons = false;
        var mainMenu = MenuButton(sidebarHeader, "open-menu-symbolic", "Main Menu", (menu, item) =>
        {
            item(menu, "Preferences", OpenPreferences);
            item(menu, "Keyboard Shortcuts", ShowShortcuts);
            item(menu, "Quit", application.Quit);
        });
        sidebarHeader.PackStart(mainMenu);
        var sidebarView = Adw.ToolbarView.New();
        sidebarView.AddTopBar(sidebarHeader);
        sidebarView.Content = Scroll(Pad(sidebar, 6, 8));
        navigation.Sidebar = Adw.NavigationPage.New(sidebarView, "Library");
        navigation.MinSidebarWidth = 190;
        navigation.MaxSidebarWidth = 240;
        navigation.SidebarWidthFraction = 0.2;

        var header = Adw.HeaderBar.New();
        header.ShowStartTitleButtons = false;
        header.ShowBackButton = false;
        header.TitleWidget = title;
        back = Icon("go-previous-symbolic", "Back", Back);
        destinations = Icon("sidebar-show-symbolic", "Show Library", () => navigation.ShowContent = false);
        searchButton = Icon("system-search-symbolic", "Search", ToggleSearch);
        queueButton = Icon("view-list-symbolic", "Show Queue", ToggleQueue);
        clearHistory = Icon("edit-clear-all-symbolic", "Clear History", ConfirmClearHistory);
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
                RenderBody(false);
            }
        };
        search.OnStopSearch += (_, _) => searchBar.SearchModeEnabled = false;

        var clamp = Adw.Clamp.New();
        clamp.MaximumSize = 1200;
        clamp.Child = Pad(body, 24, 28);
        scroll = Scroll(clamp);
        scrollPosition = scroll.Vadjustment ?? throw new InvalidOperationException("The library scroll view has no vertical adjustment.");
        scrollPosition.OnValueChanged += (_, _) => ProbeVisibleDurations();
        updateBanner.Revealed = false;
        updateBanner.ButtonStyle = Adw.BannerButtonStyle.Suggested;
        updateBanner.OnButtonClicked += (_, _) => HandleUpdateAction();
        main.Append(updateBanner);
        main.Append(searchBar);
        main.Append(scroll);

        var contentView = Adw.ToolbarView.New();
        contentView.AddTopBar(header);
        contentView.Content = main;

        var queueHeader = Adw.HeaderBar.New();
        queueHeader.ShowTitle = false;
        queueHeader.ShowBackButton = false;
        queueHeader.ShowStartTitleButtons = false;
        queueHeader.PackStart(Label("Now Playing", "heading"));
        var queueView = Adw.ToolbarView.New();
        queueView.AddTopBar(queueHeader);
        queueView.Content = queueBody;

        queuePane.Content = contentView;
        queuePane.Sidebar = queueView;
        queuePane.SidebarPosition = Gtk.PackType.End;
        queuePane.MinSidebarWidth = 270;
        queuePane.MaxSidebarWidth = 324;
        queuePane.SidebarWidthFraction = 0.30;
        queuePane.ShowSidebar = false;
        queuePane.OnNotify += (_, props) =>
        {
            if (props.Pspec.GetName() == "show-sidebar")
                queueButton.TooltipText = queuePane.ShowSidebar ? "Hide Queue" : "Show Queue";
        };
        navigation.Content = Adw.NavigationPage.New(queuePane, "Tilawa");
        navigation.ShowContent = true;
        var root = Adw.ToolbarView.New();
        root.Content = navigation;
        var player = BuildPlayer();
        root.AddBottomBar(player);
        window.Content = root;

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
        var keys = Gtk.EventControllerKey.New();
        keys.OnKeyPressed += (_, args) =>
        {
            if (args.Keyval != 0x20 || (args.State & (Gdk.ModifierType.ControlMask | Gdk.ModifierType.AltMask)) != 0
                || window.FocusWidget is Gtk.Editable or Gtk.TextView or Gtk.Button or Gtk.Range or Gtk.ListBoxRow
                || window.FocusWidget?.GetAncestor(Gtk.Entry.GetGType()) != null) return false;
            playback.Toggle();
            return true;
        };
        window.AddController(keys);

        library.CatalogChanged += () =>
        {
            RenderBody(true);
            if (library.Loaded) window.Announce("Reciter catalog loaded.", Gtk.AccessibleAnnouncementPriority.Medium);
            else if (library.Failure is { } failure) window.Announce($"Catalog unavailable. {failure}", Gtk.AccessibleAnnouncementPriority.Medium);
        };
        library.CollectionsChanged += () =>
        {
            if (IsCollection && library.Collections.All(c => c.Id != CollectionId)) Switch(Home);
            else
            {
                RememberScroll();
                RenderSidebar();
                RenderPage();
                queueIdentity = null;
                if (queuePane.ShowSidebar) RenderQueue();
            }
        };
        playback.Changed += PlaybackChanged;
        playback.ClockChanged += UpdatePlayerClock;
        mpris = Mpris.Connect(playback, Present, application.Quit);
        updates = Updates.Connect(lifetime.Token);
        if (updates != null) updates.Changed += SyncUpdateBanner;
        RenderSidebar();
        RenderPage();
        _ = library.Load(lifetime.Token);
    }

    public void Present() => window.Present();

    private bool IsCollection => destination.StartsWith("collection:", StringComparison.Ordinal);
    private string CollectionId => destination["collection:".Length..];
    private List<Route> PathForDestination => paths.TryGetValue(destination, out var path) ? path : paths[destination] = [];
    private Route? CurrentRoute => PathForDestination.LastOrDefault();
    private Page CurrentPage => pages.TryGetValue((destination, CurrentRoute), out var page)
        ? page : pages[(destination, CurrentRoute)] = new Page();
    private bool Searchable => CurrentRoute is { IsEdition: true } || CurrentRoute == null && (destination is Reciters or History || IsCollection);
    private string DestinationName => destination switch
    {
        Home => "Home",
        Reciters => "Reciters",
        History => "History",
        _ => library.Collections.FirstOrDefault(c => c.Id == CollectionId)?.Name ?? "Collection"
    };

    private void RememberScroll() => CurrentPage.Scroll = scrollPosition.Value;

    private void Switch(string target)
    {
        RememberScroll();
        destination = target;
        selectedChapter = null;
        navigation.ShowContent = true;
        RenderSidebar();
        RenderPage();
    }

    private void Open(Route route, int? chapter = null)
    {
        RememberScroll();
        var path = PathForDestination;
        var existing = path.LastIndexOf(route);
        if (existing >= 0) path.RemoveRange(existing + 1, path.Count - existing - 1);
        else path.Add(route);
        selectedChapter = chapter;
        if (chapter != null) CurrentPage.Query = "";
        navigation.ShowContent = true;
        RenderPage();
    }

    private void OpenReciter(CatalogKey key) => Open(new(false, key));
    private void OpenEdition(CatalogKey key, int? chapter = null) => Open(new(true, key), chapter);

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
        selectedChapter = null;
        RenderPage();
    }

    private void ToggleSearch()
    {
        if (!Searchable) return;
        searchBar.SearchModeEnabled = !searchBar.SearchModeEnabled;
        if (searchBar.SearchModeEnabled) search.GrabFocus();
    }

    private void ToggleQueue()
    {
        queuePane.ShowSidebar = !queuePane.ShowSidebar;
        if (queuePane.ShowSidebar) RenderQueue();
    }

    private void RenderSidebar()
    {
        for (var child = sidebar.GetFirstChild(); child != null; child = sidebar.GetFirstChild()) sidebar.Remove(child);
        var list = Gtk.ListBox.New();
        list.AddCssClass("navigation-sidebar");
        list.SelectionMode = Gtk.SelectionMode.Single;
        list.ActivateOnSingleClick = true;
        var selected = new List<Gtk.ListBoxRow>();
        void Add(Gtk.ListBox container, string id, string name, string icon, int? count = null, int? userIndex = null)
        {
            var row = Gtk.ListBoxRow.New();
            AccessibleName(row, name);
            var line = Pad(Horizontal(8), 6, 6);
            line.Append(Gtk.Image.NewFromIconName(icon));
            var title = Label(name);
            title.Hexpand = true;
            line.Append(title);
            if (count != null) line.Append(Label(count.Value.ToString(), "dimmed"));
            if (userIndex is { } index)
            {
                var menu = MenuButton(row, "view-more-symbolic", $"Actions for {name}", (m, add) =>
                {
                    add(m, "Rename…", () => NameCollection(library.Collections.First(c => "collection:" + c.Id == id)));
                    add(m, "Delete…", () => ConfirmDeleteCollection(library.Collections.First(c => "collection:" + c.Id == id)));
                    if (index > 0) add(m, "Move Up", () => ChangeLibrary(() => library.MoveCollection(id["collection:".Length..], index - 1)));
                    if (index < library.Collections.Length - 2) add(m, "Move Down", () => ChangeLibrary(() => library.MoveCollection(id["collection:".Length..], index + 1)));
                });
                line.Append(menu);
                Context(row, menu);
                DragRow(container, row, "collections", id, from => ChangeLibrary(() => library.MoveCollection(from["collection:".Length..], index)));
            }
            row.Child = line;
            SetRowAction(row, () => Switch(id));
            container.Append(row);
            if (destination == id) selected.Add(row);
        }
        Add(list, Home, "Home", "go-home-symbolic");
        Add(list, Reciters, "Reciters", "system-users-symbolic");
        Add(list, History, "History", "document-open-recent-symbolic");
        sidebar.Append(list);

        var label = Label("Library", "caption-heading");
        label.Hexpand = true;
        var heading = Horizontal(6);
        heading.Append(label);
        heading.Append(Icon("list-add-symbolic", "New Collection", () => NameCollection()));
        sidebar.Append(Pad(heading, 4, 10));
        var collections = Gtk.ListBox.New();
        collections.AddCssClass("navigation-sidebar");
        Add(collections, "collection:" + library.Favorites.Id, "Favorites", "starred-symbolic",
            library.Favorites.Items.Length + library.Favorites.Reciters.Length);
        sidebar.Append(collections);

        if (library.Collections.Length > 1)
        {
            sidebar.Append(Pad(Gtk.Separator.New(Gtk.Orientation.Horizontal), 4, 8));
            var users = Gtk.ListBox.New();
            users.AddCssClass("navigation-sidebar");
            foreach (var (collection, index) in library.Collections.Skip(1).Select((c, i) => (c, i)))
                Add(users, "collection:" + collection.Id, collection.Name, "view-list-symbolic", collection.Items.Length, index);
            sidebar.Append(users);
        }
        foreach (var row in selected)
            if (row.Parent is Gtk.ListBox parent) parent.SelectRow(row);
    }

    private void RenderPage()
    {
        var route = CurrentRoute;
        var edition = route is { IsEdition: true } ? library.Edition(route.Key) : null;
        title.Title = edition == null
            ? route is { IsEdition: false } ? library.Reciter(route.Key)?.Name ?? "Reciter" : DestinationName
            : library.Reciter(edition.Reciter)?.Name ?? "Recording Edition";
        title.Subtitle = edition == null ? "" : $"{edition.Style} · {Names.ShortRiwayah(edition.Riwayah)}";
        back.Visible = route != null;
        searchButton.Visible = Searchable;
        clearHistory.Visible = route == null && destination == History;
        collectionHeader.Visible = false;
        for (var child = collectionHeader.GetFirstChild(); child != null; child = collectionHeader.GetFirstChild()) collectionHeader.Remove(child);
        if (route == null && IsCollection && library.Collections.FirstOrDefault(c => c.Id == CollectionId && !c.IsFavorites) is { } collection)
        {
            var actions = MenuButton(collectionHeader, "view-more-symbolic", "Collection Actions", (menu, item) =>
            {
                item(menu, "Rename…", () => NameCollection(collection));
                item(menu, "Delete…", () => ConfirmDeleteCollection(collection));
            });
            collectionHeader.Append(actions);
            collectionHeader.Visible = true;
        }
        restoringPage = true;
        search.PlaceholderText = edition != null ? "Search surahs…" : destination switch
        {
            Reciters => "Search reciters…",
            History => "Search history…",
            _ => "Filter collection…"
        };
        search.Text_ = CurrentPage.Query;
        searchBar.SearchModeEnabled = Searchable && CurrentPage.Search;
        restoringPage = false;
        RenderBody(false, CurrentPage.Scroll);
    }

    private void RenderBody(bool keepScroll, double initialScroll = 0, string? focusFilter = null)
    {
        var version = ++renderVersion;
        var position = keepScroll ? scrollPosition.Value : initialScroll;
        for (var child = body.GetFirstChild(); child != null; child = body.GetFirstChild()) body.Remove(child);
        rowPlayers.Clear();
        durationLabels.RemoveAll(item => !item.Queue);
        chapterToReveal = null;
        continueIdentity = null;
        continuePosition = null;
        var route = CurrentRoute;
        if (route != null)
        {
            if (route.IsEdition) RenderEdition(library.Edition(route.Key));
            else RenderReciter(library.Reciter(route.Key));
        }
        else if (destination == Home || destination == Reciters) RenderCatalog(destination == Home, focusFilter);
        else if (destination == History) RenderHistory();
        else RenderCollection(library.Collections.FirstOrDefault(c => c.Id == CollectionId));
        clearHistory.Sensitive = library.Sessions.Length > 0;
        GLib.Functions.IdleAdd(200, () =>
        {
            if (version != renderVersion) return false;
            scrollPosition.Value = position;
            if (chapterToReveal is { } row && row.ComputeBounds(body, out var bounds))
            {
                using (bounds)
                    scrollPosition.Value = Math.Clamp(bounds!.GetY(), 0, Math.Max(0, scrollPosition.Upper - scrollPosition.PageSize));
                row.GrabFocus();
                selectedChapter = null;
            }
            ProbeVisibleDurations();
            return false;
        });
    }

    private void Retry() => _ = library.Load(lifetime.Token);

    private void ChangeLibrary(Action change)
    {
        try { change(); }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            Adw.AlertDialog.New("Library could not be updated", "Check available disk space and try again.").WithClose().Present(window);
        }
    }

    private void NameCollection(Collection? existing = null, Recording? adding = null)
    {
        var dialog = Adw.AlertDialog.New(existing == null ? "New Collection" : "Rename Collection", "");
        var entry = Gtk.Entry.New();
        entry.PlaceholderText = "Collection Name";
        entry.TooltipText = "Collection Name";
        entry.Text_ = existing?.Name ?? "";
        entry.ActivatesDefault = true;
        dialog.ExtraChild = entry;
        dialog.AddResponse("cancel", "Cancel");
        dialog.AddResponse("save", existing == null ? "Create" : "Rename");
        dialog.SetResponseAppearance("save", Adw.ResponseAppearance.Suggested);
        dialog.SetResponseEnabled("save", entry.Text_.Trim().Length > 0);
        dialog.DefaultResponse = "save";
        dialog.CloseResponse = "cancel";
        entry.OnChanged += (_, _) => dialog.SetResponseEnabled("save", entry.Text_.Trim().Length > 0);
        dialog.OnResponse += (_, args) =>
        {
            if (args.Response != "save") return;
            ChangeLibrary(() =>
            {
                if (existing != null) library.RenameCollection(existing.Id, entry.Text_);
                else if (library.CreateCollection(entry.Text_, adding) is { } id && adding == null) Switch("collection:" + id);
            });
        };
        dialog.Present(window);
        entry.GrabFocus();
        if (existing != null) entry.SelectRegion(0, -1);
    }

    private void Confirm(string title, string description, string verb, Action action)
    {
        var dialog = Adw.AlertDialog.New(title, description);
        dialog.AddResponse("cancel", "Cancel");
        dialog.AddResponse("confirm", verb);
        dialog.SetResponseAppearance("confirm", Adw.ResponseAppearance.Destructive);
        dialog.DefaultResponse = dialog.CloseResponse = "cancel";
        dialog.OnResponse += (_, args) => { if (args.Response == "confirm") ChangeLibrary(action); };
        dialog.Present(window);
    }

    private void ConfirmClearHistory() => Confirm("Clear History?", "Listening history and saved resume positions will be removed.",
        "Clear History", () => { library.ClearHistory(); RenderBody(true); });

    private void ConfirmDeleteCollection(Collection collection) => Confirm($"Delete “{collection.Name}”?",
        "This removes the collection from your library.", "Delete", () => library.DeleteCollection(collection.Id));

    private void OpenPreferences()
    {
        var dialog = Adw.PreferencesDialog.New();
        var page = Adw.PreferencesPage.New();
        page.Title = "General";
        page.IconName = "preferences-system-symbolic";
        var group = Adw.PreferencesGroup.New();
        group.Title = "Appearance";
        AddPreference("Style", ["System", "Light", "Dark"], preferences.Appearance, choice => preferences with { Appearance = choice });
        AddPreference("Accent Color", ["System", "Green", "Gold"], preferences.Accent, choice => preferences with { Accent = choice });
        page.Add(group);
        // Only a build that can send reports offers the choice.
        if (Diagnostics.IsAvailable)
        {
            var privacy = Adw.PreferencesGroup.New();
            privacy.Title = "Privacy";
            var share = Adw.SwitchRow.New();
            share.Title = "Share Crash Reports";
            share.Subtitle = "Crash reports and anonymous launch counts, with your distribution and version. Never what you listen to or search for.";
            share.Active = preferences.ShareDiagnostics == true;
            share.OnNotify += (_, args) =>
            {
                if (args.Pspec.GetName() == "active") SetSharing(share.Active);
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
            row.OnNotify += (_, args) =>
            {
                if (args.Pspec.GetName() != "selected") return;
                preferences = update(row.Selected);
                ApplyPreferences();
                SavePreferences();
            };
            group.Add(row);
        }
    }

    /// <summary>Asked once, on the first launch of a build that can send reports.</summary>
    public void AskToShare()
    {
        if (askedToShare || !Diagnostics.IsAvailable || preferences.ShareDiagnostics != null) return;
        askedToShare = true;
        var dialog = Adw.AlertDialog.New("Share Crash Reports?", Diagnostics.ConsentMessage);
        dialog.AddResponse("decline", "Don’t Share");
        dialog.AddResponse("share", "Share");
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

    private void SavePreferences() => ChangeLibrary(() =>
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(preferencesPath)!);
        File.WriteAllText(preferencesPath + ".tmp", JsonSerializer.Serialize(preferences));
        File.Move(preferencesPath + ".tmp", preferencesPath, overwrite: true);
    });

    private Preferences ReadPreferences()
    {
        try
        {
            if (File.Exists(preferencesPath) && JsonSerializer.Deserialize<Preferences>(File.ReadAllText(preferencesPath)) is { } saved)
                return new(Math.Min(saved.Appearance, 2), Math.Min(saved.Accent, 2), saved.ShareDiagnostics);
        }
        catch (Exception error) { Console.Error.WriteLine(error.Message); }
        return new();
    }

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
        Adw.AlertDialog.New("Keyboard Shortcuts", "F6 / Shift+F6   Cycle Focus Between Areas\nF10   Main Menu\nCtrl+,   Preferences\nCtrl+F   Search\nCtrl+J   Queue\nCtrl+N   New Collection\nAlt+←   Back\nSpace   Play or Pause\nEnter   Activate Row")
            .WithClose().Present(window);
    }

    private static void RegisterCommand(Adw.Application application, string name, string accelerator, Action invoke)
    {
        var action = Gio.SimpleAction.New(name, null);
        action.OnActivate += (_, _) => invoke();
        application.AddAction(action);
        application.SetAccelsForAction("app." + name, [accelerator]);
    }

    private void SyncUpdateBanner()
    {
        if (updates == null || updates.State == UpdateState.None)
        {
            updateBanner.Revealed = false;
            announcedUpdate = UpdateState.None;
            return;
        }
        updateBanner.Title = updates.Message ?? "A new version of Tilawa is available.";
        switch (updates.State)
        {
            case UpdateState.Available:
                updateBanner.ButtonLabel = "Update";
                updateBanner.ButtonStyle = Adw.BannerButtonStyle.Suggested;
                break;
            case UpdateState.Installing:
                updateBanner.ButtonLabel = "";
                updateBanner.ButtonStyle = Adw.BannerButtonStyle.Default;
                break;
            case UpdateState.ReadyToRestart:
                updateBanner.ButtonLabel = "Restart";
                updateBanner.ButtonStyle = Adw.BannerButtonStyle.Suggested;
                break;
            case UpdateState.Failed:
                updateBanner.ButtonLabel = "Dismiss";
                updateBanner.ButtonStyle = Adw.BannerButtonStyle.Default;
                break;
        }
        updateBanner.Revealed = true;
        if (announcedUpdate != updates.State && updates.State is UpdateState.Available or UpdateState.ReadyToRestart or UpdateState.Failed)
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
            case UpdateState.ReadyToRestart:
                RestartRequested = true;
                application.Quit();
                break;
            case UpdateState.Failed:
                updates.Dismiss();
                break;
        }
    }

    public void Shutdown()
    {
        lifetime.Cancel();
        if (updates != null)
        {
            updates.Changed -= SyncUpdateBanner;
            updates.Dispose();
        }
        mpris?.Dispose();
        StopDurationProbes();
        playback.Dispose();
        lifetime.Dispose();
    }

    public ValueTask DisposeLibraryAsync() => library.DisposeAsync();
}
