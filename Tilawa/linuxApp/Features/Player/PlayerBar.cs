using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

/// <summary>
/// The persistent bar, laid out as on macOS: a 28 px time rule, a 56 px row of controls and, for a
/// timed recording, the 36 px āyah lens. Its height changes only with the lens. It follows the player itself.
/// </summary>
internal sealed class PlayerBar : IDisposable
{
    private readonly RecordingActions app;
    private readonly NowPlaying nowPlaying;
    private readonly Action<string, Gtk.AccessibleAnnouncementPriority> announce;
    private readonly Action playbackChanged;
    private readonly Action clockChanged;
    private readonly Action libraryChanged;
    private readonly Gtk.Box playerNames = Vertical(1);
    private Gtk.Button playerPlay = null!;
    private readonly Gtk.Spinner playerSpinner = Gtk.Spinner.New();
    private Gtk.Button playerPrevious = null!;
    private Gtk.Button playerNext = null!;
    private Gtk.ToggleButton playerRepeat = null!;
    private Gtk.Button playerFavorite = null!;
    private Gtk.Button playerRetry = null!;
    private Gtk.VolumeButton volumeButton = null!;
    private readonly Gtk.Scale seek = Gtk.Scale.NewWithRange(Gtk.Orientation.Horizontal, 0, 1, 0.01);
    // Blank with nothing loaded, and the duration until it is known, as on macOS.
    private readonly Gtk.Label elapsed = TimeLabel(0);
    private readonly Gtk.Label duration = TimeLabel(1);
    // A failure replaces the byline in the pager, in the error colour.
    private readonly Gtk.Label playerError = Label("", "error");
    private Gtk.Widget? playerByline;
    private string announcedStatus = "";
    private Guid? playerIdentity;
    private QueueItem? playerItem;
    private bool updatingSeek;
    private double displayedSeek = -1;
    private int? previousChapterId;
    private int? currentChapterId;
    private int? nextChapterId;
    private Gtk.DrawingArea previousCalligraphy = null!;
    private Gtk.DrawingArea currentCalligraphy = null!;
    private Gtk.DrawingArea nextCalligraphy = null!;
    private Gtk.Button playerCurrentLink = null!;
    private Gtk.Box lensContainer = null!;
    private Gtk.Box lensBand = null!;
    private AyahLens lens = null!;
    private Gtk.Button previousAyah = null!;
    private Gtk.Button nextAyah = null!;
    private bool draggingSeek;
    // The queue stopped at a surah that isn't saved: what happened, then Retry, Skip and Play Downloaded.
    private readonly Gtk.Box stopBand = Horizontal(10);
    private readonly Gtk.Label stopText = Label("", wrap: true);
    private Gtk.Button stopSkip = null!;
    private Gtk.Button stopPlaySaved = null!;
    private Guid? seekIdentity;

    public Gtk.Box Root { get; } = Vertical(0);

    /// <summary>A widget in the accent colour, to read the system accent from once it is mapped.</summary>
    public Gtk.Widget AccentProbe => lens.AccentProbe;

    /// <summary>Redraws what is painted in the accent colour.</summary>
    public void Redraw() => lens.ForceRedraw();

    public void Dispose()
    {
        nowPlaying.Changed -= playbackChanged;
        nowPlaying.ClockChanged -= clockChanged;
        app.UserLibrary.CollectionsChanged -= libraryChanged;
    }

    private Gtk.DrawingArea CalligraphyGlyph(int width, int height, Func<int?> chapterId, int align = 0)
    {
        var area = Gtk.DrawingArea.New();
        area.SetSizeRequest(width, height);
        area.AddCssClass("tilawa-player-calligraphy");
        area.Halign = Gtk.Align.Center;
        area.Valign = Gtk.Align.Center;
        area.SetDrawFunc((widget, cr, w, h) =>
        {
            if (chapterId() is not int id) return;
            SurahArtwork.GetWidgetColor(widget.Handle.DangerousGetHandle(), out var color);
            SurahArtwork.DrawCalligraphyGlyph(cr.Handle.DangerousGetHandle(), w, h, id, in color, align);
        });
        return area;
    }

    private static Gtk.Label TimeLabel(float xalign)
    {
        var label = Label("", "tilawa-duration");
        label.AddCssClass("caption");
        label.AddCssClass("dimmed");
        label.Xalign = xalign;
        label.Ellipsize = Pango.EllipsizeMode.None;
        // Room for 1:23:45, so the rule keeps its length while a time is blank.
        label.WidthChars = 7;
        return label;
    }

    /// <param name="announce">Speaks a playback status to assistive technologies.</param>
    public PlayerBar(RecordingActions app, Action<string, Gtk.AccessibleAnnouncementPriority> announce)
    {
        this.app = app;
        nowPlaying = app.NowPlaying;
        this.announce = announce;
        var weakSelf = new WeakReference<PlayerBar>(this);
        previousCalligraphy = CalligraphyGlyph(62, 15, () => previousChapterId, align: -1);
        currentCalligraphy = CalligraphyGlyph(140, 22, () => currentChapterId, align: 0);
        nextCalligraphy = CalligraphyGlyph(62, 15, () => nextChapterId, align: 1);

        Root.AddCssClass("tilawa-player-surface");
        var time = Horizontal(8);
        time.AddCssClass("tilawa-time-rule");
        time.SetDirection(Gtk.TextDirection.Ltr);
        time.SetSizeRequest(-1, 28);
        time.MarginStart = time.MarginEnd = 16;
        elapsed.Valign = duration.Valign = seek.Valign = Gtk.Align.Center;
        seek.Hexpand = true;
        seek.SetDirection(Gtk.TextDirection.Ltr);
        seek.DrawValue = false;
        AccessibleName(seek, L.T("Playback Position"));
        long ClampedSeekTarget() => nowPlaying.Player.Duration > 0
            ? Math.Clamp((long)(seek.GetValue() * nowPlaying.Player.Duration), 0, (long)(nowPlaying.Player.Duration * 0.999))
            : 0;
        seek.OnValueChanged += (_, _) =>
        {
            if (updatingSeek || !nowPlaying.Player.CanSeek) return;
            if (draggingSeek) elapsed.Label_ = Text.Time((long)(seek.GetValue() * nowPlaying.Player.Duration));
            else nowPlaying.Player.Seek(ClampedSeekTarget());
        };
        var scrub = Gtk.GestureDrag.New();
        scrub.PropagationPhase = Gtk.PropagationPhase.Capture;
        scrub.OnDragBegin += (_, _) => { draggingSeek = true; seekIdentity = nowPlaying.Current?.Id; };
        scrub.OnDragEnd += (_, _) =>
        {
            draggingSeek = false;
            if (seekIdentity == nowPlaying.Current?.Id) nowPlaying.Player.Seek(ClampedSeekTarget());
        };
        seek.AddController(scrub);
        time.Append(elapsed);
        time.Append(seek);
        time.Append(duration);

        playerPlay = Icon("media-playback-start-symbolic", L.T("Play"), nowPlaying.Toggle);
        playerPlay.RemoveCssClass("flat");
        playerPlay.AddCssClass("circular");
        playerPlay.AddCssClass("suggested-action");
        playerPlay.AddCssClass("tilawa-player-play");
        playerPlay.Halign = Gtk.Align.Start;
        playerPlay.Valign = Gtk.Align.Center;
        playerSpinner.SetSizeRequest(16, 16);
        playerSpinner.Halign = playerSpinner.Valign = Gtk.Align.Center;
        var controls = Gtk.CenterBox.New();
        // Centred between the time rule's knob and the lens, as on macOS.
        controls.SetSizeRequest(-1, 49);
        controls.MarginStart = controls.MarginEnd = 16;
        controls.MarginBottom = 7;
        controls.StartWidget = playerPlay;
        // The pager keeps its direction in right-to-left languages, as the media controls do.
        var pager = Horizontal(0);
        pager.SetDirection(Gtk.TextDirection.Ltr);
        pager.AddCssClass("tilawa-surah-pager");
        pager.Valign = Gtk.Align.Center;
        playerPrevious = Neighbour(L.T("Previous Surah"), "media-skip-backward-symbolic", previousCalligraphy, leading: true, nowPlaying.PreviousSurah);
        var titleDirection = L.IsArabic ? Gtk.TextDirection.Rtl : Gtk.TextDirection.Ltr;
        var current = Vertical(1);
        current.AddCssClass("tilawa-player-title");
        current.Hexpand = true;
        current.Valign = Gtk.Align.Center;
        current.SetDirection(titleDirection);
        playerCurrentLink = Gtk.Button.New();
        playerCurrentLink.AddCssClass("flat");
        playerCurrentLink.Halign = Gtk.Align.Center;
        playerCurrentLink.Child = currentCalligraphy;
        AccessibleText(playerCurrentLink, Gtk.AccessibleProperty.Description, L.T("Go to Recording"));
        playerCurrentLink.OnClicked += (_, _) => { if (nowPlaying.Current is { } e) app.OpenRecording(e.Item.Edition.Key, e.Item.Chapter.Id); };
        current.Append(playerCurrentLink);
        current.Append(playerNames);
        playerNames.Halign = Gtk.Align.Fill;
        playerNames.Valign = Gtk.Align.Center;
        playerError.AddCssClass("caption");
        playerError.Halign = Gtk.Align.Center;
        // The recording's actions are the title's context menu, as on macOS; the bar has no menu button.
        ContextMenu(current, (model, item) =>
        {
            if (nowPlaying.Current is { } entry) app.Populate(model, item, entry.Item.Recording, nowPlaying.Play);
        });
        // A toggle, so Orca reads its state. Only the accent glyph shows it on; layout.css drops the checked fill.
        playerRepeat = Gtk.ToggleButton.New();
        playerRepeat.IconName = "media-playlist-repeat-song-symbolic";
        playerRepeat.Child?.SetDirection(Gtk.TextDirection.Ltr);
        playerRepeat.TooltipText = L.T("Repeat Surah");
        AccessibleName(playerRepeat, L.T("Repeat Surah"));
        foreach (var css in new[] { "flat", "circular", "tilawa-player-favorite", "tilawa-player-repeat" }) playerRepeat.AddCssClass(css);
        playerRepeat.Valign = Gtk.Align.Center;
        playerRepeat.Visible = false;
        playerRepeat.OnToggled += (_, _) =>
        {
            if (weakSelf.TryGetTarget(out var self)) self.nowPlaying.RepeatsSurah = self.playerRepeat.Active;
        };
        playerFavorite = Icon("non-starred-symbolic", "", () =>
        {
            if (weakSelf.TryGetTarget(out var self) && self.nowPlaying.Current is { } currentEntry)
                self.app.ChangeLibrary(() => self.app.UserLibrary.ToggleFavorite(currentEntry.Item.Recording));
        });
        playerFavorite.AddCssClass("circular");
        playerFavorite.AddCssClass("tilawa-player-favorite");
        playerFavorite.Valign = Gtk.Align.Center;
        playerFavorite.Visible = false;
        // Equal 28 px outer slots, Repeat and the circular star, keep the calligraphy dead-centre.
        var titleSlot = Horizontal(2);
        titleSlot.SetSizeRequest(220, -1);
        titleSlot.MarginStart = titleSlot.MarginEnd = 2;
        titleSlot.Hexpand = false;
        titleSlot.Valign = Gtk.Align.Center;
        titleSlot.SetDirection(titleDirection);
        titleSlot.Append(playerRepeat);
        titleSlot.Append(current);
        titleSlot.Append(playerFavorite);
        // The slot keeps its width, so long names truncate instead of widening the pager.
        // Hexpand = false stops current's Hexpand from stretching the pager across the bar.
        var title = Adw.Clamp.New();
        title.MaximumSize = 224;
        title.TighteningThreshold = 224;
        title.Hexpand = false;
        title.Child = titleSlot;
        playerNext = Neighbour(L.T("Next Surah"), "media-skip-forward-symbolic", nextCalligraphy, leading: false, nowPlaying.NextSurah);
        pager.Append(playerPrevious);
        pager.Append(title);
        pager.Append(playerNext);
        controls.CenterWidget = pager;
        volumeButton = Gtk.VolumeButton.New();
        volumeButton.TooltipText = L.T("Volume");
        AccessibleName(volumeButton, L.T("Volume"));
        volumeButton.UseSymbolic = true;
        volumeButton.Valign = Gtk.Align.Center;
        volumeButton.Value = nowPlaying.Player.Volume;
        volumeButton.OnValueChanged += (_, args) => nowPlaying.Player.Volume = args.Value;
        playerRetry = Gtk.Button.NewWithLabel(L.T("Retry"));
        playerRetry.AddCssClass("tilawa-player-retry");
        playerRetry.Valign = Gtk.Align.Center;
        playerRetry.OnClicked += (_, _) => nowPlaying.Play();
        var trailing = Horizontal(8);
        trailing.Halign = Gtk.Align.End;
        trailing.Append(playerRetry);
        trailing.Append(volumeButton);
        controls.EndWidget = trailing;

        lensBand = Horizontal(2);
        lensBand.SetDirection(Gtk.TextDirection.Ltr);
        lensBand.MarginStart = lensBand.MarginEnd = 6;
        previousAyah = Icon("go-previous-symbolic", L.T("Previous Āyah"), nowPlaying.PreviousAyah);
        previousAyah.SetDirection(Gtk.TextDirection.Ltr);
        previousAyah.Child?.SetDirection(Gtk.TextDirection.Ltr);
        nextAyah = Icon("go-next-symbolic", L.T("Next Āyah"), nowPlaying.NextAyah);
        nextAyah.SetDirection(Gtk.TextDirection.Ltr);
        nextAyah.Child?.SetDirection(Gtk.TextDirection.Ltr);
        // Centred on the rule's line, halfway down the lens.
        previousAyah.Valign = nextAyah.Valign = Gtk.Align.Center;
        lens = new AyahLens(nowPlaying);
        lensBand.Append(previousAyah);
        lensBand.Append(lens.View);
        lensBand.Append(nextAyah);
        lensContainer = Vertical(0);
        lensContainer.AddCssClass("tilawa-lens-band");
        lensContainer.Append(lensBand);

        Root.Append(time);
        Root.Append(controls);
        Root.Append(lensContainer);

        var stopIcon = Gtk.Image.NewFromIconName("network-offline-symbolic");
        stopIcon.AddCssClass("warning");
        stopText.Hexpand = true;
        stopText.Xalign = 0;
        stopSkip = Gtk.Button.NewWithLabel(L.T("Skip"));
        stopSkip.OnClicked += (_, _) => nowPlaying.Skip();
        stopPlaySaved = Gtk.Button.NewWithLabel(L.T("Play Downloaded"));
        stopPlaySaved.OnClicked += (_, _) => nowPlaying.PlayDownloaded();
        var stopRetry = Gtk.Button.NewWithLabel(L.T("Retry"));
        stopRetry.OnClicked += (_, _) => nowPlaying.Play();
        stopBand.Append(stopIcon);
        stopBand.Append(stopText);
        foreach (var button in new[] { stopRetry, stopSkip, stopPlaySaved })
        {
            button.Valign = Gtk.Align.Center;
            stopBand.Append(button);
        }
        stopBand.MarginStart = stopBand.MarginEnd = 16;
        stopBand.MarginTop = 2;
        stopBand.MarginBottom = 8;
        stopBand.Visible = false;
        Root.Append(stopBand);
        playbackChanged = () => { if (weakSelf.TryGetTarget(out var self)) self.Refresh(); };
        clockChanged = () => { if (weakSelf.TryGetTarget(out var self)) self.UpdateClock(); };
        libraryChanged = () => { if (weakSelf.TryGetTarget(out var self)) self.RefreshFavorite(); };
        nowPlaying.Changed += playbackChanged;
        nowPlaying.ClockChanged += clockChanged;
        app.UserLibrary.CollectionsChanged += libraryChanged;
        Refresh();
    }

    /// <summary>⏮ or ⏭ in the pager, with the queued surah it leads to in faded calligraphy.</summary>
    private static Gtk.Button Neighbour(string label, string icon, Gtk.Widget name, bool leading, Action action)
    {
        var glyph = Gtk.Image.NewFromIconName(icon);
        glyph.SetDirection(Gtk.TextDirection.Ltr);
        var content = Horizontal(7);
        content.SetDirection(Gtk.TextDirection.Ltr);
        content.Halign = leading ? Gtk.Align.Start : Gtk.Align.End;
        content.Append(leading ? glyph : name);
        content.Append(leading ? name : glyph);
        var button = Gtk.Button.New();
        button.AddCssClass("flat");
        button.SetDirection(Gtk.TextDirection.Ltr);
        button.SetSizeRequest(108, 38);
        button.Valign = Gtk.Align.Center;
        button.Child = content;
        button.TooltipText = label;
        AccessibleName(button, label);
        button.OnClicked += (_, _) => action();
        return button;
    }

    /// <summary>The name of the queued surah a pager button leads to, shown under the pointer.</summary>
    private static void NameNeighbour(Gtk.Button button, string label, QueueEntry? neighbour)
    {
        var name = neighbour?.Item.Chapter.DisplayName;
        if (button.TooltipText == (name ?? label)) return;
        button.TooltipText = name ?? label;
        AccessibleName(button, label);
        AccessibleText(button, Gtk.AccessibleProperty.Description, name ?? "");
    }

    private void ShowIdlePlayer()
    {
        var heading = Label(L.T("No surah selected"), "heading");
        heading.Halign = Gtk.Align.Center;
        var subtitle = Label(L.T("Choose a reciter to start listening"), "caption");
        subtitle.AddCssClass("dimmed");
        subtitle.Halign = Gtk.Align.Center;
        playerNames.Append(heading);
        playerNames.Append(subtitle);
    }

    private void Refresh()
    {
        var entry = nowPlaying.Current;
        // An import has no calligraphy: its title is in the byline.
        playerCurrentLink.Visible = entry != null && entry.Item.Import == null;
        // An import renamed while it plays is the same entry under new names.
        if (playerIdentity != entry?.Id || playerItem != entry?.Item || playerNames.GetFirstChild() == null)
        {
            if (playerIdentity != entry?.Id) draggingSeek = false;
            playerIdentity = entry?.Id;
            playerItem = entry?.Item;
            for (var child = playerNames.GetFirstChild(); child != null; child = playerNames.GetFirstChild()) playerNames.Remove(child);
            var recording = entry?.Item.Recording;

            if (entry == null || recording == null)
            {
                playerByline = null;
                ShowIdlePlayer();
            }
            else
            {
                var surah = entry.Item.Chapter.DisplayName;
                playerCurrentLink.TooltipText = surah;
                AccessibleName(playerCurrentLink, surah);
                // Secondary text whose links show only under the pointer, as on macOS. The Arabic
                // interface needs only the reciter, since the calligraphy names the surah.
                var byline = Horizontal(4);
                byline.AddCssClass("tilawa-player-byline");
                byline.AddCssClass("caption");
                byline.AddCssClass("dimmed");
                byline.Halign = Gtk.Align.Center;
                if (!L.IsArabic || entry.Item.Import != null)
                {
                    byline.Append(app.EditionLink(recording, surah));
                    byline.Append(Label("·"));
                }
                byline.Append(app.ReciterLink(recording));
                playerByline = byline;
                playerNames.Append(byline);
                playerNames.Append(playerError);
            }
        }

        var failed = nowPlaying.Player.State == PlaybackState.Failed;
        var stop = failed ? nowPlaying.Stopped : null;
        stopBand.Visible = stop != null;
        var stopMessage = stop == null ? null
            : L.F("{0} isn’t downloaded", stop.Title) + " · " + (stop.IsOffline ? L.T("You’re offline.") : L.T("Could not connect.")) + " "
                + L.F("{0} of {1} surahs in this queue are saved on this computer.", stop.Saved, stop.Total);
        if (stop != null)
        {
            UpdateLabel(stopText, stopMessage!);
            stopSkip.Sensitive = nowPlaying.CanNextSurah;
            stopPlaySaved.Visible = stop.Saved > 0;
        }
        // The band says what happened, so the pager keeps the byline.
        var error = failed && stop == null ? nowPlaying.Player.Error ?? L.T("Playback failed") : null;
        playerError.Label_ = error ?? "";
        playerError.TooltipText = error;
        playerError.Visible = error != null;
        if (playerByline != null) playerByline.Visible = error == null;
        var announcement = nowPlaying.Player.State switch
        {
            PlaybackState.Interrupted => L.T("Playback interrupted"),
            PlaybackState.Ended => L.T("Playback ended"),
            PlaybackState.Failed => error ?? stopMessage!,
            _ => ""
        };
        if (announcement != announcedStatus)
        {
            announcedStatus = announcement;
            if (failed) announce(announcement, Gtk.AccessibleAnnouncementPriority.High);
            else if (announcement.Length > 0) announce(announcement, Gtk.AccessibleAnnouncementPriority.Medium);
        }
        playerRetry.Visible = failed && stop == null && nowPlaying.Player.Retryable;
        // Loading shows a spinner inside Play, as on macOS and Windows.
        var loading = nowPlaying.Player.State is PlaybackState.Preparing or PlaybackState.Buffering;
        if (loading)
        {
            if (playerPlay.Child != playerSpinner) playerPlay.Child = playerSpinner;
            AccessibleName(playerSpinner, nowPlaying.Player.State == PlaybackState.Preparing ? L.T("Preparing…") : L.T("Buffering…"));
            playerSpinner.Start();
            playerPlay.TooltipText = nowPlaying.Player.WantsPlayback ? L.T("Pause") : L.T("Play");
        }
        else
        {
            playerSpinner.Stop();
            SetTransport(playerPlay, nowPlaying.Player.State == PlaybackState.Playing);
        }
        playerPlay.Sensitive = nowPlaying.CanPlay && (nowPlaying.Player.State != PlaybackState.Failed || nowPlaying.Player.Retryable);
        playerPrevious.Sensitive = nowPlaying.CanPreviousSurah;
        playerNext.Sensitive = nowPlaying.CanNextSurah;
        NameNeighbour(playerPrevious, L.T("Previous Surah"), nowPlaying.PreviousEntry);
        NameNeighbour(playerNext, L.T("Next Surah"), nowPlaying.NextEntry);
        var nextCurrent = entry?.Item.Chapter.Id;
        var nextPrev = nowPlaying.PreviousEntry?.Item.Chapter.Id;
        var nextNext = nowPlaying.NextEntry?.Item.Chapter.Id;
        if (currentChapterId != nextCurrent) { currentChapterId = nextCurrent; currentCalligraphy.QueueDraw(); }
        if (previousChapterId != nextPrev) { previousChapterId = nextPrev; previousCalligraphy.QueueDraw(); }
        if (nextChapterId != nextNext) { nextChapterId = nextNext; nextCalligraphy.QueueDraw(); }
        lensContainer.Visible = nowPlaying.HasTiming || nowPlaying.TimingLoading;
        previousAyah.Sensitive = nextAyah.Sensitive = nowPlaying.HasTiming;
        lens.Refresh();
        if (volumeButton.Value != nowPlaying.Player.Volume) volumeButton.Value = nowPlaying.Player.Volume;
        RefreshFavorite();
        UpdateClock();
    }

    private void RefreshFavorite()
    {
        var entry = nowPlaying.Current;
        var hasItem = entry != null;
        playerRepeat.Visible = hasItem;
        if (playerRepeat.Active != nowPlaying.RepeatsSurah) playerRepeat.Active = nowPlaying.RepeatsSurah;
        if (nowPlaying.RepeatsSurah) playerRepeat.AddCssClass("accent");
        else playerRepeat.RemoveCssClass("accent");
        playerFavorite.Visible = hasItem;
        if (entry == null) return;
        var isFavorite = app.UserLibrary.IsFavorite(entry.Item.Recording);
        UpdateFavoriteButton(playerFavorite, isFavorite);
        var name = entry.Item.Chapter.DisplayName;
        AccessibleName(playerFavorite, isFavorite
            ? L.F("Remove from Favorites · {0}", name)
            : L.F("Add to Favorites · {0}", name));
    }

    private void UpdateClock()
    {
        var loaded = nowPlaying.Current != null;
        var elapsedText = !loaded ? "" : draggingSeek ? elapsed.Label_ ?? "" : Text.Time(nowPlaying.Player.Position);
        var durationText = loaded && nowPlaying.Player.Duration > 0 ? Text.Time(nowPlaying.Player.Duration) : "";
        if (elapsedText != elapsed.Label_ || durationText != duration.Label_)
        {
            if (!draggingSeek) elapsed.Label_ = elapsedText;
            duration.Label_ = durationText;
            AccessibleText(seek, Gtk.AccessibleProperty.ValueText,
                durationText.Length == 0 ? elapsedText : L.F("{0} of {1}", elapsedText, durationText));
        }
        seek.Sensitive = nowPlaying.Player.CanSeek;
        var nextSeek = nowPlaying.Player.Duration == 0 ? 0 : Math.Clamp((double)nowPlaying.Player.Position / nowPlaying.Player.Duration, 0, 1);
        if (!draggingSeek && (Math.Abs(nextSeek - displayedSeek) > 0.0005 || (nextSeek == 0 && displayedSeek != 0)))
        {
            displayedSeek = nextSeek;
            updatingSeek = true;
            seek.SetValue(nextSeek);
            updatingSeek = false;
        }
        lens.Refresh();
    }
}
