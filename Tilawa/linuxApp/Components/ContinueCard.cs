using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

/// <summary>Continue Listening, on History and Home. Each page has its own card and updates its clock while it shows.</summary>
internal sealed class ContinueCard(RecordingActions app)
{
    private Gtk.Label? position;
    private Gtk.Button? resume;

    public Gtk.Box Root { get; } = Vertical();

    /// <summary>The surah to continue: the one in the player, or with the player empty, the newest unfinished session.</summary>
    public static (Recording? Continuing, Session? Unfinished) Target(RecordingActions app)
    {
        var current = app.NowPlaying.Current?.Item.Recording;
        var unfinished = current == null ? app.History.Sessions.FirstOrDefault(s =>
            app.Catalog.Resolve(s.Recording) is { } track && app.History.ResumePosition(s, track) > 0) : null;
        return (current ?? unfinished?.Recording, unfinished);
    }

    public void Show(Recording recording, Session? session)
    {
        Clear();
        Root.Spacing = 9;
        Root.Append(Label(L.T("Continue Listening"), "title-3"));
        var card = Horizontal(12);
        card.AddCssClass("card");
        var content = Pad(Horizontal(12), 14, 14);
        content.Hexpand = true;
        var details = Vertical(4);
        details.Hexpand = true;
        var titleRow = Horizontal(10);
        var names = Horizontal(6);
        names.Hexpand = true;
        names.Valign = Gtk.Align.Center;
        var title = app.EditionLink(recording, app.ChapterName(recording));
        title.AddCssClass("tilawa-row-title");
        names.Append(title);
        var arabic = new SecondaryNameView();
        arabic.Bind(app.Catalog.Chapter(recording.ChapterId)?.SecondaryName);
        names.Append(arabic.Widget);
        titleRow.Append(names);
        var track = app.Catalog.Resolve(recording);
        if (track?.Edition.Timed == true)
        {
            var sync = Label(L.T("Verse Sync"), "tilawa-sync-tag");
            sync.Valign = Gtk.Align.Center;
            titleRow.Append(sync);
        }
        details.Append(titleRow);
        var credits = Horizontal(4);
        credits.Append(app.ReciterLink(recording));
        credits.Append(Label($"· {app.Catalog.RiwayahShortName(recording)} ·", "dimmed"));
        credits.Append(app.EditionLink(recording, app.Catalog.StyleName(recording)));
        details.Append(credits);
        var stoppedAt = Label("", "dimmed", wrap: true);
        details.Append(stoppedAt);
        var weakApp = new WeakReference<RecordingActions>(app);
        Action? play = track == null ? null : () =>
        {
            if (!weakApp.TryGetTarget(out var a)) return;
            if (a.NowPlaying.IsCurrent(recording)) a.NowPlaying.Play();
            else if (session != null) a.Resume(track, session);
            else
            {
                var queue = a.Catalog.Queue(track.Edition);
                var index = Array.FindIndex(queue, i => i.Chapter.Id == track.Chapter.Id);
                if (index >= 0) a.NowPlaying.Play(queue, index);
            }
        };
        var button = Button(L.T("Resume"), () =>
        {
            if (!weakApp.TryGetTarget(out var a)) return;
            if (a.NowPlaying.IsCurrent(recording)) a.NowPlaying.Toggle();
            else play?.Invoke();
        }, suggested: true);
        button.Valign = Gtk.Align.Center;
        button.Sensitive = play != null;
        if (track == null) button.TooltipText = app.AvailabilityLabel;
        content.Append(SurahTile(recording.ChapterId, 84));
        content.Append(details);
        content.Append(button);
        var menu = MenuButton(card, "view-more-symbolic", L.F("Actions for {0}", app.ChapterName(recording)), (model, add) =>
        {
            if (weakApp.TryGetTarget(out var a)) a.Populate(model, add, recording, play);
        });
        content.Append(menu);
        Context(card, menu);
        card.Append(content);
        Root.Append(card);
        if (session != null)
        {
            var stopped = ResumeText(session.Ayah, session.Position, session.Duration, app.Catalog.Chapter(recording.ChapterId)?.Ayahs ?? 0, stopped: true);
            stoppedAt.Label_ = track == null ? $"{app.AvailabilityLabel} · {stopped}" : stopped;
        }
        position = stoppedAt;
        resume = button;
    }

    public void Clear()
    {
        RemoveAll(Root);
        position = null;
        resume = null;
    }

    /// <summary>Follows the player while the card shows the surah in it.</summary>
    public void UpdateClock()
    {
        var nowPlaying = app.NowPlaying;
        if (position == null || resume == null || nowPlaying.Current == null) return;
        UpdateLabel(position, ResumeText(nowPlaying.Ayah, nowPlaying.Player.Position, nowPlaying.Player.Duration, nowPlaying.Current.Item.Chapter.Ayahs));
        resume.Label = nowPlaying.Player.WantsPlayback ? L.T("Pause") : L.T("Resume");
        resume.Sensitive = nowPlaying.Player.State != PlaybackState.Failed || nowPlaying.Player.Retryable;
    }

    private static string ResumeText(int? ayah, long position, long duration, int total, bool stopped = false)
    {
        var reached = ayah is { } number
            ? L.F("Āyah {0} of {1}", number, total)
            : stopped ? L.F("Stopped at {0}", Text.Time(position)) : Text.Time(position);
        return duration > position ? reached + " · " + L.F("{0} remaining", Text.Time(duration - position)) : reached;
    }
}
