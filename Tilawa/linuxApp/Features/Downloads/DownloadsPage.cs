using System.Text;
using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

/// <summary>
/// Library → Downloads: transfers first, then what is saved on this computer by recording. It lists and plays the
/// saved copies under the names they were saved with, so it works with no catalog and no connection. The window
/// keeps one and shows it; it rebuilds only when what it lists changes.
/// </summary>
internal sealed class DownloadsPage : IDisposable
{
    /// <summary>One recording's saved surahs, in muṣḥaf order.</summary>
    private sealed record Group(string Id, QueueItem[] Items, long Bytes, bool IsEarlier)
    {
        public List<TrackKey> Keys => Items.Select(i => i.Recording.DownloadKey).ToList();
    }

    private readonly RecordingActions app;
    private readonly Downloads downloads;
    private readonly Gtk.Box body = Vertical(24);
    private readonly Dictionary<TrackKey, (Gtk.ProgressBar Bar, Gtk.Label Status)> progress = [];
    private readonly HashSet<string> expanded = [];
    private readonly List<ReciterSurahRow> surahRows = [];
    private readonly Action changed;
    private readonly Action progressChanged;
    private readonly Action catalogChanged;
    private bool expandedFirst;
    private string signature = "";
    private bool dirty = true;

    public Gtk.ScrolledWindow Root { get; }

    public DownloadsPage(RecordingActions app)
    {
        this.app = app;
        downloads = app.Downloads;
        var clamp = Adw.Clamp.New();
        clamp.MaximumSize = 900;
        clamp.Child = Pad(body, 24, 28);
        Root = Scroll(clamp);
        var weakSelf = new WeakReference<DownloadsPage>(this);
        changed = () => { if (weakSelf.TryGetTarget(out var self)) self.Changed(); };
        progressChanged = () => { if (weakSelf.TryGetTarget(out var self)) self.UpdateProgress(); };
        catalogChanged = () =>
        {
            if (!weakSelf.TryGetTarget(out var self)) return;
            self.signature = "";
            self.Changed();
        };
        downloads.Changed += changed;
        downloads.ProgressChanged += progressChanged;
        app.Catalog.Changed += catalogChanged;
    }

    public void Show()
    {
        if (dirty) Rebuild();
        UpdateProgress();
    }

    public void RefreshFavorites()
    {
        foreach (var row in surahRows) row.RefreshFavorite();
    }

    public void RefreshPlayback()
    {
        foreach (var row in surahRows) row.RefreshPlayback();
    }

    public IEnumerable<(Gtk.Widget Row, Gtk.Label Label, QueueItem Track)> ProbeTargets() =>
        surahRows.Select(row => ((Gtk.Widget)row.Root, row.DurationLabel, row.Track!));

    private void Changed()
    {
        if (Root.GetMapped()) Rebuild();
        else dirty = true;
    }

    /// <summary>Saved surahs grouped by recording, each under the names its record kept. A record from before names were kept borrows the catalog's.</summary>
    private List<Group> Groups()
    {
        var groups = new Dictionary<string, (List<QueueItem> Items, long Bytes, bool IsEarlier)>();
        foreach (var (key, copy) in downloads.Saved)
        {
            QueueItem? item = null;
            if (copy.Names != null && app.Catalog.Chapter(key.ChapterId) is { } chapter) item = QueueItem.Saved(copy.Names, chapter, copy.HasTiming);
            else if (app.Catalog.Item(key) is { } listed) item = QueueItem.Saved(listed.Recording.Names, listed.Chapter, copy.HasTiming);
            if (item == null) continue;
            var earlier = downloads.Earlier.Contains(key);
            var id = $"{key.Provider}/{key.EditionId}/{earlier}";
            if (!groups.TryGetValue(id, out var group)) group = ([], 0, earlier);
            group.Items.Add(item);
            groups[id] = (group.Items, group.Bytes + copy.Bytes, earlier);
        }
        return groups
            .Select(g => new Group(g.Key, g.Value.Items.OrderBy(i => i.Chapter.Id).ToArray(), g.Value.Bytes, g.Value.IsEarlier))
            .OrderBy(g => g.Items[0].Reciter.DisplayName, StringComparer.CurrentCulture).ThenBy(g => g.Id, StringComparer.Ordinal)
            .ToList();
    }

    private void Rebuild() => KeepingFocus(app.Window, Root, Build);

    private void Build()
    {
        dirty = false;
        var transfers = downloads.Transfers.ToList();
        var groups = Groups();
        var next = new StringBuilder().Append(downloads.IsOffline).Append(app.Catalog.Chapters.Length);
        foreach (var (key, state) in transfers) next.Append('|').Append(key).Append(state.Phase).Append(state.Message);
        foreach (var group in groups) next.Append('|').Append(group.Id).Append(group.Items.Length).Append(group.Bytes);
        if (next.ToString() == signature) return;
        signature = next.ToString();

        progress.Clear();
        surahRows.Clear();
        RemoveAll(body);
        if (transfers.Count == 0 && groups.Count == 0)
        {
            // Saved surahs are named by the bundled chapter list, which a first launch loads with the catalog.
            body.Append(downloads.SavedCount > 0
                ? CatalogStatus(app.Catalog.Failure, app.LoadCatalog)
                : Status("folder-download-symbolic", L.T("No downloads yet"),
                    downloads.IsOffline
                        ? L.T("You're offline. Connect to download surahs, then they play without a connection.")
                        : L.T("Surahs you download are kept on this computer and play without a connection."),
                    Button(L.T("Browse Reciters"), () => app.OpenDestination(AppRouter.Reciters), suggested: true)));
            return;
        }

        body.Append(Heading());
        if (transfers.Count > 0) body.Append(TransferList(transfers));
        if (groups.Count > 0)
        {
            if (!expandedFirst)
            {
                expandedFirst = true;
                expanded.Add(groups[0].Id);
            }
            var saved = Vertical(10);
            saved.Append(Label(L.T("Saved"), "title-3"));
            var list = List(false);
            foreach (var group in groups) list.Append(SavedRow(group));
            saved.Append(list);
            body.Append(saved);
        }
        UpdateProgress();
        app.ProbeDurations();
    }

    private Gtk.Widget Heading()
    {
        var text = Vertical(4);
        text.Hexpand = true;
        text.Append(Label(L.T("Downloads"), "title-1"));
        text.Append(Label(L.N(downloads.SavedCount, "{0} surah", "{0} surahs") + " · "
            + L.F("{0} on this computer", DownloadText.Bytes(downloads.SavedBytes)), "dimmed", wrap: true));
        var heading = Horizontal(8);
        heading.Append(text);
        var storage = Plain(L.T("Storage Settings…"), app.OpenStorage);
        heading.Append(storage);
        var manage = MenuButton(heading, null, L.T("Manage"), (model, add) =>
        {
            var failed = downloads.Transfers.Where(t => !t.State.IsActive && t.State.Phase != DownloadPhase.Paused).Select(t => t.Key).ToList();
            var all = downloads.Transfers.Select(t => t.Key).ToList();
            if (failed.Count > 0) add(model, L.T("Retry Failed"), () => downloads.Resume(failed));
            if (all.Count > 0) add(model, L.T("Cancel All Transfers"), () => downloads.Cancel(all));
            if (downloads.SavedCount > 0)
                add(model, L.T("Remove All Downloads…"), () => DownloadControls.ConfirmRemoval(app.Window, downloads, downloads.Saved.Keys.ToList()));
        });
        manage.Label = L.T("Manage");
        manage.RemoveCssClass("flat");
        heading.Append(manage);
        return heading;
    }

    /// <summary>A button inside the page: pills are for a page's main action.</summary>
    private static Gtk.Button Plain(string text, Action action)
    {
        var button = Gtk.Button.NewWithLabel(text);
        button.Valign = Gtk.Align.Center;
        button.OnClicked += (_, _) => action();
        return button;
    }

    private string SurahName(TrackKey key) => app.Catalog.Chapter(key.ChapterId)?.DisplayName ?? L.F("Surah {0}", key.ChapterId);

    private Gtk.Widget TransferList(List<(TrackKey Key, DownloadState State)> transfers)
    {
        var active = transfers.Where(t => t.State.IsActive).Select(t => t.Key).ToList();
        var paused = transfers.Where(t => t.State.Phase == DownloadPhase.Paused).Select(t => t.Key).ToList();
        Gtk.Widget all = active.Count > 0 ? Plain(L.T("Pause All"), () => downloads.Pause(active))
            : paused.Count > 0 ? Plain(L.T("Resume All"), () => downloads.Resume(paused))
            : Vertical();
        var section = Vertical(10);
        section.Append(Section(L.T("In Progress"), all));
        var list = List(false);
        foreach (var (key, state) in transfers) list.Append(TransferRow(key, state));
        section.Append(list);
        return section;
    }

    /// <summary>A transfer keeps its row whatever its state: a failure says why and offers Retry in place.</summary>
    private Adw.ActionRow TransferRow(TrackKey key, DownloadState state)
    {
        var name = SurahName(key);
        var names = downloads.Request(key)?.Names;
        var recording = names == null ? null : Recording.From(names);
        // Every row has the same buttons, so each says aloud what it acts on.
        var subject = recording == null ? name : $"{name}, {app.Subject(recording)}";
        var row = Row(name, recording == null ? null : $"{app.ReciterName(recording)} · {app.Catalog.RiwayahShortName(recording)} · {app.RecordingName(recording)}");
        Identify(row, key.ToString());
        var icon = Gtk.Image.NewFromIconName(DownloadControls.IconName(state.Phase));
        icon.AddCssClass(state.Phase is DownloadPhase.Failed or DownloadPhase.Blocked ? "warning" : "dimmed");
        row.AddPrefix(icon);

        var bar = Gtk.ProgressBar.New();
        bar.Valign = Gtk.Align.Center;
        bar.SetSizeRequest(120, -1);
        bar.Visible = state.Phase is DownloadPhase.Downloading or DownloadPhase.Paused;
        AccessibleName(bar, name);
        var status = Label(state.Phase == DownloadPhase.Failed && state.Message != null
            ? $"{state.Label()} · {state.Message}"
            : state.Label(downloads.IsOffline), "caption");
        status.AddCssClass("dimmed");
        status.Valign = Gtk.Align.Center;
        status.MaxWidthChars = 34;
        // One width while the bytes count up, so the bars of a list line up and stay put.
        if (state.Phase == DownloadPhase.Downloading) status.WidthChars = 16;
        status.Xalign = 1;
        progress[key] = (bar, status);
        row.AddSuffix(bar);
        row.AddSuffix(status);

        TrackKey[] one = [key];
        var action = state.Phase switch
        {
            DownloadPhase.Failed => Plain(L.T("Retry"), () => downloads.Resume(one)),
            // Trying again changes nothing until there is room.
            DownloadPhase.Blocked => Plain(L.T("Storage Settings…"), app.OpenStorage),
            DownloadPhase.Paused => Plain(L.T("Resume"), () => downloads.Resume(one)),
            DownloadPhase.WaitingForNetwork when !downloads.IsOffline => Plain(L.T("Allow Once"), () => downloads.AllowOnce(one)),
            _ => null,
        };
        if (action != null)
        {
            // GTK names a button by its label, over any name of its own, until told not to.
            action.ResetRelation(Gtk.AccessibleRelation.LabelledBy);
            AccessibleName(action, $"{action.Label}, {subject}");
            row.AddSuffix(action);
        }
        var more = MenuButton(row, "view-more-symbolic", L.F("Actions for {0}", subject), (model, add) =>
        {
            foreach (var line in downloads.Actions(key, downloads.Request(key), app.OpenStorage))
                if (line.Run is { } run) add(model, line.Title, run);
                else model.Append(line.Title, null);
        });
        AccessibleName(more, more.TooltipText!);
        row.AddSuffix(more);
        AccessibleName(row, $"{name}, {state.Label(downloads.IsOffline)}");
        return row;
    }

    /// <summary>"18 MB of 42 MB" beside each running transfer, four times a second at most.</summary>
    private void UpdateProgress()
    {
        if (!Root.GetMapped()) return;
        foreach (var (key, (bar, status)) in progress)
        {
            if (downloads.State(key) is not { Phase: DownloadPhase.Downloading or DownloadPhase.Paused } state) continue;
            bar.Fraction = downloads.Fraction(key);
            if (state.Phase == DownloadPhase.Downloading && downloads.ProgressText(key) is { } text) UpdateLabel(status, text);
        }
    }

    /// <summary>A saved recording is an expander row, whose surahs are made the first time it opens.</summary>
    private Adw.ExpanderRow SavedRow(Group group)
    {
        var items = group.Items;
        var first = items[0];
        var row = Adw.ExpanderRow.New();
        row.UseMarkup = false;
        row.Title = first.Reciter.DisplayName;
        Identify(row, group.Id);
        var subject = $"{first.Reciter.DisplayName}, {Text.ShortRiwayah(first.Edition.DisplayRiwayah)} · {first.Edition.RecordingName}";
        if (group.IsEarlier) subject += $", {L.T("Earlier version")}";
        var detail = $"{Text.ShortRiwayah(first.Edition.DisplayRiwayah)} · {first.Edition.RecordingName} · "
            + $"{L.N(items.Length, "{0} surah", "{0} surahs")} · {DownloadText.Bytes(group.Bytes)}";
        row.Subtitle = group.IsEarlier ? $"{L.T("Earlier version")} · {detail}" : detail;

        var play = Icon("media-playback-start-symbolic", L.F("Play {0}", subject), () => app.NowPlaying.Play(items));
        play.Valign = Gtk.Align.Center;
        row.AddSuffix(play);
        var more = MenuButton(row, "view-more-symbolic", L.F("Actions for {0}", subject), (model, add) =>
        {
            // Asked for, never automatic: the saved copy goes only once the new one is in.
            if (group.IsEarlier)
                add(model, L.T("Download New Version"),
                    () => downloads.Download(group.Keys.Select(k => app.Catalog.Item(k)?.Request).OfType<DownloadRequest>()));
            add(model, L.T("Remove…"), () => DownloadControls.ConfirmRemoval(app.Window, downloads, group.Keys));
        });
        AccessibleName(more, more.TooltipText!);
        row.AddSuffix(more);

        var filled = false;
        void Fill()
        {
            if (filled) return;
            filled = true;
            for (var i = 0; i < items.Length; i++)
            {
                // The row every other list of surahs has, inside the expander's own frame.
                var surah = new ReciterSurahRow(app);
                surah.Root.RemoveCssClass("tilawa-boxed-row");
                surah.Bind(items[i], items, i, isFirst: false, isLast: false,
                    downloads.Saved.TryGetValue(items[i].Recording.DownloadKey, out var copy) ? DownloadText.Bytes(copy.Bytes) : null);
                Identify(surah.Root, items[i].Recording.DownloadKey.ToString());
                surahRows.Add(surah);
                row.AddRow(surah.Root);
            }
        }
        row.OnNotify += (_, args) =>
        {
            if (args.Pspec.GetName() != "expanded") return;
            if (row.Expanded)
            {
                expanded.Add(group.Id);
                Fill();
                app.ProbeDurations();
            }
            else expanded.Remove(group.Id);
        };
        if (expanded.Contains(group.Id))
        {
            Fill();
            row.Expanded = true;
        }
        return row;
    }

    public void Dispose()
    {
        downloads.Changed -= changed;
        downloads.ProgressChanged -= progressChanged;
        app.Catalog.Changed -= catalogChanged;
    }
}
