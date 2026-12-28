using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

internal sealed record CollectionRowItem(
    string CollectionId,
    bool Reorderable,
    SavedTrack Item,
    int DisplayRowIndex,
    QueueItem? Track,
    QueueItem[] Queue,
    int PlayableIndex,
    string? AddedText,
    bool IsFirst,
    bool IsLast);

/// <summary>A saved surah as a row: in the virtualized Collection list, which pools them, and in Home’s Favorites.</summary>
internal sealed class CollectionRow
{
    private sealed class RowState
    {
        public required WeakReference<RecordingActions> App;
        public CollectionRowItem? Item;
    }

    private readonly RowState state;
    private readonly Gtk.Image grip;
    private readonly Gtk.Button favorite;
    private readonly Gtk.Label numberTile;
    private readonly Gtk.Button playButton;
    private readonly LinkOrLabel titleLink;
    private readonly SecondaryNameView secondaryName;
    private readonly LinkOrLabel reciterLink;
    private readonly Gtk.Label riwayahLabel;
    private readonly LinkOrLabel recordingLink;
    private readonly Gtk.Label ayatLabel;
    private readonly Gtk.Label addedLabel;
    private readonly Gtk.MenuButton menu;
    private readonly DownloadBadge download;

    public Gtk.Box Root { get; }
    public Gtk.Label DurationLabel { get; }
    public QueueItem? Track => state.Item?.Track;

    public CollectionRow(RecordingActions actions, CollectionColumns columns, Action<int>? select = null)
    {
        state = new RowState { App = new WeakReference<RecordingActions>(actions) };
        var rowState = state;
        Root = Vertical(0);
        Root.AddCssClass("tilawa-boxed-row");

        var line = Pad(Horizontal(6), 4, 7);
        grip = Gtk.Image.NewFromIconName("list-drag-handle-symbolic");
        grip.TooltipText = L.T("Drag to reorder");
        grip.AddCssClass("dimmed");
        line.Append(grip);

        favorite = Icon("non-starred-symbolic", "", () =>
        {
            if (rowState.Item is { } item && rowState.App.TryGetTarget(out var app))
                app.ChangeLibrary(() => app.UserLibrary.ToggleFavorite(item.Item.Recording));
        });
        line.Append(favorite);

        numberTile = NumberTile(1);
        playButton = Icon("media-playback-start-symbolic", "", () =>
        {
            if (rowState.Item is not { } item || !rowState.App.TryGetTarget(out var app)) return;
            if (app.NowPlaying.IsCurrent(item.Item.Recording)) app.NowPlaying.Toggle();
            else if (item.PlayableIndex >= 0) app.NowPlaying.Play(item.Queue, item.PlayableIndex);
        });
        playButton.Valign = Gtk.Align.Fill;
        var transport = Gtk.Overlay.New();
        transport.AddCssClass("tilawa-profile-transport");
        transport.Valign = Gtk.Align.Center;
        transport.Child = numberTile;
        transport.AddOverlay(PlayingBars());
        transport.AddOverlay(playButton);
        line.Append(transport);

        var names = Vertical(1);
        names.Hexpand = true;
        names.Valign = Gtk.Align.Center;
        var titleRow = Horizontal(6);
        titleLink = new LinkOrLabel("heading", "tilawa-row-title");
        titleRow.Append(titleLink.Root);
        secondaryName = new SecondaryNameView();
        titleRow.Append(secondaryName.Widget);
        names.Append(titleRow);
        columns.Surah.AddWidget(names);
        line.Append(names);

        var reciterCell = Horizontal(0);
        reciterCell.Valign = Gtk.Align.Center;
        reciterLink = new LinkOrLabel("dimmed");
        reciterCell.Append(reciterLink.Root);
        columns.Reciter.AddWidget(reciterCell);
        line.Append(reciterCell);

        riwayahLabel = Label("", "dimmed");
        riwayahLabel.Valign = Gtk.Align.Center;
        columns.Riwayah.AddWidget(riwayahLabel);
        line.Append(riwayahLabel);

        var recCell = Horizontal(0);
        recCell.Valign = Gtk.Align.Center;
        recordingLink = new LinkOrLabel("dimmed");
        recCell.Append(recordingLink.Root);
        columns.Recording.AddWidget(recCell);
        line.Append(recCell);

        ayatLabel = Label("", "dimmed");
        ayatLabel.Xalign = 1;
        ayatLabel.Ellipsize = Pango.EllipsizeMode.None;
        ayatLabel.Valign = Gtk.Align.Center;
        columns.Ayat.AddWidget(ayatLabel);
        line.Append(ayatLabel);

        DurationLabel = Label("", "tilawa-duration");
        DurationLabel.Xalign = 1;
        DurationLabel.Ellipsize = Pango.EllipsizeMode.None;
        DurationLabel.Valign = Gtk.Align.Center;
        columns.Time.AddWidget(DurationLabel);
        line.Append(DurationLabel);

        addedLabel = Label("", "dimmed");
        addedLabel.Xalign = 1;
        addedLabel.Ellipsize = Pango.EllipsizeMode.None;
        addedLabel.MarginStart = 6;
        addedLabel.Valign = Gtk.Align.Center;
        columns.Added?.AddWidget(addedLabel);
        line.Append(addedLabel);

        download = new DownloadBadge(actions);
        line.Append(download.Widget);

        menu = MenuButton(Root, "view-more-symbolic", "", (model, add) =>
        {
            if (rowState.Item is not { } item || !rowState.App.TryGetTarget(out var app)) return;
            var recording = item.Item.Recording;
            var transportMenu = Gio.Menu.New();
            if (item.PlayableIndex >= 0)
                add(transportMenu, L.T("Play"), () => app.NowPlaying.Play(item.Queue, item.PlayableIndex));
            if ((item.Track ?? app.Catalog.Resolve(recording)) is { } playable)
            {
                add(transportMenu, L.T("Play Next"), () => app.NowPlaying.Enqueue(playable, next: true));
                add(transportMenu, L.T("Add to Queue"), () => app.NowPlaying.Enqueue(playable, next: false));
            }
            model.AppendSection(null, transportMenu);
            app.AppendLinks(model, add, recording);
            app.AppendLibrary(model, add, recording);

            var context = Gio.Menu.New();
            if (app.UserLibrary.Collections.FirstOrDefault(c => c.Id == item.CollectionId) is { } latest)
            {
                var fullOrder = (latest.IsFavorites ? latest.Items.Reverse() : latest.Items).ToArray();
                var displayIndex = Array.FindIndex(fullOrder, i => i.Recording.Key == recording.Key);
                if (displayIndex > 0)
                    add(context, L.T("Move Up"), () => Move(app, item.CollectionId, recording, fullOrder[displayIndex - 1].Recording));
                if (displayIndex >= 0 && displayIndex < fullOrder.Length - 1)
                    add(context, L.T("Move Down"), () => Move(app, item.CollectionId, recording, fullOrder[displayIndex + 1].Recording));
            }
            add(context, L.T("Remove from Collection"), () => app.ChangeLibrary(() => app.UserLibrary.RemoveFromCollection(item.CollectionId, recording)));
            model.AppendSection(null, context);
        });
        line.Append(menu);
        Context(Root, menu);

        DragItem(Root, "collection-items",
            () => rowState.Item is { Reorderable: true } d ? CollectionDragKey(d.CollectionId, d.Item.Recording) : null,
            (source, _) =>
            {
                if (rowState.Item is not { Reorderable: true } target || !rowState.App.TryGetTarget(out var app)) return;
                var prefix = target.CollectionId + ":";
                if (!source.StartsWith(prefix, StringComparison.Ordinal)) return;
                var itemKey = source[prefix.Length..];
                var latest = app.UserLibrary.Collections.FirstOrDefault(c => c.Id == target.CollectionId);
                var from = latest?.Items.FirstOrDefault(i => RecordingDragKey(i.Recording) == itemKey);
                if (from != null) Move(app, target.CollectionId, from.Recording, target.Item.Recording);
            },
            () =>
            {
                if (rowState.Item is { } item) select?.Invoke(item.DisplayRowIndex);
            });

        Root.Append(line);
    }

    private static void Move(RecordingActions app, string collectionId, Recording from, Recording to) =>
        app.ChangeLibrary(() => app.UserLibrary.MoveRecordingItem(collectionId, from, to));

    private static string RecordingDragKey(Recording recording) =>
        $"{recording.Edition.Provider}/{recording.Edition.Id}/{recording.ChapterId}";

    private static string CollectionDragKey(string collectionId, Recording recording) =>
        $"{collectionId}:{RecordingDragKey(recording)}";

    private Gtk.ListItem? boundItem;

    public void Update(CollectionRowItem[] rows)
    {
        if (boundItem == null || state.Item is not { } old || old.DisplayRowIndex >= rows.Length) return;
        var row = rows[old.DisplayRowIndex];
        if (row == (old with { Queue = row.Queue, PlayableIndex = row.PlayableIndex }))
        {
            state.Item = row;
            RefreshFavorite();
            return;
        }
        Bind(row, boundItem);
    }

    /// <summary>Home's rows have no <paramref name="container"/>; they sit in a plain box.</summary>
    public void Bind(CollectionRowItem item, Gtk.ListItem? container)
    {
        boundItem = container;
        if (container != null) container.Activatable = item.Track != null;
        state.Item = item;
        if (!state.App.TryGetTarget(out var app)) return;

        if (item.IsFirst) Root.AddCssClass("first");
        else Root.RemoveCssClass("first");
        if (item.IsLast) Root.AddCssClass("last");
        else Root.RemoveCssClass("last");
        if (item.Track != null) Root.AddCssClass("tilawa-profile-surah");
        else Root.RemoveCssClass("tilawa-profile-surah");

        if (grip.Visible != item.Reorderable) grip.Visible = item.Reorderable;
        var recording = item.Item.Recording;
        var chapter = app.Catalog.Chapter(recording.ChapterId);
        var name = app.ChapterName(recording);
        var metadata = item.AddedText ?? "";
        var description = metadata.Length == 0 ? name : $"{name}, {metadata}";
        AccessibleName(Root, item.Track == null ? $"{description}, {app.Availability(recording)}" : description);

        playButton.Sensitive = item.Track != null;
        SetTileText(numberTile, RecordingActions.TileText(recording.ChapterId));

        var editionAction = app.Catalog.Edition(recording.Edition) != null
            ? () =>
            {
                if (state.App.TryGetTarget(out var a) && state.Item is { } current)
                    a.OpenRecording(current.Item.Recording.Edition, current.Item.Recording.ChapterId);
            }
        : (Action?)null;
        titleLink.Bind(name, editionAction);
        var widthChars = Math.Min(name.Length, 10);
        titleLink.LinkLabel.WidthChars = widthChars;
        titleLink.FallbackLabel.WidthChars = widthChars;
        secondaryName.Bind(chapter?.SecondaryName);

        var reciterInfo = app.Catalog.Reciter(recording.Reciter);
        var reciterAction = reciterInfo != null
            ? () =>
            {
                if (state.App.TryGetTarget(out var a) && state.Item is { } current)
                    a.OpenReciter(current.Item.Recording.Reciter);
            }
        : (Action?)null;
        reciterLink.Bind(app.ReciterName(recording), reciterAction);
        UpdateLabel(riwayahLabel, app.Catalog.RiwayahShortName(recording));

        var hasPlayable = item.Track != null;
        recordingLink.Bind(hasPlayable ? app.RecordingName(recording) : app.Availability(recording),
            hasPlayable ? editionAction : null);

        UpdateLabel(ayatLabel, chapter != null ? L.N(chapter.Ayahs, "{0} āyah", "{0} āyāt") : "");

        UpdateLabel(DurationLabel, item.Track is { } track ? app.Lengths.Time(track) : "");

        if (addedLabel.Visible != (item.AddedText != null)) addedLabel.Visible = item.AddedText != null;
        if (item.AddedText != null) UpdateLabel(addedLabel, item.AddedText);

        menu.TooltipText = L.F("Actions for {0}", name);
        // A collection can hold one surah from several recordings.
        var subject = RecordingActions.IsImport(recording) ? name : $"{name}, {app.Subject(recording)}";
        AccessibleName(menu, L.F("Actions for {0}", subject));
        download.Bind(recording, subject);

        RefreshFavorite();
        RefreshPlayback();
    }

    public void Unbind()
    {
        boundItem = null;
        state.Item = null;
        download.Unbind();
    }

    public void RefreshFavorite()
    {
        if (state.Item is not { } item || !state.App.TryGetTarget(out var app)) return;
        UpdateFavoriteButton(favorite, app.UserLibrary.IsFavorite(item.Item.Recording), app.ChapterName(item.Item.Recording));
    }

    public void RefreshPlayback()
    {
        if (state.Item is not { } item || !state.App.TryGetTarget(out var app)) return;
        var current = app.NowPlaying.IsCurrent(item.Item.Recording);
        var marked = Root.HasCssClass("tilawa-now-playing");
        if (current && !marked) Root.AddCssClass("tilawa-now-playing");
        else if (!current && marked) Root.RemoveCssClass("tilawa-now-playing");
        SetTransport(playButton, current && app.NowPlaying.Player.WantsPlayback, app.ChapterName(item.Item.Recording));
    }
}
