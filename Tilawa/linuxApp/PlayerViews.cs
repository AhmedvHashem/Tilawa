using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

internal sealed partial class MainWindow
{
    private readonly Gtk.Box playerNames = Vertical(3);
    private Gtk.DrawingArea playerTile = null!;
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
    private long[]? markedTiming;
    private long markedDuration;
    private bool updatingSeek;
    private int? displayedAyah;
    private int displayedAyahTotal;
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
    private (Guid? Current, Guid[] Upcoming)? queueIdentity;
    private QueueEntry[] upcomingEntries = [];
    private readonly Dictionary<Guid, int> queueUpcomingIndex = [];
    private readonly Dictionary<Guid, QueueEntry> queueUpcomingById = [];
    private readonly Dictionary<nint, QueueRowHolder> realizedQueueRows = [];
    private readonly Stack<QueueRowHolder> queueRowPool = [];
    private readonly List<(Gtk.ListBoxRow Row, Gtk.Button Play, Recording Recording)> queuePlayers = [];

    private readonly List<(Gtk.Widget Row, Gtk.Label Label, Track Track)> pageDurationLabels = [];
    private (Gtk.Widget Row, Gtk.Label Label, Track Track)? queueCurrentDuration;
    private readonly Dictionary<(CatalogKey, int, string), long> durations = [];
    private readonly Dictionary<(CatalogKey, int, string), (GstPbutils.Discoverer Discoverer, bool Queue)> probes = [];
    private uint durationProbeTimer;

    private Gtk.Widget BuildPlayer()
    {
        var player = Vertical(3);
        player.AddCssClass("tilawa-player-bar");
        var controls = Horizontal(12);
        playerTile = SurahTile(() => playback.Current?.Track.Recording.ChapterId, 58);
        playerNames.Hexpand = true;
        playerNames.Valign = Gtk.Align.Center;
        ShowIdlePlayer();
        controls.Append(playerTile);
        controls.Append(playerNames);

        playerPrevious = Icon("media-skip-backward-symbolic", L.T("Previous"), playback.Previous);
        playerPlay = Icon("media-playback-start-symbolic", L.T("Play"), playback.Toggle);
        playerPlay.Valign = Gtk.Align.Center;
        playerPlay.RemoveCssClass("flat");
        playerPlay.AddCssClass("circular");
        playerPlay.AddCssClass("suggested-action");
        playerSpinner.SetSizeRequest(16, 16);
        playerNext = Icon("media-skip-forward-symbolic", L.T("Next"), playback.Next);
        // Playback controls and the timeline keep their direction in right-to-left languages.
        var transport = Horizontal(8);
        transport.SetDirection(Gtk.TextDirection.Ltr);
        transport.Append(playerPrevious);
        transport.Append(playerPlay);
        transport.Append(playerNext);
        controls.Append(transport);
        volumeButton = Gtk.VolumeButton.New();
        volumeButton.TooltipText = L.T("Volume");
        volumeButton.UseSymbolic = true;
        volumeButton.Value = playback.Volume;
        volumeButton.OnValueChanged += (_, args) => playback.Volume = args.Value;
        controls.Append(volumeButton);
        player.Append(controls);

        playerState.Hexpand = true;
        playerState.Valign = Gtk.Align.Center;
        playerStatusLine.Append(playerState);
        playerRetry = Button(L.T("Retry"), playback.Play, suggested: true);
        playerStatusLine.Append(playerRetry);
        player.Append(playerStatusLine);

        var time = Horizontal(8);
        time.SetDirection(Gtk.TextDirection.Ltr);
        elapsed.Label_ = duration.Label_ = "0:00";
        duration.Xalign = 1;
        seek.Hexpand = true;
        seek.SetDirection(Gtk.TextDirection.Ltr);
        seek.DrawValue = false;
        seek.TooltipText = L.T("Playback Position");
        AccessibleName(seek, L.T("Playback Position"));
        seek.OnValueChanged += (_, _) =>
        {
            if (!updatingSeek && playback.CanSeek)
                playback.Seek((long)(seek.GetValue() * playback.Duration));
        };
        ayah.Valign = Gtk.Align.Center;
        ayah.Visible = false;
        time.Append(elapsed);
        time.Append(seek);
        time.Append(duration);
        time.Append(ayah);
        player.Append(time);

        var wrap = Vertical();
        wrap.Append(Pad(player, 6, 16));
        wrap.AddCssClass("tilawa-player-surface");
        PlaybackChanged();
        return wrap;
    }

    private void ShowIdlePlayer()
    {
        playerNames.Append(Label(L.T("Nothing playing"), "heading"));
        playerNames.Append(Label(L.T("Choose a surah to start listening"), "dimmed"));
    }

    private void PlaybackChanged()
    {
        var entry = playback.Current;
        if (playerIdentity != entry?.Id)
        {
            playerIdentity = entry?.Id;
            displayedAyah = null;
            displayedAyahTotal = 0;
            for (var child = playerNames.GetFirstChild(); child != null; child = playerNames.GetFirstChild()) playerNames.Remove(child);
            var recording = entry?.Track.Recording;
            playerTile.QueueDraw();
            if (entry == null || recording == null)
            {
                ShowIdlePlayer();
            }
            else
            {
                var heading = EditionLink(recording, entry.Track.Chapter.DisplayName, recording.ChapterId, entry.Track.Chapter.SecondaryName);
                heading.Halign = Gtk.Align.Start;
                playerNames.Append(heading);
                var reciter = ReciterLink(recording, withArabic: true);
                reciter.Halign = Gtk.Align.Start;
                playerNames.Append(reciter);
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
        playerPrevious.Sensitive = playback.CanPrevious;
        playerNext.Sensitive = playback.CanNext;
        if (volumeButton.Value != playback.Volume) volumeButton.Value = playback.Volume;
        if (queuePane.ShowSidebar) RenderQueue();
        UpdateRowPlayback(rowPlayers);
        UpdateRowPlayback(queuePlayers);
        if (destination == History && CurrentRoute == null && continueIdentity != entry?.Id) RenderBody(true);
        UpdatePlayerClock();
    }

    private void UpdatePlayerClock()
    {
        var elapsedText = Names.Time(playback.Position);
        var durationText = Names.Time(playback.Duration);
        if (elapsedText != elapsed.Label_ || durationText != duration.Label_)
        {
            elapsed.Label_ = elapsedText;
            duration.Label_ = durationText;
            AccessibleText(seek, Gtk.AccessibleProperty.ValueText, L.F("{0} of {1}", elapsedText, durationText));
        }
        seek.Sensitive = playback.CanSeek;
        playerPrevious.Sensitive = playback.CanPrevious;
        playerNext.Sensitive = playback.CanNext;
        var nextSeek = playback.Duration == 0 ? 0 : Math.Clamp((double)playback.Position / playback.Duration, 0, 1);
        if (Math.Abs(nextSeek - displayedSeek) > 0.0005 || (nextSeek == 0 && displayedSeek != 0))
        {
            displayedSeek = nextSeek;
            updatingSeek = true;
            seek.SetValue(nextSeek);
            updatingSeek = false;
        }
        if (markedDuration != playback.Duration || !ReferenceEquals(markedTiming, playback.TimingStarts))
        {
            seek.ClearMarks();
            markedDuration = playback.Duration;
            markedTiming = playback.TimingStarts;
            if (markedDuration > 0 && markedTiming.Length > 0)
            {
                var visibleCount = 0;
                foreach (var start in markedTiming)
                {
                    if (start > 0 && start < markedDuration && ++visibleCount >= 120) break;
                }
                if (visibleCount > 0 && visibleCount < 120)
                {
                    foreach (var start in markedTiming)
                        if (start > 0 && start < markedDuration)
                            seek.AddMark((double)start / markedDuration, Gtk.PositionType.Bottom, null);
                }
            }
        }

        var verse = playback.Ayah;
        ayah.Visible = verse.HasValue;
        if (verse.HasValue && playback.Current is { } entry)
        {
            var ayahs = entry.Track.Chapter.Ayahs;
            if (displayedAyah != verse || displayedAyahTotal != ayahs)
            {
                displayedAyah = verse;
                displayedAyahTotal = ayahs;
                ayah.Label_ = L.F("Āyah {0} of {1}", verse, ayahs);
            }
        }
        else if (displayedAyah != null)
        {
            displayedAyah = null;
        }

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
        var selection = Gtk.NoSelection.New(queueModel);
        var factory = Gtk.SignalListItemFactory.New();
        factory.OnSetup += (_, args) =>
        {
            if (args.Object is not Gtk.ListItem item) return;
            item.Activatable = true;
            item.Selectable = false;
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
        queueListView.MarginStart = 10;
        queueListView.MarginEnd = 10;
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
                    playback.Toggle, queueRow: true, styleMenu: false, resolvedTrack: current.Track));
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
        private readonly Gtk.Label titleLabel;
        private readonly Gtk.Label subtitleLabel;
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
            Root.Append(numberTile);

            var names = Vertical(1);
            names.Hexpand = true;
            names.Valign = Gtk.Align.Center;
            titleLabel = Label("", "heading");
            subtitleLabel = Label("", "dimmed");
            names.Append(titleLabel);
            names.Append(subtitleLabel);
            Root.Append(names);

            DurationLabel = Label("", "tilawa-duration");
            DurationLabel.Xalign = 1;
            Root.Append(DurationLabel);

            menu = MenuButton(Root, "view-more-symbolic", "", (model, item) =>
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
                    item(addMenu, collection.Name, () => owner.ChangeLibrary(() => owner.library.AddToCollection(collection.Id, recording)));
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
            Root.Append(menu);
            Context(Root, menu);
            DragItem(Root, "queue", () => Entry?.Id.ToString("N") ?? "", (source, _) =>
            {
                if (Entry is { } target && Guid.TryParseExact(source, "N", out var id))
                    owner.playback.MoveQueued(id, target.Id);
            });
        }

        public void Bind(QueueEntry entry)
        {
            Entry = entry;
            var name = entry.Track.Chapter.DisplayName;
            var reciter = entry.Track.Reciter.DisplayName;
            AccessibleName(Root, $"{name}, {reciter}");
            SetTileText(numberTile, L.Number(entry.Track.Chapter.Id));
            UpdateLabel(titleLabel, name);
            UpdateLabel(subtitleLabel, reciter);
            menu.TooltipText = L.F("Actions for {0}", name);
            var durationText = owner.durations.TryGetValue(DurationKey(entry.Track), out var known) && known > 0
                ? Names.Time(known) : "";
            UpdateLabel(DurationLabel, durationText);
        }

        public void Unbind()
        {
            Entry = null;
        }
    }

    private Gtk.ListBoxRow SurahRow(Recording recording, ChapterInfo? chapter, string metadata, Action? play,
        bool editionRow = false, bool queueRow = false, bool styleMenu = true, bool reorderable = false,
        Gtk.Widget? leadingAction = null, Gtk.Widget? trailingAction = null,
        Action<Gio.Menu, Action<Gio.Menu, string, Action>>? menuItems = null,
        Track? resolvedTrack = null)
    {
        var row = Gtk.ListBoxRow.New();
        SetRowAction(row, play);
        var line = Pad(Horizontal(queueRow ? 3 : 8), 4, 7);
        if (leadingAction != null) line.Append(leadingAction);
        var upcoming = queueRow && styleMenu;
        if (upcoming || reorderable)
        {
            var grip = Gtk.Image.NewFromIconName("list-drag-handle-symbolic");
            grip.TooltipText = L.T("Drag to reorder");
            grip.AddCssClass("dimmed");
            line.Append(grip);
        }
        Gtk.Button? playButton = null;
        var number = NumberTile(recording.ChapterId);
        if (!upcoming)
        {
            playButton = Icon("media-playback-start-symbolic", L.F("Play {0}", ChapterName(recording)), play ?? (() => { }));
            playButton.Sensitive = play != null;
            playButton.Valign = Gtk.Align.Center;
            if (editionRow)
            {
                var transport = Gtk.Overlay.New();
                transport.AddCssClass("tilawa-profile-transport");
                transport.Valign = Gtk.Align.Center;
                transport.Child = number;
                playButton.Valign = Gtk.Align.Fill;
                transport.AddOverlay(playButton);
                row.AddCssClass("tilawa-profile-surah");
                line.Append(transport);
            }
            else line.Append(playButton);
        }
        if (!editionRow) line.Append(number);

        var names = Vertical(1);
        names.Hexpand = true;
        var name = ChapterName(recording);
        var description = metadata.Length == 0 ? name : $"{name}, {metadata}";
        AccessibleName(row, play == null ? $"{description}, {AvailabilityLabel}" : description);
        if (editionRow || queueRow) names.Append(Label(name, "heading"));
        else
        {
            var link = EditionLink(recording, name, recording.ChapterId);
            link.Halign = Gtk.Align.Start;
            names.Append(link);
        }
        if (editionRow)
        {
            if (chapter?.SecondaryName is { Length: > 0 } arabic) names.Append(ArabicLabel(arabic, "dimmed"));
        }
        else if (queueRow) names.Append(Label(metadata, "dimmed"));
        else
        {
            var credits = Horizontal(2);
            credits.Append(ReciterLink(recording));
            credits.Append(Label($"· {library.StyleName(recording)} · {library.RiwayahShortName(recording)}", "dimmed"));
            names.Append(credits);
        }
        names.Valign = Gtk.Align.Center;
        line.Append(names);

        if (!queueRow && (play == null || metadata.Length > 0))
        {
            var data = Vertical(2);
            data.Valign = Gtk.Align.Center;
            if (play == null) data.Append(Label(AvailabilityLabel, "dimmed"));
            if (metadata.Length > 0)
            {
                var detail = Label(metadata, "dimmed");
                detail.MaxWidthChars = editionRow ? 10 : 22;
                detail.TooltipText = metadata;
                data.Append(detail);
            }
            line.Append(data);
        }

        Track? track = null;
        if (play != null && (editionRow || queueRow || destination != History))
        {
            track = resolvedTrack ?? library.Resolve(recording);
            if (track != null)
            {
                var length = Label("", "tilawa-duration");
                length.Xalign = 1;
                if (durations.TryGetValue(DurationKey(track), out var known) && known > 0) length.Label_ = Names.Time(known);
                line.Append(length);
                if (queueRow) queueCurrentDuration = (row, length, track);
                else pageDurationLabels.Add((row, length, track));
            }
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
                    item(addMenu, collection.Name, () => ChangeLibrary(() => library.AddToCollection(collection.Id, recording)));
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
        if (play != null && playButton != null)
            (queueRow ? queuePlayers : rowPlayers).Add((row, playButton, recording));
        if (!queueRow && playButton != null && playback.IsCurrent(recording))
        {
            row.AddCssClass("tilawa-now-playing");
            SetTransport(playButton, playback.WantsPlayback, name);
        }
        return row;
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
        foreach (var (row, control, recording) in players)
        {
            var current = playback.IsCurrent(recording);
            var marked = row.HasCssClass("tilawa-now-playing");
            if (current && !marked) row.AddCssClass("tilawa-now-playing");
            else if (!current && marked) row.RemoveCssClass("tilawa-now-playing");
            SetTransport(control, current && playback.WantsPlayback, ChapterName(recording));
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
