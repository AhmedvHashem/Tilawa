using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;
using TilawaWindows.Playback;

namespace TilawaWindows.Shell;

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
    protected void WatchPlayback(NowPlaying nowPlaying, Action handler)
    {
        Watch(h => nowPlaying.Changed += h, h => nowPlaying.Changed -= h, handler);
        Watch(h => nowPlaying.Player.Changed += h, h => nowPlaying.Player.Changed -= h, handler);
    }

    protected void WatchLibrary(UserLibrary library, Action handler) =>
        Watch(h => library.Changed += h, h => library.Changed -= h, handler);

    protected void WatchCatalog(Catalog catalog, Action handler) =>
        Watch(h => catalog.Changed += h, h => catalog.Changed -= h, handler);

    protected void WatchHistory(ListeningHistory history, Action handler) =>
        Watch(h => history.Changed += h, h => history.Changed -= h, handler);

    /// <summary>A surah was saved or removed, or a transfer changed state or moved on.</summary>
    protected void WatchDownloads(Downloads downloads, Action handler)
    {
        Watch(h => downloads.Changed += h, h => downloads.Changed -= h, handler);
        Watch(h => downloads.ProgressChanged += h, h => downloads.ProgressChanged -= h, handler);
    }

    // Saved pages stay usable when the catalog is offline.
    protected InfoBar LibraryCatalogNotice(Catalog catalog)
    {
        var notice = new InfoBar
        {
            Title = L.T("Couldn't reach the catalogue"),
            Severity = InfoBarSeverity.Warning,
            IsClosable = false,
            ActionButton = V.Button(L.T("Try Again"), null, () => _ = catalog.LoadAsync()),
        };
        void Update()
        {
            notice.IsOpen = catalog.Failure != null;
            notice.Visibility = notice.IsOpen ? Visibility.Visible : Visibility.Collapsed;
        }
        WatchCatalog(catalog, Update);
        Update();
        return notice;
    }

    protected void OnDispose(Action cleanup) => _detach.Add(cleanup);

    public void Dispose()
    {
        foreach (var detach in _detach) detach();
        _detach.Clear();
        GC.SuppressFinalize(this);
    }
}
