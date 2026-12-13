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

    // Persistent virtualized Queue widgets.
    private bool queueViewBuilt;
    private Gtk.Box? queueCurrentSlot;
    private Gtk.Box? queueUpcomingHeader;
    private Gtk.Button? queueClearButton;
    private Gtk.Label? queueEmptyLabel;
    private Gtk.ScrolledWindow? queueScroll;
    private Gtk.ListView? queueListView;
    private Gtk.StringList? queueModel;
    private Gtk.SingleSelection? queueSelection;
    private (Guid? Current, Guid[] Upcoming)? queueIdentity;
    private QueueEntry[] upcomingEntries = [];
    private readonly Dictionary<Guid, int> queueUpcomingIndex = [];
    private readonly Dictionary<Guid, QueueEntry> queueUpcomingById = [];
    private readonly Dictionary<nint, QueueRowHolder> realizedQueueRows = [];
    private readonly Stack<QueueRowHolder> queueRowPool = [];
    private readonly List<(Gtk.ListBoxRow Row, Gtk.Button Play, Recording Recording)> queuePlayers = [];

    private (Gtk.Widget Row, Gtk.Label Label, Track Track)? queueCurrentDuration;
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
        var heading = Label(L.T("Not Playing"), "heading");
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
        UpdateRowPlayback(queuePlayers);
        reciterProfile?.RefreshPlayback();
        RefreshHistoryPlayback();
        RefreshCollectionPlayback();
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
        if (queueCurrentDuration is { } qCur && DurationKey(qCur.Track) == key)
            UpdateLabel(qCur.Label, formatted);
        foreach (var row in realizedQueueRows.Values)
            if (row.Entry is { } entry && DurationKey(entry.Track) == key)
                UpdateLabel(row.DurationLabel, formatted);
    }

    private void EnsureQueueView()
    {
        if (queueViewBuilt) return;
        queueViewBuilt = true;

        var top = Pad(Vertical(12), 8, 10);
        top.MarginBottom = 0;
        queueCurrentSlot = Vertical();
        top.Append(queueCurrentSlot);

        queueUpcomingHeader = Horizontal(9);
        var heading = Label(L.T("Up Next"), "title-3");
        heading.Hexpand = true;
        queueUpcomingHeader.Append(heading);
        queueClearButton = Button(L.T("Clear"), playback.ClearUpcoming);
        queueUpcomingHeader.Append(queueClearButton);
        top.Append(queueUpcomingHeader);

        queueEmptyLabel = Label("", "dimmed", wrap: true);
        top.Append(queueEmptyLabel);
        queueBody.Append(top);

        queueModel = Gtk.StringList.New([]);
        var selection = Gtk.SingleSelection.New(queueModel);
        selection.Autoselect = false;
        selection.CanUnselect = true;
        queueSelection = selection;
        var factory = Gtk.SignalListItemFactory.New();
        factory.OnSetup += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item) return;
            item.Activatable = true;
            item.Selectable = true;
            item.Focusable = true;
            var holder = queueRowPool.Count > 0 ? queueRowPool.Pop() : new QueueRowHolder(this);
            realizedQueueRows[item.Handle.DangerousGetHandle()] = holder;
            item.Child = holder.Root;
        };
        factory.OnBind += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item) return;
            if (!realizedQueueRows.TryGetValue(item.Handle.DangerousGetHandle(), out var holder)) return;
            if (item.GetItem() is Gtk.StringObject idObj && Guid.TryParseExact(idObj.GetString(), "N", out var id)
                && queueUpcomingById.TryGetValue(id, out var entry))
            {
                holder.Bind(entry);
            }
        };
        factory.OnUnbind += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item) return;
            if (realizedQueueRows.TryGetValue(item.Handle.DangerousGetHandle(), out var holder))
                holder.Unbind();
        };
        factory.OnTeardown += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item) return;
            if (realizedQueueRows.Remove(item.Handle.DangerousGetHandle(), out var holder))
            {
                item.Child = null;
                queueRowPool.Push(holder);
            }
        };

        queueListView = Gtk.ListView.New(selection, factory);
        queueListView.AddCssClass("tilawa-queue-list");
        queueListView.SingleClickActivate = false;
        queueListView.MarginStart = 6;
        queueListView.MarginEnd = 6;
        queueListView.MarginTop = 8;
        queueListView.MarginBottom = 10;
        queueListView.OnActivate += (_, args) =>
        {
            if (args.Position < (uint)upcomingEntries.Length)
                playback.PlayQueued(upcomingEntries[args.Position].Id);
        };

        queueScroll = Scroll(queueListView);
        queueScroll.Vadjustment!.OnValueChanged += (_, _) => ScheduleDurationProbe();
        queueBody.Append(queueScroll);
    }

    private void RenderQueue()
    {
        EnsureQueueView();
        var upcoming = playback.Upcoming.ToArray();
        var current = playback.Current;
        var upcomingIds = new Guid[upcoming.Length];
        for (var i = 0; i < upcoming.Length; i++) upcomingIds[i] = upcoming[i].Id;

        if (queueIdentity is { } old && old.Current == current?.Id && old.Upcoming.SequenceEqual(upcomingIds))
            return;

        var prevUpcoming = queueIdentity?.Upcoming;
        var currentChanged = !queueIdentity.HasValue || queueIdentity.Value.Current != current?.Id;
        queueIdentity = (current?.Id, upcomingIds);
        upcomingEntries = upcoming;
        queueUpcomingById.Clear();
        queueUpcomingIndex.Clear();
        for (var i = 0; i < upcoming.Length; i++)
        {
            queueUpcomingById[upcoming[i].Id] = upcoming[i];
            queueUpcomingIndex[upcoming[i].Id] = i;
        }

        if (currentChanged && queueCurrentSlot != null)
        {
            queuePlayers.Clear();
            queueCurrentDuration = null;
            for (var child = queueCurrentSlot.GetFirstChild(); child != null; child = queueCurrentSlot.GetFirstChild())
                queueCurrentSlot.Remove(child);
            if (current != null)
            {
                var playingList = List(false);
                playingList.Append(SurahRow(current.Track.Recording, current.Track.Chapter, current.Track.Reciter.DisplayName,
                    playback.Play, queueRow: true, styleMenu: true, resolvedTrack: current.Track));
                queueCurrentSlot.Append(playingList);
            }
            else queueCurrentSlot.Append(Label(L.T("Nothing playing"), "dimmed"));
        }

        if (queueClearButton != null) queueClearButton.Visible = upcoming.Length > 0;
        if (queueEmptyLabel != null)
        {
            queueEmptyLabel.Visible = upcoming.Length == 0;
            if (upcoming.Length == 0)
                queueEmptyLabel.Label_ = current == null ? L.T("Play a surah or add one from its menu.") : L.T("No upcoming surahs.");
        }

        if (queueScroll != null) queueScroll.Visible = upcoming.Length > 0;

        if (queueModel != null)
        {
            if (prevUpcoming != null && prevUpcoming.Length == upcomingIds.Length + 1
                && prevUpcoming.AsSpan(1).SequenceEqual(upcomingIds))
            {
                queueModel.Remove(0);
            }
            else
            {
                var idStrings = new string[upcomingIds.Length];
                for (var i = 0; i < upcomingIds.Length; i++) idStrings[i] = upcomingIds[i].ToString("N");
                queueModel.Splice(0, queueModel.GetNItems(), idStrings);
            }
        }

        UpdateRowPlayback(queuePlayers);
        GLib.Functions.IdleAdd(200, () =>
        {
            ProbeVisibleDurations();
            return false;
        });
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
            linkLabel = Label("", "accent");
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
            public QueueEntry? Entry;
        }

        private readonly RowState state;
        private readonly Gtk.Label numberTile;
        private readonly LinkOrLabel titleLink;
        private readonly SecondaryNameView secondaryName;
        private readonly LinkOrLabel reciterLink;
        private readonly LinkOrLabel editionLink;
        private readonly Gtk.MenuButton menu;

        public Gtk.Box Root { get; }
        public Gtk.Label DurationLabel { get; }
        public QueueEntry? Entry => state.Entry;

        public QueueRowHolder(MainWindow owner)
        {
            state = new RowState { Owner = new WeakReference<MainWindow>(owner) };
            var rowState = state;
            Root = Pad(Horizontal(3), 4, 7);

            var grip = Gtk.Image.NewFromIconName("list-drag-handle-symbolic");
            grip.TooltipText = L.T("Drag to reorder");
            grip.AddCssClass("dimmed");
            Root.Append(grip);

            numberTile = NumberTile(1);
            var transport = Gtk.Overlay.New();
            transport.AddCssClass("tilawa-profile-transport");
            transport.Child = numberTile;
            var play = Icon("media-playback-start-symbolic", L.T("Play"), () =>
            {
                if (rowState.Entry is { } entry && rowState.Owner.TryGetTarget(out var main))
                    main.playback.PlayQueued(entry.Id);
            });
            transport.AddOverlay(play);
            Root.AddCssClass("tilawa-profile-surah");
            Root.Append(transport);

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

            Root.Append(names);

            DurationLabel = Label("", "tilawa-duration");
            DurationLabel.Xalign = 1;
            DurationLabel.Ellipsize = Pango.EllipsizeMode.None;
            Root.Append(DurationLabel);

            menu = MenuButton(Root, "view-more-symbolic", L.T("More actions"), (model, item) =>
            {
                if (rowState.Entry is not { } entry || !rowState.Owner.TryGetTarget(out var main)) return;
                var recording = entry.Track.Recording;
                var transportMenu = Gio.Menu.New();
                item(transportMenu, L.T("Play"), () => main.playback.PlayQueued(entry.Id));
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

                var context = Gio.Menu.New();
                if (main.queueUpcomingIndex.TryGetValue(entry.Id, out var i))
                {
                    if (i > 0) item(context, L.T("Move Up"), () => main.playback.MoveQueued(entry.Id, main.upcomingEntries[i - 1].Id));
                    if (i < main.upcomingEntries.Length - 1) item(context, L.T("Move Down"), () => main.playback.MoveQueued(entry.Id, main.upcomingEntries[i + 1].Id));
                }
                item(context, L.T("Remove from Queue"), () => main.playback.RemoveQueued(entry.Id));
                model.AppendSection(null, context);
            });
            AccessibleName(menu, L.T("Queue actions"));
            Root.Append(menu);
            Context(Root, menu);
            DragItem(Root, "queue", () => rowState.Entry?.Id.ToString("N") ?? "", (source, _) =>
            {
                if (rowState.Entry is { } target && rowState.Owner.TryGetTarget(out var main) && Guid.TryParseExact(source, "N", out var id))
                    main.playback.MoveQueued(id, target.Id);
            }, () =>
            {
                if (rowState.Entry is { } entry && rowState.Owner.TryGetTarget(out var main)
                    && main.queueUpcomingIndex.TryGetValue(entry.Id, out var position))
                    main.queueSelection?.SetSelected((uint)position);
            });
        }

        public void Bind(QueueEntry entry)
        {
            state.Entry = entry;
            if (!state.Owner.TryGetTarget(out var main)) return;
            var recording = entry.Track.Recording;
            var chapter = entry.Track.Chapter;
            var name = chapter.DisplayName;
            var reciter = entry.Track.Reciter.DisplayName;
            AccessibleName(Root, $"{name}, {reciter}");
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
        }

        public void Unbind()
        {
            state.Entry = null;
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

    private Gtk.ListBoxRow SurahRow(Recording recording, ChapterInfo? chapter, string metadata, Action? play,
        bool editionRow = false, bool queueRow = false, bool styleMenu = true, bool reorderable = false,
        Gtk.Widget? leadingAction = null, Gtk.Widget? trailingAction = null,
        Action<Gio.Menu, Action<Gio.Menu, string, Action>>? menuItems = null,
        Track? resolvedTrack = null, Session? session = null,
        CollectionColumns? collectionColumns = null, string? addedText = null)
    {
        var row = Gtk.ListBoxRow.New();
        // Activation and menu Play use the source queue. Only the inline button toggles.
        SetRowAction(row, play);
        var line = Pad(Horizontal(queueRow ? 3 : collectionColumns != null ? 6 : 8), 4, 7);
        if (leadingAction != null) line.Append(leadingAction);
        if (reorderable)
        {
            var grip = Gtk.Image.NewFromIconName("list-drag-handle-symbolic");
            grip.TooltipText = L.T("Drag to reorder");
            grip.AddCssClass("dimmed");
            line.Append(grip);
        }
        else if (queueRow)
        {
            var spacer = Gtk.Box.New(Gtk.Orientation.Horizontal, 0);
            spacer.SetSizeRequest(16, 16);
            line.Append(spacer);
        }
        if (!queueRow)
        {
            var isFav = library.IsFavorite(recording);
            var favorite = Icon(isFav ? "tilawa-heart-filled-symbolic" : "tilawa-heart-symbolic",
                isFav ? L.T("Remove from Favorites") : L.T("Add to Favorites"),
                () => ChangeLibrary(() => library.ToggleFavorite(recording)));
            if (isFav) favorite.AddCssClass("accent");
            line.Append(favorite);
        }
        var number = NumberTile(recording.ChapterId);
        var playButton = Icon("media-playback-start-symbolic", L.F("Play {0}", ChapterName(recording)), () =>
        {
            if (playback.IsCurrent(recording)) playback.Toggle(); else play?.Invoke();
        });
        playButton.Sensitive = play != null;
        var transport = Gtk.Overlay.New();
        transport.AddCssClass("tilawa-profile-transport");
        transport.Valign = Gtk.Align.Center;
        transport.Child = number;
        playButton.Valign = Gtk.Align.Fill;
        transport.AddOverlay(playButton);
        if (play != null) row.AddCssClass("tilawa-profile-surah");
        line.Append(transport);

        var name = ChapterName(recording);
        var position = session == null ? null : $"{Names.Time(session.Position)} / {Names.Time(session.Duration)}";
        var description = metadata.Length == 0 ? name : $"{name}, {metadata}";
        if (position != null) description = $"{name}, {position}, {metadata}";
        AccessibleName(row, play == null ? $"{description}, {AvailabilityLabel}" : description);
        var indicator = queueRow ? null : PlayingBars();
        Track? track = null;
        Gtk.Label? lengthLabel = null;
        if (play != null && (editionRow || queueRow || destination != History || collectionColumns != null))
        {
            track = resolvedTrack ?? library.Resolve(recording);
            if (track != null)
            {
                lengthLabel = Label("", "tilawa-duration");
                lengthLabel.Xalign = 1;
                lengthLabel.Ellipsize = Pango.EllipsizeMode.None;
                if (durations.TryGetValue(DurationKey(track), out var known) && known > 0) lengthLabel.Label_ = Names.Time(known);
                if (queueRow) queueCurrentDuration = (row, lengthLabel, track);
            }
        }
        var names = SurahNames(recording, chapter, editionRow, queueRow,
            showCredits: collectionColumns == null && !editionRow, indicator: indicator, collectionColumns: collectionColumns);
        line.Append(names);

        if (collectionColumns != null)
        {
            var reciterCell = Horizontal(0);
            reciterCell.Valign = Gtk.Align.Center;
            reciterCell.Append(ReciterLink(recording));
            collectionColumns.Reciter.AddWidget(reciterCell);
            line.Append(reciterCell);

            var riwayahLabel = Label(library.RiwayahShortName(recording), "dimmed");
            riwayahLabel.Valign = Gtk.Align.Center;
            collectionColumns.Riwayah.AddWidget(riwayahLabel);
            line.Append(riwayahLabel);

            Gtk.Widget recWidget = play == null
                ? Label(AvailabilityLabel, "dimmed")
                : EditionLink(recording, RecordingDisplayName(recording), recording.ChapterId);
            var recCell = Horizontal(0);
            recCell.Valign = Gtk.Align.Center;
            recCell.Append(recWidget);
            collectionColumns.Recording.AddWidget(recCell);
            line.Append(recCell);

            var ayatLabel = Label(chapter != null ? L.N(chapter.Ayahs, "{0} āyah", "{0} āyāt") : "", "dimmed");
            ayatLabel.Xalign = 1;
            ayatLabel.Ellipsize = Pango.EllipsizeMode.None;
            ayatLabel.Valign = Gtk.Align.Center;
            collectionColumns.Ayat.AddWidget(ayatLabel);
            line.Append(ayatLabel);

            var timeCell = lengthLabel ?? Label("", "tilawa-duration");
            timeCell.Xalign = 1;
            timeCell.Ellipsize = Pango.EllipsizeMode.None;
            timeCell.Valign = Gtk.Align.Center;
            collectionColumns.Time.AddWidget(timeCell);
            line.Append(timeCell);

            if (collectionColumns.Added is { } addedGroup)
            {
                var addedLabel = Label(addedText ?? "", "dimmed");
                addedLabel.Xalign = 1;
                addedLabel.Ellipsize = Pango.EllipsizeMode.None;
                addedLabel.MarginStart = 6;
                addedLabel.Valign = Gtk.Align.Center;
                addedGroup.AddWidget(addedLabel);
                line.Append(addedLabel);
            }
        }
        else if (editionRow)
        {
            if (metadata.Length > 0)
            {
                var ayat = Label(metadata, "dimmed");
                ayat.Xalign = 1;
                ayat.Valign = Gtk.Align.Center;
                line.Append(ayat);
            }
            if (lengthLabel != null) line.Append(lengthLabel);
        }
        else if (queueRow)
        {
            if (lengthLabel != null) line.Append(lengthLabel);
        }
        else
        {
            if (session != null && position != null)
            {
                var progress = Vertical(3);
                progress.Valign = Gtk.Align.Center;
                var time = Label(position);
                time.SetDirection(Gtk.TextDirection.Ltr);
                time.Halign = Gtk.Align.Center;
                progress.Append(time);
                var bar = Gtk.ProgressBar.New();
                bar.SetDirection(Gtk.TextDirection.Ltr);
                bar.Fraction = session.Duration > 0 ? Math.Clamp((double)session.Position / session.Duration, 0, 1) : 0;
                AccessibleName(bar, $"{name}, {position}");
                progress.Append(bar);
                line.Append(progress);
            }
            if (play == null || metadata.Length > 0)
            {
                var data = Vertical(2);
                data.Valign = Gtk.Align.Center;
                if (play == null && position != null) data.Append(Label(AvailabilityLabel, "dimmed"));
                if (metadata.Length > 0)
                {
                    var detail = Label(metadata, "dimmed");
                    detail.MaxWidthChars = 24;
                    detail.TooltipText = metadata;
                    data.Append(detail);
                }
                line.Append(data);
            }
            if (lengthLabel != null) line.Append(lengthLabel);
        }

        if (trailingAction != null) line.Append(trailingAction);
        if (styleMenu)
        {
            var menu = MenuButton(row, "view-more-symbolic", L.F("Actions for {0}", name), (model, item) =>
            {
                var transport = Gio.Menu.New();
                if (play != null) item(transport, L.T("Play"), play);
                if (!queueRow && (track ?? library.Resolve(recording)) is { } playable)
                {
                    item(transport, L.T("Play Next"), () => playback.Enqueue(playable, next: true));
                    item(transport, L.T("Add to Queue"), () => playback.Enqueue(playable, next: false));
                }
                model.AppendSection(null, transport);

                var links = Gio.Menu.New();
                if (library.Reciter(recording.Reciter) != null) item(links, L.T("Go to Reciter"), () => OpenReciter(recording.Reciter));
                if (library.Edition(recording.Edition) != null) item(links, L.T("Go to Recording"), () => OpenEdition(recording.Edition, recording.ChapterId));
                model.AppendSection(null, links);

                var libraryMenu = Gio.Menu.New();
                item(libraryMenu, library.IsFavorite(recording) ? L.T("Remove from Favorites") : L.T("Add to Favorites"),
                    () => ChangeLibrary(() => library.ToggleFavorite(recording)));
                var addMenu = Gio.Menu.New();
                foreach (var collection in library.Collections.Where(c => !c.IsFavorites))
                    if (collection.Items.Any(i => i.Recording.Key == recording.Key)) addMenu.Append(collection.Name, null);
                    else item(addMenu, collection.Name, () => ChangeLibrary(() => library.AddToCollection(collection.Id, recording)));
                item(addMenu, L.T("New Collection…"), () => NameCollection(adding: recording));
                libraryMenu.AppendSubmenu(L.T("Add to Collection"), addMenu);
                model.AppendSection(null, libraryMenu);

                if (menuItems != null)
                {
                    var context = Gio.Menu.New();
                    menuItems(context, item);
                    model.AppendSection(null, context);
                }
            });
            line.Append(menu);
            Context(row, menu);
        }

        row.Child = line;
        if (queueRow && play != null && playButton != null)
            queuePlayers.Add((row, playButton, recording));
        if (playback.IsCurrent(recording))
        {
            row.AddCssClass("tilawa-now-playing");
            if (indicator != null) indicator.Visible = true;
            if (playButton != null) SetTransport(playButton, playback.WantsPlayback, name);
        }
        return row;
    }

    private string RecordingDisplayName(Recording recording) =>
        library.Edition(recording.Edition)?.RecordingName ?? library.StyleName(recording);

    private static Gtk.Box PlayingBars()
    {
        var bars = Horizontal(2);
        bars.Valign = Gtk.Align.Center;
        bars.Visible = false;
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

    private void UpdateRowPlayback(IEnumerable<(Gtk.ListBoxRow Row, Gtk.Button Play, Recording Recording)> players)
    {
        foreach (var (row, control, recording) in players)
        {
            var current = playback.IsCurrent(recording);
            var marked = row.HasCssClass("tilawa-now-playing");
            if (current && !marked) row.AddCssClass("tilawa-now-playing");
            else if (!current && marked) row.RemoveCssClass("tilawa-now-playing");
            SetTransport(control, current && playback.WantsPlayback, ChapterName(recording));
        }
    }

    private static void UpdateHeartButton(Gtk.Button heart, bool isFav)
    {
        var icon = isFav ? "tilawa-heart-filled-symbolic" : "tilawa-heart-symbolic";
        if (heart.IconName != icon) heart.IconName = icon;
        if (isFav) heart.AddCssClass("accent");
        else heart.RemoveCssClass("accent");
        var tip = isFav ? L.T("Remove from Favorites") : L.T("Add to Favorites");
        if (heart.TooltipText != tip)
        {
            heart.TooltipText = tip;
            AccessibleName(heart, tip);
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
            if (queueCurrentDuration is { } cur)
            {
                var key = DurationKey(cur.Track);
                if (durations.TryGetValue(key, out var known))
                    UpdateLabel(cur.Label, known > 0 ? Names.Time(known) : "");
                else if (!pendingProbeKeys.Contains(key)
                    && (!failedProbeUntil.TryGetValue(key, out var retryAt) || Environment.TickCount64 >= retryAt))
                {
                    ProbeDuration(cur.Track.Edition.Core.AudioUrl(cur.Track.Chapter.Id), key);
                    if (pendingProbesByUri.Count >= 2) return;
                }
            }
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
