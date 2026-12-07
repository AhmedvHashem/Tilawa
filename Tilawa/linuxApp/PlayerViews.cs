using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

internal sealed partial class MainWindow
{
    private readonly Gtk.Box playerNames = Vertical(3);
    private Gtk.Label playerNumber = null!;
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
    private Gtk.ScrolledWindow? queueScroll;
    private (Guid? Current, Guid[] Upcoming)? queueIdentity;
    private readonly List<(Gtk.ListBoxRow Row, Gtk.Button Play, Recording Recording)> queuePlayers = [];
    private readonly List<(Gtk.Widget Row, Gtk.Label Label, Track Track, bool Queue)> durationLabels = [];
    private readonly Dictionary<(CatalogKey, int, string), long> durations = [];
    private readonly Dictionary<(CatalogKey, int, string), GstPbutils.Discoverer> probes = [];

    private Gtk.Widget BuildPlayer()
    {
        var player = Vertical(3);
        player.AddCssClass("tilawa-player-bar");
        var controls = Horizontal(8);
        playerNumber = Tile("–", 36, 36, "tilawa-mushaf-tile");
        playerNames.Hexpand = true;
        playerNames.Valign = Gtk.Align.Center;
        ShowIdlePlayer();
        controls.Append(playerNumber);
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
            for (var child = playerNames.GetFirstChild(); child != null; child = playerNames.GetFirstChild()) playerNames.Remove(child);
            var recording = entry?.Track.Recording;
            SetTileText(playerNumber, recording == null ? "–" : L.Number(recording.ChapterId));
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
        updatingSeek = true;
        seek.SetValue(playback.Duration == 0 ? 0 : Math.Clamp((double)playback.Position / playback.Duration, 0, 1));
        updatingSeek = false;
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
            ayah.Label_ = L.F("Āyah {0} of {1}", verse, entry.Track.Chapter.Ayahs);
        UpdateContinueClock();
        if (playback.Current is { } current && playback.Duration > 0)
        {
            var key = DurationKey(current.Track);
            if (!durations.TryGetValue(key, out var cached) || cached != playback.Duration)
            {
                durations[key] = playback.Duration;
                foreach (var bound in durationLabels.Where(item => DurationKey(item.Track) == key))
                    bound.Label.Label_ = Names.Time(playback.Duration);
            }
        }
    }

    private void RenderQueue()
    {
        var upcoming = playback.Upcoming.ToArray();
        var current = playback.Current;
        if (queueIdentity is { } old && old.Current == current?.Id && old.Upcoming.SequenceEqual(upcoming.Select(item => item.Id)))
            return;
        queueIdentity = (current?.Id, upcoming.Select(item => item.Id).ToArray());
        var queuePosition = queueScroll?.Vadjustment?.Value ?? 0;
        queuePlayers.Clear();
        durationLabels.RemoveAll(item => item.Queue);
        for (var child = queueBody.GetFirstChild(); child != null; child = queueBody.GetFirstChild()) queueBody.Remove(child);
        var content = Pad(Vertical(12), 8, 10);
        if (current != null)
        {
            var playingList = List(false);
            playingList.Append(SurahRow(current.Track.Recording, current.Track.Chapter, current.Track.Reciter.DisplayName,
                playback.Toggle, queueRow: true, styleMenu: false));
            content.Append(playingList);
        }
        else content.Append(Label(L.T("Nothing playing"), "dimmed"));
        var upcomingHeader = Horizontal(9);
        var heading = Label(L.T("Up Next"), "title-3");
        heading.Hexpand = true;
        upcomingHeader.Append(heading);
        if (upcoming.Length > 0) upcomingHeader.Append(Button(L.T("Clear"), playback.ClearUpcoming));
        content.Append(upcomingHeader);
        if (upcoming.Length == 0)
            content.Append(Label(current == null ? L.T("Play a surah or add one from its menu.") : L.T("No upcoming surahs."), "dimmed", wrap: true));
        else
        {
            var list = List();
            for (var index = 0; index < upcoming.Length; index++)
            {
                var i = index;
                var entry = upcoming[i];
                var row = SurahRow(entry.Track.Recording, entry.Track.Chapter, entry.Track.Reciter.DisplayName,
                    () => playback.PlayQueued(entry.Id), queueRow: true,
                    menuItems: (menu, add) =>
                    {
                        if (i > 0) add(menu, L.T("Move Up"), () => playback.MoveQueued(entry.Id, upcoming[i - 1].Id));
                        if (i < upcoming.Length - 1) add(menu, L.T("Move Down"), () => playback.MoveQueued(entry.Id, upcoming[i + 1].Id));
                        add(menu, L.T("Remove from Queue"), () => playback.RemoveQueued(entry.Id));
                    });
                list.Append(row);
                DragRow(list, row, "queue", entry.Id.ToString("N"), source =>
                {
                    if (Guid.TryParseExact(source, "N", out var id)) playback.MoveQueued(id, entry.Id);
                });
            }
            content.Append(list);
        }
        queueScroll = Scroll(content);
        var adjustment = queueScroll.Vadjustment ?? throw new InvalidOperationException("The queue has no vertical adjustment.");
        adjustment.OnValueChanged += (_, _) => ProbeVisibleDurations();
        queueBody.Append(queueScroll);
        GLib.Functions.IdleAdd(200, () =>
        {
            adjustment.Value = queuePosition;
            ProbeVisibleDurations();
            return false;
        });
        UpdateRowPlayback(queuePlayers);
    }

    private Gtk.ListBoxRow SurahRow(Recording recording, ChapterInfo? chapter, string metadata, Action? play,
        bool editionRow = false, bool queueRow = false, bool styleMenu = true, bool reorderable = false,
        Gtk.Widget? leadingAction = null, Gtk.Widget? trailingAction = null,
        Action<Gio.Menu, Action<Gio.Menu, string, Action>>? menuItems = null)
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
        if (!upcoming)
        {
            playButton = Icon("media-playback-start-symbolic", L.F("Play {0}", ChapterName(recording)), play ?? (() => { }));
            playButton.Sensitive = play != null;
            playButton.Valign = Gtk.Align.Center;
            line.Append(playButton);
        }
        line.Append(NumberTile(recording.ChapterId));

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

        if (play != null && (editionRow || queueRow || destination != History) && library.Resolve(recording) is { } track)
        {
            var length = Label("", "tilawa-duration");
            length.Xalign = 1;
            if (durations.TryGetValue(DurationKey(track), out var known) && known > 0) length.Label_ = Names.Time(known);
            line.Append(length);
            durationLabels.Add((row, length, track, queueRow));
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
                if (!queueRow && library.Resolve(recording) is { } playable)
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

    private void ProbeVisibleDurations()
    {
        if (lifetime.IsCancellationRequested || probes.Count >= 2) return;
        foreach (var (row, label, track, inQueue) in durationLabels)
        {
            var viewport = inQueue ? queueScroll : scroll;
            if (viewport == null || inQueue && !queuePane.ShowSidebar || !row.GetMapped()
                || !row.ComputeBounds(viewport, out var bounds)) continue;
            using (bounds)
            {
                if (bounds!.GetY() + bounds.GetHeight() < 0 || bounds!.GetY() > viewport.GetHeight()) continue;
            }
            var key = DurationKey(track);
            if (durations.TryGetValue(key, out var known))
            {
                label.Label_ = known > 0 ? Names.Time(known) : "";
                continue;
            }
            if (probes.ContainsKey(key)) continue;
            ProbeDuration(track.Edition.Core.AudioUrl(track.Chapter.Id), key);
            if (probes.Count == 2) return;
        }
    }

    private void ProbeDuration(string uri, (CatalogKey, int, string) key)
    {
        try
        {
            var discoverer = GstPbutils.Discoverer.New(8_000_000_000UL);
            probes.Add(key, discoverer);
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

    private void StopDurationProbes()
    {
        var active = probes.Values.ToArray();
        probes.Clear();
        foreach (var probe in active) probe.Stop();
    }

    private static void UpdateLabel(Gtk.Label label, string value)
    {
        if (label.Label_ != value) label.Label_ = value;
    }
}
