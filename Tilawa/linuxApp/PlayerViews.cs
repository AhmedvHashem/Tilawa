using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

internal sealed partial class MainWindow
{
    private readonly Gtk.Box playerNames = Vertical(3);
    private Gtk.Button playerPlay = null!;
    private readonly Gtk.Spinner playerSpinner = Gtk.Spinner.New();
    private Gtk.Button playerPrevious = null!;
    private Gtk.Button playerNext = null!;
    private Gtk.Button playerRetry = null!;
    private Gtk.VolumeButton volumeButton = null!;
    private readonly Gtk.Scale seek = Gtk.Scale.NewWithRange(Gtk.Orientation.Horizontal, 0, 1, 0.01);
    private readonly Gtk.Label elapsed = Label("0:00", "tilawa-duration");
    private readonly Gtk.Label duration = Label("0:00", "tilawa-duration");
    private readonly Gtk.Label ayah = Label("", "tilawa-ayah-pill");
    private readonly Gtk.Label playerState = Label("", "dimmed", wrap: true);
    private readonly Gtk.Box playerStatusLine = Horizontal(8);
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
    private readonly List<(Gtk.ListBoxRow Row, Gtk.Widget Indicator)> rowPlayingIndicators = [];
    private readonly List<(Gtk.Button Heart, Recording Recording)> rowHearts = [];

    private readonly List<(Gtk.Widget Row, Gtk.Label Label, Track Track)> pageDurationLabels = [];
    private (Gtk.Widget Row, Gtk.Label Label, Track Track)? queueCurrentDuration;
    private readonly Dictionary<(CatalogKey, int, string), long> durations = [];
    private readonly Dictionary<(CatalogKey, int, string), (GstPbutils.Discoverer Discoverer, bool Queue)> probes = [];
    private uint durationProbeTimer;

    private int? previousChapterId;
    private int? currentChapterId;
    private int? nextChapterId;
    private Gtk.DrawingArea previousCalligraphy = null!;
    private Gtk.DrawingArea currentCalligraphy = null!;
    private Gtk.DrawingArea nextCalligraphy = null!;
    private Gtk.Button playerCurrentLink = null!;
    private Gtk.MenuButton playerRecordingMenu = null!;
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

    private Gtk.Widget BuildPlayer()
    {
        previousCalligraphy = CalligraphyGlyph(62, 15, () => previousChapterId, align: -1);
        currentCalligraphy = CalligraphyGlyph(210, 22, () => currentChapterId, align: 0);
        nextCalligraphy = CalligraphyGlyph(62, 15, () => nextChapterId, align: 1);

        var player = Vertical(0);
        player.AddCssClass("tilawa-player-surface");
        var time = Horizontal(8);
        time.SetDirection(Gtk.TextDirection.Ltr);
        duration.Xalign = 1;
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
        playerPlay.Valign = Gtk.Align.Center;
        playerSpinner.SetSizeRequest(16, 16);
        var controls = Gtk.CenterBox.New();
        controls.StartWidget = playerPlay;
        var pager = Horizontal(0);
        pager.SetDirection(Gtk.TextDirection.Ltr);
        pager.AddCssClass("tilawa-surah-pager");
        var prevIcon = Gtk.Image.NewFromIconName("go-previous-symbolic");
        prevIcon.SetDirection(Gtk.TextDirection.Ltr);
        playerPrevious = Icon("go-previous-symbolic", L.T("Previous Surah"), playback.PreviousSurah);
        playerPrevious.SetDirection(Gtk.TextDirection.Ltr);
        playerPrevious.SetSizeRequest(108, 38);
        playerPrevious.Valign = Gtk.Align.Center;
        var previousContent = Horizontal(4);
        previousContent.SetDirection(Gtk.TextDirection.Ltr);
        previousContent.Halign = Gtk.Align.Start;
        previousContent.Append(prevIcon);
        previousContent.Append(previousCalligraphy);
        playerPrevious.Child = previousContent;
        var current = Vertical(1);
        current.SetSizeRequest(224, -1);
        current.Valign = Gtk.Align.Center;
        current.SetDirection(L.IsArabic ? Gtk.TextDirection.Rtl : Gtk.TextDirection.Ltr);
        playerCurrentLink = Gtk.Button.New();
        playerCurrentLink.AddCssClass("flat");
        playerCurrentLink.Halign = Gtk.Align.Center;
        playerCurrentLink.Child = currentCalligraphy;
        AccessibleName(playerCurrentLink, L.T("Go to Recording"));
        playerCurrentLink.OnClicked += (_, _) => { if (playback.Current is { } e) OpenEdition(e.Track.Edition.Key, e.Track.Chapter.Id); };
        current.Append(playerCurrentLink);
        current.Append(playerNames);
        playerNames.Halign = Gtk.Align.Center;
        playerNames.Valign = Gtk.Align.Center;
        var nextIcon = Gtk.Image.NewFromIconName("go-next-symbolic");
        nextIcon.SetDirection(Gtk.TextDirection.Ltr);
        playerNext = Icon("go-next-symbolic", L.T("Next Surah"), playback.NextSurah);
        playerNext.SetDirection(Gtk.TextDirection.Ltr);
        playerNext.SetSizeRequest(108, 38);
        playerNext.Valign = Gtk.Align.Center;
        var nextContent = Horizontal(4);
        nextContent.SetDirection(Gtk.TextDirection.Ltr);
        nextContent.Halign = Gtk.Align.End;
        nextContent.Append(nextCalligraphy);
        nextContent.Append(nextIcon);
        playerNext.Child = nextContent;
        pager.Append(playerPrevious);
        pager.Append(current);
        pager.Append(playerNext);
        controls.CenterWidget = pager;
        volumeButton = Gtk.VolumeButton.New();
        volumeButton.TooltipText = L.T("Volume");
        AccessibleName(volumeButton, L.T("Volume"));
        volumeButton.UseSymbolic = true;
        volumeButton.Value = playback.Volume;
        volumeButton.OnValueChanged += (_, args) => playback.Volume = args.Value;
        var trailing = Horizontal(2);
        playerRecordingMenu = MenuButton(controls, "view-more-symbolic", L.T("More actions"), (model, item) =>
        {
            if (playback.Current is not { } entry) return;
            PopulateRecordingActions(model, item, entry.Track.Recording, includeQueue: true);
        });
        AccessibleName(playerRecordingMenu, L.T("More actions"));
        Context(current, playerRecordingMenu);
        trailing.Append(playerRecordingMenu);
        trailing.Append(volumeButton);
        controls.EndWidget = trailing;

        playerState.Hexpand = true;
        playerStatusLine.Append(playerState);
        playerRetry = Button(L.T("Retry"), playback.Play, suggested: true);
        playerStatusLine.Append(playerRetry);

        var main = Pad(Vertical(3), 6, 16);
        main.MarginBottom = 1;
        main.Append(time);
        main.Append(controls);
        main.Append(playerStatusLine);

        lensBand = Horizontal(4);
        lensBand.SetDirection(Gtk.TextDirection.Ltr);
        lensBand.MarginStart = 16;
        lensBand.MarginEnd = 16;
        previousAyah = Icon("go-previous-symbolic", L.T("Previous Āyah"), playback.PreviousAyah);
        previousAyah.SetDirection(Gtk.TextDirection.Ltr);
        previousAyah.Child?.SetDirection(Gtk.TextDirection.Ltr);
        nextAyah = Icon("go-next-symbolic", L.T("Next Āyah"), playback.NextAyah);
        nextAyah.SetDirection(Gtk.TextDirection.Ltr);
        nextAyah.Child?.SetDirection(Gtk.TextDirection.Ltr);
        lens = new AyahLens(playback);
        lensBand.Append(previousAyah);
        lensBand.Append(lens.View);
        lensBand.Append(nextAyah);
        lensContainer = Vertical(0);
        lensContainer.AddCssClass("tilawa-lens-band");
        lensContainer.Append(lensBand);

        player.Append(main);
        player.Append(lensContainer);
        PlaybackChanged();
        return player;
    }

    private void ShowIdlePlayer()
    {
        var heading = Label(L.T("Nothing playing"), "heading");
        heading.Halign = Gtk.Align.Center;
        var subtitle = Label(L.T("Choose a surah to start listening"), "dimmed");
        subtitle.Halign = Gtk.Align.Center;
        subtitle.Ellipsize = Pango.EllipsizeMode.End;
        playerNames.Append(heading);
        playerNames.Append(subtitle);
    }

    private void PlaybackChanged()
    {
        var entry = playback.Current;
        playerCurrentLink.Visible = entry != null;
        playerRecordingMenu.Sensitive = entry != null;
        if (playerIdentity != entry?.Id || playerNames.GetFirstChild() == null)
        {
            draggingSeek = false;
            playerIdentity = entry?.Id;
            for (var child = playerNames.GetFirstChild(); child != null; child = playerNames.GetFirstChild()) playerNames.Remove(child);
            var recording = entry?.Track.Recording;

            if (entry == null || recording == null)
            {
                ShowIdlePlayer();
            }
            else
            {
                var byline = Horizontal(4);
                byline.Halign = Gtk.Align.Center;
                if (!L.IsArabic)
                {
                    byline.Append(EditionLink(recording, entry.Track.Chapter.DisplayName, recording.ChapterId));
                    byline.Append(Label("·", "dimmed"));
                }
                byline.Append(ReciterLink(recording));
                playerNames.Append(byline);
            }
        }

        var status = playback.State switch
        {
            PlaybackState.Preparing => L.T("Preparing…"),
            PlaybackState.Buffering => L.T("Buffering…"),
            PlaybackState.Interrupted => L.T("Playback interrupted"),
            PlaybackState.Ended => L.T("Playback ended"),
            PlaybackState.Failed => playback.Error ?? L.T("Playback failed"),
            _ => ""
        };
        if (status != playerState.Label_)
        {
            if (playback.State == PlaybackState.Failed)
                window.Announce(status, Gtk.AccessibleAnnouncementPriority.High);
            else if (playback.State is PlaybackState.Interrupted or PlaybackState.Ended)
                window.Announce(status, Gtk.AccessibleAnnouncementPriority.Medium);
        }
        playerState.Label_ = status;
        playerStatusLine.Visible = status.Length > 0;
        playerRetry.Visible = playback.State == PlaybackState.Failed && playback.Retryable;
        var loading = playback.State is PlaybackState.Preparing or PlaybackState.Buffering;
        if (loading)
        {
            if (playerPlay.Child != playerSpinner) playerPlay.Child = playerSpinner;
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
        UpdateRowPlayback(rowPlayers);
        UpdateRowPlayback(queuePlayers);
        if (destination == History && CurrentRoute == null && continueIdentity != entry?.Id) RenderBody(true);
        UpdatePlayerClock();
    }

    private void UpdatePlayerClock()
    {
        var elapsedText = draggingSeek ? elapsed.Label_ : Names.Time(playback.Position);
        var durationText = Names.Time(playback.Duration);
        if (elapsedText != elapsed.Label_ || durationText != duration.Label_)
        {
            if (!draggingSeek) elapsed.Label_ = elapsedText;
            duration.Label_ = durationText;
            AccessibleText(seek, Gtk.AccessibleProperty.ValueText, L.F("{0} of {1}", elapsedText, durationText));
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
        foreach (var item in pageDurationLabels)
            if (DurationKey(item.Track) == key) UpdateLabel(item.Label, formatted);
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
                    playback.Toggle, queueRow: true, styleMenu: true, resolvedTrack: current.Track));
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

    private sealed class QueueRowHolder
    {
        private readonly MainWindow owner;
        private readonly Gtk.Label numberTile;
        private readonly Gtk.Box names;
        private readonly Gtk.MenuButton menu;

        public Gtk.Box Root { get; }
        public Gtk.Label DurationLabel { get; }
        public QueueEntry? Entry { get; private set; }

        public QueueRowHolder(MainWindow owner)
        {
            this.owner = owner;
            Root = Pad(Horizontal(3), 4, 7);

            var grip = Gtk.Image.NewFromIconName("list-drag-handle-symbolic");
            grip.TooltipText = L.T("Drag to reorder");
            grip.AddCssClass("dimmed");
            Root.Append(grip);

            numberTile = NumberTile(1);
            var transport = Gtk.Overlay.New();
            transport.AddCssClass("tilawa-profile-transport");
            transport.Child = numberTile;
            var play = Icon("media-playback-start-symbolic", L.T("Play"), () => { if (Entry is { } entry) owner.playback.PlayQueued(entry.Id); });
            transport.AddOverlay(play);
            Root.AddCssClass("tilawa-profile-surah");
            Root.Append(transport);

            names = Vertical(1);
            names.Hexpand = true;
            names.Valign = Gtk.Align.Center;
            Root.Append(names);

            DurationLabel = Label("", "tilawa-duration");
            DurationLabel.Xalign = 1;
            DurationLabel.Ellipsize = Pango.EllipsizeMode.None;
            Root.Append(DurationLabel);

            menu = MenuButton(Root, "view-more-symbolic", L.T("More actions"), (model, item) =>
            {
                if (Entry is not { } entry) return;
                var recording = entry.Track.Recording;
                var transport = Gio.Menu.New();
                item(transport, L.T("Play"), () => owner.playback.PlayQueued(entry.Id));
                model.AppendSection(null, transport);

                var links = Gio.Menu.New();
                if (owner.library.Reciter(recording.Reciter) != null)
                    item(links, L.T("Go to Reciter"), () => owner.OpenReciter(recording.Reciter));
                if (owner.library.Edition(recording.Edition) != null)
                    item(links, L.T("Go to Recording"), () => owner.OpenEdition(recording.Edition, recording.ChapterId));
                model.AppendSection(null, links);

                var libraryMenu = Gio.Menu.New();
                item(libraryMenu, owner.library.IsFavorite(recording) ? L.T("Remove from Favorites") : L.T("Add to Favorites"),
                    () => owner.ChangeLibrary(() => owner.library.ToggleFavorite(recording)));
                var addMenu = Gio.Menu.New();
                foreach (var collection in owner.library.Collections.Where(c => !c.IsFavorites))
                    if (collection.Items.Any(i => i.Recording.Key == recording.Key)) addMenu.Append(collection.Name, null);
                    else item(addMenu, collection.Name, () => owner.ChangeLibrary(() => owner.library.AddToCollection(collection.Id, recording)));
                item(addMenu, L.T("New Collection…"), () => owner.NameCollection(adding: recording));
                libraryMenu.AppendSubmenu(L.T("Add to Collection"), addMenu);
                model.AppendSection(null, libraryMenu);

                var context = Gio.Menu.New();
                if (owner.queueUpcomingIndex.TryGetValue(entry.Id, out var i))
                {
                    if (i > 0) item(context, L.T("Move Up"), () => owner.playback.MoveQueued(entry.Id, owner.upcomingEntries[i - 1].Id));
                    if (i < owner.upcomingEntries.Length - 1) item(context, L.T("Move Down"), () => owner.playback.MoveQueued(entry.Id, owner.upcomingEntries[i + 1].Id));
                }
                item(context, L.T("Remove from Queue"), () => owner.playback.RemoveQueued(entry.Id));
                model.AppendSection(null, context);
            });
            AccessibleName(menu, L.T("Queue actions"));
            Root.Append(menu);
            Context(Root, menu);
            DragItem(Root, "queue", () => Entry?.Id.ToString("N") ?? "", (source, _) =>
            {
                if (Entry is { } target && Guid.TryParseExact(source, "N", out var id))
                    owner.playback.MoveQueued(id, target.Id);
            }, () =>
            {
                if (Entry is { } entry && owner.queueUpcomingIndex.TryGetValue(entry.Id, out var position))
                    owner.queueSelection?.SetSelected((uint)position);
            });
        }

        public void Bind(QueueEntry entry)
        {
            Entry = entry;
            var name = entry.Track.Chapter.DisplayName;
            var reciter = entry.Track.Reciter.DisplayName;
            AccessibleName(Root, $"{name}, {reciter}");
            SetTileText(numberTile, L.Number(entry.Track.Chapter.Id));
            for (var child = names.GetFirstChild(); child != null; child = names.GetFirstChild()) names.Remove(child);
            names.Append(owner.SurahNames(entry.Track.Recording, entry.Track.Chapter, false, true, showCredits: true,
                reserveDuration: () => string.IsNullOrEmpty(DurationLabel.Label_)));
            var actionsLabel = L.F("Actions for {0}", name);
            menu.TooltipText = actionsLabel;
            AccessibleName(menu, actionsLabel);
            var durationText = owner.durations.TryGetValue(DurationKey(entry.Track), out var known) && known > 0
                ? Names.Time(known) : "";
            UpdateLabel(DurationLabel, durationText);
        }

        public void Unbind()
        {
            Entry = null;
        }
    }

    internal sealed class CollectionColumns(bool showsAdded)
    {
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
        Track? resolvedTrack = null, double? heard = null,
        CollectionColumns? collectionColumns = null, string? addedText = null)
    {
        var row = Gtk.ListBoxRow.New();
        SetRowAction(row, play == null ? null : () =>
        {
            if (playback.IsCurrent(recording)) playback.Play(); else play();
        });
        var line = Pad(Horizontal(queueRow ? 3 : 8), 4, 7);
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
            rowHearts.Add((favorite, recording));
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
        row.AddCssClass("tilawa-profile-surah");
        line.Append(transport);

        var name = ChapterName(recording);
        var description = metadata.Length == 0 ? name : $"{name}, {metadata}";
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
                else pageDurationLabels.Add((row, lengthLabel, track));
            }
        }
        var names = SurahNames(recording, chapter, editionRow, queueRow,
            showCredits: collectionColumns == null && !editionRow, indicator: indicator,
            reserveDuration: () => lengthLabel != null && string.IsNullOrEmpty(lengthLabel.Label_));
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
            if (heard is { } progress)
            {
                var progressBar = Gtk.ProgressBar.New();
                progressBar.Fraction = Math.Clamp(progress, 0, 1);
                progressBar.SetSizeRequest(54, -1);
                progressBar.Valign = Gtk.Align.Center;
                AccessibleName(progressBar, L.F("{0:P0} heard", progress));
                line.Append(progressBar);
            }
            if (play == null || metadata.Length > 0)
            {
                var data = Vertical(2);
                data.Valign = Gtk.Align.Center;
                if (play == null && heard != null) data.Append(Label(AvailabilityLabel, "dimmed"));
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
                if (play != null) item(transport, L.T("Play"), () =>
                {
                    if (!queueRow && playback.IsCurrent(recording)) playback.Play();
                    else play();
                });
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
        if (indicator != null) rowPlayingIndicators.Add((row, indicator));
        if (play != null && playButton != null)
            (queueRow ? queuePlayers : rowPlayers).Add((row, playButton, recording));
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
        bool showCredits = true, Gtk.Widget? indicator = null, Func<bool>? reserveDuration = null)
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
        titleRow.Append(primary);

        if (chapter?.SecondaryName is { Length: > 0 } arabic)
        {
            var secondary = ArabicLabel(arabic, "dimmed");
            secondary.Ellipsize = Pango.EllipsizeMode.None;
            titleRow.Append(secondary);
            AttachWholeOrOmit(titleRow, primary, name, secondary, arabic, queueRow, reserveDuration);
        }
        if (indicator != null) titleRow.Append(indicator);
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

    private static void AttachWholeOrOmit(Gtk.Widget container, Gtk.Widget primary, string primaryText,
        Gtk.Label secondary, string secondaryText, bool tight, Func<bool>? reserveDuration = null)
    {
        int MeasureText(Gtk.Widget w, string t)
        {
            var source = w is Gtk.Button btn && btn.Child != null ? btn.Child : w;
            using var layout = source.CreatePangoLayout(t);
            layout.GetPixelSize(out var width, out _);
            return width;
        }
        var needed = MeasureText(primary, primaryText) + MeasureText(secondary, secondaryText) + (tight ? 52 : 32);
        if (tight && needed > 165) secondary.Visible = false;
        container.OnMap += (_, _) => GLib.Functions.IdleAdd(80, () =>
        {
            if (!container.GetMapped()) return false;
            var width = container.GetWidth();
            if (tight && reserveDuration?.Invoke() == true) width -= 52;
            if (width > 0) secondary.Visible = needed <= width;
            return false;
        });
    }

    private void PopulateRecordingActions(Gio.Menu model, Action<Gio.Menu, string, Action> add, Recording recording, bool includeQueue, Action? play = null)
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
        if (includeQueue && library.Resolve(recording) is { } track)
        {
            add(model, L.T("Play Next"), () => playback.Enqueue(track, true));
            add(model, L.T("Add to Queue"), () => playback.Enqueue(track, false));
        }
    }

    private void PlayOrToggle(Recording recording, Action play)
    {
        if (playback.IsCurrent(recording)) playback.Toggle();
        else play();
    }

    private static void SetTransport(Gtk.Button button, bool pause, string? surah = null)
    {
        var icon = pause ? "media-playback-pause-symbolic" : "media-playback-start-symbolic";
        if (button.IconName == icon) return;
        button.IconName = icon;
        button.Child?.SetDirection(Gtk.TextDirection.Ltr);
        button.TooltipText = surah == null ? pause ? L.T("Pause") : L.T("Play")
            : pause ? L.F("Pause {0}", surah) : L.F("Play {0}", surah);
    }

    private void UpdateRowPlayback(IEnumerable<(Gtk.ListBoxRow Row, Gtk.Button Play, Recording Recording)> players)
    {
        var playingRows = new HashSet<Gtk.ListBoxRow>();
        foreach (var (row, control, recording) in players)
        {
            var current = playback.IsCurrent(recording);
            if (current) playingRows.Add(row);
            var marked = row.HasCssClass("tilawa-now-playing");
            if (current && !marked) row.AddCssClass("tilawa-now-playing");
            else if (!current && marked) row.RemoveCssClass("tilawa-now-playing");
            SetTransport(control, current && playback.WantsPlayback, ChapterName(recording));
        }
        if (ReferenceEquals(players, rowPlayers))
            foreach (var (row, indicator) in rowPlayingIndicators)
                indicator.Visible = playingRows.Contains(row);
    }

    private void UpdateRowHearts()
    {
        foreach (var (heart, recording) in rowHearts)
        {
            var isFav = library.IsFavorite(recording);
            var icon = isFav ? "tilawa-heart-filled-symbolic" : "tilawa-heart-symbolic";
            if (heart.IconName != icon) heart.IconName = icon;
            if (isFav) heart.AddCssClass("accent");
            else heart.RemoveCssClass("accent");
            var tip = isFav ? L.T("Remove from Favorites") : L.T("Add to Favorites");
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
        if (lifetime.IsCancellationRequested || probes.Count >= 2) return;

        foreach (var (row, label, track) in pageDurationLabels)
        {
            if (!TryProbeRow(row, label, track, scroll, inQueue: false)) continue;
            if (probes.Count == 2) return;
        }

        if (queuePane.ShowSidebar && queueScroll != null)
        {
            if (queueCurrentDuration is { } cur)
            {
                var key = DurationKey(cur.Track);
                if (durations.TryGetValue(key, out var known))
                    UpdateLabel(cur.Label, known > 0 ? Names.Time(known) : "");
                else if (!probes.ContainsKey(key))
                {
                    ProbeDuration(cur.Track.Edition.Core.AudioUrl(cur.Track.Chapter.Id), key, inQueue: true);
                    if (probes.Count == 2) return;
                }
            }
            foreach (var holder in realizedQueueRows.Values)
            {
                if (holder.Entry is not { } entry) continue;
                if (!TryProbeRow(holder.Root, holder.DurationLabel, entry.Track, queueScroll, inQueue: true)) continue;
                if (probes.Count == 2) return;
            }
        }
    }

    private bool TryProbeRow(Gtk.Widget row, Gtk.Label label, Track track, Gtk.ScrolledWindow viewport, bool inQueue)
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
        if (probes.ContainsKey(key)) return false;
        ProbeDuration(track.Edition.Core.AudioUrl(track.Chapter.Id), key, inQueue);
        return true;
    }

    private void ProbeDuration(string uri, (CatalogKey, int, string) key, bool inQueue)
    {
        try
        {
            GStreamerRuntime.EnsureInitialized();
            var discoverer = GstPbutils.Discoverer.New(8_000_000_000UL);
            probes.Add(key, (discoverer, inQueue));
            long length = 0;
            discoverer.OnDiscovered += (_, args) =>
            {
                if (args.Info is not { } info || info.GetResult() != GstPbutils.DiscovererResult.Ok) return;
                var nanoseconds = (ulong)info.GetDuration();
                if (nanoseconds != ulong.MaxValue) length = (long)(nanoseconds / 1_000_000);
            };
            discoverer.OnFinished += (_, _) =>
            {
                if (!probes.Remove(key)) return;
                discoverer.Stop();
                durations.TryAdd(key, length);
                ApplyKnownDuration(key, length);
                ProbeVisibleDurations();
            };
            discoverer.Start();
            if (discoverer.DiscoverUriAsync(uri)) return;
            discoverer.Stop();
        }
        catch (GLib.GException error)
        {
            error.Dispose();
        }
        probes.Remove(key);
        durations.TryAdd(key, 0);
    }

    private void StopPageDurationProbes()
    {
        var keys = probes.Where(p => !p.Value.Queue).Select(p => p.Key).ToArray();
        foreach (var key in keys)
        {
            if (probes.Remove(key, out var entry)) entry.Discoverer.Stop();
        }
    }

    private void StopDurationProbes()
    {
        if (durationProbeTimer != 0)
        {
            GLib.Source.Remove(durationProbeTimer);
            durationProbeTimer = 0;
        }
        var active = probes.Values.ToArray();
        probes.Clear();
        foreach (var entry in active) entry.Discoverer.Stop();
    }

    private static void UpdateLabel(Gtk.Label label, string value)
    {
        if (label.Label_ != value) label.Label_ = value;
    }
}
