using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using TilawaWindows.Core;
using TilawaWindows.Ui;

namespace TilawaWindows.Pages;

/// <summary>
/// One page in a destination's stack. Pages stay alive while they are in the stack, hidden when
/// covered, so scroll positions survive; they stop listening when disposed.
/// </summary>
public abstract partial class PageView : UserControl, IDisposable
{
    private readonly List<Action> _detach = [];
    private string _query = "";

    /// <summary>The title bar's subtitle, and the back button's label on the page above.</summary>
    public abstract string Title { get; }

    /// <summary>The search box's prompt. Pages without their own search send it to Reciters.</summary>
    public virtual string? SearchPrompt => null;

    public string Query
    {
        get => _query;
        set
        {
            if (_query == value) return;
            _query = value;
            OnQueryChanged();
        }
    }

    /// <summary>The page cleared its query itself, so the search box must follow.</summary>
    public event Action? QueryReset;

    protected virtual void OnQueryChanged() { }

    protected void ResetQuery()
    {
        Query = "";
        QueryReset?.Invoke();
    }

    /// <summary>True while this page is the active top page of the window.</summary>
    protected bool IsPageVisible { get; private set; }

    internal void SetPageVisible(bool visible)
    {
        if (IsPageVisible == visible) return;
        IsPageVisible = visible;
        if (visible) OnShown();
        else OnHidden();
    }

    /// <summary>The page came to the top of the window.</summary>
    public virtual void OnShown() { }

    /// <summary>Another page or destination covered this page.</summary>
    public virtual void OnHidden() { }

    protected void Watch(Action<Action> add, Action<Action> remove, Action handler)
    {
        add(handler);
        _detach.Add(() => remove(handler));
    }

    /// <summary>The queue, the current surah, or the player's observed state changed.</summary>
    protected void WatchPlayback(Action handler)
    {
        Watch(h => Services.NowPlaying.Changed += h, h => Services.NowPlaying.Changed -= h, handler);
        Watch(h => Services.Player.Changed += h, h => Services.Player.Changed -= h, handler);
    }

    protected void WatchLibrary(Action handler) =>
        Watch(h => Services.UserLibrary.Changed += h, h => Services.UserLibrary.Changed -= h, handler);

    protected void WatchCatalog(Action handler) =>
        Watch(h => Services.Catalog.Changed += h, h => Services.Catalog.Changed -= h, handler);

    // Saved pages stay usable when the catalog is offline.
    protected InfoBar LibraryCatalogNotice()
    {
        var catalog = Services.Catalog;
        var notice = new InfoBar
        {
            Title = L.T("Couldn't reach the catalogue"),
            Severity = InfoBarSeverity.Warning,
            IsClosable = false,
            ActionButton = V.Button(L.T("Try Again"), null, () => _ = catalog.LoadAsync(Services.ShutdownToken)),
        };
        void Update()
        {
            notice.IsOpen = catalog.Failure != null;
            notice.Visibility = notice.IsOpen ? Visibility.Visible : Visibility.Collapsed;
        }
        WatchCatalog(Update);
        Update();
        return notice;
    }

    protected void WatchHistory(Action handler) =>
        Watch(h => Services.History.Changed += h, h => Services.History.Changed -= h, handler);

    protected void OnDispose(Action cleanup) => _detach.Add(cleanup);

    public void Dispose()
    {
        foreach (var detach in _detach) detach();
        _detach.Clear();
        GC.SuppressFinalize(this);
    }
}

/// <summary>Shows a page's content once the catalog has loaded, and its loading and failure states until then.</summary>
public sealed partial class CatalogGate : ContentControl
{
    private readonly Func<UIElement> _content;
    private UIElement? _built;
    private bool _wasLoading;

    public CatalogGate(Func<UIElement> content)
    {
        _content = content;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        IsTabStop = false;
        Update();
    }

    public void Update()
    {
        var catalog = Services.Catalog;
        if (catalog.IsLoaded)
        {
            Content = _built ??= _content();
            if (_wasLoading)
            {
                _wasLoading = false;
                var message = catalog.Reciters.Count == 0
                    ? L.T("Catalogue loaded with no reciters.")
                    : L.N(catalog.Reciters.Count, "{0} reciter loaded.", "{0} reciters loaded.")
;
                FrameworkElementAutomationPeer.FromElement(this)?.RaiseNotificationEvent(
                    AutomationNotificationKind.ActionCompleted,
                    AutomationNotificationProcessing.MostRecent,
                    message,
                    "CatalogLoaded");
            }
        }
        else if (catalog.Failure != null)
        {
            _wasLoading = false;
            Content = V.StateMessage(Glyph.Warning, L.T("Couldn't reach the catalogue"), L.T("Check your connection and try again."),
                L.T("Try Again"), () => _ = catalog.LoadAsync(Services.ShutdownToken));
        }
        else
        {
            _wasLoading = true;
            Content = V.Loading(L.T("Loading reciters"));
        }
    }
}
