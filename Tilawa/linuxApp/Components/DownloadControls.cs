using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

/// <summary>The download controls every list shares: the state's icon, the batch summary and the removal question.</summary>
internal static class DownloadControls
{
    /// <summary>An icon for each state, so none is told apart by color alone.</summary>
    public static string IconName(DownloadPhase phase) => phase switch
    {
        DownloadPhase.Queued => "content-loading-symbolic",
        DownloadPhase.WaitingForNetwork => "network-offline-symbolic",
        DownloadPhase.Paused => "media-playback-pause-symbolic",
        DownloadPhase.Saved => "object-select-symbolic",
        DownloadPhase.Failed => "dialog-warning-symbolic",
        DownloadPhase.Blocked => "drive-harddisk-symbolic",
        _ => "folder-download-symbolic",
    };

    /// <summary>Asks before removing several saved surahs, with the count and the room it frees.</summary>
    public static void ConfirmRemoval(Gtk.Widget window, Downloads downloads, IReadOnlyCollection<TrackKey> keys)
    {
        if (keys.Count == 0) return;
        var (title, message, confirm) = downloads.RemovalQuestion(keys);
        var dialog = Adw.AlertDialog.New(title, message);
        dialog.AddResponse("cancel", L.T("Cancel"));
        dialog.AddResponse("confirm", confirm);
        dialog.SetResponseAppearance("confirm", Adw.ResponseAppearance.Destructive);
        dialog.DefaultResponse = dialog.CloseResponse = "cancel";
        dialog.OnResponse += (_, args) => { if (args.Response == "confirm") downloads.Remove(keys); };
        dialog.Present(window);
    }

    /// <summary>
    /// What a batch holds and what can be done with it: the body of the recording and collection popover, and of
    /// the reciter card's. It redraws itself while it shows.
    /// </summary>
    public static Gtk.Widget Summary(RecordingActions app, string title, string? detail, Func<IReadOnlyList<QueueItem>> items,
        int unavailable, Action dismiss)
    {
        var downloads = app.Downloads;
        var panel = Vertical(12);
        panel.SetSizeRequest(270, -1);
        void Build()
        {
            RemoveAll(panel);
            var batch = new DownloadBatch(items().Select(i => i.Request).ToList(), downloads);
            var text = Vertical(3);
            text.Append(Label(title, "heading", wrap: true));
            if (detail != null) text.Append(Label(detail, "dimmed", wrap: true));
            text.Append(Label(batch.Counts(unavailable), "dimmed", wrap: true));
            panel.Append(text);
            var waiting = batch.Waiting;
            if (waiting.Count > 0)
                panel.Append(Button(batch.DownloadTitle, () =>
                {
                    downloads.Download(waiting);
                    dismiss();
                }, suggested: true));
            if (batch.Active.Count > 0)
            {
                var row = Horizontal(8);
                row.Append(Button(L.T("Pause"), () => downloads.Pause(batch.Active)));
                row.Append(Button(L.T("Cancel Downloads"), () => downloads.Cancel([.. batch.Active, .. batch.Stopped.Select(s => s.Names.Key)])));
                panel.Append(row);
            }
            if (batch.Saved.Count > 0)
                panel.Append(Button(L.T("Remove Downloads…"), () =>
                {
                    // One surface at a time: the popover goes before the question opens.
                    dismiss();
                    ConfirmRemoval(app.Window, downloads, batch.Saved);
                }));
            var footnote = Label(DownloadBatch.Footnote(downloads), "caption", wrap: true);
            footnote.AddCssClass("dimmed");
            panel.Append(footnote);
        }
        panel.OnMap += (_, _) =>
        {
            downloads.Changed += Build;
            Build();
        };
        panel.OnUnmap += (_, _) => downloads.Changed -= Build;
        return panel;
    }

    /// <summary>
    /// From a reciter's card: which recording to save, then the same summary their page shows. A reciter with one
    /// recording goes straight to it, and no recording is ever fetched unasked.
    /// </summary>
    public static void ShowReciterPopover(Gtk.Widget anchor, ReciterInfo reciter, RecordingActions app)
    {
        var editions = app.Catalog.Editions(reciter.Key).Where(e => e.Available.Count > 0).ToArray();
        if (editions.Length == 0) return;
        var popover = Gtk.Popover.New();
        popover.SetParent(anchor);
        // The card is pooled and outlives this popover.
        popover.OnClosed += (_, _) => GLib.Functions.IdleAdd(200, () => { popover.Unparent(); return false; });
        var host = Vertical();
        void Show(EditionInfo edition)
        {
            RemoveAll(host);
            host.Append(Summary(app, L.T("Download this recording"), $"{edition.DisplayRiwayah} · {edition.RecordingName}",
                () => app.Catalog.Queue(edition), 0, popover.Popdown));
        }
        var panel = Pad(Vertical(12), 6, 6);
        panel.Append(Label(reciter.DisplayName, "title-4", wrap: true));
        var preferred = app.Catalog.PreferredEdition(reciter.Key)?.Key ?? editions[0].Key;
        if (editions.Length > 1)
        {
            var choices = Vertical(2);
            Gtk.CheckButton? group = null;
            foreach (var edition in editions)
            {
                var choice = Gtk.CheckButton.NewWithLabel(
                    $"{edition.DisplayRiwayah} · {edition.RecordingName} · {L.N(edition.Available.Count, "{0} surah", "{0} surahs")}");
                if (group == null) group = choice;
                else choice.SetGroup(group);
                choice.Active = edition.Key == preferred;
                choice.OnToggled += (_, _) => { if (choice.Active) Show(edition); };
                choices.Append(choice);
            }
            var scroller = Gtk.ScrolledWindow.New();
            scroller.SetPolicy(Gtk.PolicyType.Never, Gtk.PolicyType.Automatic);
            scroller.MaxContentHeight = 220;
            scroller.PropagateNaturalHeight = true;
            scroller.Child = choices;
            AccessibleName(scroller, L.T("Recording"));
            panel.Append(scroller);
        }
        Show(editions.First(e => e.Key == preferred));
        panel.Append(host);
        popover.Child = panel;
        popover.Popup();
    }
}

/// <summary>
/// A surah row's download status before its menu button: the state's icon, or the percent while it transfers. It
/// opens what can be done about it. Empty for a surah that is neither saved nor on its way; the row's menu downloads it.
/// </summary>
internal sealed class DownloadBadge
{
    private readonly WeakReference<RecordingActions> app;
    private readonly Gtk.Image icon = Gtk.Image.New();
    private readonly Gtk.Label percent = Label("", "caption");
    private readonly Gtk.MenuButton button;
    private Recording? recording;
    private string name = "";
    private DownloadState? shown;
    private bool drawn;

    /// <summary>A fixed slot, so the row's columns stay in line whether or not a state shows.</summary>
    public Gtk.Box Widget { get; } = Horizontal();

    public DownloadBadge(RecordingActions actions)
    {
        app = new WeakReference<RecordingActions>(actions);
        Widget.SetSizeRequest(34, -1);
        Widget.Valign = Gtk.Align.Center;
        Widget.Halign = Gtk.Align.Center;
        button = MenuButton(Widget, null, "", (model, add) =>
        {
            if (recording != null && app.TryGetTarget(out var host)) host.AppendDownloads(model, add, recording);
        });
        percent.AddCssClass("numeric");
        percent.Ellipsize = Pango.EllipsizeMode.None;
        var content = Horizontal();
        content.Halign = Gtk.Align.Center;
        content.Append(icon);
        content.Append(percent);
        button.Child = content;
        button.Visible = false;
        Widget.Append(button);
        Action refresh = Refresh;
        Widget.OnMap += (_, _) =>
        {
            if (!app.TryGetTarget(out var host)) return;
            host.Downloads.Changed += refresh;
            host.Downloads.ProgressChanged += refresh;
            Refresh();
        };
        Widget.OnUnmap += (_, _) =>
        {
            if (!app.TryGetTarget(out var host)) return;
            host.Downloads.Changed -= refresh;
            host.Downloads.ProgressChanged -= refresh;
        };
    }

    public void Bind(Recording recording, string name)
    {
        this.recording = recording;
        this.name = name;
        drawn = false;
        Refresh();
    }

    public void Unbind() => recording = null;

    private void Refresh()
    {
        if (recording is not { } bound || !app.TryGetTarget(out var host)) return;
        var downloads = host.Downloads;
        var key = bound.DownloadKey;
        var state = downloads.State(key);
        if (state?.Phase == DownloadPhase.Downloading)
            UpdateLabel(percent, L.F("{0}%", (int)Math.Round(downloads.Fraction(key) * 100)));
        if (drawn && state == shown) return;
        drawn = true;
        shown = state;
        button.Visible = state != null;
        if (state is not { } known) return;
        var downloading = known.Phase == DownloadPhase.Downloading;
        icon.Visible = !downloading;
        percent.Visible = downloading;
        icon.IconName = DownloadControls.IconName(known.Phase);
        foreach (var style in new[] { "accent", "warning", "dimmed" }) icon.RemoveCssClass(style);
        icon.AddCssClass(known.Phase switch
        {
            DownloadPhase.Saved => "accent",
            DownloadPhase.Failed or DownloadPhase.Blocked => "warning",
            _ => "dimmed",
        });
        var label = known.Label(downloads.IsOffline);
        button.TooltipText = label;
        AccessibleName(button, $"{name}, {label}");
    }
}

/// <summary>
/// Downloads a recording's or a collection's surahs: a round button like the favorite star, whose popover says
/// what will be saved before anything transfers.
/// </summary>
internal sealed class DownloadButton
{
    private readonly RecordingActions app;
    private readonly Func<IReadOnlyList<QueueItem>> items;
    private bool? complete;

    public Gtk.MenuButton Root { get; } = Gtk.MenuButton.New();

    /// <param name="detail">The recording's riwayah and style, or the collection's name.</param>
    /// <param name="unavailable">Surahs of a collection the catalog no longer lists.</param>
    public DownloadButton(RecordingActions app, string title, Func<string?> detail, Func<IReadOnlyList<QueueItem>> items, Func<int>? unavailable = null)
    {
        this.app = app;
        this.items = items;
        Root.AddCssClass("circular");
        Root.Valign = Gtk.Align.Center;
        var popover = Gtk.Popover.New();
        Root.Popover = popover;
        Root.SetCreatePopupFunc(_ =>
            popover.Child = Pad(DownloadControls.Summary(app, title, detail(), items, unavailable?.Invoke() ?? 0, popover.Popdown), 6, 6));
        Action refresh = Refresh;
        Root.OnMap += (_, _) =>
        {
            app.Downloads.Changed += refresh;
            Refresh();
        };
        Root.OnUnmap += (_, _) => app.Downloads.Changed -= refresh;
        Refresh();
    }

    /// <summary>The check once every surah is saved. Call when the list changes; downloads are followed while it shows.</summary>
    public void Refresh()
    {
        var list = items();
        Root.Sensitive = list.Count > 0;
        var saved = list.Count > 0 && list.All(i => app.Downloads.IsSaved(i.Recording.DownloadKey));
        if (saved == complete) return;
        complete = saved;
        Root.IconName = saved ? "object-select-symbolic" : "folder-download-symbolic";
        if (saved) Root.AddCssClass("accent");
        else Root.RemoveCssClass("accent");
        Root.TooltipText = saved ? L.T("Downloaded") : L.T("Download");
        AccessibleName(Root, Root.TooltipText);
    }
}
