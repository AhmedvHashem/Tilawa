using System.Globalization;
using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

/// <summary>
/// A reciter's riwayat, recordings and virtualized surah list in one scroll. The window creates one per route and
/// disposes it on navigation; the page then drops its signal handlers and returns its rows to the pool.
/// </summary>
internal sealed class ReciterDetailPage : IDisposable
{
    private sealed record Choice(EditionInfo Edition, string Name);

    private readonly RecordingActions app;
    private readonly Stack<ReciterSurahRow> rowPool;
    private readonly Action<CatalogKey> editionChanged;
    private readonly ReciterInfo reciter;
    private readonly CatalogKey? defaultEdition;
    private readonly bool missingEdition;
    private readonly Choice[][] groups;
    private readonly Gtk.Box headerRoot = Vertical(14);
    private readonly Gtk.Button play;
    private readonly Gtk.Button favorite;
    private readonly DownloadButton download;
    private string recordingName = "";
    private readonly Gtk.Box chips = Vertical();
    private readonly Adw.WrapBox summary = WrapControls();
    private readonly Gtk.Box emptyStatusSlot = Vertical();
    private readonly Gtk.Label recordingSummary = Label("", "dimmed", wrap: true);
    private readonly Gtk.Label defaultTag = Label(L.T("Default"), "tilawa-sync-tag");
    private readonly Gtk.Widget verseSyncTag = Capability(true);
    private readonly Gtk.Widget fullAudioTag = Capability(false);
    private readonly Gtk.StringList model = Gtk.StringList.New(["__header__"]);
    private readonly Gtk.SingleSelection selection;
    private readonly Gtk.SignalListItemFactory factory = Gtk.SignalListItemFactory.New();
    private readonly Gtk.ListView listView;
    private readonly Dictionary<nint, ReciterSurahRow> realizedRows = [];
    private readonly Action playbackChanged;
    private readonly Action collectionsChanged;
    private Gtk.ListItem? boundHeaderItem;
    private QueueItem[] tracks = [];
    private (QueueItem Track, int QueueIndex)[] filteredTracks = [];
    private string query = "";
    private int currentGroupIndex;
    private int fillVersion;
    private Adw.ToggleGroup? recordingsToggle;
    private GObject.SignalHandler<GObject.Object, GObject.Object.NotifySignalArgs>? recordingsNotifyHandler;
    private GObject.SignalHandler<Gtk.Adjustment>? vadjHandler;
    private Gtk.Adjustment? trackedVadj;
    private bool disposed;

    public Gtk.ScrolledWindow Scroll { get; }

    /// <param name="edition">The recording to open: an explicit link or filter result, else the reciter's default.</param>
    /// <param name="editionChanged">Records the chosen recording in the route, so Back and restarts return to it.</param>
    /// <param name="rowPool">Surah rows kept across pages, so opening the next reciter binds rows instead of building them.</param>
    public ReciterDetailPage(ReciterInfo reciter, CatalogKey? edition, RecordingActions app, Stack<ReciterSurahRow> rowPool,
        Action<CatalogKey> editionChanged)
    {
        this.app = app;
        this.rowPool = rowPool;
        this.editionChanged = editionChanged;
        this.reciter = reciter;
        var weakSelf = new WeakReference<ReciterDetailPage>(this);
        // The default is the first ranked recording that can play. A reciter without one has no default.
        defaultEdition = app.Catalog.PreferredEdition(reciter.Key)?.Key;
        groups = app.Catalog.Editions(reciter.Key).GroupBy(e => e.Riwayah).Select(RecordingChoices).ToArray();

        play = Gtk.Button.New();
        play.AddCssClass("pill");
        play.AddCssClass("suggested-action");
        play.Sensitive = false;
        play.OnClicked += (_, _) =>
        {
            if (weakSelf.TryGetTarget(out var self) && !self.disposed)
                self.app.NowPlaying.Play(self.tracks);
        };
        SetButtonContent(play, "media-playback-start-symbolic", Label(L.T("Start")));
        AccessibleName(play, L.T("Start"));
        favorite = Icon("non-starred-symbolic", "", () =>
        {
            if (weakSelf.TryGetTarget(out var self) && !self.disposed)
                self.app.ChangeLibrary(() => self.app.UserLibrary.ToggleFavorite(self.reciter));
        });
        favorite.RemoveCssClass("flat");
        favorite.AddCssClass("circular");
        favorite.Valign = Gtk.Align.Center;
        download = new DownloadButton(app, L.T("Download this recording"),
            () => weakSelf.TryGetTarget(out var self) ? self.recordingName : null,
            () => weakSelf.TryGetTarget(out var self) ? self.tracks : []);

        headerRoot.Append(Hero());
        missingEdition = edition != null && !groups.Any(group => group.Any(choice => choice.Edition.Key == edition));
        if (missingEdition)
        {
            headerRoot.Append(Unavailable(L.T("This recording is no longer available.")));
        }
        else if (groups.Length == 0)
        {
            headerRoot.Append(Status("audio-x-generic-symbolic", L.T("No recordings available"), ""));
        }
        else
        {
            var initial = edition ?? defaultEdition;
            var groupIndex = Math.Max(0, Array.FindIndex(groups, group => group.Any(choice => choice.Edition.Key == initial)));
            var recordingIndex = Math.Max(0, Array.FindIndex(groups[groupIndex], choice => choice.Edition.Key == initial));
            headerRoot.Append(Riwayat(groupIndex));
            headerRoot.Append(chips);
            summary.Append(defaultTag);
            summary.Append(recordingSummary);
            summary.Append(verseSyncTag);
            summary.Append(fullAudioTag);
            headerRoot.Append(summary);
            headerRoot.Append(emptyStatusSlot);
            SelectGroup(groupIndex, recordingIndex);
        }

        selection = Gtk.SingleSelection.New(model);
        selection.Autoselect = false;
        selection.CanUnselect = true;

        factory.OnSetup += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item) return;
            item.Activatable = false;
            item.Selectable = false;
            item.Focusable = false;
        };
        factory.OnBind += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item || !weakSelf.TryGetTarget(out var self) || self.disposed) return;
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
                    self.PoolRow(oldRow);
                }
                if (self.boundHeaderItem != null && !ReferenceEquals(self.boundHeaderItem, item))
                    self.boundHeaderItem.Child = null;
                self.boundHeaderItem = item;
                item.Child = self.headerRoot;
                return;
            }

            if (!int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var rowIndex)
                || (uint)rowIndex >= (uint)self.filteredTracks.Length)
                return;

            item.Activatable = true;
            item.Selectable = true;
            item.Focusable = true;
            if (ReferenceEquals(self.boundHeaderItem, item))
            {
                self.boundHeaderItem = null;
                item.Child = null;
            }
            if (!self.realizedRows.TryGetValue(handle, out var row))
                self.realizedRows[handle] = row = self.TakeRow();
            if (!ReferenceEquals(item.Child, row.Root)) item.Child = row.Root;
            var (track, queueIndex) = self.filteredTracks[rowIndex];
            row.Bind(track, self.tracks, queueIndex, isFirst: rowIndex == 0, isLast: rowIndex == self.filteredTracks.Length - 1);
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
                self.PoolRow(row);
            }
            else
            {
                item.Child = null;
            }
        };

        listView = Gtk.ListView.New(selection, factory);
        listView.AddCssClass("tilawa-virtual-page");
        listView.SingleClickActivate = false;
        AccessibleName(listView, L.T("Surahs"));
        listView.OnActivate += (_, args) =>
        {
            if (!weakSelf.TryGetTarget(out var self) || self.disposed) return;
            if (args.Position == 0 || args.Position - 1 >= (uint)self.filteredTracks.Length) return;
            self.app.NowPlaying.Play(self.tracks, self.filteredTracks[args.Position - 1].QueueIndex);
        };

        var clampScrollable = Adw.ClampScrollable.New();
        clampScrollable.MaximumSize = 1200;
        clampScrollable.Child = listView;
        Scroll = Widgets.Scroll(clampScrollable);
        if (Scroll.Vadjustment is { } vadj)
        {
            trackedVadj = vadj;
            vadjHandler = (_, _) =>
            {
                if (weakSelf.TryGetTarget(out var self) && !self.disposed) self.app.ProbeDurations();
            };
            vadj.OnValueChanged += vadjHandler;
        }

        playbackChanged = () => { if (weakSelf.TryGetTarget(out var self)) self.RefreshPlayback(); };
        collectionsChanged = () => { if (weakSelf.TryGetTarget(out var self)) self.RefreshFavorite(); };
        app.NowPlaying.Changed += playbackChanged;
        app.UserLibrary.CollectionsChanged += collectionsChanged;
        RefreshFavorite();
    }

    private static Gtk.Widget Capability(bool timed) => Label(timed ? L.T("Verse Sync") : L.T("Full Audio"), timed ? "tilawa-sync-tag" : "dimmed");

    private Gtk.Widget Hero()
    {
        var hero = Vertical(16);
        hero.MarginBottom = 8;
        hero.Append(Avatar(reciter, 176, cover: true));

        var names = Vertical(4);
        names.Append(CenterLabel(reciter.DisplayName, "title-1"));
        if (reciter.SecondaryName is { Length: > 0 } arabic)
            names.Append(CenterLabel(arabic, "tilawa-arabic"));
        hero.Append(names);

        var actions = WrapControls();
        actions.Halign = Gtk.Align.Center;
        actions.Append(favorite);
        actions.Append(play);
        actions.Append(download.Root);
        hero.Append(actions);
        return hero;
    }

    private static Gtk.Label CenterLabel(string text, string style)
    {
        var label = Label(text, style, wrap: true);
        label.Xalign = 0.5f;
        label.Justify = Gtk.Justification.Center;
        return label;
    }

    private static void SetButtonContent(Gtk.Button button, string iconName, Gtk.Label title)
    {
        var content = Horizontal(6);
        var image = Gtk.Image.NewFromIconName(iconName);
        image.SetDirection(Gtk.TextDirection.Ltr);
        content.Append(image);
        content.Append(title);
        button.Child = content;
    }

    private void RefreshFavorite()
    {
        if (disposed) return;
        var saved = app.UserLibrary.IsFavorite(reciter.Key);
        favorite.IconName = saved ? "starred-symbolic" : "non-starred-symbolic";
        favorite.TooltipText = saved
            ? L.F("Remove from Favorites · {0}", reciter.DisplayName)
            : L.F("Add to Favorites · {0}", reciter.DisplayName);
        AccessibleName(favorite, favorite.TooltipText);
        if (saved) favorite.AddCssClass("accent");
        else favorite.RemoveCssClass("accent");
        foreach (var row in realizedRows.Values)
            row.RefreshFavorite();
    }

    private void RefreshPlayback()
    {
        if (disposed) return;
        foreach (var row in realizedRows.Values)
            row.RefreshPlayback();
    }

    private ReciterSurahRow TakeRow() => rowPool.Count > 0 ? rowPool.Pop() : new ReciterSurahRow(app);

    private void PoolRow(ReciterSurahRow row)
    {
        if (rowPool.Count < 32) rowPool.Push(row);
    }

    public void RefreshDurations()
    {
        if (disposed) return;
        foreach (var row in realizedRows.Values)
            if (row.Track is { } track) UpdateLabel(row.DurationLabel, app.Lengths.Time(track));
    }

    /// <summary>Visible rows with a surah, for the window's duration probes.</summary>
    public IEnumerable<(Gtk.Widget Row, Gtk.Label Label, QueueItem Track)> RealizedProbeTargets()
    {
        if (disposed) yield break;
        foreach (var row in realizedRows.Values)
            if (row.Track is { } track)
                yield return (row.Root, row.DurationLabel, track);
    }

    public void ScrollToPosition(uint position)
    {
        if (!disposed && position < model.GetNItems())
            listView.ScrollTo(position, Gtk.ListScrollFlags.Focus | Gtk.ListScrollFlags.Select, null);
    }

    public void SetScrollPosition(double value)
    {
        if (!disposed && Scroll.Vadjustment is { } adj)
            adj.Value = Math.Clamp(value, 0, Math.Max(0, adj.Upper - adj.PageSize));
    }

    private Gtk.Widget Riwayat(int selected)
    {
        if (groups.Length == 1)
            return RiwayahLabel(groups[0][0].Edition.DisplayRiwayah);

        var tabs = WrapControls();
        tabs.ChildSpacing = tabs.LineSpacing = 6;
        AccessibleName(tabs, L.T("Riwayah"));
        var weakSelf = new WeakReference<ReciterDetailPage>(this);
        Gtk.ToggleButton? first = null;
        for (var i = 0; i < groups.Length; i++)
        {
            var index = i;
            var name = groups[i][0].Edition.DisplayRiwayah;
            var tab = Gtk.ToggleButton.New();
            if (first == null) first = tab;
            else tab.SetGroup(first);
            tab.AddCssClass("tilawa-chip");
            tab.AddCssClass("tilawa-riwayah");
            tab.Child = RiwayahLabel(name);
            AccessibleName(tab, name);
            tab.Active = i == selected;
            tab.OnToggled += (sender, _) =>
            {
                if (sender is not Gtk.ToggleButton { Active: true }
                    || !weakSelf.TryGetTarget(out var self) || self.disposed) return;
                self.SelectGroup(index, 0);
                self.Filter();
            };
            var keys = Gtk.EventControllerKey.New();
            keys.PropagationPhase = Gtk.PropagationPhase.Capture;
            keys.OnKeyPressed += (controller, args) =>
            {
                if (args.Keyval is not (0xff51 or 0xff53)
                    || (args.State & (Gdk.ModifierType.AltMask | Gdk.ModifierType.ControlMask | Gdk.ModifierType.SuperMask)) != 0
                    || controller.GetWidget() is not Gtk.ToggleButton current) return false;
                var forward = L.IsArabic ? args.Keyval == 0xff51 : args.Keyval == 0xff53;
                if ((forward ? current.GetNextSibling() : current.GetPrevSibling()) is not Gtk.ToggleButton next) return false;
                next.GrabFocus();
                next.Active = true;
                return true;
            };
            tab.AddController(keys);
            tabs.Append(tab);
        }
        return tabs;
    }

    private static Gtk.Box RiwayahLabel(string name)
    {
        var narrator = Text.ShortRiwayah(name);
        var reader = name[narrator.Length..].TrimStart();
        var label = Vertical(1);
        label.Append(Label(narrator, "heading", wrap: true));
        if (reader.Length > 0) label.Append(Label(reader, "dimmed", wrap: true));
        return label;
    }

    private static Gtk.ScrolledWindow HorizontalScroll(Gtk.Widget child)
    {
        var scroll = Gtk.ScrolledWindow.New();
        scroll.SetPolicy(Gtk.PolicyType.Automatic, Gtk.PolicyType.Never);
        scroll.PropagateNaturalHeight = true;
        scroll.Child = child;
        return scroll;
    }

    private static Choice[] RecordingChoices(IEnumerable<EditionInfo> editions)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        return editions.Select(edition =>
        {
            var name = edition.RecordingName;
            var number = seen[name] = seen.GetValueOrDefault(name) + 1;
            return new Choice(edition, number > 1 ? $"{name} {L.Number(number)}" : name);
        }).ToArray();
    }

    private void SelectGroup(int groupIndex, int recordingIndex)
    {
        currentGroupIndex = groupIndex;
        DisconnectRecordings();
        if (chips.GetFirstChild() is { } previous) chips.Remove(previous);
        var group = groups[groupIndex];
        if (group.Length > 1)
        {
            var recordings = Adw.ToggleGroup.New();
            recordings.CanShrink = false;
            recordings.Halign = Gtk.Align.Start;
            recordings.AddCssClass("round");
            AccessibleName(recordings, L.T("Recordings"));
            foreach (var choice in group)
            {
                var toggle = Adw.Toggle.New();
                toggle.Label = choice.Name;
                recordings.Add(toggle);
            }
            recordings.Active = (uint)recordingIndex;
            var weakSelf = new WeakReference<ReciterDetailPage>(this);
            recordingsToggle = recordings;
            recordingsNotifyHandler = (sender, args) =>
            {
                if (args.Pspec.GetName() != "active" || sender is not Adw.ToggleGroup target) return;
                if (!weakSelf.TryGetTarget(out var self) || self.disposed) return;
                var activeGroup = self.groups[self.currentGroupIndex];
                if (target.Active >= activeGroup.Length) return;
                self.SelectRecording(activeGroup[target.Active]);
                self.Filter();
            };
            recordings.OnNotify += recordingsNotifyHandler;
            chips.Append(HorizontalScroll(recordings));
        }
        chips.Visible = group.Length > 1;
        SelectRecording(group[recordingIndex]);
    }

    private void SelectRecording(Choice choice)
    {
        var edition = choice.Edition;
        editionChanged(edition.Key);
        tracks = app.Catalog.Queue(edition);
        // Start needs a surah to play, and an empty recording is never the default.
        play.Sensitive = tracks.Length > 0;

        var count = tracks.Length;
        var coverage = count < 114 ? L.F("{0} of 114 surahs", count) : L.N(count, "{0} surah", "{0} surahs");
        recordingSummary.Label_ = $"{choice.Name} · {coverage}";
        recordingName = $"{edition.DisplayRiwayah} · {edition.RecordingName}";
        download.Refresh();
        defaultTag.Visible = count > 0 && edition.Key == defaultEdition;
        verseSyncTag.Visible = count > 0 && edition.Timed;
        fullAudioTag.Visible = count > 0 && !edition.Timed;
    }

    /// <summary>Filters the surahs by the window's search text. Returns the list position of <paramref name="chapter"/>.</summary>
    public uint? Search(string searchText, int? chapter = null, bool fillAtOnce = false)
    {
        query = Text.SearchKey(searchText.Trim());
        return Filter(chapter, fillAtOnce);
    }

    private uint? Filter(int? chapter = null, bool fillAtOnce = false)
    {
        if (disposed || missingEdition || groups.Length == 0) return null;
        var queue = tracks;
        var matching = new List<(QueueItem Track, int QueueIndex)>(queue.Length);
        uint? targetPos = null;
        for (var i = 0; i < queue.Length; i++)
        {
            var track = queue[i];
            if (!MatchesChapter(track.Chapter, query)) continue;
            if (chapter is { } ch && track.Chapter.Id == ch) targetPos = (uint)(matching.Count + 1);
            matching.Add((track, i));
        }

        filteredTracks = [.. matching];
        for (var child = emptyStatusSlot.GetFirstChild(); child != null; child = emptyStatusSlot.GetFirstChild())
            emptyStatusSlot.Remove(child);
        if (filteredTracks.Length == 0)
        {
            emptyStatusSlot.Visible = true;
            headerRoot.MarginBottom = 0;
            emptyStatusSlot.Append(queue.Length == 0 ? Unavailable(L.T("This recording has no available surahs.")) : NoMatches(L.T("No Matching Surahs")));
        }
        else
        {
            emptyStatusSlot.Visible = false;
            headerRoot.MarginBottom = 14;
        }

        var keys = new string[filteredTracks.Length];
        for (var i = 0; i < keys.Length; i++) keys[i] = i.ToString(CultureInfo.InvariantCulture);
        var version = ++fillVersion;
        var weakSelf = new WeakReference<ReciterDetailPage>(this);
        if (fillAtOnce) model.Splice(1, model.GetNItems() - 1, keys);
        else SpliceScreenfulFirst(listView, model, 1, keys,
            () => weakSelf.TryGetTarget(out var self) && !self.disposed && self.fillVersion == version);

        if (targetPos is { } pos) selection.SetSelected(pos);
        else selection.UnselectAll();

        app.ProbeDurations();
        return targetPos;
    }

    private void DisconnectRecordings()
    {
        if (recordingsToggle != null && recordingsNotifyHandler != null)
            recordingsToggle.OnNotify -= recordingsNotifyHandler;
        recordingsToggle = null;
        recordingsNotifyHandler = null;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        app.NowPlaying.Changed -= playbackChanged;
        app.UserLibrary.CollectionsChanged -= collectionsChanged;
        DisconnectRecordings();
        if (trackedVadj != null && vadjHandler != null)
        {
            trackedVadj.OnValueChanged -= vadjHandler;
            trackedVadj = null;
        }
        var released = realizedRows.Values.ToArray();
        foreach (var row in released) row.Unbind();
        realizedRows.Clear();
        boundHeaderItem = null;
        listView.SetFactory(null);
        listView.SetModel(null);
        Scroll.Child = null;
        // Tearing the items down lets go of their rows, which the next reciter page reuses.
        foreach (var row in released)
            if (row.Root.GetParent() == null) PoolRow(row);
    }
}
