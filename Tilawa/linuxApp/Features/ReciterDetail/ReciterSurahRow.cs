using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

/// <summary>A surah row on a reciter page, which pools them across pages, and in Downloads. It holds the app's actions weakly.</summary>
internal sealed class ReciterSurahRow
{
    private sealed class RowState
    {
        public required WeakReference<RecordingActions> App;
        public QueueItem? Track;
        public QueueItem[] Queue = [];
        public int QueueIndex;
    }

    private readonly RowState state;
    private readonly Gtk.Button favorite;
    private readonly Gtk.Label numberTile;
    private readonly Gtk.Button playButton;
    private readonly Gtk.Label titleLabel;
    private readonly SecondaryNameView secondaryName;
    private readonly Gtk.Label ayatLabel;
    private readonly Gtk.MenuButton menu;
    private readonly DownloadBadge download;

    public Gtk.Box Root { get; }
    public Gtk.Label DurationLabel { get; }
    public QueueItem? Track => state.Track;

    public ReciterSurahRow(RecordingActions actions)
    {
        state = new RowState { App = new WeakReference<RecordingActions>(actions) };
        var rowState = state;
        Root = Vertical(0);
        Root.AddCssClass("tilawa-boxed-row");
        Root.AddCssClass("tilawa-profile-surah");

        var line = Pad(Horizontal(8), 4, 7);
        favorite = Icon("non-starred-symbolic", "", () =>
        {
            if (rowState.Track is { } track && rowState.App.TryGetTarget(out var app))
                app.ChangeLibrary(() => app.UserLibrary.ToggleFavorite(track.Recording));
        });
        line.Append(favorite);

        numberTile = NumberTile(1);
        playButton = Icon("media-playback-start-symbolic", "", () =>
        {
            if (rowState.Track is not { } track || !rowState.App.TryGetTarget(out var app)) return;
            if (app.NowPlaying.IsCurrent(track.Recording)) app.NowPlaying.Toggle();
            else app.NowPlaying.Play(rowState.Queue, rowState.QueueIndex);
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
        titleLabel = Label("", "heading");
        titleLabel.AddCssClass("tilawa-row-title");
        titleRow.Append(titleLabel);
        secondaryName = new SecondaryNameView();
        titleRow.Append(secondaryName.Widget);
        names.Append(titleRow);
        line.Append(names);

        ayatLabel = Label("", "dimmed");
        ayatLabel.Xalign = 1;
        ayatLabel.Valign = Gtk.Align.Center;
        line.Append(ayatLabel);

        DurationLabel = Label("", "tilawa-duration");
        DurationLabel.Xalign = 1;
        DurationLabel.Ellipsize = Pango.EllipsizeMode.None;
        line.Append(DurationLabel);

        download = new DownloadBadge(actions);
        line.Append(download.Widget);

        menu = MenuButton(Root, "view-more-symbolic", "", (model, item) =>
        {
            if (rowState.Track is not { } track || !rowState.App.TryGetTarget(out var app)) return;
            var recording = track.Recording;
            var queue = rowState.Queue;
            var queueIndex = rowState.QueueIndex;
            var transportMenu = Gio.Menu.New();
            item(transportMenu, L.T("Play"), () => app.NowPlaying.Play(queue, queueIndex));
            item(transportMenu, L.T("Play Next"), () => app.NowPlaying.Enqueue(track, next: true));
            item(transportMenu, L.T("Add to Queue"), () => app.NowPlaying.Enqueue(track, next: false));
            model.AppendSection(null, transportMenu);
            app.AppendLinks(model, item, recording);
            app.AppendLibrary(model, item, recording);
        });
        line.Append(menu);
        Context(Root, menu);
        Root.Append(line);
    }

    /// <param name="size">What the saved file takes, for Downloads.</param>
    public void Bind(QueueItem track, QueueItem[] queue, int queueIndex, bool isFirst, bool isLast, string? size = null)
    {
        state.Track = track;
        state.Queue = queue;
        state.QueueIndex = queueIndex;
        if (!state.App.TryGetTarget(out var app)) return;

        if (isFirst) Root.AddCssClass("first");
        else Root.RemoveCssClass("first");
        if (isLast) Root.AddCssClass("last");
        else Root.RemoveCssClass("last");

        var name = track.Chapter.DisplayName;
        var ayahs = L.N(track.Chapter.Ayahs, "{0} āyah", "{0} āyāt");
        AccessibleName(Root, $"{name}, {ayahs}");
        SetTileText(numberTile, L.Number(track.Chapter.Id));
        UpdateLabel(titleLabel, name);
        secondaryName.Bind(track.Chapter.SecondaryName);
        UpdateLabel(ayatLabel, size == null ? ayahs : $"{ayahs} · {size}");
        menu.TooltipText = L.F("Actions for {0}", name);
        AccessibleName(menu, menu.TooltipText);
        UpdateLabel(DurationLabel, app.Lengths.Time(track));
        download.Bind(track.Recording, name);

        RefreshFavorite();
        RefreshPlayback();
    }

    public void Unbind()
    {
        state.Track = null;
        download.Unbind();
        state.Queue = [];
        state.QueueIndex = 0;
    }

    public void RefreshFavorite()
    {
        if (state.Track is not { } track || !state.App.TryGetTarget(out var app)) return;
        UpdateFavoriteButton(favorite, app.UserLibrary.IsFavorite(track.Recording), track.Chapter.DisplayName);
    }

    public void RefreshPlayback()
    {
        if (state.Track is not { } track || !state.App.TryGetTarget(out var app)) return;
        var current = app.NowPlaying.IsCurrent(track.Recording);
        var marked = Root.HasCssClass("tilawa-now-playing");
        if (current && !marked) Root.AddCssClass("tilawa-now-playing");
        else if (!current && marked) Root.RemoveCssClass("tilawa-now-playing");
        SetTransport(playButton, current && app.NowPlaying.Player.WantsPlayback, track.Chapter.DisplayName);
    }
}
