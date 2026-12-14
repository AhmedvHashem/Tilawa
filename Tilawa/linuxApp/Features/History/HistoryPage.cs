using System.Globalization;
using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

/// <summary>
/// Listening history as one virtualized list under Continue Listening, grouped by when each surah was played. The
/// window keeps one, owns the search text and Clear History, and calls it only while History shows.
/// </summary>
internal sealed class HistoryPage : IDisposable
{
    private readonly RecordingActions app;
    private readonly Action browseReciters;
    private readonly Action retry;
    private readonly ContinueCard continueCard;
    private readonly Gtk.Box headerRoot = Vertical(18);
    private readonly Gtk.Box offlineSlot = Vertical();
    private readonly Gtk.Box emptySlot = Vertical();
    private readonly Gtk.Label countLabel = Label("", "dimmed");
    private readonly Gtk.StringList model = Gtk.StringList.New(["__header__"]);
    private readonly Dictionary<nint, HistoryRow> realizedRows = [];
    private readonly Stack<HistoryRow> rowPool = [];
    private HistoryRowItem[] items = [];
    private Gtk.ListItem? boundHeaderItem;
    private bool built;
    private bool dirty = true;
    private string query = "";
    private string? lastQuery;
    private Guid? continueIdentity;
    private long showVersion;

    public Gtk.ScrolledWindow Root { get; } = Gtk.ScrolledWindow.New();

    public HistoryPage(RecordingActions app, Action browseReciters, Action retry)
    {
        this.app = app;
        this.browseReciters = browseReciters;
        this.retry = retry;
        continueCard = new ContinueCard(app);
        Root.Vexpand = true;
    }

    private void EnsureBuilt()
    {
        if (built) return;
        built = true;

        Root.SetPolicy(Gtk.PolicyType.Never, Gtk.PolicyType.Automatic);
        headerRoot.Append(Label(L.T("History"), "title-1"));
        offlineSlot.Visible = false;
        headerRoot.Append(offlineSlot);
        continueCard.Root.Visible = false;
        headerRoot.Append(continueCard.Root);
        headerRoot.Append(Section(L.T("Recently Listened"), countLabel));
        emptySlot.Visible = false;
        headerRoot.Append(emptySlot);

        var selection = Gtk.SingleSelection.New(model);
        selection.Autoselect = false;
        selection.CanUnselect = true;

        var weakSelf = new WeakReference<HistoryPage>(this);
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
            if (args.Object is not Gtk.ListItem item || !weakSelf.TryGetTarget(out var self)) return;
            if (item.GetItem() is not Gtk.StringObject keyObj) return;
            var key = keyObj.GetString();
            var handle = item.Handle.DangerousGetHandle();
            if (key == "__header__")
            {
                item.Activatable = false;
                item.Selectable = false;
                item.Focusable = false;
                if (self.realizedRows.Remove(handle, out var oldRow))
                {
                    oldRow.Unbind();
                    self.rowPool.Push(oldRow);
                }
                if (self.boundHeaderItem != null && !ReferenceEquals(self.boundHeaderItem, item))
                    self.boundHeaderItem.Child = null;
                self.boundHeaderItem = item;
                item.Child = self.headerRoot;
                return;
            }

            if (!int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var rowIndex)
                || (uint)rowIndex >= (uint)self.items.Length)
                return;

            var rowItem = self.items[rowIndex];
            item.Activatable = rowItem.Track != null;
            item.Selectable = true;
            item.Focusable = true;
            if (ReferenceEquals(self.boundHeaderItem, item))
            {
                self.boundHeaderItem = null;
                item.Child = null;
            }
            if (!self.realizedRows.TryGetValue(handle, out var row))
            {
                row = self.rowPool.Count > 0 ? self.rowPool.Pop() : new HistoryRow(self.app);
                self.realizedRows[handle] = row;
            }
            if (!ReferenceEquals(item.Child, row.Root)) item.Child = row.Root;
            row.Bind(rowItem);
        };
        factory.OnUnbind += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item || !weakSelf.TryGetTarget(out var self)) return;
            if (ReferenceEquals(self.boundHeaderItem, item))
            {
                self.boundHeaderItem = null;
                item.Child = null;
                return;
            }
            if (self.realizedRows.TryGetValue(item.Handle.DangerousGetHandle(), out var row))
                row.Unbind();
        };
        factory.OnTeardown += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item || !weakSelf.TryGetTarget(out var self)) return;
            if (ReferenceEquals(self.boundHeaderItem, item)) self.boundHeaderItem = null;
            if (self.realizedRows.Remove(item.Handle.DangerousGetHandle(), out var row))
            {
                row.Unbind();
                item.Child = null;
                self.rowPool.Push(row);
            }
            else
            {
                item.Child = null;
            }
        };

        var list = Gtk.ListView.New(selection, factory);
        list.AddCssClass("tilawa-virtual-page");
        list.SingleClickActivate = false;
        list.OnActivate += (_, args) =>
        {
            if (!weakSelf.TryGetTarget(out var self)) return;
            if (args.Position == 0 || args.Position - 1 >= (uint)self.items.Length) return;
            var rowItem = self.items[args.Position - 1];
            if (rowItem.Track is { } track) self.app.Resume(track, rowItem.Session);
        };

        var clamp = Adw.ClampScrollable.New();
        clamp.MaximumSize = 1200;
        clamp.Child = list;
        Root.Child = clamp;
    }

    /// <summary>Shows History, rebuilding it if anything it shows changed since it last showed.</summary>
    public void Show(string searchText, bool keepScroll, double initialScroll = 0)
    {
        EnsureBuilt();
        query = Text.SearchKey(searchText.Trim());
        if (dirty || lastQuery != query || continueIdentity != app.NowPlaying.Current?.Id)
        {
            Sync(keepScroll, initialScroll);
            return;
        }
        if (continueCard.Root.Visible)
        {
            continueIdentity = app.NowPlaying.Current?.Id;
            continueCard.UpdateClock();
        }
        RefreshFavorites();
        RefreshPlayback();
    }

    public void Search(string searchText)
    {
        query = Text.SearchKey(searchText.Trim());
        Sync(keepScroll: false);
    }

    /// <summary>Another page shows; the next <see cref="Show"/> rebuilds Continue Listening for what plays then.</summary>
    public void Leave() => continueIdentity = null;

    public void MarkDirty() => dirty = true;

    /// <summary>Marks History to rebuild, and rebuilds it now if it shows a session that was removed.
    /// Saving a position also changes the sessions, so that alone leaves the visible list in place.</summary>
    public void SessionsChanged(bool showing)
    {
        dirty = true;
        if (showing && items.Any(i => app.History.Sessions.All(s => s.Recording.Key != i.Session.Recording.Key)))
            Sync(keepScroll: true);
    }

    /// <summary>Rebuilds History in place if the surah in the player changed, or marks it to rebuild when it next shows.</summary>
    public void PlaybackChanged(bool showing)
    {
        if (continueIdentity == app.NowPlaying.Current?.Id) return;
        if (showing) Sync(keepScroll: true);
        else dirty = true;
    }

    public void UpdateClock() => continueCard.UpdateClock();

    /// <summary>Rebuilds the list for the current search, keeping its place unless <paramref name="keepScroll"/> is false.</summary>
    public void Sync(bool keepScroll, double initialScroll = 0)
    {
        EnsureBuilt();
        dirty = false;
        lastQuery = query;
        RemoveAll(offlineSlot);
        offlineSlot.Visible = app.Catalog.Failure != null;
        if (offlineSlot.Visible) offlineSlot.Append(OfflineBanner(retry));

        var (continuing, unfinished) = ContinueCard.Target(app);
        continueIdentity = app.NowPlaying.Current?.Id;
        var earlier = app.History.Sessions.Where(s => s.Recording.Key != continuing?.Key).ToArray();
        var shown = earlier.Where(s => app.Matches(s.Recording, query)).ToArray();
        var showContinue = continuing != null && app.Matches(continuing, query);

        if (showContinue)
        {
            continueCard.Show(continuing!, unfinished);
            continueCard.UpdateClock();
            continueCard.Root.Visible = true;
        }
        else
        {
            continueCard.Clear();
            continueCard.Root.Visible = false;
            continueIdentity = null;
        }

        UpdateLabel(countLabel, L.N(shown.Length, "{0} session", "{0} sessions"));

        RemoveAll(emptySlot);
        emptySlot.Visible = shown.Length == 0 && !showContinue;
        if (emptySlot.Visible)
            emptySlot.Append(app.History.Sessions.Length == 0 && continuing == null
                ? Status("document-open-recent-symbolic", L.T("No Listening History"), L.T("Surahs you listen to and resume positions appear here."),
                    Button(L.T("Browse Reciters"), browseReciters))
                : NoMatches(L.T("No Matching Sessions")));

        var rows = new List<HistoryRowItem>(shown.Length);
        var groupIndex = 0;
        foreach (var group in shown.GroupBy(s => Group(s.PlayedAt)))
        {
            var entries = group.ToArray();
            for (var i = 0; i < entries.Length; i++)
            {
                var session = entries[i];
                rows.Add(new HistoryRowItem(session, app.Catalog.Resolve(session.Recording), i == 0 ? group.Key : null,
                    groupIndex == 0, i == 0, i == entries.Length - 1));
            }
            groupIndex++;
        }

        items = [.. rows];
        headerRoot.MarginBottom = items.Length > 0 ? 18 : 0;
        var keys = new string[items.Length];
        for (var i = 0; i < keys.Length; i++) keys[i] = i.ToString(CultureInfo.InvariantCulture);
        model.Splice(1, model.GetNItems() - 1, keys);

        if (!keepScroll && Root.Vadjustment is { } adj && Math.Abs(adj.Value - initialScroll) > 0.5)
        {
            var version = ++showVersion;
            GLib.Functions.IdleAdd(200, () =>
            {
                if (version != showVersion || !Root.GetMapped()) return false;
                adj.Value = Math.Clamp(initialScroll, 0, Math.Max(0, adj.Upper - adj.PageSize));
                return false;
            });
        }
    }

    public void RefreshFavorites()
    {
        foreach (var row in realizedRows.Values)
            row.RefreshFavorite();
    }

    public void RefreshPlayback()
    {
        foreach (var row in realizedRows.Values)
            row.RefreshPlayback();
    }

    private static string Group(long playedAt)
    {
        var date = Text.LocalDate(playedAt).Date;
        var days = (DateTime.Today - date).Days;
        return days switch
        {
            0 => L.T("Today"),
            1 => L.T("Yesterday"),
            <= 6 => L.T("Last 7 Days"),
            _ => L.Digits(date.ToString("MMMM yyyy"))
        };
    }

    public void Dispose() => rowPool.Clear();
}
