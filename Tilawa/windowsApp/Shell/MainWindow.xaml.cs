using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.System;
using TilawaWindows.Components;
using TilawaWindows.DesignSystem;
using TilawaWindows.Features.Collections;
using TilawaWindows.Features.Downloads;
using TilawaWindows.Features.History;
using TilawaWindows.Features.Home;
using TilawaWindows.Features.Player;
using TilawaWindows.Features.ReciterDetail;
using TilawaWindows.Features.Reciters;
using TilawaWindows.Features.Settings;
using TilawaWindows.Library;
using TilawaWindows.Platform;
using TilawaWindows.Playback;

namespace TilawaWindows.Shell;

/// <summary>
/// The window: title bar with back and search, the navigation pane, one page stack per
/// destination, the queue pane or the reader, and the player bar.
/// </summary>
public sealed partial class MainWindow : Window
{
    private readonly Dictionary<Destination, PageStack> _stacks = new();
    private readonly List<NavigationViewItemBase> _collectionItems = [];
    private readonly List<NavigationViewItem> _collectionNavItems = [];
    private readonly List<string> _collectionIds = [];
    private readonly NavigationViewItem _favoritesItem = new();
    private readonly NavigationViewItem _downloadsItem = new();
    private readonly NavigationViewItem _importsItem = new();
    private readonly Button _updateBannerButton = new();
    private readonly PlayerBar _playerBar;
    private readonly QueuePane _queuePane;
    private readonly ReaderPane _readerPane;
    private readonly QueueToggle _queueToggle;
    private readonly AppDependencies _app;
    private readonly RecordingActions _actions;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _searchDebounce;
    private PageView? _top;
    private TextBox? _searchTextBox;
    private string? _pendingQuery;
    private string? _debouncedText;
    private string? _draggedCollectionId;
    private bool _syncingNav;
    private bool _closing;
    private bool _closedCleanly;
    private bool _uiDisposed;

    public MainWindow(AppDependencies app)
    {
        _app = app;
        _actions = new RecordingActions(app.Catalog, app.UserLibrary, app.NowPlaying, app.Router, app.Downloads, app.Imports, app.History,
            () => Content.XamlRoot);
        _queueToggle = new QueueToggle(app.Router, app.NowPlaying);
        InitializeComponent();
        if (L.IsArabic) Root.FlowDirection = FlowDirection.RightToLeft;
        // RightHeader mirrors with the side pane to the left in RTL.
        AppTitleBar.RightHeader = _queueToggle;
        var titleBarInitialized = false;
        AppTitleBar.Loaded += (_, _) =>
        {
            if (titleBarInitialized) return;
            if (Descendant(AppTitleBar, "PART_BackButton") is not { Parent: Grid bar } back ||
                Descendant(AppTitleBar, "PART_PaneToggleButton") is not { } toggle) return;
            titleBarInitialized = true;
            // Round, 32 across in a 36 cell, as every button in the title bar is.
            foreach (var button in new[] { back, toggle })
            {
                button.Width = 32;
                button.Height = 32;
                button.Margin = new Thickness(2, 0, 2, 0);
                button.VerticalAlignment = VerticalAlignment.Center;
                if (button is Control control) control.CornerRadius = new CornerRadius(16);
            }
            // WinUI sizes the caption-button gap in pixels as if they were DIPs, so above 100% it is
            // too wide and holds the queue away from Minimise. Size it in DIPs.
            void FitInsets()
            {
                var scale = AppTitleBar.XamlRoot.RasterizationScale;
                double left = AppWindow.TitleBar.LeftInset / scale, right = AppWindow.TitleBar.RightInset / scale;
                bar.ColumnDefinitions[0].Width = new GridLength(L.IsArabic ? right : left);
                bar.ColumnDefinitions[bar.ColumnDefinitions.Count - 1].Width = new GridLength(L.IsArabic ? left : right);
            }
            FitInsets();
            // On a scale change, and on maximise, where the insets change too.
            AppTitleBar.XamlRoot.Changed += (_, _) => FitInsets();
            // Keep the sidebar toggle before Back in both layout and focus order.
            Grid.SetColumn(toggle, 1);
            Grid.SetColumn(back, 2);
            bar.Children.Remove(back);
            bar.Children.Insert(bar.Children.IndexOf(toggle) + 1, back);
            // Its arrow does not mirror; right to left, Back points right.
            if (L.IsArabic)
            {
                back.RenderTransformOrigin = new Windows.Foundation.Point(0.5, 0.5);
                back.RenderTransform = new ScaleTransform { ScaleX = -1 };
            }
        };
        // The built-in Settings item, in the interface language even where WinUI's own text is not.
        Nav.Loaded += (_, _) =>
        {
            if (Nav.SettingsItem is NavigationViewItem settings) settings.Content = L.T("Settings");
            ShowQueue();
        };
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        // The title bar is 48 tall with its search box; Standard caption buttons stay 32 and sit short of it.
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        var iconPath = System.IO.Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
        AppWindow.SetIcon(iconPath);
        SystemBackdrop = new MicaBackdrop();
        SizeWindow();

        _searchDebounce = DispatcherQueue.CreateTimer();
        _searchDebounce.Interval = TimeSpan.FromMilliseconds(120);
        _searchDebounce.IsRepeating = false;
        _searchDebounce.Tick += (_, _) => Diagnostics.Guard(ApplyDebouncedSearch);
        SearchBox.Loaded += (_, _) => SyncSearchBoxAutomationName();

        _playerBar = new PlayerBar(_actions);
        _queuePane = new QueuePane(_actions);
        _readerPane = new ReaderPane(app.NowPlaying, app.Router, app.Preferences);
        // Escape in the reader closes it and returns to the button that opened it.
        _readerPane.KeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Escape) return;
            e.Handled = true;
            app.Router.ShowsReader = false;
            _queueToggle.FocusReader();
        };
        PlayerHost.Child = _playerBar;
        QueueHost.Child = new Grid { Children = { _queuePane, _readerPane } };
        _updateBannerButton.Click += (_, _) => _ = _app.Updates.ApplyUpdateAsync();
        UpdateBanner.ActionButton = _updateBannerButton;
        BuildNavigation();
        // One spoken line per download change that matters.
        _app.Announced += text => Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.FromElement(Root)?.RaiseNotificationEvent(
            Microsoft.UI.Xaml.Automation.Peers.AutomationNotificationKind.ActionCompleted,
            Microsoft.UI.Xaml.Automation.Peers.AutomationNotificationProcessing.MostRecent, text, "Downloads");

        var router = _app.Router;
        router.Changed += Sync;
        router.PanelToggled += ShowQueue;
        router.NewCollectionRequested += NewCollection;
        router.RenameRequested += Rename;
        router.DeleteRequested += Delete;
        _app.UserLibrary.Changed += LibraryChanged;
        _app.Preferences.Changed += ApplyTheme;
        _app.Updates.Initialize(WinRT.Interop.WindowNative.GetWindowHandle(this));
        _app.Updates.Changed += SyncUpdateBanner;
        // System appearance and accent follow Windows, which can change while Tilawa runs.
        Root.ActualThemeChanged += OnActualThemeChanged;
        ThemeService.WatchSystem(DispatcherQueue);
        ThemeService.SystemColorsChanged += OnSystemColorsChanged;
        ThemeService.Apply(this, Root, _app.Preferences.Appearance, _app.Preferences.Accent);

        AddShortcuts();
        Root.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(OnSpace), false);
        Root.PointerPressed += (_, e) =>
        {
            // The mouse's back button.
            if (e.GetCurrentPoint(Root).Properties.IsXButton1Pressed) _app.Router.GoBack();
        };
        // Closing hides the window and Tilawa keeps running, as on macOS. The tray icon, or
        // launching Tilawa again (App.OnLaunched), shows it; the tray icon's menu quits.
        AppWindow.Closing += (_, args) =>
        {
            if (_closedCleanly) return;
            args.Cancel = true;
            AppWindow.Hide();
        };
        TrayIcon.Add(WinRT.Interop.WindowNative.GetWindowHandle(this), iconPath, Reveal, Quit);
        Closed += (_, _) =>
        {
            DisposeUi();
            _app.ShutdownSync();
        };
        Sync();
        ShowQueue();
        SyncUpdateBanner();
        Root.Loaded += OnRootLoaded;
    }

    /// <summary>Brings the window back when Tilawa is launched again, hidden or minimized.</summary>
    public void Reveal()
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter) presenter.Restore();
        AppWindow.Show();
        Activate();
    }

    /// <summary>Saves the session, releases the shared core and ends Tilawa.</summary>
    private async void Quit()
    {
        if (_closing) return;
        _closing = true;
        try
        {
            DisposeUi();
            await _app.ShutdownAsync();
        }
        finally
        {
            _closedCleanly = true;
            Close();
        }
    }

    private async void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        Root.Loaded -= OnRootLoaded;
        if (_app.Updates.IsAvailable && _app.Preferences.AutoCheckUpdates)
            _ = _app.Updates.CheckAsync(userInitiated: false);
        if (!Diagnostics.IsAvailable || _app.Preferences.ShareDiagnostics != null) return;
        var answer = await Dialogs.Ask(Root.XamlRoot, L.T("Share crash reports?"), Diagnostics.ConsentMessage, L.T("Share"), L.T("Don’t share"));
        if (answer != null) _app.Preferences.ShareDiagnostics = answer;
    }

    private void SyncUpdateBanner()
    {
        var updates = _app.Updates;
        if (!updates.ShouldShowBanner)
        {
            UpdateBanner.IsOpen = false;
            return;
        }
        UpdateBanner.Title = updates.State == UpdateState.ReadyToRestart ? L.T("Update ready") : L.T("Update available");
        UpdateBanner.Message = updates.StatusMessage ?? L.T("A new version of Tilawa is available.");
        var actionLabel = updates.State switch
        {
            UpdateState.Downloading => L.T("Downloading…"),
            UpdateState.ReadyToRestart => L.T("Restart Now"),
            _ => L.T("Install update"),
        };
        if (_updateBannerButton.Content as string != actionLabel) _updateBannerButton.Content = actionLabel;
        _updateBannerButton.IsEnabled = updates.State != UpdateState.Downloading;
        if (!ReferenceEquals(UpdateBanner.ActionButton, _updateBannerButton)) UpdateBanner.ActionButton = _updateBannerButton;
        AutomationProperties.SetName(UpdateBanner, $"{UpdateBanner.Title}. {UpdateBanner.Message}");
        UpdateBanner.IsOpen = true;
    }

    private void OnUpdateBannerClosed(InfoBar sender, InfoBarClosedEventArgs args)
    {
        if (args.Reason == InfoBarCloseReason.CloseButton) _app.Updates.DismissBanner();
    }

    private void ApplyTheme()
    {
        // Pages out of sight keep the theme they have and catch up when shown, so a theme or accent
        // change re-resolves only what is on screen.
        foreach (var other in _stacks.Values)
        {
            if (other.Host.Visibility != Visibility.Collapsed || other.Host.RequestedTheme != ElementTheme.Default) continue;
            other.Host.RequestedTheme = other.Host.ActualTheme;
            other.PinnedRamp = ThemeService.RampVersion;
        }
        ThemeService.Apply(this, Root, _app.Preferences.Appearance, _app.Preferences.Accent);
    }

    private static FrameworkElement? Descendant(DependencyObject parent, string name)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is FrameworkElement element && element.Name == name) return element;
            if (Descendant(child, name) is { } found) return found;
        }
        return null;
    }

    private void OnActualThemeChanged(FrameworkElement sender, object args) =>
        ThemeService.ColorCaptions(this, Root.ActualTheme);

    private void OnSystemColorsChanged() => ApplyTheme();

    private void DisposeUi()
    {
        if (_uiDisposed) return;
        _uiDisposed = true;
        var router = _app.Router;
        router.Changed -= Sync;
        router.PanelToggled -= ShowQueue;
        router.NewCollectionRequested -= NewCollection;
        router.RenameRequested -= Rename;
        router.DeleteRequested -= Delete;
        _app.UserLibrary.Changed -= LibraryChanged;
        _app.Preferences.Changed -= ApplyTheme;
        _app.Updates.Changed -= SyncUpdateBanner;
        Root.ActualThemeChanged -= OnActualThemeChanged;
        ThemeService.SystemColorsChanged -= OnSystemColorsChanged;
        ThemeService.UnwatchSystem();
        if (_top != null)
        {
            _top.SetPageVisible(false);
            _top.QueryReset -= OnQueryReset;
        }
        _searchDebounce.Stop();
        foreach (var stack in _stacks.Values) stack.Dispose();
        _stacks.Clear();
        _playerBar.Dispose();
        _queueToggle.Dispose();
        _queuePane.Dispose();
        _readerPane.Dispose();
        TrayIcon.Dispose();
    }

    // Window

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    /// <summary>1280 × 800 at first (clamped to the display work area), never smaller than 960 × 600, in effective pixels.</summary>
    private void SizeWindow()
    {
        var dpi = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this));
        var scale = (dpi == 0 ? 96 : dpi) / 96.0;
        var width = (int)(1280 * scale);
        var height = (int)(800 * scale);
        var workArea = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        if (workArea.Width > 0 && workArea.Height > 0)
        {
            width = Math.Min(width, workArea.Width);
            height = Math.Min(height, workArea.Height);
        }
        AppWindow.Resize(new SizeInt32(width, height));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            var minWidth = (int)(960 * scale);
            var minHeight = (int)(600 * scale);
            presenter.PreferredMinimumWidth = workArea.Width > 0 ? Math.Min(minWidth, workArea.Width) : minWidth;
            presenter.PreferredMinimumHeight = workArea.Height > 0 ? Math.Min(minHeight, workArea.Height) : minHeight;
        }
    }

    // Navigation pane

    private void BuildNavigation()
    {
        Nav.MenuItems.Add(NavItem(L.T("Home"), Glyph.Home, Destination.Home));
        Nav.MenuItems.Add(NavItem(L.T("Reciters"), Glyph.Person, Destination.Reciters));
        Nav.MenuItems.Add(NavItem(L.T("History"), Glyph.History, Destination.History));

        var add = V.IconButton(Glyph.Add, L.T("New Collection (Ctrl+N)"), () => _app.Router.NewCollection(), 24, 11);
        ((FontIcon)add.Content).Style = V.Style("AccentIcon");
        var header = V.Columns(0, "*", "auto");
        var label = V.Text(L.T("Library"), 12, "SecondaryText", semibold: true);
        label.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetHeadingLevel(label, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
        header.Add(label.At(0), add.At(1));
        Nav.MenuItems.Add(new NavigationViewItemHeader { Content = header, Style = V.Style("NavHeader") });
        // The custom header template has no compact state, so the rail hides it; Ctrl+N still adds.
        Nav.PaneClosing += (_, _) => header.Visibility = Visibility.Collapsed;
        Nav.PaneOpening += (_, _) => header.Visibility = Visibility.Visible;

        _favoritesItem.Icon = new FontIcon { Glyph = Glyph.Star, Style = V.Style("AccentIcon") };
        _favoritesItem.Tag = Destination.Collection(_app.UserLibrary.Favorites.Id);
        _favoritesItem.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Nav.MenuItems.Add(_favoritesItem);
        _downloadsItem.Icon = new FontIcon { Glyph = Glyph.Download };
        _downloadsItem.Tag = Destination.Downloads;
        _downloadsItem.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Nav.MenuItems.Add(_downloadsItem);
        _app.Downloads.Changed += LabelDownloads;
        LabelDownloads();
        _importsItem.Icon = new FontIcon { Glyph = Glyph.Music };
        _importsItem.Tag = Destination.Imports;
        _importsItem.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Nav.MenuItems.Add(_importsItem);
        _app.Imports.Changed += LabelImports;
        LabelImports();
        BuildCollections();
    }

    /// <summary>Downloads with the number of surahs saved on this PC.</summary>
    private void LabelDownloads() => SetLabel(_downloadsItem, L.T("Downloads"), _app.Downloads.SavedCount);

    /// <summary>Imports with the number of recordings kept on this PC.</summary>
    private void LabelImports() => SetLabel(_importsItem, L.T("Imports"), _app.Imports.Recordings.Count);

    private static NavigationViewItem NavItem(string title, string glyph, Destination destination) => new()
    {
        Content = title,
        Icon = new FontIcon { Glyph = glyph },
        Tag = destination,
    };

    /// <summary>Favorites with its count, then the user's collections in their order.</summary>
    private void BuildCollections()
    {
        var library = _app.UserLibrary;
        var favorites = library.Favorites;
        SetLabel(_favoritesItem, L.T("Favorites"), favorites.Items.Count + favorites.Reciters.Count);

        var collections = library.UserCollections.ToList();
        var sameSequence = collections.Count == _collectionIds.Count;
        if (sameSequence)
        {
            for (var i = 0; i < collections.Count; i++)
            {
                if (collections[i].Id != _collectionIds[i]) { sameSequence = false; break; }
            }
        }
        if (sameSequence)
        {
            for (var i = 0; i < collections.Count; i++)
                SetLabel(_collectionNavItems[i], collections[i].Name, collections[i].Items.Count);
            return;
        }

        foreach (var item in _collectionItems) Nav.MenuItems.Remove(item);
        _collectionItems.Clear();
        _collectionNavItems.Clear();
        _collectionIds.Clear();

        if (collections.Count > 0) _collectionItems.Add(new NavigationViewItemSeparator());
        for (var index = 0; index < collections.Count; index++)
        {
            var collection = collections[index];
            var collectionId = collection.Id;
            var position = index;
            var item = new NavigationViewItem
            {
                Icon = new FontIcon { Glyph = Glyph.List, Style = V.Style("AccentIcon") },
                Tag = Destination.Collection(collectionId),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                CanDrag = true,
                AllowDrop = true,
            };
            SetLabel(item, collection.Name, collection.Items.Count);
            item.DragStarting += (_, args) =>
            {
                _draggedCollectionId = collectionId;
                args.Data.RequestedOperation = DataPackageOperation.Move;
                args.Data.SetText(collectionId);
            };
            item.DragOver += (_, args) =>
            {
                if (_draggedCollectionId is { } sourceId && sourceId != collectionId)
                    args.AcceptedOperation = DataPackageOperation.Move;
            };
            item.Drop += (_, args) =>
            {
                if (_draggedCollectionId is { } sourceId && sourceId != collectionId)
                {
                    _draggedCollectionId = null;
                    args.AcceptedOperation = DataPackageOperation.Move;
                    DispatcherQueue.Enqueue(() => library.Move(sourceId, position));
                }
            };
            item.DropCompleted += (_, _) => _draggedCollectionId = null;
            item.ContextFlyout = V.Menu(items =>
            {
                if (library.Collection(collectionId) is not { } current) return;
                var total = library.Collections.Count - 1;
                items.Add(V.Item(L.T("Rename…"), () => _app.Router.Rename(current)));
                items.Add(V.Item(L.T("Delete…"), () => _app.Router.Delete(current)));
                items.Add(new MenuFlyoutSeparator());
                items.Add(V.Item(L.T("Move Up"), () => library.Move(collectionId, position - 1), position > 0));
                items.Add(V.Item(L.T("Move Down"), () => library.Move(collectionId, position + 1), position < total - 1));
            });
            _collectionItems.Add(item);
            _collectionNavItems.Add(item);
            _collectionIds.Add(collectionId);
        }
        foreach (var item in _collectionItems) Nav.MenuItems.Add(item);
        SelectNav();
    }

    private static void SetLabel(NavigationViewItem item, string title, int count)
    {
        if (item.Content is not Grid grid || grid.Children.Count != 2 ||
            grid.Children[0] is not TextBlock titleBlock || grid.Children[1] is not TextBlock countBlock)
        {
            grid = V.Columns(8, "*", "auto");
            titleBlock = V.Text("", 14);
            titleBlock.VerticalAlignment = VerticalAlignment.Center;
            countBlock = V.Secondary("", 11);
            countBlock.VerticalAlignment = VerticalAlignment.Center;
            grid.Add(titleBlock.At(0), countBlock.At(1));
            item.Content = grid;
        }
        if (titleBlock.Text != title)
        {
            titleBlock.Text = title;
            ToolTipService.SetToolTip(item, title);
        }
        var countText = count > 0 ? L.Number(count) : "";
        if (countBlock.Text != countText) countBlock.Text = countText;
        var countVis = count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (countBlock.Visibility != countVis) countBlock.Visibility = countVis;

        var a11yName = count > 0 ? $"{title}, {countText}" : title;
        if (AutomationProperties.GetName(item) != a11yName) AutomationProperties.SetName(item, a11yName);
    }

    private void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (_syncingNav) return;
        if (args.IsSettingsSelected) _app.Router.Destination = Destination.Settings;
        else if (args.SelectedItem is NavigationViewItem { Tag: Destination destination }) _app.Router.Destination = destination;
    }

    /// <summary>Choosing the destination already shown returns it to its first page.</summary>
    private void OnNavItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        var destination = args.IsSettingsInvoked ? Destination.Settings : (args.InvokedItemContainer?.Tag as Destination);
        if (destination != null && destination == _app.Router.Destination) _app.Router.PopToRoot();
    }

    private void SelectNav()
    {
        var destination = _app.Router.Destination;
        _syncingNav = true;
        Nav.SelectedItem = destination == Destination.Settings
            ? Nav.SettingsItem
            : Nav.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(i => Equals(i.Tag, destination));
        _syncingNav = false;
    }

    private void LibraryChanged()
    {
        // A deleted collection's pages go with it.
        foreach (var destination in _stacks.Keys.Where(d => d.Kind == "collection" && _app.UserLibrary.Collection(d.CollectionId!) == null).ToList())
        {
            var stack = _stacks[destination];
            stack.Top.SetPageVisible(false);
            if (_top == stack.Top)
            {
                _top.QueryReset -= OnQueryReset;
                _top = null;
            }
            stack.Dispose();
            PageHost.Children.Remove(stack.Host);
            _stacks.Remove(destination);
            _app.Router.Forget(destination);
        }
        BuildCollections();
        UpdateChrome();
    }

    // Pages

    private void Sync()
    {
        var destination = _app.Router.Destination;
        if (!_stacks.TryGetValue(destination, out var stack))
        {
            if (RootPage(destination) is not { } root)
            {
                _app.Router.Destination = Destination.Home;
                return;
            }
            stack = new PageStack(root);
            _stacks[destination] = stack;
            PageHost.Children.Add(stack.Host);
        }
        stack.Reconcile(_app.Router.Path, Page);
        if (stack.Host.RequestedTheme != ElementTheme.Default)
        {
            // Switching away and back re-resolves the accent the page missed while hidden.
            if (stack.PinnedRamp != ThemeService.RampVersion)
                stack.Host.RequestedTheme = stack.Host.ActualTheme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
            stack.Host.RequestedTheme = ElementTheme.Default;
        }
        foreach (var other in _stacks.Values) other.Host.Visibility = other == stack ? Visibility.Visible : Visibility.Collapsed;

        var top = stack.Top;
        var pageChanged = _top != top;
        if (pageChanged)
        {
            _searchDebounce.Stop();
            _debouncedText = null;
            if (_top != null)
            {
                _top.SetPageVisible(false);
                _top.QueryReset -= OnQueryReset;
            }
            _top = top;
            top.QueryReset += OnQueryReset;
        }
        if (_pendingQuery != null && top.SearchPrompt != null) top.Query = _pendingQuery;
        _pendingQuery = null;
        UpdateChrome();
        SelectNav();
        if (pageChanged) top.SetPageVisible(true);
        else top.OnShown();
    }

    private ReciterGrid CreateReciterGrid() => new(() => new ReciterCard(
        _app.Catalog, _app.UserLibrary, _app.Router,
        edition => _app.NowPlaying.Play(_app.Catalog.Queue(edition)),
        (card, reciter) => DownloadControls.ShowReciterFlyout(card, reciter, _actions)));

    private PageView? RootPage(Destination destination) => destination.Kind switch
    {
        "home" => new HomePage(_actions, _app.History, CreateReciterGrid),
        "reciters" => new RecitersPage(_app.Catalog, _app.UserLibrary, CreateReciterGrid()),
        "history" => new HistoryPage(_actions, _app.History),
        "downloads" => new DownloadsPage(_actions),
        "imports" => new Features.Imports.ImportsPage(_actions),
        "settings" => new SettingsPage(_app.Preferences, _app.Updates, _app.SaveBeforeExit, _app.Downloads, _app.Imports, _app.Router),
        "collection" when _app.UserLibrary.Collection(destination.CollectionId!) != null => new CollectionPage(destination.CollectionId!, _actions),
        _ => null,
    };

    private PageView Page(Route route) => new ReciterDetailPage(route.Reciter, _actions);

    private void UpdateChrome()
    {
        if (_top == null) return;
        AppTitleBar.Subtitle = _top is ReciterDetailPage ? "" : _top.Title;
        AppTitleBar.IsBackButtonEnabled = _app.Router.CanGoBack;
        var prompt = _top.SearchPrompt ?? L.T("Search reciters");
        SearchBox.PlaceholderText = L.F("{0} (Ctrl+F)", prompt);
        AutomationProperties.SetName(SearchBox, prompt);
        SyncSearchBoxAutomationName();
        var text = _top.SearchPrompt != null ? _top.Query : "";
        if (SearchBox.Text != text) SearchBox.Text = text;
    }

    private void SyncSearchBoxAutomationName()
    {
        var prompt = _top?.SearchPrompt ?? L.T("Search reciters");
        _searchTextBox ??= FindDescendant<TextBox>(SearchBox);
        if (_searchTextBox != null) AutomationProperties.SetName(_searchTextBox, prompt);
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match) return match;
            if (FindDescendant<T>(child) is { } nested) return nested;
        }
        return null;
    }

    private void OnBackRequested(TitleBar sender, object args) => _app.Router.GoBack();

    /// <summary>Closing the pane leaves an icon rail.</summary>
    private void OnPaneToggleRequested(TitleBar sender, object args) => Nav.IsPaneOpen = !Nav.IsPaneOpen;

    private void OnSearchTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput || _top == null) return;
        if (_top.SearchPrompt != null)
        {
            var text = sender.Text;
            if (text.Length == 0)
            {
                _searchDebounce.Stop();
                _debouncedText = null;
                _top.Query = "";
                return;
            }
            _debouncedText = text;
            _searchDebounce.Stop();
            _searchDebounce.Start();
            return;
        }
        // A page without its own search sends the query to the whole catalog.
        _pendingQuery = sender.Text;
        _app.Router.OpenRoot(Destination.Reciters);
        if (_pendingQuery != null) Sync();
    }

    private void ApplyDebouncedSearch()
    {
        if (_debouncedText is not { } text || _top?.SearchPrompt == null) return;
        _debouncedText = null;
        _top.Query = text;
    }

    private void OnQueryReset()
    {
        _searchDebounce.Stop();
        _debouncedText = null;
        SearchBox.Text = "";
    }

    // Queue

    private void ShowQueue()
    {
        var reads = _app.Router.ShowsReader;
        var shown = _app.Router.ShowsQueue || reads;
        QueueHost.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        _queuePane.Visibility = reads ? Visibility.Collapsed : Visibility.Visible;
        _readerPane.Visibility = reads ? Visibility.Visible : Visibility.Collapsed;
        // The pane sits on the window base like the sidebar, so the page's layer rounds and edges
        // the corner it shares with the pane too. NavigationView reads both from theme resources
        // once, so the template part is set directly.
        if (VisualTreeHelper.GetChildrenCount(Nav) == 0) return;
        if (((FrameworkElement)VisualTreeHelper.GetChild(Nav, 0)).FindName("ContentGrid") is not Grid content) return;
        content.CornerRadius = new CornerRadius(8, shown ? 8 : 0, 0, 0);
        content.BorderThickness = new Thickness(1, 1, shown ? 1 : 0, 0);
    }
    // Collection dialogs

    private async void NewCollection(Recording? adding)
    {
        try
        {
            var name = await Dialogs.Name(Root.XamlRoot, L.T("New Collection"), L.T("Create"));
            if (_uiDisposed || name == null || _app.UserLibrary.Create(name) is not { } created) return;
            // Adding from a row's menu keeps you where you are.
            if (adding != null) _app.UserLibrary.Add(adding, created.Id);
            else _app.Router.Destination = Destination.Collection(created.Id);
        }
        catch (Exception)
        {
            // Window closed while dialog was open.
        }
    }

    private async void Rename(CollectionInfo collection)
    {
        try
        {
            var name = await Dialogs.Name(Root.XamlRoot, L.T("Rename Collection"), L.T("Rename"), collection.Name);
            if (!_uiDisposed && name != null) _app.UserLibrary.Rename(collection.Id, name);
        }
        catch (Exception)
        {
            // Window closed while dialog was open.
        }
    }

    private async void Delete(CollectionInfo collection)
    {
        try
        {
            if (!await Dialogs.Confirm(Root.XamlRoot, L.F("Delete “{0}”?", collection.Name),
                    L.T("The collection is removed. The recitations in it stay in the catalog."), L.T("Delete Collection"))) return;
            if (_uiDisposed) return;
            if (_app.Router.Destination == Destination.Collection(collection.Id)) _app.Router.Destination = Destination.Home;
            _app.UserLibrary.Delete(collection.Id);
        }
        catch (Exception)
        {
            // Window closed while dialog was open.
        }
    }

    // Keyboard

    private void AddShortcuts()
    {
        // The shortcuts belong to the whole window, so their "Ctrl+F" tooltip followed the pointer everywhere.
        Root.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        Shortcut(VirtualKey.F, VirtualKeyModifiers.Control, () => SearchBox.Focus(FocusState.Keyboard), inText: true);
        Shortcut(VirtualKey.N, VirtualKeyModifiers.Control, () => _app.Router.NewCollection(), inText: true);
        Shortcut(VirtualKey.Left, VirtualKeyModifiers.Control, _app.NowPlaying.PreviousSurah);
        Shortcut(VirtualKey.Right, VirtualKeyModifiers.Control, _app.NowPlaying.NextSurah);
        // macOS adds Option for āyāt; Ctrl+Alt is AltGr on many Windows layouts, so Shift stands in.
        Shortcut(VirtualKey.Left, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, _app.NowPlaying.PreviousAyah);
        Shortcut(VirtualKey.Right, VirtualKeyModifiers.Control | VirtualKeyModifiers.Shift, _app.NowPlaying.NextAyah);
        Shortcut(VirtualKey.Left, VirtualKeyModifiers.Menu, _app.Router.GoBack, inText: true);
        Shortcut((VirtualKey)188, VirtualKeyModifiers.Control, () => _app.Router.Destination = Destination.Settings, inText: true);
    }

    private void Shortcut(VirtualKey key, VirtualKeyModifiers modifiers, Action action, bool inText = false)
    {
        var accelerator = new KeyboardAccelerator { Key = key, Modifiers = modifiers };
        accelerator.Invoked += (_, args) =>
        {
            // Ctrl+arrows move the caret by word while typing.
            if (!inText && IsTyping()) { args.Handled = false; return; }
            args.Handled = true;
            action();
        };
        Root.KeyboardAccelerators.Add(accelerator);
    }

    private bool IsTyping() => Root.XamlRoot != null && FocusManager.GetFocusedElement(Root.XamlRoot) is TextBox or AutoSuggestBox or PasswordBox;

    /// <summary>Space plays and pauses unless a control or text field takes it.</summary>
    private void OnSpace(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Space || IsTyping()) return;
        e.Handled = true;
        _app.NowPlaying.TogglePlay();
    }

    /// <summary>A destination's pages: its first page, then the pages opened from it.</summary>
    private sealed class PageStack(PageView root) : IDisposable
    {
        private readonly List<(Route? Route, PageView Page)> _pages = [(null, root)];

        public Grid Host { get; } = new() { Children = { root } };

        /// <summary>The accent version the host was left in when it was hidden through a theme change.</summary>
        public int PinnedRamp { get; set; }

        public PageView Top => _pages[^1].Page;

        public void Reconcile(IReadOnlyList<Route> path, Func<Route, PageView> create)
        {
            var keep = 0;
            while (keep < path.Count && keep + 1 < _pages.Count && _pages[keep + 1].Route == path[keep]) keep++;
            while (_pages.Count > keep + 1)
            {
                var page = _pages[^1].Page;
                _pages.RemoveAt(_pages.Count - 1);
                Host.Children.Remove(page);
                page.Dispose();
            }
            for (var i = keep; i < path.Count; i++)
            {
                var page = create(path[i]);
                _pages.Add((path[i], page));
                Host.Children.Add(page);
            }
            // Covered pages stay alive, so going back finds them where they were.
            for (var i = 0; i < _pages.Count; i++)
                _pages[i].Page.Visibility = i == _pages.Count - 1 ? Visibility.Visible : Visibility.Collapsed;
        }

        public void Dispose()
        {
            foreach (var (_, page) in _pages) page.Dispose();
        }
    }
}
