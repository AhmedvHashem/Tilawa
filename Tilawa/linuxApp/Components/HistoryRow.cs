using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

internal sealed record HistoryRowItem(
    Session Session,
    QueueItem? Track,
    string? GroupHeading,
    bool IsFirstGroup,
    bool IsFirstInGroup,
    bool IsLastInGroup);

/// <summary>A History session as a row: in the virtualized History list, which pools them, and on Home.</summary>
internal sealed class HistoryRow
{
    private sealed class RowState
    {
        public required WeakReference<RecordingActions> App;
        public HistoryRowItem? Item;
    }

    private readonly RowState state;
    private readonly Gtk.Label groupHeading;
    private readonly Gtk.Box cardBox;
    private readonly Gtk.Button favorite;
    private readonly Gtk.Label numberTile;
    private readonly Gtk.Button playButton;
    private readonly LinkOrLabel titleLink;
    private readonly SecondaryNameView secondaryName;
    private readonly LinkOrLabel reciterLink;
    private readonly Gtk.Label riwayahLabel;
    private readonly Gtk.Label riwayahDot = Label("·", "dimmed");
    private readonly Gtk.Label editionDot = Label("·", "dimmed");
    private readonly LinkOrLabel editionLink;
    private readonly Gtk.Label progressTime;
    private readonly Gtk.ProgressBar progressBar;
    private readonly Gtk.Label availabilityLabel;
    private readonly Gtk.Label detailLabel;
    private readonly Gtk.Button removeButton;
    private readonly Gtk.MenuButton menu;

    public Gtk.Box Root { get; } = Vertical(0);

    public HistoryRow(RecordingActions actions)
    {
        state = new RowState { App = new WeakReference<RecordingActions>(actions) };
        var rowState = state;

        groupHeading = Label("", "heading");
        groupHeading.MarginBottom = 8;
        Root.Append(groupHeading);

        cardBox = Vertical(0);
        cardBox.AddCssClass("tilawa-boxed-row");
        var line = Pad(Horizontal(8), 4, 7);

        favorite = Icon("non-starred-symbolic", "", () =>
        {
            if (rowState.Item is { } item && rowState.App.TryGetTarget(out var app))
                app.ChangeLibrary(() => app.UserLibrary.ToggleFavorite(item.Session.Recording));
        });
        line.Append(favorite);

        numberTile = NumberTile(1);
        playButton = Icon("media-playback-start-symbolic", "", () =>
        {
            if (rowState.Item is not { } item || !rowState.App.TryGetTarget(out var app)) return;
            if (app.NowPlaying.IsCurrent(item.Session.Recording)) app.NowPlaying.Toggle();
            else if (item.Track is { } track) app.Resume(track, item.Session);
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

        var credits = Horizontal(4);
        reciterLink = new LinkOrLabel("dimmed");
        credits.Append(reciterLink.Root);
        credits.Append(riwayahDot);
        riwayahLabel = Label("", "dimmed");
        credits.Append(riwayahLabel);
        credits.Append(editionDot);
        editionLink = new LinkOrLabel("heading");
        credits.Append(editionLink.Root);
        names.Append(credits);
        line.Append(names);

        var progress = Vertical(3);
        progress.Valign = Gtk.Align.Center;
        progressTime = Label("");
        progressTime.SetDirection(Gtk.TextDirection.Ltr);
        progressTime.Halign = Gtk.Align.Center;
        progress.Append(progressTime);
        progressBar = Gtk.ProgressBar.New();
        progressBar.SetDirection(Gtk.TextDirection.Ltr);
        progress.Append(progressBar);
        line.Append(progress);

        var data = Vertical(2);
        data.Valign = Gtk.Align.Center;
        availabilityLabel = Label("", "dimmed");
        data.Append(availabilityLabel);
        detailLabel = Label("", "dimmed");
        detailLabel.MaxWidthChars = 24;
        data.Append(detailLabel);
        line.Append(data);

        removeButton = Icon("window-close-symbolic", "", () =>
        {
            if (rowState.Item is { } item && rowState.App.TryGetTarget(out var app))
                app.ChangeLibrary(() => app.History.RemoveSession(item.Session.Recording));
        });
        line.Append(removeButton);

        menu = MenuButton(cardBox, "view-more-symbolic", "", (model, add) =>
        {
            if (rowState.Item is not { } item || !rowState.App.TryGetTarget(out var app)) return;
            var recording = item.Session.Recording;
            var transportMenu = Gio.Menu.New();
            if (item.Track is { } track)
            {
                add(transportMenu, L.T("Play"), () => app.Resume(track, item.Session));
                add(transportMenu, L.T("Play Next"), () => app.NowPlaying.Enqueue(track, next: true));
                add(transportMenu, L.T("Add to Queue"), () => app.NowPlaying.Enqueue(track, next: false));
            }
            model.AppendSection(null, transportMenu);
            app.AppendLinks(model, add, recording);
            app.AppendLibrary(model, add, recording);

            var context = Gio.Menu.New();
            add(context, L.T("Remove from History"), () => app.ChangeLibrary(() => app.History.RemoveSession(recording)));
            model.AppendSection(null, context);
        });
        line.Append(menu);
        Context(cardBox, menu);
        cardBox.Append(line);
        Root.Append(cardBox);
    }

    public void Bind(HistoryRowItem item)
    {
        state.Item = item;
        if (!state.App.TryGetTarget(out var app)) return;

        var hasHeading = item.GroupHeading != null;
        if (groupHeading.Visible != hasHeading) groupHeading.Visible = hasHeading;
        if (hasHeading)
        {
            groupHeading.MarginTop = item.IsFirstGroup ? 0 : 12;
            UpdateLabel(groupHeading, item.GroupHeading!);
        }

        if (item.IsFirstInGroup) cardBox.AddCssClass("first");
        else cardBox.RemoveCssClass("first");
        if (item.IsLastInGroup) cardBox.AddCssClass("last");
        else cardBox.RemoveCssClass("last");
        if (item.Track != null) cardBox.AddCssClass("tilawa-profile-surah");
        else cardBox.RemoveCssClass("tilawa-profile-surah");

        var session = item.Session;
        var recording = session.Recording;
        var chapter = app.Catalog.Chapter(recording.ChapterId);
        var name = app.ChapterName(recording);
        var metadata = Text.ContextualTime(session.PlayedAt);
        var position = $"{Text.Time(session.Position)} / {Text.Time(session.Duration)}";
        var description = $"{name}, {position}, {metadata}";
        AccessibleName(cardBox, item.Track == null ? $"{description}, {app.Availability(recording)}" : description);

        playButton.Sensitive = item.Track != null;
        SetTileText(numberTile, RecordingActions.TileText(recording.ChapterId));

        var editionAction = app.Catalog.Edition(recording.Edition) != null
            ? () =>
            {
                if (state.App.TryGetTarget(out var a) && state.Item is { } current)
                    a.OpenRecording(current.Session.Recording.Edition, current.Session.Recording.ChapterId);
            }
        : (Action?)null;
        titleLink.Bind(name, editionAction);
        secondaryName.Bind(chapter?.SecondaryName);

        var reciterInfo = app.Catalog.Reciter(recording.Reciter);
        var reciterAction = reciterInfo != null
            ? () =>
            {
                if (state.App.TryGetTarget(out var a) && state.Item is { } current)
                    a.OpenReciter(current.Session.Recording.Reciter);
            }
        : (Action?)null;
        var reciterName = app.ReciterName(recording);
        var riwayah = app.Catalog.RiwayahShortName(recording);
        reciterLink.Bind(reciterName, reciterAction);
        UpdateLabel(riwayahLabel, riwayah);
        // An import has no riwayah and may have no reciter: no dot stands beside an empty name.
        riwayahDot.Visible = riwayahLabel.Visible = riwayah.Length > 0;
        editionDot.Visible = reciterName.Length > 0 || riwayah.Length > 0;
        editionLink.Bind(app.RecordingName(recording), editionAction);

        UpdateLabel(progressTime, position);
        progressBar.Fraction = session.Duration > 0 ? Math.Clamp((double)session.Position / session.Duration, 0, 1) : 0;
        AccessibleName(progressBar, $"{name}, {position}");

        var unavailable = item.Track == null;
        if (availabilityLabel.Visible != unavailable) availabilityLabel.Visible = unavailable;
        if (unavailable) UpdateLabel(availabilityLabel, app.Availability(recording));
        UpdateLabel(detailLabel, metadata);
        detailLabel.TooltipText = metadata;

        var removeTip = L.F("Remove {0} from History", name);
        removeButton.TooltipText = removeTip;
        AccessibleName(removeButton, removeTip);

        menu.TooltipText = L.F("Actions for {0}", name);
        AccessibleName(menu, menu.TooltipText);

        RefreshFavorite();
        RefreshPlayback();
    }

    public void Unbind()
    {
        state.Item = null;
    }

    public void RefreshFavorite()
    {
        if (state.Item is not { } item || !state.App.TryGetTarget(out var app)) return;
        UpdateFavoriteButton(favorite, app.UserLibrary.IsFavorite(item.Session.Recording), app.ChapterName(item.Session.Recording));
    }

    public void RefreshPlayback()
    {
        if (state.Item is not { } item || !state.App.TryGetTarget(out var app)) return;
        var current = app.NowPlaying.IsCurrent(item.Session.Recording);
        var marked = cardBox.HasCssClass("tilawa-now-playing");
        if (current && !marked) cardBox.AddCssClass("tilawa-now-playing");
        else if (!current && marked) cardBox.RemoveCssClass("tilawa-now-playing");
        SetTransport(playButton, current && app.NowPlaying.Player.WantsPlayback, app.ChapterName(item.Session.Recording));
    }
}
