using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

/// <summary>
/// Library → Imports: the one running import above the recordings kept on this computer. An import has a title
/// and an optional reciter, and nothing else: no surah number, calligraphy, timing or āyah lens. It needs no
/// catalog and no connection to list or play.
/// </summary>
internal sealed class ImportsPage : IDisposable
{
    private readonly RecordingActions app;
    private readonly Imports imports;
    private readonly Gtk.Box body = Vertical(24);
    private readonly Action changed;
    private readonly Action progressChanged;
    private readonly Action playbackChanged;
    private readonly Action clearSearch;
    private Adw.ActionRow? jobRow;
    private Gtk.ProgressBar? jobBar;
    private readonly Dictionary<string, Gtk.Button> transports = [];
    private readonly Dictionary<string, (Gtk.Button Star, Recording Recording, string Title)> stars = [];
    private string query = "";
    private bool dirty = true;

    public Gtk.ScrolledWindow Root { get; }

    public ImportsPage(RecordingActions app, Action clearSearch)
    {
        this.app = app;
        this.clearSearch = clearSearch;
        imports = app.Imports;
        var clamp = Adw.Clamp.New();
        clamp.MaximumSize = 900;
        clamp.Child = Pad(body, 24, 28);
        Root = Scroll(clamp);
        var weakSelf = new WeakReference<ImportsPage>(this);
        changed = () => { if (weakSelf.TryGetTarget(out var self)) self.Changed(); };
        progressChanged = () => { if (weakSelf.TryGetTarget(out var self)) self.UpdateProgress(); };
        playbackChanged = () => { if (weakSelf.TryGetTarget(out var self)) self.RefreshPlayback(); };
        imports.Changed += changed;
        imports.ProgressChanged += progressChanged;
        app.NowPlaying.Changed += playbackChanged;
    }

    public void Show(string searchText)
    {
        var key = Text.SearchKey(searchText.Trim());
        if (query != key)
        {
            query = key;
            dirty = true;
        }
        if (dirty) Rebuild();
        else RefreshPlayback();
    }

    private void Changed()
    {
        if (Root.GetMapped()) Rebuild();
        else dirty = true;
    }

    /// <summary>Pause on the row that sounds, Play on the rest. The rows stay, so an open menu does too.</summary>
    private void RefreshPlayback()
    {
        if (!Root.GetMapped()) return;
        var current = app.NowPlaying.Player.WantsPlayback ? app.NowPlaying.Current?.Item.Import?.Id : null;
        foreach (var (id, button) in transports)
            if (imports.Recording(id) is { } import) SetTransport(button, id == current, import.Title);
    }

    public void RefreshFavorites()
    {
        foreach (var (star, recording, title) in stars.Values) UpdateFavoriteButton(star, app.UserLibrary.IsFavorite(recording), title);
    }

    private void Rebuild()
    {
        // Asked to show one recording: the window clears a search that may hide it, which shows the page again.
        if (imports.Revealing != null && query.Length > 0)
        {
            clearSearch();
            return;
        }
        KeepingFocus(app.Window, Root, Build);
        if (imports.Revealing is not { } id || !imports.IsLoaded || !Root.GetMapped()) return;
        imports.Revealed();
        // Focus brings the row into view once it has its place.
        GLib.Functions.IdleAdd(200, () =>
        {
            if (stars.TryGetValue(id, out var row)) row.Star.GrabFocus();
            return false;
        });
    }

    private void Build()
    {
        dirty = false;
        jobRow = null;
        jobBar = null;
        transports.Clear();
        stars.Clear();
        RemoveAll(body);
        if (!imports.IsLoaded) return;
        if (imports.Recordings.Count == 0 && imports.Job == null)
        {
            body.Append(Status("folder-music-symbolic", L.T("No imports yet"), ImportText.Empty,
                Button(L.T("Import from YouTube…"), () => ImportDialogs.Ask(app), suggested: true)));
            return;
        }

        var text = Vertical(4);
        text.Hexpand = true;
        text.Append(Label(L.T("Imports"), "title-1"));
        text.Append(Label(ImportText.Summary(imports), "dimmed", wrap: true));
        var heading = Horizontal(8);
        heading.Append(text);
        var ask = Plain(L.T("Import from YouTube…"), () => ImportDialogs.Ask(app));
        ask.Sensitive = imports.Job?.IsRunning != true;
        heading.Append(ask);
        body.Append(heading);

        if (imports.Notice is { } notice)
        {
            var list = List(false);
            var row = Row(notice);
            row.TitleLines = 0;
            row.AddPrefix(Gtk.Image.NewFromIconName("dialog-information-symbolic"));
            row.AddSuffix(Plain(L.T("Dismiss"), imports.DismissNotice));
            list.Append(row);
            body.Append(list);
        }
        if (imports.Job is { } job) body.Append(JobCard(job));

        var shown = imports.Recordings.Where(r => query.Length == 0 || Text.Matches(query, r.Title, r.Reciter ?? "")).ToArray();
        if (shown.Length > 0)
        {
            var saved = Vertical(10);
            saved.Append(Label(L.T("Saved"), "title-3"));
            var list = List(false);
            foreach (var recording in shown) list.Append(SavedRow(recording, shown));
            saved.Append(list);
            body.Append(saved);
        }
        else if (query.Length > 0) body.Append(NoMatches(L.T("No imports match")));
        RefreshPlayback();
    }

    /// <summary>A button inside the page: pills are for a page's main action.</summary>
    private static Gtk.Button Plain(string text, Action action)
    {
        var button = Gtk.Button.NewWithLabel(text);
        button.Valign = Gtk.Align.Center;
        button.OnClicked += (_, _) => action();
        return button;
    }

    /// <summary>The running import, or the one that stopped: its stage in words, with Cancel, or Retry and Dismiss.</summary>
    private Gtk.Widget JobCard(ImportJob job)
    {
        var section = Vertical(10);
        section.Append(Label(job.IsRunning ? L.T("Importing") : L.T("Not Imported"), "title-3"));
        var list = List(false);
        var row = Row(ImportText.Title(job), ImportText.Status(job));
        row.SubtitleLines = 0;
        if (job.IsRunning)
        {
            if (ImportText.Fraction(job) is { } fraction)
            {
                var bar = Gtk.ProgressBar.New();
                bar.Valign = Gtk.Align.Center;
                bar.SetSizeRequest(120, -1);
                bar.Fraction = fraction;
                AccessibleName(bar, ImportText.Title(job));
                row.AddSuffix(jobBar = bar);
            }
            else
            {
                var spinner = Gtk.Spinner.New();
                spinner.Valign = Gtk.Align.Center;
                spinner.Start();
                row.AddSuffix(spinner);
            }
            row.AddSuffix(Plain(L.T("Cancel"), imports.Cancel));
        }
        else
        {
            row.AddCssClass("tilawa-explains");
            var warning = Gtk.Image.NewFromIconName("dialog-warning-symbolic");
            warning.AddCssClass("warning");
            row.AddPrefix(warning);
            row.AddSuffix(Plain(L.T("Retry"), imports.Retry));
            row.AddSuffix(Plain(L.T("Dismiss"), imports.Cancel));
        }
        jobRow = row;
        list.Append(row);
        section.Append(list);
        return section;
    }

    /// <summary>"3.1 MB of 12 MB" under the running import. A new stage rebuilds the card instead.</summary>
    private void UpdateProgress()
    {
        if (!Root.GetMapped() || imports.Job is not { IsRunning: true } job || jobRow == null) return;
        jobRow.Subtitle = ImportText.Status(job);
        // The size is known only once the transfer starts: the bar replaces the spinner then.
        if (jobBar == null && ImportText.Fraction(job) != null) Rebuild();
        else if (jobBar != null && ImportText.Fraction(job) is { } fraction) jobBar.Fraction = fraction;
    }

    private Adw.ActionRow SavedRow(ImportEntry import, ImportEntry[] shown)
    {
        var item = QueueItem.Imported(import);
        var recording = item.Recording;
        var missing = imports.PlayableFile(import) == null;
        var row = Row(import.Title, missing ? L.T("Unavailable · file missing") : item.Reciter.DisplayName);

        // Plays the list from here, from where this recording was left.
        void Play()
        {
            if (app.NowPlaying.IsCurrent(recording)) { app.NowPlaying.Toggle(); return; }
            var items = shown.Where(r => imports.PlayableFile(r) != null).Select(QueueItem.Imported).ToArray();
            var start = Array.FindIndex(items, i => i.Import!.Id == import.Id);
            if (start < 0) return;
            var session = app.History.Sessions.FirstOrDefault(s => s.Recording.Key == recording.Key);
            app.NowPlaying.Play(items, start, session == null ? 0 : app.History.ResumePosition(session, items[start]));
        }

        var play = Icon("media-playback-start-symbolic", L.F("Play {0}", import.Title), Play);
        play.Valign = Gtk.Align.Center;
        play.Sensitive = !missing;
        transports[import.Id] = play;
        row.AddPrefix(play);
        var star = Icon("non-starred-symbolic", "", () => app.ChangeLibrary(() => app.UserLibrary.ToggleFavorite(recording)));
        star.Valign = Gtk.Align.Center;
        UpdateFavoriteButton(star, app.UserLibrary.IsFavorite(recording), import.Title);
        stars[import.Id] = (star, recording, import.Title);
        // Prefixes stack towards the start, so the star leads as it does in every other list.
        row.AddPrefix(star);
        Identify(row, import.Id);

        var length = Label(Text.Time(import.DurationMs), "dimmed");
        length.Valign = Gtk.Align.Center;
        length.SetDirection(Gtk.TextDirection.Ltr);
        row.AddSuffix(length);
        var size = Label(missing ? "" : DownloadText.Bytes(import.ByteCount), "dimmed");
        size.Valign = Gtk.Align.Center;
        size.WidthChars = 8;
        size.Xalign = 1;
        row.AddSuffix(size);

        var more = MenuButton(row, "view-more-symbolic", L.F("Actions for {0}", import.Title), (model, add) =>
        {
            var transport = Gio.Menu.New();
            if (!missing)
            {
                add(transport, L.T("Play"), Play);
                add(transport, L.T("Play Next"), () => app.NowPlaying.Enqueue(item, next: true));
                add(transport, L.T("Add to Queue"), () => app.NowPlaying.Enqueue(item, next: false));
            }
            model.AppendSection(null, transport);
            app.AppendLibrary(model, add, recording);
        });
        AccessibleName(more, more.TooltipText!);
        row.AddSuffix(more);
        Context(row, more);
        if (!missing)
        {
            row.Activatable = true;
            row.OnActivated += (_, _) => Play();
        }
        AccessibleName(row, missing ? $"{import.Title}, {L.T("Unavailable · file missing")}" : $"{import.Title}, {item.Reciter.DisplayName}");
        return row;
    }

    public void Dispose()
    {
        imports.Changed -= changed;
        imports.ProgressChanged -= progressChanged;
        app.NowPlaying.Changed -= playbackChanged;
    }
}

/// <summary>The importer's dialogs: paste a link and name the recording, agree to the tools, edit the names, delete.</summary>
internal static class ImportDialogs
{
    /// <summary>What the listener typed, which Back from the tools step brings back.</summary>
    private sealed record Draft(string Link = "", string Title = "", string Reciter = "", string? CollectionId = null);

    private static Gtk.Entry Field(Gtk.Box form, string title, string placeholder, string text)
    {
        var field = Vertical(4);
        var label = Label(title, "caption-heading");
        field.Append(label);
        var entry = Gtk.Entry.New();
        entry.PlaceholderText = placeholder;
        entry.Text_ = text;
        entry.ActivatesDefault = true;
        AccessibleName(entry, title);
        field.Append(entry);
        form.Append(field);
        return entry;
    }

    public static void Ask(RecordingActions app) => Ask(app, new Draft());

    /// <summary>Reads the link here, before any tool is installed or anything is sent.</summary>
    private static void Ask(RecordingActions app, Draft draft)
    {
        var imports = app.Imports;
        var dialog = Adw.AlertDialog.New(L.T("Import from YouTube"), ImportText.Intro);
        var form = Vertical(10);
        form.SetSizeRequest(360, -1);
        var link = Field(form, L.T("Link"), "https://youtu.be/…", draft.Link);
        // A link reads left to right in every language.
        link.SetDirection(Gtk.TextDirection.Ltr);
        // The entry's own text widget keeps the app's direction unless told, and would align right.
        link.GetFirstChild()?.SetDirection(Gtk.TextDirection.Ltr);
        var title = Field(form, L.T("Title"), L.T("Video title"), draft.Title);
        var reciter = Field(form, L.T("Reciter"), L.T("Optional"), draft.Reciter);

        var collections = app.UserLibrary.Collections;
        var list = List(false);
        // One click opens the picker, as it does in Preferences.
        list.ActivateOnSingleClick = true;
        var also = Adw.ComboRow.New();
        also.Title = L.T("Also add to");
        also.Model = Gtk.StringList.New([L.T("None"), .. collections.Select(c => c.Title)]);
        also.Selected = (uint)(Array.FindIndex(collections, c => c.Id == draft.CollectionId) + 1);
        list.Append(also);
        form.Append(list);

        var note = Label("", "caption", wrap: true);
        note.Visible = false;
        form.Append(note);
        var show = Gtk.Button.NewWithLabel(L.T("Show Recording"));
        show.Halign = Gtk.Align.Start;
        show.Visible = false;
        form.Append(show);
        if (ImportText.Replaces(imports) is { } replaces) form.Append(Label(replaces, "caption", wrap: true));
        var permission = Label(L.T("Only import recordings you have permission to download."), "caption", wrap: true);
        permission.AddCssClass("dimmed");
        form.Append(permission);

        dialog.ExtraChild = form;
        dialog.AddResponse("cancel", L.T("Cancel"));
        dialog.AddResponse("import", imports.ToolsInstalled ? L.T("Import M4A") : L.T("Continue"));
        dialog.SetResponseAppearance("import", Adw.ResponseAppearance.Suggested);
        dialog.DefaultResponse = "import";
        dialog.CloseResponse = "cancel";

        var weakDialog = new WeakReference<Adw.AlertDialog>(dialog);
        void Validate(string typed)
        {
            if (!weakDialog.TryGetTarget(out var target)) return;
            var text = typed.Trim();
            var parsed = Imports.Link(text);
            var duplicate = parsed.VideoId is { } id && imports.Existing(id) != null;
            var problem = text.Length == 0 ? null
                : duplicate ? L.T("Already in Imports. Same video, so nothing is copied.")
                : ImportText.Problem(parsed);
            UpdateLabel(note, problem ?? "");
            note.Visible = problem != null;
            show.Visible = duplicate;
            target.SetResponseEnabled("import", parsed.Kind == ImportLinkKind.Video && !duplicate && imports.Job?.IsRunning != true);
        }
        link.OnChanged += (sender, _) => Validate(sender.Text_ ?? "");
        show.OnClicked += (_, _) =>
        {
            if (weakDialog.TryGetTarget(out var target)) target.Close();
            if (Imports.Link((link.Text_ ?? "").Trim()).VideoId is { } id && imports.Existing(id) is { } existing) app.ShowImport(existing);
        };
        Validate(draft.Link);

        dialog.OnResponse += (_, args) =>
        {
            if (args.Response != "import") return;
            var typed = new Draft(link.Text_ ?? "", title.Text_ ?? "", reciter.Text_ ?? "",
                also.Selected > 0 && also.Selected <= collections.Length ? collections[also.Selected - 1].Id : null);
            if (Imports.Link(typed.Link) is not { Kind: ImportLinkKind.Video, VideoId: { } id }) return;
            var request = new ImportRequest { VideoId = id, Title = typed.Title, Reciter = typed.Reciter, CollectionId = typed.CollectionId };
            if (imports.ToolsInstalled) Start(app, request);
            // Back keeps what was typed.
            else ConfirmTools(app, () => Start(app, request), L.T("Back"), () => Ask(app, typed));
        };
        dialog.Present(app.Window);
        link.GrabFocus();
    }

    private static Adw.ActionRow Value(string title, string value)
    {
        var row = Row(title);
        var label = Label(value, "dimmed");
        label.Valign = Gtk.Align.Center;
        row.AddSuffix(label);
        return row;
    }

    /// <summary>Brings a missing file back, asking about the tools first when they are gone.</summary>
    public static void Reimport(RecordingActions app, ImportEntry import)
    {
        if (app.Imports.ToolsInstalled) app.Imports.Reimport(import);
        else ConfirmTools(app, () => app.Imports.Reimport(import), L.T("Cancel"));
    }

    /// <summary>The first import only: what the tools download, asked before the link goes anywhere.</summary>
    private static void ConfirmTools(RecordingActions app, Action install, string close, Action? closed = null)
    {
        var dialog = Adw.AlertDialog.New(L.T("Install import tools?"),
            L.T("First import only. They are kept apart from your recordings and can be removed in Settings."));
        var box = Vertical(10);
        box.SetSizeRequest(360, -1);
        var list = List(false);
        list.Append(Value(L.T("Import tools"), DownloadText.Bytes(Imports.ToolsDownloadBytes)));
        list.Append(Value(L.T("This recording"), L.T("Known after download")));
        if (app.Downloads.FreeBytes is { } free) list.Append(Value(ImportText.FreeLabel, DownloadText.Bytes(free)));
        box.Append(list);
        var note = Label(L.T("Your link is not sent until you choose Install & Import."), "caption", wrap: true);
        note.AddCssClass("dimmed");
        box.Append(note);
        dialog.ExtraChild = box;
        dialog.AddResponse("back", close);
        dialog.AddResponse("install", L.T("Install & Import"));
        dialog.SetResponseAppearance("install", Adw.ResponseAppearance.Suggested);
        dialog.DefaultResponse = "install";
        dialog.CloseResponse = "back";
        dialog.OnResponse += (_, args) =>
        {
            if (args.Response == "install") install();
            else closed?.Invoke();
        };
        dialog.Present(app.Window);
    }

    private static void Start(RecordingActions app, ImportRequest request)
    {
        app.Imports.Start(request);
        app.OpenDestination(AppRouter.Imports);
    }

    /// <summary>An import's own names. Its file, length and source never change here.</summary>
    public static void Edit(RecordingActions app, ImportEntry import)
    {
        var dialog = Adw.AlertDialog.New(L.T("Edit Details"), "");
        var form = Vertical(10);
        form.SetSizeRequest(320, -1);
        var title = Field(form, L.T("Title"), "", import.Title);
        var reciter = Field(form, L.T("Reciter"), L.T("Optional"), import.Reciter ?? "");
        dialog.ExtraChild = form;
        dialog.AddResponse("cancel", L.T("Cancel"));
        dialog.AddResponse("save", L.T("Save"));
        dialog.SetResponseAppearance("save", Adw.ResponseAppearance.Suggested);
        dialog.DefaultResponse = "save";
        dialog.CloseResponse = "cancel";
        var weakDialog = new WeakReference<Adw.AlertDialog>(dialog);
        title.OnChanged += (sender, _) =>
        {
            if (weakDialog.TryGetTarget(out var target)) target.SetResponseEnabled("save", (sender.Text_ ?? "").Trim().Length > 0);
        };
        dialog.OnResponse += (_, args) =>
        {
            if (args.Response == "save") app.Imports.Update(import, title.Text_ ?? "", reciter.Text_ ?? "");
        };
        dialog.Present(app.Window);
        title.GrabFocus();
    }

    /// <summary>Says what goes with the file: every collection, History and the queue that hold it.</summary>
    public static void ConfirmDelete(RecordingActions app, ImportEntry import)
    {
        var key = QueueItem.Imported(import).Recording.Key;
        var references = app.UserLibrary.Collections.Where(c => c.Items.Any(i => i.Recording.Key == key)).Select(c => c.Title).ToList();
        if (app.History.Sessions.Any(s => s.Recording.Key == key)) references.Add(L.T("History"));
        if (app.NowPlaying.Holds(import)) references.Add(L.T("Queue"));
        var dialog = Adw.AlertDialog.New(ImportText.DeleteQuestion(import), ImportText.DeleteMessage(app.Imports, import, references));
        dialog.AddResponse("cancel", L.T("Cancel"));
        dialog.AddResponse("confirm", L.T("Delete Recording"));
        dialog.SetResponseAppearance("confirm", Adw.ResponseAppearance.Destructive);
        dialog.DefaultResponse = dialog.CloseResponse = "cancel";
        dialog.OnResponse += (_, args) => { if (args.Response == "confirm") app.Imports.Delete(import); };
        dialog.Present(app.Window);
    }
}
