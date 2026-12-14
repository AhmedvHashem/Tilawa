using System.Runtime.InteropServices;
using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

internal sealed partial class MainWindow
{
    private readonly Gtk.Box playerNames = Vertical(1);
    private Gtk.Button playerPlay = null!;
    private readonly Gtk.Spinner playerSpinner = Gtk.Spinner.New();
    private Gtk.Button playerPrevious = null!;
    private Gtk.Button playerNext = null!;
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
    private bool updatingSeek;
    private double displayedSeek = -1;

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

    // Persistent virtualized Queue widgets.
    private bool queueViewBuilt;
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
    private readonly Dictionary<nint, QueueRowHolder> realizedQueueRows = [];
    private readonly Dictionary<Gtk.Widget, Gtk.ListItem> boundQueueStaticItems = [];
    private readonly Stack<QueueRowHolder> queueRowPool = [];
    private readonly Dictionary<(CatalogKey, int, string), long> durations = [];
    private readonly Dictionary<string, (CatalogKey Edition, int ChapterId, string Revision)> pendingProbesByUri = [];
    private readonly HashSet<(CatalogKey Edition, int ChapterId, string Revision)> pendingProbeKeys = [];
    private readonly Dictionary<(CatalogKey Edition, int ChapterId, string Revision), long> failedProbeUntil = [];
    private uint durationProbeTimer;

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
    private Guid? seekIdentity;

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

    /// <summary>
    /// The persistent bar, laid out as on macOS: a 28 px time rule, a 56 px row of controls and, for a
    /// timed recording, the 36 px āyah lens. Its height changes only with the lens.
    /// </summary>
    private Gtk.Widget BuildPlayer()
    {
        previousCalligraphy = CalligraphyGlyph(62, 15, () => previousChapterId, align: -1);
        currentCalligraphy = CalligraphyGlyph(210, 22, () => currentChapterId, align: 0);
        nextCalligraphy = CalligraphyGlyph(62, 15, () => nextChapterId, align: 1);

        var player = Vertical(0);
        player.AddCssClass("tilawa-player-surface");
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
        long ClampedSeekTarget() => playback.Duration > 0
            ? Math.Clamp((long)(seek.GetValue() * playback.Duration), 0, (long)(playback.Duration * 0.999))
            : 0;
        seek.OnValueChanged += (_, _) =>
        {
            if (updatingSeek || !playback.CanSeek) return;
            if (draggingSeek) elapsed.Label_ = Names.Time((long)(seek.GetValue() * playback.Duration));
            else playback.Seek(ClampedSeekTarget());
        };
        var scrub = Gtk.GestureDrag.New();
        scrub.PropagationPhase = Gtk.PropagationPhase.Capture;
        scrub.OnDragBegin += (_, _) => { draggingSeek = true; seekIdentity = playback.Current?.Id; };
        scrub.OnDragEnd += (_, _) =>
        {
            draggingSeek = false;
            if (seekIdentity == playback.Current?.Id) playback.Seek(ClampedSeekTarget());
        };
        seek.AddController(scrub);
        time.Append(elapsed);
        time.Append(seek);
        time.Append(duration);

        playerPlay = Icon("media-playback-start-symbolic", L.T("Play"), playback.Toggle);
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
        playerPrevious = Neighbour(L.T("Previous Surah"), "media-skip-backward-symbolic", previousCalligraphy, leading: true, playback.PreviousSurah);
        var current = Vertical(1);
        current.AddCssClass("tilawa-player-title");
        current.SetSizeRequest(224, -1);
        current.Valign = Gtk.Align.Center;
        current.SetDirection(L.IsArabic ? Gtk.TextDirection.Rtl : Gtk.TextDirection.Ltr);
        playerCurrentLink = Gtk.Button.New();
        playerCurrentLink.AddCssClass("flat");
        playerCurrentLink.Halign = Gtk.Align.Center;
        playerCurrentLink.Child = currentCalligraphy;
        AccessibleText(playerCurrentLink, Gtk.AccessibleProperty.Description, L.T("Go to Recording"));
        playerCurrentLink.OnClicked += (_, _) => { if (playback.Current is { } e) OpenEdition(e.Track.Edition.Key, e.Track.Chapter.Id); };
        current.Append(playerCurrentLink);
        current.Append(playerNames);
        playerNames.Halign = Gtk.Align.Fill;
        playerNames.Valign = Gtk.Align.Center;
        playerError.AddCssClass("caption");
        playerError.Halign = Gtk.Align.Center;
        // The recording's actions are the title's context menu, as on macOS; the bar has no menu button.
        ContextMenu(current, (model, item) =>
        {
            if (playback.Current is { } entry) PopulateRecordingActions(model, item, entry.Track.Recording, playback.Play);
        });
        // The slot keeps its width, so long names truncate instead of widening the pager.
        var title = Adw.Clamp.New();
        title.MaximumSize = 224;
        title.TighteningThreshold = 224;
        title.Child = current;
        playerNext = Neighbour(L.T("Next Surah"), "media-skip-forward-symbolic", nextCalligraphy, leading: false, playback.NextSurah);
        pager.Append(playerPrevious);
        pager.Append(title);
        pager.Append(playerNext);
        controls.CenterWidget = pager;
        volumeButton = Gtk.VolumeButton.New();
        volumeButton.TooltipText = L.T("Volume");
        AccessibleName(volumeButton, L.T("Volume"));
        volumeButton.UseSymbolic = true;
        volumeButton.Valign = Gtk.Align.Center;
        volumeButton.Value = playback.Volume;
        volumeButton.OnValueChanged += (_, args) => playback.Volume = args.Value;
        playerRetry = Gtk.Button.NewWithLabel(L.T("Retry"));
        playerRetry.AddCssClass("tilawa-player-retry");
        playerRetry.Valign = Gtk.Align.Center;
        playerRetry.OnClicked += (_, _) => playback.Play();
        var trailing = Horizontal(8);
        trailing.Halign = Gtk.Align.End;
        trailing.Append(playerRetry);
        trailing.Append(volumeButton);
        controls.EndWidget = trailing;

        lensBand = Horizontal(2);
        lensBand.SetDirection(Gtk.TextDirection.Ltr);
        lensBand.MarginStart = lensBand.MarginEnd = 6;
        previousAyah = Icon("go-previous-symbolic", L.T("Previous Āyah"), playback.PreviousAyah);
        previousAyah.SetDirection(Gtk.TextDirection.Ltr);
        previousAyah.Child?.SetDirection(Gtk.TextDirection.Ltr);
        nextAyah = Icon("go-next-symbolic", L.T("Next Āyah"), playback.NextAyah);
        nextAyah.SetDirection(Gtk.TextDirection.Ltr);
        nextAyah.Child?.SetDirection(Gtk.TextDirection.Ltr);
        // Centred on the rule's line, halfway down the lens.
        previousAyah.Valign = nextAyah.Valign = Gtk.Align.Center;
        lens = new AyahLens(playback);
        lensBand.Append(previousAyah);
        lensBand.Append(lens.View);
        lensBand.Append(nextAyah);
        lensContainer = Vertical(0);
        lensContainer.AddCssClass("tilawa-lens-band");
        lensContainer.Append(lensBand);

        player.Append(time);
        player.Append(controls);
        player.Append(lensContainer);
        PlaybackChanged();
        return player;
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
        var name = neighbour?.Track.Chapter.DisplayName;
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

    private void PlaybackChanged()
    {
        var entry = playback.Current;
        playerCurrentLink.Visible = entry != null;
        if (playerIdentity != entry?.Id || playerNames.GetFirstChild() == null)
        {
            draggingSeek = false;
            playerIdentity = entry?.Id;
            for (var child = playerNames.GetFirstChild(); child != null; child = playerNames.GetFirstChild()) playerNames.Remove(child);
            var recording = entry?.Track.Recording;

            if (entry == null || recording == null)
            {
                playerByline = null;
                ShowIdlePlayer();
            }
            else
            {
                var surah = entry.Track.Chapter.DisplayName;
                playerCurrentLink.TooltipText = surah;
                AccessibleName(playerCurrentLink, surah);
                // Secondary text whose links show only under the pointer, as on macOS. The Arabic
                // interface needs only the reciter, since the calligraphy names the surah.
                var byline = Horizontal(4);
                byline.AddCssClass("tilawa-player-byline");
                byline.AddCssClass("caption");
                byline.AddCssClass("dimmed");
                byline.Halign = Gtk.Align.Center;
                if (!L.IsArabic)
                {
                    byline.Append(EditionLink(recording, surah, recording.ChapterId));
                    byline.Append(Label("·"));
                }
                byline.Append(ReciterLink(recording));
                playerByline = byline;
                playerNames.Append(byline);
                playerNames.Append(playerError);
            }
        }

        var failed = playback.State == PlaybackState.Failed;
        var error = failed ? playback.Error ?? L.T("Playback failed") : null;
        playerError.Label_ = error ?? "";
        playerError.TooltipText = error;
        playerError.Visible = error != null;
        if (playerByline != null) playerByline.Visible = error == null;
        var announcement = playback.State switch
        {
            PlaybackState.Interrupted => L.T("Playback interrupted"),
            PlaybackState.Ended => L.T("Playback ended"),
            PlaybackState.Failed => error!,
            _ => ""
        };
        if (announcement != announcedStatus)
        {
            announcedStatus = announcement;
            if (failed) window.Announce(announcement, Gtk.AccessibleAnnouncementPriority.High);
            else if (announcement.Length > 0) window.Announce(announcement, Gtk.AccessibleAnnouncementPriority.Medium);
        }
        playerRetry.Visible = failed && playback.Retryable;
        // Loading shows a spinner inside Play, as on macOS and Windows.
        var loading = playback.State is PlaybackState.Preparing or PlaybackState.Buffering;
        if (loading)
        {
            if (playerPlay.Child != playerSpinner) playerPlay.Child = playerSpinner;
            AccessibleName(playerSpinner, playback.State == PlaybackState.Preparing ? L.T("Preparing…") : L.T("Buffering…"));
            playerSpinner.Start();
            playerPlay.TooltipText = playback.WantsPlayback ? L.T("Pause") : L.T("Play");
        }
        else
        {
            playerSpinner.Stop();
            SetTransport(playerPlay, playback.State == PlaybackState.Playing);
        }
        playerPlay.Sensitive = playback.CanPlay && (playback.State != PlaybackState.Failed || playback.Retryable);
        playerPrevious.Sensitive = playback.CanPreviousSurah;
        playerNext.Sensitive = playback.CanNextSurah;
        NameNeighbour(playerPrevious, L.T("Previous Surah"), playback.PreviousEntry);
        NameNeighbour(playerNext, L.T("Next Surah"), playback.NextEntry);
        var nextCurrent = entry?.Track.Chapter.Id;
        var nextPrev = playback.PreviousEntry?.Track.Chapter.Id;
        var nextNext = playback.NextEntry?.Track.Chapter.Id;
        if (currentChapterId != nextCurrent) { currentChapterId = nextCurrent; currentCalligraphy.QueueDraw(); }
        if (previousChapterId != nextPrev) { previousChapterId = nextPrev; previousCalligraphy.QueueDraw(); }
        if (nextChapterId != nextNext) { nextChapterId = nextNext; nextCalligraphy.QueueDraw(); }
        lensContainer.Visible = playback.HasTiming || playback.TimingLoading;
        previousAyah.Sensitive = nextAyah.Sensitive = playback.HasTiming;
        lens.Refresh();
        SyncTransportActions();
        if (volumeButton.Value != playback.Volume) volumeButton.Value = playback.Volume;
        if (queuePane.ShowSidebar) RenderQueue();
        RefreshQueuePlayback();
        reciterProfile?.RefreshPlayback();
        RefreshHistoryPlayback();
        RefreshCollectionPlayback();
        RenderHomeListening();
        if (destination == History && CurrentRoute == null && continueIdentity != entry?.Id)
            SyncHistoryView(keepScroll: true);
        else if (continueIdentity != entry?.Id)
            historyDirty = true;
        UpdatePlayerClock();
    }

    private void UpdatePlayerClock()
    {
        var loaded = playback.Current != null;
        var elapsedText = !loaded ? "" : draggingSeek ? elapsed.Label_ ?? "" : Names.Time(playback.Position);
        var durationText = loaded && playback.Duration > 0 ? Names.Time(playback.Duration) : "";
        if (elapsedText != elapsed.Label_ || durationText != duration.Label_)
        {
            if (!draggingSeek) elapsed.Label_ = elapsedText;
            duration.Label_ = durationText;
            AccessibleText(seek, Gtk.AccessibleProperty.ValueText,
                durationText.Length == 0 ? elapsedText : L.F("{0} of {1}", elapsedText, durationText));
        }
        seek.Sensitive = playback.CanSeek;
        var nextSeek = playback.Duration == 0 ? 0 : Math.Clamp((double)playback.Position / playback.Duration, 0, 1);
        if (!draggingSeek && (Math.Abs(nextSeek - displayedSeek) > 0.0005 || (nextSeek == 0 && displayedSeek != 0)))
        {
            displayedSeek = nextSeek;
            updatingSeek = true;
            seek.SetValue(nextSeek);
            updatingSeek = false;
        }
        lens.Refresh();

        UpdateContinueClock();
        if (playback.Current is { } current && playback.Duration > 0)
        {
            var key = DurationKey(current.Track);
            if (!durations.TryGetValue(key, out var cached) || cached != playback.Duration)
            {
                durations[key] = playback.Duration;
                ApplyKnownDuration(key, playback.Duration);
            }
        }
    }

    private void ApplyKnownDuration((CatalogKey, int, string) key, long durationMs)
    {
        var formatted = durationMs > 0 ? Names.Time(durationMs) : "";
        reciterProfile?.ApplyDuration(key, formatted);
        foreach (var row in realizedCollectionRows.Values)
            if (row.Track is { } track && DurationKey(track) == key) UpdateLabel(row.DurationLabel, formatted);
        foreach (var row in realizedQueueRows.Values)
            if (row.Entry is { } entry && DurationKey(entry.Track) == key)
                UpdateLabel(row.DurationLabel, formatted);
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

    private void EnsureQueueView()
    {
        if (queueViewBuilt) return;
        queueViewBuilt = true;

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
        queueClearButton = Button(L.T("Clear"), playback.ClearUpcoming);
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
        var weakMain = new WeakReference<MainWindow>(this);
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
            if (args.Object is not Gtk.ListItem item || !weakMain.TryGetTarget(out var main)) return;
            if (item.GetItem() is not Gtk.StringObject keyObj
                || !main.queueKeyIndex.TryGetValue(keyObj.GetString(), out var rowIndex))
                return;

            var rowItem = main.queueItems[rowIndex];
            switch (rowItem.Kind)
            {
                case QueueItemKind.PlayedHeading:
                    if (main.queuePlayedHeading != null) main.BindStaticQueueWidget(item, main.queuePlayedHeading);
                    return;
                case QueueItemKind.NowPlayingHeading:
                    if (main.queueNowPlayingHeading != null) main.BindStaticQueueWidget(item, main.queueNowPlayingHeading);
                    return;
                case QueueItemKind.NothingPlaying:
                    if (main.queueNothingPlayingLabel != null) main.BindStaticQueueWidget(item, main.queueNothingPlayingLabel);
                    return;
                case QueueItemKind.UpNextHeading:
                    if (main.queueUpcomingHeader != null) main.BindStaticQueueWidget(item, main.queueUpcomingHeader);
                    return;
                case QueueItemKind.UpNextEmpty:
                    if (main.queueEmptyLabel != null) main.BindStaticQueueWidget(item, main.queueEmptyLabel);
                    return;
                case QueueItemKind.Filler:
                    main.BindStaticQueueWidget(item, main.queueFiller);
                    return;
            }

            main.DetachStaticQueueItem(item);
            item.Activatable = true;
            item.Selectable = true;
            item.Focusable = true;
            var handle = item.Handle.DangerousGetHandle();
            if (!main.realizedQueueRows.TryGetValue(handle, out var holder))
            {
                holder = main.queueRowPool.Count > 0 ? main.queueRowPool.Pop() : new QueueRowHolder(main);
                main.realizedQueueRows[handle] = holder;
            }
            if (!ReferenceEquals(item.Child, holder.Root)) item.Child = holder.Root;
            holder.Bind(rowItem);
        };
        factory.OnUnbind += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item || !weakMain.TryGetTarget(out var main)) return;
            main.DetachStaticQueueItem(item);
            if (main.realizedQueueRows.TryGetValue(item.Handle.DangerousGetHandle(), out var holder))
                holder.Unbind();
        };
        factory.OnTeardown += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item || !weakMain.TryGetTarget(out var main)) return;
            main.DetachStaticQueueItem(item);
            if (main.realizedQueueRows.Remove(item.Handle.DangerousGetHandle(), out var holder))
            {
                holder.Unbind();
                item.Child = null;
                main.queueRowPool.Push(holder);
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
            if (!weakMain.TryGetTarget(out var main) || args.Position >= (uint)main.queueItems.Length) return;
            var item = main.queueItems[args.Position];
            switch (item.Kind)
            {
                case QueueItemKind.PlayedRow when item.Entry is { } played:
                    main.playback.PlayPlayed(played.Id);
                    break;
                case QueueItemKind.CurrentRow:
                    main.playback.Play();
                    break;
                case QueueItemKind.UpcomingRow when item.Entry is { } upcoming:
                    main.playback.PlayQueued(upcoming.Id);
                    break;
            }
        };

        queueScroll = Scroll(queueListView);
        queueScroll.Vadjustment!.OnValueChanged += (_, _) =>
        {
            if (weakMain.TryGetTarget(out var main)) main.ScheduleDurationProbe();
        };
        queueBody.Append(queueScroll);
    }

    private void RenderQueue(bool anchorOnOpen = false)
    {
        EnsureQueueView();
        var played = playback.Played.ToArray();
        var current = playback.Current;
        var upcoming = playback.Upcoming.ToArray();
        var playedIds = new Guid[played.Length];
        for (var i = 0; i < played.Length; i++) playedIds[i] = played[i].Id;
        var upcomingIds = new Guid[upcoming.Length];
        for (var i = 0; i < upcoming.Length; i++) upcomingIds[i] = upcoming[i].Id;

        if (queueIdentity is { } old
            && old.Current == current?.Id
            && old.Played.SequenceEqual(playedIds)
            && old.Upcoming.SequenceEqual(upcomingIds))
        {
            RefreshQueuePlayback();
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
        var weakMain = new WeakReference<MainWindow>(this);
        var frames = 0;
        queueListView.AddTickCallback((_, _) =>
        {
            if (!weakMain.TryGetTarget(out var main)
                || version != main.queueAnchorVersion
                || !main.queuePane.ShowSidebar
                || main.lifetime.IsCancellationRequested
                || main.queueListView is not { } listView
                || main.queueScroll is not { } scroll
                || main.queueNowPlayingHeading is not { } heading)
                return false;

            if (listView.GetHeight() <= 0 || scroll.Vadjustment is not { } vadj || vadj.PageSize <= 0)
                return true;
            // The first frame still shows the list before the change; GTK keeps the row it was
            // anchored on in place through it.
            if (++frames == 1) return true;
            if (frames > 12)
            {
                main.ScheduleDurationProbe();
                return false;
            }

            if (!heading.GetMapped() || !heading.ComputeBounds(scroll, out var bounds))
            {
                // Scrolled far into Played, the room waits for the next surah.
                if (!toTop)
                {
                    main.ScheduleDurationProbe();
                    return false;
                }
                listView.ScrollTo((uint)main.queueNowPlayingPosition, Gtk.ListScrollFlags.None, null);
                return true;
            }
            // The heading's row at the top, as with nothing played.
            double target;
            using (bounds) target = vadj.Value + bounds!.GetY() - heading.MarginTop;
            // An unrealized filler lies past the end of a long Up Next, which needs no room.
            var filler = main.queueFiller;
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
                listView.ScrollTo((uint)main.queueNowPlayingPosition, Gtk.ListScrollFlags.None, null);
            }
            main.ScheduleDurationProbe();
            return false;
        });
    }

    private void RefreshQueuePlayback()
    {
        foreach (var holder in realizedQueueRows.Values)
            holder.RefreshPlayback();
    }

    private sealed class SecondaryNameView
    {
        private sealed class RenderState
        {
            public string Text = "";
        }

        private readonly RenderState state = new();
        public Gtk.DrawingArea Widget { get; }

        public SecondaryNameView()
        {
            Widget = Gtk.DrawingArea.New();
            Widget.Hexpand = true;
            Widget.AddCssClass("tilawa-arabic");
            Widget.AddCssClass("dimmed");
            var drawState = state;
            Widget.SetDrawFunc((widget, cr, width, height) =>
            {
                var arabic = drawState.Text;
                if (arabic.Length == 0) return;
                using var layout = widget.CreatePangoLayout(arabic);
                layout.GetPixelExtents(out var inkBounds, out var logical);
                if (Math.Max(logical.Width, inkBounds.Width) > width || inkBounds.Height > height) return;
                SurahArtwork.GetWidgetColor(widget.Handle.DangerousGetHandle(), out var ink);
                SurahArtwork.ShowLayout(cr.Handle.DangerousGetHandle(), layout.Handle.DangerousGetHandle(),
                    -inkBounds.X, (height - inkBounds.Height) / 2.0 - inkBounds.Y, in ink);
            });
        }

        public void Bind(string? arabic)
        {
            var next = arabic ?? "";
            var visible = next.Length > 0;
            if (Widget.Visible != visible) Widget.Visible = visible;
            if (state.Text == next) return;
            state.Text = next;
            if (visible) AccessibleName(Widget, next);
            Widget.QueueDraw();
        }
    }

    private sealed class LinkOrLabel
    {
        private sealed class ClickState
        {
            public Action? OnClick;
        }

        private readonly ClickState state = new();
        private readonly Gtk.Button link;
        private readonly Gtk.Label linkLabel;
        private readonly Gtk.Label arabicLabel;
        private readonly Gtk.Label fallback;

        public Gtk.Box Root { get; } = Horizontal(0);
        public Gtk.Label LinkLabel => linkLabel;
        public Gtk.Label FallbackLabel => fallback;

        public LinkOrLabel(string fallbackStyle = "dimmed", string? extraClass = null, bool noneEllipsize = false)
        {
            link = Gtk.Button.New();
            link.AddCssClass("flat");
            link.AddCssClass("tilawa-link");
            if (extraClass != null) link.AddCssClass(extraClass);
            linkLabel = Label("", extraClass == "tilawa-row-title" ? null : "dimmed");
            if (noneEllipsize) linkLabel.Ellipsize = Pango.EllipsizeMode.None;
            arabicLabel = ArabicLabel("", "dimmed");
            arabicLabel.Visible = false;
            var box = Horizontal(8);
            box.Append(linkLabel);
            box.Append(arabicLabel);
            link.Child = box;
            var clickState = state;
            link.OnClicked += (_, _) => clickState.OnClick?.Invoke();

            fallback = Label("", fallbackStyle);
            if (extraClass != null) fallback.AddCssClass(extraClass);
            if (noneEllipsize) fallback.Ellipsize = Pango.EllipsizeMode.None;

            Root.Append(link);
            Root.Append(fallback);
        }

        public void Bind(string text, Action? onClick, string? arabic = null)
        {
            state.OnClick = onClick;
            var isLink = onClick != null;
            if (link.Visible != isLink) link.Visible = isLink;
            if (fallback.Visible == isLink) fallback.Visible = !isLink;
            if (isLink)
            {
                UpdateLabel(linkLabel, text);
                var hasArabic = !string.IsNullOrEmpty(arabic);
                if (arabicLabel.Visible != hasArabic) arabicLabel.Visible = hasArabic;
                if (hasArabic) UpdateLabel(arabicLabel, arabic!);
            }
            else
            {
                UpdateLabel(fallback, text);
            }
        }
    }

    private sealed class QueueRowHolder
    {
        private sealed class RowState
        {
            public required WeakReference<MainWindow> Owner;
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

        public QueueRowHolder(MainWindow owner)
        {
            state = new RowState { Owner = new WeakReference<MainWindow>(owner) };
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
                if (rowState.Entry is not { } entry || !rowState.Owner.TryGetTarget(out var main)) return;
                switch (rowState.Kind)
                {
                    case QueueItemKind.PlayedRow:
                        main.playback.PlayPlayed(entry.Id);
                        break;
                    case QueueItemKind.CurrentRow:
                        main.playback.Toggle();
                        break;
                    case QueueItemKind.UpcomingRow:
                        main.playback.PlayQueued(entry.Id);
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
                if (rowState.Entry is not { } entry || !rowState.Owner.TryGetTarget(out var main)) return;
                var recording = entry.Track.Recording;
                var transportMenu = Gio.Menu.New();
                switch (rowState.Kind)
                {
                    case QueueItemKind.PlayedRow:
                        item(transportMenu, L.T("Play"), () => main.playback.PlayPlayed(entry.Id));
                        item(transportMenu, L.T("Play Next"), () => main.playback.Enqueue(entry.Track, next: true));
                        item(transportMenu, L.T("Add to Queue"), () => main.playback.Enqueue(entry.Track, next: false));
                        break;
                    case QueueItemKind.CurrentRow:
                        item(transportMenu, L.T("Play"), main.playback.Play);
                        break;
                    case QueueItemKind.UpcomingRow:
                        item(transportMenu, L.T("Play"), () => main.playback.PlayQueued(entry.Id));
                        break;
                }
                model.AppendSection(null, transportMenu);

                var links = Gio.Menu.New();
                if (main.library.Reciter(recording.Reciter) != null)
                    item(links, L.T("Go to Reciter"), () => main.OpenReciter(recording.Reciter));
                if (main.library.Edition(recording.Edition) != null)
                    item(links, L.T("Go to Recording"), () => main.OpenEdition(recording.Edition, recording.ChapterId));
                model.AppendSection(null, links);

                var libraryMenu = Gio.Menu.New();
                item(libraryMenu, main.library.IsFavorite(recording) ? L.T("Remove from Favorites") : L.T("Add to Favorites"),
                    () => main.ChangeLibrary(() => main.library.ToggleFavorite(recording)));
                var addMenu = Gio.Menu.New();
                foreach (var collection in main.library.Collections.Where(c => !c.IsFavorites))
                    if (collection.Items.Any(i => i.Recording.Key == recording.Key)) addMenu.Append(collection.Name, null);
                    else item(addMenu, collection.Name, () => main.ChangeLibrary(() => main.library.AddToCollection(collection.Id, recording)));
                item(addMenu, L.T("New Collection…"), () => main.NameCollection(adding: recording));
                libraryMenu.AppendSubmenu(L.T("Add to Collection"), addMenu);
                model.AppendSection(null, libraryMenu);

                if (rowState.Kind == QueueItemKind.UpcomingRow)
                {
                    var context = Gio.Menu.New();
                    if (main.queueUpcomingIndex.TryGetValue(entry.Id, out var i))
                    {
                        if (i > 0) item(context, L.T("Move Up"), () => main.playback.MoveQueued(entry.Id, main.upcomingEntries[i - 1].Id));
                        if (i < main.upcomingEntries.Length - 1) item(context, L.T("Move Down"), () => main.playback.MoveQueued(entry.Id, main.upcomingEntries[i + 1].Id));
                    }
                    item(context, L.T("Remove from Queue"), () => main.playback.RemoveQueued(entry.Id));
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
                    && rowState.Owner.TryGetTarget(out var main) && Guid.TryParseExact(source, "N", out var id))
                    main.playback.MoveQueued(id, target.Id);
            }, () =>
            {
                if (rowState.Kind == QueueItemKind.UpcomingRow && rowState.Entry is { } entry
                    && rowState.Owner.TryGetTarget(out var main)
                    && main.queueUpcomingIndex.TryGetValue(entry.Id, out var position))
                    main.queueSelection?.SetSelected((uint)(main.queueUpcomingOffset + position));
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

            if (item.Entry is not { } entry || !state.Owner.TryGetTarget(out var main)) return;
            var recording = entry.Track.Recording;
            var chapter = entry.Track.Chapter;
            var name = chapter.DisplayName;
            var reciter = entry.Track.Reciter.DisplayName;
            var description = $"{name}, {reciter}";
            var rowLabel = isPlayed ? L.F("{0}, listened", description) : description;
            AccessibleName(Root, rowLabel);
            AccessibleListItemName(Root, rowLabel);
            SetTileText(numberTile, L.Number(chapter.Id));

            var editionAction = main.library.Edition(recording.Edition) != null
                ? () =>
                {
                    if (state.Owner.TryGetTarget(out var m) && state.Entry is { } e)
                        m.OpenEdition(e.Track.Edition.Key, e.Track.Chapter.Id);
                }
            : (Action?)null;
            titleLink.Bind(name, editionAction);
            secondaryName.Bind(chapter.SecondaryName);

            var reciterAction = main.library.Reciter(recording.Reciter) != null
                ? () =>
                {
                    if (state.Owner.TryGetTarget(out var m) && state.Entry is { } e)
                        m.OpenReciter(e.Track.Reciter.Key);
                }
            : (Action?)null;
            reciterLink.Bind(reciter, reciterAction);
            editionLink.Bind(main.RecordingDisplayName(recording), editionAction);

            var actionsLabel = L.F("Actions for {0}", name);
            menu.TooltipText = actionsLabel;
            AccessibleName(menu, actionsLabel);
            var durationText = main.durations.TryGetValue(DurationKey(entry.Track), out var known) && known > 0
                ? Names.Time(known) : "";
            UpdateLabel(DurationLabel, durationText);
            RefreshPlayback();
        }

        public void RefreshPlayback()
        {
            if (state.Entry is not { } entry || !state.Owner.TryGetTarget(out var main)) return;
            SetTransport(playButton, state.Kind == QueueItemKind.CurrentRow && main.playback.WantsPlayback, entry.Track.Chapter.DisplayName);
        }

        public void Unbind()
        {
            state.Entry = null;
            AccessibleListItemName(Root, null);
            Root.RemoveCssClass("tilawa-drop");
            Root.RemoveCssClass("tilawa-dragging");
        }
    }

    internal sealed class CollectionColumns(bool showsAdded)
    {
        public Gtk.SizeGroup Surah { get; } = Gtk.SizeGroup.New(Gtk.SizeGroupMode.Horizontal);
        public Gtk.SizeGroup Reciter { get; } = Gtk.SizeGroup.New(Gtk.SizeGroupMode.Horizontal);
        public Gtk.SizeGroup Riwayah { get; } = Gtk.SizeGroup.New(Gtk.SizeGroupMode.Horizontal);
        public Gtk.SizeGroup Recording { get; } = Gtk.SizeGroup.New(Gtk.SizeGroupMode.Horizontal);
        public Gtk.SizeGroup Ayat { get; } = Gtk.SizeGroup.New(Gtk.SizeGroupMode.Horizontal);
        public Gtk.SizeGroup Time { get; } = Gtk.SizeGroup.New(Gtk.SizeGroupMode.Horizontal);
        public Gtk.SizeGroup? Added { get; } = showsAdded ? Gtk.SizeGroup.New(Gtk.SizeGroupMode.Horizontal) : null;
    }

    private string RecordingDisplayName(Recording recording) =>
        library.Edition(recording.Edition)?.RecordingName ?? library.StyleName(recording);

    private static Gtk.Box PlayingBars()
    {
        var bars = Horizontal(2);
        bars.Valign = Gtk.Align.Center;
        bars.Halign = Gtk.Align.Center;
        bars.CanTarget = false;
        bars.AddCssClass("tilawa-playing-bars");
        foreach (var height in new[] { 7, 11, 6 })
        {
            var bar = Vertical(0);
            bar.SetSizeRequest(2, height);
            bar.Valign = Gtk.Align.Center;
            bar.AddCssClass("tilawa-playing-bar");
            bars.Append(bar);
        }
        return bars;
    }

    private Gtk.Box SurahNames(Recording recording, ChapterInfo? chapter, bool editionRow, bool queueRow,
        bool showCredits = true, Gtk.Widget? indicator = null, CollectionColumns? collectionColumns = null)
    {
        var names = Vertical(1);
        names.Hexpand = true;
        names.Valign = Gtk.Align.Center;
        var name = ChapterName(recording);
        var titleRow = Horizontal(6);
        Gtk.Widget primary;
        if (editionRow)
        {
            var heading = Label(name, "heading");
            heading.AddCssClass("tilawa-row-title");
            primary = heading;
        }
        else
        {
            var link = EditionLink(recording, name, recording.ChapterId);
            link.AddCssClass("tilawa-row-title");
            primary = link;
        }
        if (collectionColumns != null)
        {
            // Reserve the primary title before distributing spare width to the reciter.
            // Cap the reservation so long titles can still shrink on narrow windows.
            var label = primary is Gtk.Button button ? button.Child as Gtk.Label : primary as Gtk.Label;
            if (label != null) label.WidthChars = Math.Min(name.Length, 10);
            collectionColumns.Surah.AddWidget(names);
        }
        titleRow.Append(primary);

        if (indicator != null) titleRow.Append(indicator);
        if (chapter?.SecondaryName is { Length: > 0 } arabic)
            titleRow.Append(SecondarySurahName(arabic));
        names.Append(titleRow);

        if (showCredits && !editionRow)
        {
            var credits = Horizontal(queueRow ? 2 : 4);
            credits.Append(ReciterLink(recording));
            credits.Append(Label("·", "dimmed"));
            if (!queueRow)
            {
                credits.Append(Label(library.RiwayahShortName(recording), "dimmed"));
                credits.Append(Label("·", "dimmed"));
            }
            var edLink = EditionLink(recording, RecordingDisplayName(recording), recording.ChapterId);
            if (queueRow && edLink is Gtk.Button edBtn && edBtn.Child is Gtk.Label edLabel)
                edLabel.Ellipsize = Pango.EllipsizeMode.None;
            else if (queueRow && edLink is Gtk.Label edLbl)
                edLbl.Ellipsize = Pango.EllipsizeMode.None;
            credits.Append(edLink);
            names.Append(credits);
        }
        return names;
    }

    // The primary title gets its natural width first. Paint only in the space left
    // by GTK on this allocation, including after a resize or a duration arriving.
    private static Gtk.DrawingArea SecondarySurahName(string arabic)
    {
        var name = Gtk.DrawingArea.New();
        name.Hexpand = true;
        name.AddCssClass("tilawa-arabic");
        name.AddCssClass("dimmed");
        AccessibleName(name, arabic);
        name.SetDrawFunc((widget, cr, width, height) =>
        {
            using var layout = widget.CreatePangoLayout(arabic);
            layout.GetPixelExtents(out var inkBounds, out var logical);
            if (Math.Max(logical.Width, inkBounds.Width) > width || inkBounds.Height > height) return;
            SurahArtwork.GetWidgetColor(widget.Handle.DangerousGetHandle(), out var ink);
            SurahArtwork.ShowLayout(cr.Handle.DangerousGetHandle(), layout.Handle.DangerousGetHandle(),
                -inkBounds.X, (height - inkBounds.Height) / 2.0 - inkBounds.Y, in ink);
        });
        return name;
    }

    private void PopulateRecordingActions(Gio.Menu model, Action<Gio.Menu, string, Action> add, Recording recording, Action? play)
    {
        if (play != null) add(model, L.T("Play"), play);
        add(model, L.T("Go to Reciter"), () => OpenReciter(recording.Reciter));
        add(model, L.T("Go to Recording"), () => OpenEdition(recording.Edition, recording.ChapterId));
        add(model, library.IsFavorite(recording) ? L.T("Remove from Favorites") : L.T("Add to Favorites"),
            () => ChangeLibrary(() => library.ToggleFavorite(recording)));
        var destinations = Gio.Menu.New();
        foreach (var collection in library.Collections.Where(c => !c.IsFavorites))
            if (collection.Items.Any(i => i.Recording.Key == recording.Key)) destinations.Append(collection.Name, null);
            else add(destinations, collection.Name, () => ChangeLibrary(() => library.AddToCollection(collection.Id, recording)));
        add(destinations, L.T("New Collection…"), () => NameCollection(adding: recording));
        model.AppendSubmenu(L.T("Add to Collection"), destinations);
        if (library.Resolve(recording) is { } track)
        {
            add(model, L.T("Play Next"), () => playback.Enqueue(track, true));
            add(model, L.T("Add to Queue"), () => playback.Enqueue(track, false));
        }
    }

    private static void SetTransport(Gtk.Button button, bool pause, string? surah = null)
    {
        var icon = pause ? "media-playback-pause-symbolic" : "media-playback-start-symbolic";
        if (button.IconName != icon)
        {
            button.IconName = icon;
            button.Child?.SetDirection(Gtk.TextDirection.Ltr);
        }
        // Recycled rows can switch surahs without changing the play icon.
        var label = surah == null ? pause ? L.T("Pause") : L.T("Play")
            : pause ? L.F("Pause {0}", surah) : L.F("Play {0}", surah);
        if (button.TooltipText == label) return;
        button.TooltipText = label;
        AccessibleName(button, label);
    }

    private static void UpdateFavoriteButton(Gtk.Button button, bool isFav)
    {
        var icon = isFav ? "starred-symbolic" : "non-starred-symbolic";
        if (button.IconName != icon) button.IconName = icon;
        if (isFav) button.AddCssClass("accent");
        else button.RemoveCssClass("accent");
        var tip = isFav ? L.T("Remove from Favorites") : L.T("Add to Favorites");
        if (button.TooltipText != tip)
        {
            button.TooltipText = tip;
            AccessibleName(button, tip);
        }
    }

    private static (CatalogKey, int, string) DurationKey(Track track) => (track.Edition.Key, track.Chapter.Id, track.Edition.Revision);

    private void ScheduleDurationProbe()
    {
        if (lifetime.IsCancellationRequested) return;
        if (durationProbeTimer != 0)
        {
            GLib.Source.Remove(durationProbeTimer);
            durationProbeTimer = 0;
        }
        durationProbeTimer = GLib.Functions.TimeoutAdd(0, 120, () =>
        {
            durationProbeTimer = 0;
            ProbeVisibleDurations();
            return false;
        });
    }

    private void ProbeVisibleDurations()
    {
        if (lifetime.IsCancellationRequested || pendingProbesByUri.Count >= 2) return;

        if (CurrentRoute != null && reciterProfile != null)
        {
            foreach (var (row, label, track) in reciterProfile.RealizedProbeTargets())
            {
                if (!TryProbeRow(row, label, track, reciterProfile.Scroll)) continue;
                if (pendingProbesByUri.Count >= 2) return;
            }
        }
        else if (IsCollection && CurrentRoute == null)
        {
            foreach (var holder in realizedCollectionRows.Values)
            {
                if (holder.Track is not { } track) continue;
                if (!TryProbeRow(holder.Root, holder.DurationLabel, track, collectionHost)) continue;
                if (pendingProbesByUri.Count >= 2) return;
            }
        }

        if (queuePane.ShowSidebar && queueScroll != null)
        {
            foreach (var holder in realizedQueueRows.Values)
            {
                if (holder.Entry is not { } entry) continue;
                if (!TryProbeRow(holder.Root, holder.DurationLabel, entry.Track, queueScroll)) continue;
                if (pendingProbesByUri.Count >= 2) return;
            }
        }
    }

    private bool TryProbeRow(Gtk.Widget row, Gtk.Label label, Track track, Gtk.ScrolledWindow viewport)
    {
        if (!row.GetMapped() || !row.ComputeBounds(viewport, out var bounds)) return false;
        using (bounds)
        {
            if (bounds!.GetY() + bounds.GetHeight() < 0 || bounds!.GetY() > viewport.GetHeight()) return false;
        }
        var key = DurationKey(track);
        if (durations.TryGetValue(key, out var known))
        {
            UpdateLabel(label, known > 0 ? Names.Time(known) : "");
            return false;
        }
        if (pendingProbeKeys.Contains(key)) return false;
        if (failedProbeUntil.TryGetValue(key, out var retryAt) && Environment.TickCount64 < retryAt) return false;
        return ProbeDuration(track.Edition.Core.AudioUrl(track.Chapter.Id), key);
    }

    private bool ProbeDuration(string uri, (CatalogKey, int, string) key)
    {
        if (pendingProbesByUri.Count >= 2 || pendingProbeKeys.Contains(key) || pendingProbesByUri.ContainsKey(uri))
            return false;

        pendingProbesByUri[uri] = key;
        pendingProbeKeys.Add(key);
        _ = RunDurationProbeAsync(uri, key);
        return true;
    }

    private async Task RunDurationProbeAsync(string uri, (CatalogKey Edition, int ChapterId, string Revision) key)
    {
        long? length = null;
        try
        {
            length = await Mp3DurationProber.ProbeAsync(uri, lifetime.Token).ConfigureAwait(false);
        }
        catch
        {
            length = null;
        }

        GLib.Functions.IdleAdd(GLib.Constants.PRIORITY_DEFAULT_IDLE, () =>
        {
            CompleteDurationProbe(uri, key, length);
            return false;
        });
    }

    private void CompleteDurationProbe(string uri, (CatalogKey Edition, int ChapterId, string Revision) key, long? length)
    {
        if (pendingProbesByUri.TryGetValue(uri, out var activeKey) && activeKey == key)
            pendingProbesByUri.Remove(uri);
        pendingProbeKeys.Remove(key);
        if (lifetime.IsCancellationRequested) return;

        if (length is > 0)
        {
            failedProbeUntil.Remove(key);
            durations[key] = length.Value;
            ApplyKnownDuration(key, length.Value);
        }
        else
        {
            failedProbeUntil[key] = Environment.TickCount64 + 30_000;
        }

        ProbeVisibleDurations();
    }

    private void StopPageDurationProbes()
    {
        if (durationProbeTimer != 0)
        {
            GLib.Source.Remove(durationProbeTimer);
            durationProbeTimer = 0;
        }
    }

    private void StopDurationProbes()
    {
        StopPageDurationProbes();
        pendingProbesByUri.Clear();
        pendingProbeKeys.Clear();
    }

    private static void UpdateLabel(Gtk.Label label, string value)
    {
        if (label.Label_ != value) label.Label_ = value;
    }
}
