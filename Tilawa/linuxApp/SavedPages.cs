using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

internal sealed partial class MainWindow
{
    private Guid? continueIdentity;
    private Gtk.Label? continuePosition;
    private Gtk.Button? continueResume;
    private int? selectedCollectionItem;

    private void RenderHistory()
    {
        body.Append(Label(L.T("History"), "title-1"));
        AddOfflineBanner();
        var query = Query;
        var current = playback.Current?.Track.Recording;
        var unfinished = current == null ? library.Sessions.FirstOrDefault(s => s.Position > 0 && s.Position < s.Duration - 2_000) : null;
        var continuing = current ?? unfinished?.Recording;
        continueIdentity = playback.Current?.Id;
        var earlier = library.Sessions.Where(s => s.Recording.Key != continuing?.Key).ToArray();
        var shown = earlier.Where(s => MatchesRecording(s.Recording, query)).ToArray();
        var showContinue = continuing != null && MatchesRecording(continuing, query);

        if (showContinue)
        {
            RenderContinue(continuing!, unfinished);
            body.Append(continueSlot);
        }
        body.Append(Section(L.T("Recently Played"), L.N(shown.Length, "{0} session", "{0} sessions")));
        if (shown.Length == 0 && !showContinue)
        {
            body.Append(library.Sessions.Length == 0 && continuing == null
                ? Status("document-open-recent-symbolic", L.T("No Listening History"), L.T("Played surahs and resume positions appear here."),
                    Button(L.T("Browse Reciters"), () => Switch(Reciters)))
                : NoMatches(L.T("No Matching Sessions")));
            return;
        }

        foreach (var group in shown.GroupBy(s => HistoryGroup(s.PlayedAt)))
        {
            body.Append(Label(group.Key, "heading"));
            var list = List();
            foreach (var session in group)
            {
                var recording = session.Recording;
                var track = library.Resolve(recording);
                void Remove() => ChangeLibrary(() =>
                {
                    library.RemoveSession(recording);
                    RenderBody(true);
                });
                var row = SurahRow(recording, library.Chapter(recording.ChapterId),
                    L.F("{0:P0} heard · {1:g}", session.Heard, Names.LocalDate(session.PlayedAt)),
                    track == null ? null : () => PlayOrToggle(recording, () => Resume(track, session)),
                    trailingAction: Icon("window-close-symbolic", L.F("Remove {0} from History", ChapterName(recording)), Remove),
                    menuItems: (menu, add) => add(menu, L.T("Remove from History"), Remove),
                    resolvedTrack: track);
                list.Append(row);
            }
            body.Append(list);
        }
    }

    private void RenderContinue(Recording recording, Session? session)
    {
        for (var child = continueSlot.GetFirstChild(); child != null; child = continueSlot.GetFirstChild())
            continueSlot.Remove(child);
        continueSlot.Spacing = 9;
        continueSlot.Append(Label(L.T("Continue Listening"), "title-3"));
        var card = Horizontal(12);
        card.AddCssClass("card");
        var content = Pad(Horizontal(12), 14, 14);
        content.Hexpand = true;
        var details = Vertical(4);
        details.Hexpand = true;
        details.Append(EditionLink(recording, ChapterName(recording), recording.ChapterId));
        var credits = Horizontal(4);
        credits.Append(ReciterLink(recording));
        credits.Append(Label($"· {library.StyleName(recording)} · {library.RiwayahShortName(recording)}", "dimmed", wrap: true));
        details.Append(credits);
        continuePosition = Label("", "dimmed", wrap: true);
        details.Append(continuePosition);
        var track = library.Resolve(recording);
        continueResume = Button(L.T("Resume"), () =>
        {
            if (playback.IsCurrent(recording)) playback.Toggle();
            else if (track != null && session != null) Resume(track, session);
        }, suggested: true);
        continueResume.Valign = Gtk.Align.Center;
        continueResume.Sensitive = track != null;
        if (track == null) continueResume.TooltipText = AvailabilityLabel;
        content.Append(SurahTile(recording.ChapterId, 84));
        content.Append(details);
        content.Append(continueResume);
        card.Append(content);
        continueSlot.Append(card);
        if (session == null) UpdateContinueClock();
        else
        {
            var position = ResumeText(session.Ayah, session.Position, session.Duration);
            continuePosition.Label_ = track == null ? $"{AvailabilityLabel} · {position}" : position;
        }
    }

    private void Resume(Track track, Session session)
    {
        var tracks = library.Queue(track.Edition);
        playback.PlayTracks(tracks, Array.FindIndex(tracks, item => item.Chapter.Id == track.Chapter.Id),
            library.ResumePosition(session, track));
    }

    private void UpdateContinueClock()
    {
        if (continuePosition == null || continueResume == null || playback.Current == null) return;
        UpdateLabel(continuePosition, ResumeText(playback.Ayah, playback.Position, playback.Duration));
        continueResume.Label = playback.WantsPlayback ? L.T("Pause") : L.T("Resume");
        continueResume.Sensitive = playback.State != PlaybackState.Failed || playback.Retryable;
    }

    private static string ResumeText(int? ayah, long position, long duration)
    {
        var reached = ayah is { } number ? L.F("Āyah {0} · {1}", number, Names.Time(position)) : Names.Time(position);
        return duration > 0 ? reached + " · " + L.F("{0} remaining", Names.Time(duration - position)) : reached;

    }

    private static string HistoryGroup(long playedAt)
    {
        var date = Names.LocalDate(playedAt).Date;
        var days = (DateTime.Today - date).Days;
        return days switch
        {
            0 => L.T("Today"),
            1 => L.T("Yesterday"),
            <= 6 => L.T("Last 7 Days"),
            _ => L.Digits(date.ToString("MMMM yyyy"))
        };
    }

    private void RenderCollection(Collection? collection)
    {
        if (collection == null)
        {
            body.Append(Status("view-list-symbolic", L.T("Collection Unavailable"), L.T("This collection has been removed.")));
            return;
        }

        AddOfflineBanner();
        var ordered = collection.IsFavorites ? collection.Items.Reverse() : collection.Items;
        var tracks = ordered.Select(item => library.Resolve(item.Recording)).OfType<Track>().ToArray();
        var details = Vertical(6);
        details.Append(Label(collection.IsFavorites ? L.T("Pinned Collection") : L.T("Collection"), "caption-heading"));
        details.Append(Label(collection.Title, "title-1", wrap: true));

        var reciters = collection.IsFavorites ? collection.Reciters.Length : collection.Items.Select(i => i.Recording.Reciter).Distinct().Count();
        details.Append(Label(L.N(collection.Items.Length, "{0} recitation", "{0} recitations") + " · " + L.N(reciters, "{0} reciter", "{0} reciters")
            + (!collection.IsFavorites ? " · " + L.F("Updated {0:d}", Names.LocalDate(collection.UpdatedAt)) : ""), "dimmed", wrap: true));

        var actions = PlayActions(tracks);
        details.Append(actions);
        body.Append(Hero(Tile(collection.IsFavorites ? "★" : "☰", 102, 102, "tilawa-avatar", "tilawa-ornament-tile"), details));

        var query = Query;
        var favorites = collection.Reciters.Where(saved => library.Reciter(saved.Key) is { } reciter
            ? Names.MatchesPrecomputed(query, reciter.NameKey, reciter.ArabicKey)
            : Names.Matches(query, saved.Name, saved.Arabic ?? "")).ToArray();
        if (favorites.Length > 0)
        {
            body.Append(Section(L.T("Reciters"), L.Number(favorites.Length)));
            var reciterList = List(false);
            reciterList.ActivateOnSingleClick = true;
            foreach (var favorite in favorites)
            {
                var reciter = library.Reciter(favorite.Key);
                var row = Row(reciter?.DisplayName ?? favorite.DisplayName,
                    reciter == null ? AvailabilityLabel : reciter.SecondaryName ?? library.ReciterStyles(reciter.Key));
                row.AddPrefix(Avatar(reciter?.ArtworkName ?? favorite.ArtworkName, 38));
                row.Activatable = reciter != null;
                row.OnActivated += (_, _) => { if (reciter != null) OpenReciter(reciter.Key); };
                row.AddSuffix(Icon("tilawa-heart-filled-symbolic", L.F("Remove from Favorites · {0}", reciter?.DisplayName ?? favorite.DisplayName),
                    () => ChangeLibrary(() => library.RemoveFavorite(favorite.Key))));
                reciterList.Append(row);
            }
            body.Append(reciterList);
        }

        var shown = new List<(SavedTrack Item, int OriginalIndex)>(collection.Items.Length);
        if (collection.IsFavorites)
        {
            for (var i = collection.Items.Length - 1; i >= 0; i--)
                if (MatchesRecording(collection.Items[i].Recording, query)) shown.Add((collection.Items[i], i));
        }
        else
        {
            for (var i = 0; i < collection.Items.Length; i++)
                if (MatchesRecording(collection.Items[i].Recording, query)) shown.Add((collection.Items[i], i));
        }
        if (collection.Items.Length == 0 && collection.Reciters.Length == 0)
        {
            body.Append(collection.IsFavorites
                ? Status("tilawa-heart-symbolic", L.T("No Favorites Yet"), L.T("Add a surah or reciter to keep it here."))
                : Status("view-list-symbolic", L.T("This Collection Is Empty"), L.T("Choose Add to Collection from a surah’s actions menu.")));
            return;
        }
        if (collection.Items.Length == 0)
        {
            if (favorites.Length == 0) body.Append(NoMatches(L.T("No Matching Reciters")));
            return;
        }
        body.Append(Section(L.T("Recitations"), L.Number(shown.Count)));
        if (shown.Count == 0)
        {
            if (favorites.Length == 0) body.Append(NoMatches(L.T("No Matching Recitations")));
            return;
        }

        var playableByKey = new Dictionary<(CatalogKey Edition, int Chapter), (Track Track, int Index)>(tracks.Length);
        for (var i = 0; i < tracks.Length; i++) playableByKey.TryAdd(tracks[i].Recording.Key, (tracks[i], i));

        var list = List();
        Gtk.ListBoxRow? rowToFocus = null;
        foreach (var (item, originalIndex) in shown)
        {
            var index = originalIndex;
            var hasPlayable = playableByKey.TryGetValue(item.Recording.Key, out var playable);
            var playableIndex = hasPlayable ? playable.Index : -1;
            var favorite = collection.IsFavorites ? Icon("tilawa-heart-filled-symbolic", L.F("Remove {0} from Favorites", ChapterName(item.Recording)),
                () => ChangeLibrary(() => library.RemoveFromCollection(collection.Id, item.Recording))) : null;
            favorite?.AddCssClass("accent");
            var row = SurahRow(item.Recording, library.Chapter(item.Recording.ChapterId),
                collection.IsFavorites ? L.F("Added {0:d}", Names.LocalDate(item.AddedAt)) : "",
                playableIndex == -1 ? null : () => PlayOrToggle(item.Recording, () => playback.PlayTracks(tracks, playableIndex)),
                reorderable: !collection.IsFavorites,
                leadingAction: favorite,
                menuItems: (menu, add) =>
                {
                    if (!collection.IsFavorites)
                    {
                        if (index > 0) add(menu, L.T("Move Up"), () => Move(index, index - 1));
                        if (index < collection.Items.Length - 1) add(menu, L.T("Move Down"), () => Move(index, index + 1));
                    }
                    add(menu, L.T("Remove from Collection"), () => ChangeLibrary(() => library.RemoveFromCollection(collection.Id, item.Recording)));
                },
                resolvedTrack: hasPlayable ? playable.Track : null);
            list.Append(row);
            if (!collection.IsFavorites)
                DragRow(list, row, "items-" + collection.Id, index.ToString(), source => { if (int.TryParse(source, out var from)) Move(from, index); });
            if (selectedCollectionItem == index)
            {
                list.SelectRow(row);
                rowToFocus = row;
            }
        }
        body.Append(list);
        if (selectedCollectionItem != null)
        {
            rowToFocus?.GrabFocus();
            selectedCollectionItem = null;
        }

        void Move(int from, int to) => ChangeLibrary(() =>
        {
            selectedCollectionItem = to;
            library.MoveItem(collection.Id, from, to);
        });
    }

    private void AddOfflineBanner()
    {
        if (library.Failure == null) return;
        var banner = Adw.Banner.New(L.T("Offline · The catalog could not be reached"));
        banner.ButtonLabel = L.T("Retry");
        banner.Revealed = true;
        banner.OnButtonClicked += (_, _) => Retry();
        body.Append(banner);
    }

    private string AvailabilityLabel => library.Loaded ? L.T("Unavailable") : library.Loading ? L.T("Waiting for catalog") : L.T("Offline");

    private bool MatchesRecording(Recording recording, string query)
    {
        if (query.Length == 0) return true;
        if (library.Reciter(recording.Reciter) is { } reciter)
        {
            if (Names.MatchesPrecomputed(query, reciter.NameKey, reciter.ArabicKey)) return true;
        }
        else if (Names.Matches(query, recording.ReciterName, recording.ReciterArabicName ?? "")) return true;

        if (Names.Matches(query, recording.Style, recording.Riwayah, recording.ArabicStyle ?? "", recording.ArabicRiwayah ?? "")) return true;
        return library.Chapter(recording.ChapterId) is { } chapter && MatchesChapter(chapter, query);
    }

    private string ChapterName(Recording recording) => library.Chapter(recording.ChapterId)?.DisplayName ?? L.F("Surah {0}", recording.ChapterId);

    private Gtk.Widget ReciterLink(Recording recording, bool withArabic = false)
    {
        var reciter = library.Reciter(recording.Reciter);
        return reciter == null ? Label(recording.DisplayReciterName, "dimmed")
            : Link(reciter.DisplayName, () => OpenReciter(reciter.Key), withArabic ? reciter.SecondaryName : null);
    }

    private Gtk.Widget EditionLink(Recording recording, string label, int? chapter = null, string? arabic = null) =>
        library.Edition(recording.Edition) != null
            ? Link(label, () => OpenEdition(recording.Edition, chapter), arabic)
            : Label(label, "heading");

}
