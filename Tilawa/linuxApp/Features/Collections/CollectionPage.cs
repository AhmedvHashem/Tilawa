using System.Globalization;
using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

/// <summary>
/// A collection, Favorites included: its reciters, then its recitations as one virtualized, reorderable list. The
/// window keeps one for every collection, owns the search text and the header's Rename and Delete, and calls it only
/// while a collection shows.
/// </summary>
internal sealed class CollectionPage : IDisposable
{
    private readonly RecordingActions app;
    private readonly Action retry;
    private readonly Gtk.Box headerRoot = Vertical(18);
    private readonly CollectionColumns columns = new(showsAdded: true);
    private readonly Gtk.StringList model = Gtk.StringList.New(["__header__"]);
    private readonly Gtk.SingleSelection selection;
    private readonly Dictionary<nint, CollectionRow> realizedRows = [];
    private readonly Stack<CollectionRow> rowPool = [];
    private Gtk.ListView? list;
    private Gtk.ListItem? boundHeaderItem;
    private CollectionRowItem[] items = [];
    private Collection? rendered;
    private (string Id, string Query)? lastState;
    private string searchText = "";
    private bool built;
    private bool dirty = true;
    private int fillVersion;
    private long showVersion;

    public Gtk.ScrolledWindow Root { get; } = Gtk.ScrolledWindow.New();

    public CollectionPage(RecordingActions app, Action retry)
    {
        this.app = app;
        this.retry = retry;
        selection = Gtk.SingleSelection.New(model);
        selection.Autoselect = false;
        selection.CanUnselect = true;
        Root.Vexpand = true;
    }

    private void EnsureBuilt()
    {
        if (built) return;
        built = true;

        Root.SetPolicy(Gtk.PolicyType.Never, Gtk.PolicyType.Automatic);
        var weakSelf = new WeakReference<CollectionPage>(this);
        if (Root.Vadjustment is { } vadj)
            vadj.OnValueChanged += (_, _) => { if (weakSelf.TryGetTarget(out var self)) self.app.ProbeDurations(); };
        Action<int> select = index => { if (weakSelf.TryGetTarget(out var self)) self.selection.SetSelected((uint)(index + 1)); };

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
            item.Selectable = true;
            item.Focusable = true;
            if (ReferenceEquals(self.boundHeaderItem, item))
            {
                self.boundHeaderItem = null;
                item.Child = null;
            }
            if (!self.realizedRows.TryGetValue(handle, out var row))
            {
                row = self.rowPool.Count > 0 ? self.rowPool.Pop() : new CollectionRow(self.app, self.columns, select);
                self.realizedRows[handle] = row;
            }
            if (!ReferenceEquals(item.Child, row.Root)) item.Child = row.Root;
            row.Bind(rowItem, item);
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

        list = Gtk.ListView.New(selection, factory);
        list.AddCssClass("tilawa-virtual-page");
        list.SingleClickActivate = false;
        list.OnActivate += (_, args) =>
        {
            if (!weakSelf.TryGetTarget(out var self)) return;
            if (args.Position == 0 || args.Position - 1 >= (uint)self.items.Length) return;
            var rowItem = self.items[args.Position - 1];
            if (rowItem.Track != null && rowItem.PlayableIndex >= 0)
                self.app.NowPlaying.Play(rowItem.Queue, rowItem.PlayableIndex);
        };

        var clamp = Adw.ClampScrollable.New();
        clamp.MaximumSize = 1200;
        clamp.Child = list;
        Root.Child = clamp;
    }

    public void MarkDirty() => dirty = true;

    /// <summary>
    /// Shows collection <paramref name="id"/> filtered by <paramref name="searchText"/>, rebuilding only what changed.
    /// With <paramref name="keepScroll"/> an update keeps the list's place and selection.
    /// </summary>
    public void Show(string id, string searchText, bool keepScroll, double initialScroll = 0)
    {
        EnsureBuilt();
        this.searchText = searchText;
        var query = Text.SearchKey(searchText.Trim());
        var state = (id, query);
        if (!dirty && lastState == state)
        {
            RefreshPlayback();
            return;
        }
        var updating = keepScroll && lastState == state;
        var selected = selection.GetSelected();
        var kept = updating && selected > 0 && selected <= items.Length ? items[selected - 1].Item.Recording : null;
        var fill = ++fillVersion;
        dirty = false;
        lastState = state;
        RemoveAll(headerRoot);

        var collection = rendered = app.UserLibrary.Collections.FirstOrDefault(c => c.Id == id);
        if (collection == null)
        {
            headerRoot.Append(Status("view-list-symbolic", L.T("Collection Unavailable"), L.T("This collection has been removed.")));
            ShowNoRows();
            return;
        }

        if (app.Catalog.Failure != null) headerRoot.Append(OfflineBanner(retry));
        var ordered = collection.IsFavorites ? collection.Items.Reverse() : collection.Items;
        var tracks = ordered.Select(item => app.Catalog.Resolve(item.Recording)).OfType<QueueItem>().ToArray();
        var details = Vertical(6);
        if (!collection.IsFavorites) details.Append(Label(L.T("Collection"), "caption-heading"));
        details.Append(Label(collection.Title, "title-1", wrap: true));

        var reciterCount = collection.Items.Select(i => i.Recording.Reciter).Distinct().Count();
        details.Append(Label(L.N(collection.Items.Length, "{0} recitation", "{0} recitations") + " · " + L.N(reciterCount, "{0} reciter", "{0} reciters")
            + (!collection.IsFavorites ? " · " + L.F("Updated {0}", Text.RelativeDate(collection.UpdatedAt)) : ""), "dimmed", wrap: true));

        var actions = WrapControls();
        var playAll = Button(L.T("Play All"), () => app.NowPlaying.Play(tracks), suggested: true);
        playAll.Sensitive = tracks.Length > 0;
        actions.Append(playAll);
        // Only what the catalog lists can be saved; a collection with none has no button.
        if (tracks.Length > 0)
            actions.Append(new DownloadButton(app, L.T("Download this collection"), () => collection.Title, () => tracks,
                () => collection.Items.Length - tracks.Length).Root);
        details.Append(actions);
        details.Hexpand = true;
        var cover = Gtk.Image.NewFromIconName(collection.IsFavorites ? "starred-symbolic" : "view-list-symbolic");
        cover.PixelSize = 40;
        cover.SetSizeRequest(102, 102);
        cover.Valign = Gtk.Align.Center;
        cover.AddCssClass("tilawa-ornament-tile");
        var hero = Horizontal(18);
        hero.Append(cover);
        hero.Append(details);
        headerRoot.Append(hero);

        var reciters = collection.Reciters.Where(saved => app.Catalog.Reciter(saved.Key) is { } reciter
            ? Text.MatchesPrecomputed(query, reciter.NameKey, reciter.ArabicKey)
            : Text.Matches(query, saved.Name, saved.Arabic ?? "")).ToArray();
        if (reciters.Length > 0)
        {
            headerRoot.Append(Section(L.T("Reciters"), L.Number(reciters.Length)));
            headerRoot.Append(FavoriteReciterList.New(app, reciters));
        }

        var shown = ordered.Where(item => app.Matches(item.Recording, query)).ToList();
        if (collection.Items.Length == 0 && collection.Reciters.Length == 0)
        {
            headerRoot.Append(collection.IsFavorites
                ? Status("non-starred-symbolic", L.T("No Favorites Yet"), L.T("Add a surah or reciter to keep it here."))
                : Status("view-list-symbolic", L.T("This Collection Is Empty"), L.T("Choose Add to Collection from a surah’s actions menu.")));
            ShowNoRows();
            return;
        }
        if (collection.Items.Length == 0)
        {
            if (reciters.Length == 0) headerRoot.Append(NoMatches(L.T("No Matching Reciters")));
            ShowNoRows();
            return;
        }
        headerRoot.Append(Section(L.T("Recitations"), L.Number(shown.Count)));
        if (shown.Count == 0)
        {
            if (reciters.Length == 0) headerRoot.Append(NoMatches(L.T("No Matching Recitations")));
            ShowNoRows();
            return;
        }

        var playable = new Dictionary<(CatalogKey Edition, int Chapter), (QueueItem Track, int Index)>(tracks.Length);
        for (var i = 0; i < tracks.Length; i++) playable.TryAdd(tracks[i].Recording.Key, (tracks[i], i));

        var reorderable = query.Length == 0;
        var next = new CollectionRowItem[shown.Count];
        for (var i = 0; i < shown.Count; i++)
        {
            var item = shown[i];
            var found = playable.TryGetValue(item.Recording.Key, out var match);
            next[i] = new CollectionRowItem(collection.Id, reorderable, item, i, found ? match.Track : null, tracks, found ? match.Index : -1,
                collection.IsFavorites ? Text.RelativeDate(item.AddedAt) : null, i == 0, i == shown.Count - 1);
        }

        items = next;
        headerRoot.MarginBottom = 18;
        var keys = new string[next.Length];
        for (var i = 0; i < keys.Length; i++) keys[i] = i.ToString(CultureInfo.InvariantCulture);
        if (updating)
        {
            // The model stores display positions, not recordings. Keep those
            // positions alive so GTK retains its scroll anchor and focus.
            var count = (int)model.GetNItems() - 1;
            if (count > next.Length)
                model.Splice((uint)next.Length + 1, (uint)(count - next.Length), []);
            else if (count < next.Length)
                model.Splice((uint)count + 1, 0, keys[count..]);
            foreach (var row in realizedRows.Values)
                row.Update(next);
            var index = kept == null ? -1 : Array.FindIndex(next, row => row.Item.Recording.Key == kept.Key);
            if (index >= 0) selection.SetSelected((uint)index + 1);
            else selection.UnselectAll();
        }
        else if (!keepScroll && initialScroll > 0.5)
            model.Splice(1, model.GetNItems() - 1, keys);
        else SpliceScreenfulFirst(list!, model, 1, keys, () => fill == fillVersion);

        if (!updating)
        {
            selection.UnselectAll();
            if (!keepScroll && Root.Vadjustment is { } adj && Math.Abs(adj.Value - initialScroll) > 0.5)
            {
                var version = ++showVersion;
                GLib.Functions.IdleAdd(200, () =>
                {
                    if (version != showVersion || !Root.GetMapped() || lastState?.Id != id) return false;
                    adj.Value = Math.Clamp(initialScroll, 0, Math.Max(0, adj.Upper - adj.PageSize));
                    return false;
                });
            }
        }
        app.ProbeDurations();
    }

    private void ShowNoRows()
    {
        headerRoot.MarginBottom = 0;
        items = [];
        model.Splice(1, model.GetNItems() - 1, []);
    }

    /// <summary>After a library change: redraws only the stars unless the collection itself changed.</summary>
    public void RefreshContents()
    {
        if (lastState is not { } state) return;
        var current = app.UserLibrary.Collections.FirstOrDefault(c => c.Id == state.Id);
        if (current != null && rendered is { } previous && previous.Id == current.Id
            && previous.Name == current.Name && previous.UpdatedAt == current.UpdatedAt
            && previous.Items.SequenceEqual(current.Items) && previous.Reciters.SequenceEqual(current.Reciters))
        {
            dirty = false;
            foreach (var row in realizedRows.Values) row.RefreshFavorite();
            return;
        }
        dirty = true;
        Show(state.Id, searchText, keepScroll: true);
    }

    public void RefreshPlayback()
    {
        foreach (var row in realizedRows.Values)
            row.RefreshPlayback();
    }

    public void RefreshDurations()
    {
        foreach (var row in realizedRows.Values)
            if (row.Track is { } track) UpdateLabel(row.DurationLabel, app.Lengths.Time(track));
    }

    /// <summary>Realized rows with a surah, for the window's duration probes.</summary>
    public IEnumerable<(Gtk.Widget Row, Gtk.Label Label, QueueItem Track)> ProbeTargets()
    {
        foreach (var row in realizedRows.Values)
            if (row.Track is { } track)
                yield return (row.Root, row.DurationLabel, track);
    }

    public void Dispose() => rowPool.Clear();
}
