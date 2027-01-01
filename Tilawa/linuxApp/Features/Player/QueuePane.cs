using System.Runtime.InteropServices;
using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

/// <summary>
/// The queue beside the content: Listened, Listening Now and Up Next in one virtualized list that keeps Now Playing
/// at the top. It follows the player itself and renders while the window shows it.
/// </summary>
internal sealed class QueuePane : IDisposable
{
    private enum QueueItemKind
    {
        PlayedHeading,
        PlayedRow,
        NowPlayingHeading,
        CurrentRow,
        NothingPlaying,
        UpNextHeading,
        UpcomingRow,
        UpNextEmpty,
        Filler,
    }

    private sealed record QueueListItem(
        QueueItemKind Kind,
        QueueEntry? Entry = null,
        bool IsFirst = false,
        bool IsLast = false);

    private bool built;
    private bool disposed;
    private Gtk.Label? queuePlayedHeading;
    private Gtk.Label? queueNowPlayingHeading;
    private Gtk.Label? queueNothingPlayingLabel;
    private Gtk.Box? queueUpcomingHeader;
    private Gtk.Button? queueClearButton;
    private Gtk.Label? queueEmptyLabel;
    // Room under a short Up Next, so Now Playing still reaches the top.
    private readonly Gtk.Box queueFiller = Vertical();
    private Gtk.ScrolledWindow? queueScroll;
    private Gtk.ListView? queueListView;
    private Gtk.StringList? queueModel;
    private Gtk.SingleSelection? queueSelection;
    private (Guid[] Played, Guid? Current, Guid[] Upcoming)? queueIdentity;
    private QueueListItem[] queueItems = [];
    // Each row's key names its entry and its first/last styling, so a changed row splices in anew.
    private string[] queueKeys = [];
    private readonly Dictionary<string, int> queueKeyIndex = [];
    private QueueEntry[] upcomingEntries = [];
    private int queueUpcomingOffset;
    private int queueNowPlayingPosition;
    private int queueAnchorVersion;
    private readonly Dictionary<Guid, int> queueUpcomingIndex = [];
    private readonly Dictionary<nint, QueueRow> realizedQueueRows = [];
    private readonly Dictionary<Gtk.Widget, Gtk.ListItem> boundQueueStaticItems = [];
    private readonly Stack<QueueRow> queueRowPool = [];

    private readonly RecordingActions app;
    private readonly Func<bool> isOpen;
    private readonly Action playbackChanged;
    private readonly Gtk.Box body = Vertical();

    public Adw.ToolbarView Root { get; } = Adw.ToolbarView.New();
    public Gtk.ScrolledWindow? Viewport => queueScroll;

    /// <param name="isOpen">Whether the window shows the queue.</param>
    public QueuePane(RecordingActions app, Func<bool> isOpen)
    {
        this.app = app;
        this.isOpen = isOpen;
        var header = Adw.HeaderBar.New();
        header.ShowTitle = false;
        header.ShowBackButton = false;
        header.ShowStartTitleButtons = false;
        Root.AddTopBar(header);
        Root.Content = body;
        var weakSelf = new WeakReference<QueuePane>(this);
        playbackChanged = () =>
        {
            if (!weakSelf.TryGetTarget(out var self)) return;
            if (self.isOpen()) self.Render();
            self.RefreshPlayback();
        };
        app.NowPlaying.Changed += playbackChanged;
    }

    private static Gtk.Label QueueSectionHeading(string text)
    {
        var label = Label(text, "title-3");
        label.AccessibleRole = Gtk.AccessibleRole.Heading;
        label.Hexpand = true;
        return label;
    }

    private void DetachStaticQueueItem(Gtk.ListItem item)
    {
        Gtk.Widget? ownedWidget = null;
        foreach (var pair in boundQueueStaticItems)
        {
            if (!ReferenceEquals(pair.Value, item)) continue;
            ownedWidget = pair.Key;
            break;
        }
        if (ownedWidget == null) return;
        boundQueueStaticItems.Remove(ownedWidget);
        item.Child = null;
    }

    private void BindStaticQueueWidget(Gtk.ListItem item, Gtk.Widget widget)
    {
        item.Activatable = false;
        item.Selectable = false;
        item.Focusable = false;
        var handle = item.Handle.DangerousGetHandle();
        if (realizedQueueRows.Remove(handle, out var oldHolder))
        {
            oldHolder.Unbind();
            item.Child = null;
            queueRowPool.Push(oldHolder);
        }
        DetachStaticQueueItem(item);
        if (boundQueueStaticItems.TryGetValue(widget, out var prevOwner) && !ReferenceEquals(prevOwner, item))
        {
            prevOwner.Child = null;
            boundQueueStaticItems.Remove(widget);
        }
        boundQueueStaticItems[widget] = item;
        if (!ReferenceEquals(item.Child, widget)) item.Child = widget;
        AccessibleListItemName(widget, null);
    }

    private void EnsureBuilt()
    {
        if (built) return;
        built = true;

        queuePlayedHeading = QueueSectionHeading(L.T("Listened"));
        queuePlayedHeading.MarginTop = 10;
        queuePlayedHeading.MarginBottom = 8;
        queuePlayedHeading.MarginStart = queuePlayedHeading.MarginEnd = 2;

        queueNowPlayingHeading = QueueSectionHeading(L.T("Listening Now"));
        queueNowPlayingHeading.MarginTop = 10;
        queueNowPlayingHeading.MarginBottom = 8;
        queueNowPlayingHeading.MarginStart = queueNowPlayingHeading.MarginEnd = 2;

        queueNothingPlayingLabel = Label(L.T("No surah selected"), "dimmed");
        queueNothingPlayingLabel.MarginStart = queueNothingPlayingLabel.MarginEnd = 2;
        queueNothingPlayingLabel.MarginBottom = 4;

        queueUpcomingHeader = Horizontal(9);
        queueUpcomingHeader.MarginTop = 16;
        queueUpcomingHeader.MarginBottom = 8;
        queueUpcomingHeader.MarginStart = queueUpcomingHeader.MarginEnd = 2;
        var upNextHeading = QueueSectionHeading(L.T("Up Next"));
        upNextHeading.Valign = Gtk.Align.Center;
        queueUpcomingHeader.Append(upNextHeading);
        queueClearButton = Button(L.T("Clear"), app.NowPlaying.ClearUpcoming);
        queueClearButton.Valign = Gtk.Align.Center;
        queueUpcomingHeader.Append(queueClearButton);

        queueEmptyLabel = Label("", "dimmed", wrap: true);
        queueEmptyLabel.MarginStart = queueEmptyLabel.MarginEnd = 2;
        queueEmptyLabel.MarginBottom = 4;

        queueModel = Gtk.StringList.New([]);
        var selection = Gtk.SingleSelection.New(queueModel);
        selection.Autoselect = false;
        selection.CanUnselect = true;
        queueSelection = selection;
        var weakSelf = new WeakReference<QueuePane>(this);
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
            if (item.GetItem() is not Gtk.StringObject keyObj
                || !self.queueKeyIndex.TryGetValue(keyObj.GetString(), out var rowIndex))
                return;

            var rowItem = self.queueItems[rowIndex];
            switch (rowItem.Kind)
            {
                case QueueItemKind.PlayedHeading:
                    if (self.queuePlayedHeading != null) self.BindStaticQueueWidget(item, self.queuePlayedHeading);
                    return;
                case QueueItemKind.NowPlayingHeading:
                    if (self.queueNowPlayingHeading != null) self.BindStaticQueueWidget(item, self.queueNowPlayingHeading);
                    return;
                case QueueItemKind.NothingPlaying:
                    if (self.queueNothingPlayingLabel != null) self.BindStaticQueueWidget(item, self.queueNothingPlayingLabel);
                    return;
                case QueueItemKind.UpNextHeading:
                    if (self.queueUpcomingHeader != null) self.BindStaticQueueWidget(item, self.queueUpcomingHeader);
                    return;
                case QueueItemKind.UpNextEmpty:
                    if (self.queueEmptyLabel != null) self.BindStaticQueueWidget(item, self.queueEmptyLabel);
                    return;
                case QueueItemKind.Filler:
                    self.BindStaticQueueWidget(item, self.queueFiller);
                    return;
            }

            self.DetachStaticQueueItem(item);
            item.Activatable = true;
            item.Selectable = true;
            item.Focusable = true;
            var handle = item.Handle.DangerousGetHandle();
            if (!self.realizedQueueRows.TryGetValue(handle, out var holder))
            {
                holder = self.queueRowPool.Count > 0 ? self.queueRowPool.Pop() : new QueueRow(self);
                self.realizedQueueRows[handle] = holder;
            }
            if (!ReferenceEquals(item.Child, holder.Root)) item.Child = holder.Root;
            holder.Bind(rowItem);
        };
        factory.OnUnbind += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item || !weakSelf.TryGetTarget(out var self)) return;
            self.DetachStaticQueueItem(item);
            if (self.realizedQueueRows.TryGetValue(item.Handle.DangerousGetHandle(), out var holder))
                holder.Unbind();
        };
        factory.OnTeardown += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item || !weakSelf.TryGetTarget(out var self)) return;
            self.DetachStaticQueueItem(item);
            if (self.realizedQueueRows.Remove(item.Handle.DangerousGetHandle(), out var holder))
            {
                holder.Unbind();
                item.Child = null;
                self.queueRowPool.Push(holder);
            }
            else
            {
                item.Child = null;
            }
        };

        queueListView = Gtk.ListView.New(selection, factory);
        queueListView.AddCssClass("tilawa-queue-list");
        queueListView.SingleClickActivate = false;
        queueListView.OnActivate += (_, args) =>
        {
            if (!weakSelf.TryGetTarget(out var self) || args.Position >= (uint)self.queueItems.Length) return;
            var item = self.queueItems[args.Position];
            switch (item.Kind)
            {
                case QueueItemKind.PlayedRow when item.Entry is { } played:
                    self.app.NowPlaying.PlayPlayed(played.Id);
                    break;
                case QueueItemKind.CurrentRow:
                    self.app.NowPlaying.Play();
                    break;
                case QueueItemKind.UpcomingRow when item.Entry is { } upcoming:
                    self.app.NowPlaying.PlayQueued(upcoming.Id);
                    break;
            }
        };

        queueScroll = Scroll(queueListView);
        queueScroll.Vadjustment!.OnValueChanged += (_, _) =>
        {
            if (weakSelf.TryGetTarget(out var self)) self.app.ProbeDurations();
        };
        body.Append(queueScroll);
    }

    /// <summary>Rebuilds the rows that changed. <paramref name="anchorOnOpen"/> puts Now Playing at the top, as on opening.</summary>
    public void Render(bool anchorOnOpen = false)
    {
        EnsureBuilt();
        var played = app.NowPlaying.Played.ToArray();
        var current = app.NowPlaying.Current;
        var upcoming = app.NowPlaying.Upcoming.ToArray();
        var playedIds = new Guid[played.Length];
        for (var i = 0; i < played.Length; i++) playedIds[i] = played[i].Id;
        var upcomingIds = new Guid[upcoming.Length];
        for (var i = 0; i < upcoming.Length; i++) upcomingIds[i] = upcoming[i].Id;

        if (queueIdentity is { } old
            && old.Current == current?.Id
            && old.Played.SequenceEqual(playedIds)
            && old.Upcoming.SequenceEqual(upcomingIds))
        {
            RefreshPlayback();
            if (anchorOnOpen) ScheduleQueueAnchor();
            return;
        }

        var newSurah = anchorOnOpen || queueIdentity is not { } prev || prev.Current != current?.Id;
        var removedRows = queueIdentity is { } before ? before.Upcoming.Length - upcoming.Length : 0;
        queueIdentity = (playedIds, current?.Id, upcomingIds);
        upcomingEntries = upcoming;
        queueUpcomingIndex.Clear();
        for (var i = 0; i < upcoming.Length; i++)
            queueUpcomingIndex[upcoming[i].Id] = i;

        var items = new List<QueueListItem>(played.Length + upcoming.Length + 6);
        var keys = new List<string>(items.Capacity);
        void Add(QueueListItem item, string key)
        {
            items.Add(item);
            keys.Add(key);
        }
        static string RowKey(char section, QueueEntry entry, bool first, bool last) =>
            $"{section}{entry.Id:N}{(first ? "f" : "")}{(last ? "l" : "")}";

        if (played.Length > 0)
        {
            Add(new(QueueItemKind.PlayedHeading), "played");
            for (var i = 0; i < played.Length; i++)
            {
                bool first = i == 0, last = i == played.Length - 1;
                Add(new(QueueItemKind.PlayedRow, played[i], first, last), RowKey('p', played[i], first, last));
            }
        }

        queueNowPlayingPosition = items.Count;
        Add(new(QueueItemKind.NowPlayingHeading), "now");
        if (current != null)
            Add(new(QueueItemKind.CurrentRow, current, IsFirst: true, IsLast: true), RowKey('c', current, true, true));
        else
            Add(new(QueueItemKind.NothingPlaying), "nothing");

        Add(new(QueueItemKind.UpNextHeading), "next");
        queueUpcomingOffset = items.Count;
        if (upcoming.Length > 0)
        {
            for (var i = 0; i < upcoming.Length; i++)
            {
                bool first = i == 0, last = i == upcoming.Length - 1;
                Add(new(QueueItemKind.UpcomingRow, upcoming[i], first, last), RowKey('u', upcoming[i], first, last));
            }
        }
        else
        {
            Add(new(QueueItemKind.UpNextEmpty), "empty");
        }
        Add(new(QueueItemKind.Filler), "filler");

        if (queueClearButton != null) queueClearButton.Visible = upcoming.Length > 0;
        if (queueEmptyLabel != null)
            queueEmptyLabel.Label_ = current == null ? L.T("Play a surah or add one from its menu.") : L.T("No upcoming surahs.");

        // Rows leaving Up Next would let the list fall short and slide Now Playing down before the
        // room under it is measured, so the room takes their place at once.
        if (removedRows > 0 && queueScroll?.Vadjustment is { } vadj)
        {
            var rowHeight = 56;
            foreach (var holder in realizedQueueRows.Values)
            {
                if (holder.Kind != QueueItemKind.UpcomingRow || holder.Root.GetHeight() <= 0) continue;
                rowHeight = holder.Root.GetHeight();
                break;
            }
            var below = vadj.Upper - vadj.Value - vadj.PageSize;
            // One row spare covers the headings changing with it; any excess is trimmed next frame.
            var grow = (int)Math.Ceiling((removedRows + 1) * rowHeight - below);
            if (grow > 0) queueFiller.HeightRequest = Math.Max(0, queueFiller.HeightRequest) + grow;
        }

        queueItems = [.. items];
        queueKeyIndex.Clear();
        for (var i = 0; i < keys.Count; i++) queueKeyIndex[keys[i]] = i;
        if (queueModel != null)
        {
            // Only what changed on either side of Now Playing is replaced, so GTK keeps the list's place.
            var newKeys = CollectionsMarshal.AsSpan(keys);
            var oldNow = Array.IndexOf(queueKeys, "now");
            if (oldNow < 0)
            {
                queueModel.Splice(0, queueModel.GetNItems(), [.. keys]);
            }
            else
            {
                // A row clicked to play it takes focus, and GTK then keeps that row in place as the list
                // changes. It leaves Up Next, so the list would slip a row for a frame; Now Playing holds instead.
                if (newSurah && queueNowPlayingHeading?.GetMapped() == true)
                    queueListView?.ScrollTo((uint)oldNow, Gtk.ListScrollFlags.None, null);
                SpliceChanged(queueModel, (uint)oldNow + 1, queueKeys.AsSpan(oldNow + 1), newKeys[(queueNowPlayingPosition + 1)..]);
                SpliceChanged(queueModel, 0, queueKeys.AsSpan(0, oldNow), newKeys[..queueNowPlayingPosition]);
            }
            queueKeys = [.. keys];
            queueSelection?.UnselectAll();
        }

        ScheduleQueueAnchor(toTop: newSurah);
    }

    /// Replaces the keys between the runs <paramref name="old"/> and <paramref name="new"/> share at either end.
    private static void SpliceChanged(Gtk.StringList model, uint offset, ReadOnlySpan<string> old, ReadOnlySpan<string> @new)
    {
        var prefix = 0;
        while (prefix < old.Length && prefix < @new.Length && old[prefix] == @new[prefix]) prefix++;
        var suffix = 0;
        while (suffix < old.Length - prefix && suffix < @new.Length - prefix
               && old[old.Length - 1 - suffix] == @new[@new.Length - 1 - suffix])
            suffix++;
        var removed = old.Length - prefix - suffix;
        var added = @new[prefix..(@new.Length - suffix)];
        if (removed > 0 || added.Length > 0) model.Splice(offset + (uint)prefix, (uint)removed, added.ToArray());
    }

    /// Sizes the room under Up Next so Now Playing can reach the top, and with <paramref name="toTop"/>
    /// puts it there, where it sits with nothing played.
    private void ScheduleQueueAnchor(bool toTop = true)
    {
        var version = ++queueAnchorVersion;
        if (queueListView == null || queueScroll == null) return;
        var weakSelf = new WeakReference<QueuePane>(this);
        var frames = 0;
        queueListView.AddTickCallback((_, _) =>
        {
            if (!weakSelf.TryGetTarget(out var self)
                || version != self.queueAnchorVersion
                || !self.isOpen()
                || self.disposed
                || self.queueListView is not { } listView
                || self.queueScroll is not { } scroll
                || self.queueNowPlayingHeading is not { } heading)
                return false;

            if (listView.GetHeight() <= 0 || scroll.Vadjustment is not { } vadj || vadj.PageSize <= 0)
                return true;
            // The first frame still shows the list before the change; GTK keeps the row it was
            // anchored on in place through it.
            if (++frames == 1) return true;
            if (frames > 12)
            {
                self.app.ProbeDurations();
                return false;
            }

            if (!heading.GetMapped() || !heading.ComputeBounds(scroll, out var bounds))
            {
                // Scrolled far into Played, the room waits for the next surah.
                if (!toTop)
                {
                    self.app.ProbeDurations();
                    return false;
                }
                listView.ScrollTo((uint)self.queueNowPlayingPosition, Gtk.ListScrollFlags.None, null);
                return true;
            }
            // The heading's row at the top, as with nothing played.
            double target;
            using (bounds) target = vadj.Value + bounds!.GetY() - heading.MarginTop;
            // An unrealized filler lies past the end of a long Up Next, which needs no room.
            var filler = self.queueFiller;
            var height = Math.Max(0, filler.HeightRequest);
            var room = filler.GetMapped()
                ? (int)Math.Ceiling(Math.Max(0, target + vadj.PageSize - (vadj.Upper - height)))
                : 0;
            if (Math.Abs(room - height) > 1 || filler.HeightRequest < 0)
            {
                filler.HeightRequest = room;
                return true;
            }

            if (toTop)
            {
                target = Math.Clamp(target, 0, Math.Max(0, vadj.Upper - vadj.PageSize));
                if (Math.Abs(vadj.Value - target) > 1)
                {
                    vadj.Value = target;
                    return true;
                }
                // GTK holds the row a scroll lands on in place as rows change around it and the pane
                // resizes, as when the lens comes and goes. A heading already in view isn't scrolled to,
                // so the scroll starts a pixel past its top.
                vadj.Value = target + 1;
                listView.ScrollTo((uint)self.queueNowPlayingPosition, Gtk.ListScrollFlags.None, null);
            }
            self.app.ProbeDurations();
            return false;
        });
    }

    public void RefreshPlayback()
    {
        foreach (var holder in realizedQueueRows.Values)
            holder.RefreshPlayback();
    }

    public void RefreshDurations()
    {
        foreach (var row in realizedQueueRows.Values)
            if (row.Entry is { } entry) UpdateLabel(row.DurationLabel, app.Lengths.Time(entry.Item));
    }

    /// <summary>Realized rows with a surah, for the window's duration probes.</summary>
    public IEnumerable<(Gtk.Widget Row, Gtk.Label Label, QueueItem Track)> ProbeTargets()
    {
        foreach (var row in realizedQueueRows.Values)
            if (row.Entry is { } entry)
                yield return (row.Root, row.DurationLabel, entry.Item);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        app.NowPlaying.Changed -= playbackChanged;
        queueAnchorVersion++;
        boundQueueStaticItems.Clear();
        realizedQueueRows.Clear();
        queueRowPool.Clear();
    }

    private sealed class QueueRow
    {
        private sealed class RowState
        {
            public required WeakReference<QueuePane> Pane;
            public QueueItemKind Kind;
            public QueueEntry? Entry;
        }

        private readonly RowState state;
        private readonly Gtk.Box content;
        private readonly Gtk.Image grip;
        private readonly Gtk.Box gripSpacer;
        private readonly Gtk.Label numberTile;
        private readonly Gtk.Button playButton;
        private readonly LinkOrLabel titleLink;
        private readonly SecondaryNameView secondaryName;
        private readonly LinkOrLabel reciterLink;
        private readonly LinkOrLabel editionLink;
        private readonly Gtk.MenuButton menu;

        public Gtk.Box Root { get; }
        public Gtk.Label DurationLabel { get; }
        public QueueItemKind Kind => state.Kind;
        public QueueEntry? Entry => state.Entry;

        public QueueRow(QueuePane pane)
        {
            state = new RowState { Pane = new WeakReference<QueuePane>(pane) };
            var rowState = state;
            Root = Vertical(0);
            Root.AddCssClass("tilawa-boxed-row");
            Root.AddCssClass("tilawa-profile-surah");

            var line = Pad(Horizontal(3), 5, 7);
            content = Horizontal(3);
            content.Hexpand = true;
            content.AddCssClass("tilawa-queue-row-content");

            grip = Gtk.Image.NewFromIconName("list-drag-handle-symbolic");
            grip.TooltipText = L.T("Drag to reorder");
            grip.AddCssClass("dimmed");
            grip.SetSizeRequest(16, 16);
            grip.Valign = Gtk.Align.Center;
            content.Append(grip);

            gripSpacer = Horizontal(0);
            gripSpacer.SetSizeRequest(16, 16);
            gripSpacer.Valign = Gtk.Align.Center;
            content.Append(gripSpacer);

            numberTile = NumberTile(1);
            var transport = Gtk.Overlay.New();
            transport.AddCssClass("tilawa-profile-transport");
            transport.Valign = Gtk.Align.Center;
            transport.Child = numberTile;
            transport.AddOverlay(PlayingBars());
            playButton = Icon("media-playback-start-symbolic", L.T("Play"), () =>
            {
                if (rowState.Entry is not { } entry || !rowState.Pane.TryGetTarget(out var owner)) return;
                switch (rowState.Kind)
                {
                    case QueueItemKind.PlayedRow:
                        owner.app.NowPlaying.PlayPlayed(entry.Id);
                        break;
                    case QueueItemKind.CurrentRow:
                        owner.app.NowPlaying.Toggle();
                        break;
                    case QueueItemKind.UpcomingRow:
                        owner.app.NowPlaying.PlayQueued(entry.Id);
                        break;
                }
            });
            playButton.Valign = Gtk.Align.Fill;
            transport.AddOverlay(playButton);
            content.Append(transport);

            var names = Vertical(1);
            names.Hexpand = true;
            names.Valign = Gtk.Align.Center;

            var titleRow = Horizontal(6);
            titleLink = new LinkOrLabel("heading", "tilawa-row-title");
            titleRow.Append(titleLink.Root);
            secondaryName = new SecondaryNameView();
            titleRow.Append(secondaryName.Widget);
            names.Append(titleRow);

            var credits = Horizontal(2);
            reciterLink = new LinkOrLabel("dimmed");
            credits.Append(reciterLink.Root);
            credits.Append(Label("·", "dimmed"));
            editionLink = new LinkOrLabel("heading", noneEllipsize: true);
            credits.Append(editionLink.Root);
            names.Append(credits);

            content.Append(names);

            DurationLabel = Label("", "tilawa-duration");
            DurationLabel.Xalign = 1;
            DurationLabel.Ellipsize = Pango.EllipsizeMode.None;
            DurationLabel.Valign = Gtk.Align.Center;
            content.Append(DurationLabel);

            line.Append(content);

            menu = MenuButton(Root, "view-more-symbolic", L.T("More actions"), (model, item) =>
            {
                if (rowState.Entry is not { } entry || !rowState.Pane.TryGetTarget(out var owner)) return;
                var recording = entry.Item.Recording;
                var transportMenu = Gio.Menu.New();
                switch (rowState.Kind)
                {
                    case QueueItemKind.PlayedRow:
                        item(transportMenu, L.T("Play"), () => owner.app.NowPlaying.PlayPlayed(entry.Id));
                        item(transportMenu, L.T("Play Next"), () => owner.app.NowPlaying.Enqueue(entry.Item, next: true));
                        item(transportMenu, L.T("Add to Queue"), () => owner.app.NowPlaying.Enqueue(entry.Item, next: false));
                        break;
                    case QueueItemKind.CurrentRow:
                        item(transportMenu, L.T("Play"), owner.app.NowPlaying.Play);
                        break;
                    case QueueItemKind.UpcomingRow:
                        item(transportMenu, L.T("Play"), () => owner.app.NowPlaying.PlayQueued(entry.Id));
                        break;
                }
                model.AppendSection(null, transportMenu);
                owner.app.AppendLinks(model, item, recording);
                owner.app.AppendLibrary(model, item, recording);

                if (rowState.Kind == QueueItemKind.UpcomingRow)
                {
                    var context = Gio.Menu.New();
                    if (owner.queueUpcomingIndex.TryGetValue(entry.Id, out var i))
                    {
                        if (i > 0) item(context, L.T("Move Up"), () => owner.app.NowPlaying.MoveQueued(entry.Id, owner.upcomingEntries[i - 1].Id));
                        if (i < owner.upcomingEntries.Length - 1) item(context, L.T("Move Down"), () => owner.app.NowPlaying.MoveQueued(entry.Id, owner.upcomingEntries[i + 1].Id));
                    }
                    item(context, L.T("Remove from Queue"), () => owner.app.NowPlaying.RemoveQueued(entry.Id));
                    model.AppendSection(null, context);
                }
            });
            AccessibleName(menu, L.T("Queue actions"));
            line.Append(menu);
            Context(Root, menu);
            Root.Append(line);
            DragItem(Root, "queue", () => rowState.Kind == QueueItemKind.UpcomingRow ? rowState.Entry?.Id.ToString("N") ?? "" : null, (source, _) =>
            {
                if (rowState.Kind == QueueItemKind.UpcomingRow && rowState.Entry is { } target
                    && rowState.Pane.TryGetTarget(out var owner) && Guid.TryParseExact(source, "N", out var id))
                    owner.app.NowPlaying.MoveQueued(id, target.Id);
            }, () =>
            {
                if (rowState.Kind == QueueItemKind.UpcomingRow && rowState.Entry is { } entry
                    && rowState.Pane.TryGetTarget(out var owner)
                    && owner.queueUpcomingIndex.TryGetValue(entry.Id, out var position))
                    owner.queueSelection?.SetSelected((uint)(owner.queueUpcomingOffset + position));
            });
        }

        public void Bind(QueueListItem item)
        {
            state.Kind = item.Kind;
            state.Entry = item.Entry;
            Root.RemoveCssClass("tilawa-drop");
            Root.RemoveCssClass("tilawa-dragging");

            if (item.IsFirst) Root.AddCssClass("first");
            else Root.RemoveCssClass("first");
            if (item.IsLast) Root.AddCssClass("last");
            else Root.RemoveCssClass("last");

            var isCurrent = item.Kind == QueueItemKind.CurrentRow;
            var isPlayed = item.Kind == QueueItemKind.PlayedRow;
            var isUpcoming = item.Kind == QueueItemKind.UpcomingRow;
            if (isCurrent) Root.AddCssClass("tilawa-now-playing");
            else Root.RemoveCssClass("tilawa-now-playing");
            if (isPlayed) Root.AddCssClass("tilawa-queue-played");
            else Root.RemoveCssClass("tilawa-queue-played");
            // The gap above Now Playing belongs to Played, so the heading keeps one position.
            Root.MarginBottom = isPlayed && item.IsLast ? 6 : 0;

            if (grip.Visible != isUpcoming) grip.Visible = isUpcoming;
            if (gripSpacer.Visible == isUpcoming) gripSpacer.Visible = !isUpcoming;

            if (item.Entry is not { } entry || !state.Pane.TryGetTarget(out var owner)) return;
            var recording = entry.Item.Recording;
            var chapter = entry.Item.Chapter;
            var name = chapter.DisplayName;
            var reciter = entry.Item.Reciter.DisplayName;
            var description = $"{name}, {reciter}";
            var rowLabel = isPlayed ? L.F("{0}, listened", description) : description;
            AccessibleName(Root, rowLabel);
            AccessibleListItemName(Root, rowLabel);
            SetTileText(numberTile, RecordingActions.TileText(chapter.Id));

            var editionAction = owner.app.Catalog.Edition(recording.Edition) != null
                ? () =>
                {
                    if (state.Pane.TryGetTarget(out var p) && state.Entry is { } e)
                        p.app.OpenRecording(e.Item.Edition.Key, e.Item.Chapter.Id);
                }
            : (Action?)null;
            titleLink.Bind(name, editionAction);
            secondaryName.Bind(chapter.SecondaryName);

            var reciterAction = owner.app.Catalog.Reciter(recording.Reciter) != null
                ? () =>
                {
                    if (state.Pane.TryGetTarget(out var p) && state.Entry is { } e)
                        p.app.OpenReciter(e.Item.Reciter.Key);
                }
            : (Action?)null;
            reciterLink.Bind(reciter, reciterAction);
            editionLink.Bind(owner.app.RecordingName(recording), editionAction);

            var actionsLabel = L.F("Actions for {0}", name);
            menu.TooltipText = actionsLabel;
            AccessibleName(menu, actionsLabel);
            UpdateLabel(DurationLabel, owner.app.Lengths.Time(entry.Item));
            RefreshPlayback();
        }

        public void RefreshPlayback()
        {
            if (state.Entry is not { } entry || !state.Pane.TryGetTarget(out var owner)) return;
            SetTransport(playButton, state.Kind == QueueItemKind.CurrentRow && owner.app.NowPlaying.Player.WantsPlayback, entry.Item.Chapter.DisplayName);
        }

        public void Unbind()
        {
            state.Entry = null;
            AccessibleListItemName(Root, null);
            Root.RemoveCssClass("tilawa-drop");
            Root.RemoveCssClass("tilawa-dragging");
        }
    }
}
