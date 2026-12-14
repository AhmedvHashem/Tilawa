using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

/// <summary>
/// What pages and rows that show recordings need from the app: its stores, the player, routes and the shared
/// actions menus. The window creates it once; pooled rows hold it weakly.
/// </summary>
internal sealed record RecordingActions(
    Catalog Catalog,
    UserLibrary UserLibrary,
    ListeningHistory History,
    NowPlaying NowPlaying,
    SurahLengths Lengths,
    Action<CatalogKey> OpenReciter,
    Action<CatalogKey, int> OpenRecording,
    Action<Recording> NewCollection,
    Action<Action> ChangeLibrary,
    Action ProbeDurations)
{
    public string AvailabilityLabel => Catalog.Loaded ? L.T("Unavailable") : Catalog.Loading ? L.T("Waiting for catalog") : L.T("Offline");

    public string ChapterName(Recording recording) => Catalog.Chapter(recording.ChapterId)?.DisplayName ?? L.F("Surah {0}", recording.ChapterId);

    public string RecordingName(Recording recording) => Catalog.Edition(recording.Edition)?.RecordingName ?? Catalog.StyleName(recording);

    public bool Matches(Recording recording, string query)
    {
        if (query.Length == 0) return true;
        if (Catalog.Reciter(recording.Reciter) is { } reciter)
        {
            if (Text.MatchesPrecomputed(query, reciter.NameKey, reciter.ArabicKey)) return true;
        }
        else if (Text.Matches(query, recording.ReciterName, recording.ReciterArabicName ?? "")) return true;

        if (Text.Matches(query, recording.Style, recording.Riwayah, recording.ArabicStyle ?? "", recording.ArabicRiwayah ?? "")) return true;
        return Catalog.Chapter(recording.ChapterId) is { } chapter && MatchesChapter(chapter, query);
    }

    public Gtk.Widget ReciterLink(Recording recording) => Catalog.Reciter(recording.Reciter) is { } reciter
        ? Link(reciter.DisplayName, () => OpenReciter(reciter.Key))
        : Label(recording.DisplayReciterName, "dimmed");

    public Gtk.Widget EditionLink(Recording recording, string label) => Catalog.Edition(recording.Edition) != null
        ? Link(label, () => OpenRecording(recording.Edition, recording.ChapterId))
        : Label(label, "heading");

    /// <summary>Plays <paramref name="track"/> from where <paramref name="session"/> stopped, continuing through its recording.</summary>
    public void Resume(QueueItem track, Session session, bool autoplay = true)
    {
        if (NowPlaying.IsCurrent(track.Recording)) { NowPlaying.Play(); return; }
        var tracks = Catalog.Queue(track.Edition);
        NowPlaying.Play(tracks, Array.FindIndex(tracks, item => item.Chapter.Id == track.Chapter.Id),
            History.ResumePosition(session, track), autoplay);
    }

    /// <summary>Opens a session's surah at launch, paused, in the queue it was played from, or else in its edition.</summary>
    public void Restore(QueueItem track, Session session)
    {
        if (History.RestoredQueue(track.Recording) is not { } saved)
        {
            Resume(track, session, autoplay: false);
            return;
        }
        // Surahs that left the catalog drop out around the restored one.
        var before = saved.Recordings.Take(saved.Index).Select(Catalog.Resolve).OfType<QueueItem>().ToArray();
        var after = saved.Recordings.Skip(saved.Index + 1).Select(Catalog.Resolve).OfType<QueueItem>();
        NowPlaying.Play([.. before, track, .. after], before.Length, History.ResumePosition(session, track), autoplay: false);
    }

    /// <summary>Go to Reciter and Go to Recording, for what the catalog still has.</summary>
    public void AppendLinks(Gio.Menu model, Action<Gio.Menu, string, Action> add, Recording recording)
    {
        var links = Gio.Menu.New();
        if (Catalog.Reciter(recording.Reciter) != null) add(links, L.T("Go to Reciter"), () => OpenReciter(recording.Reciter));
        if (Catalog.Edition(recording.Edition) != null) add(links, L.T("Go to Recording"), () => OpenRecording(recording.Edition, recording.ChapterId));
        model.AppendSection(null, links);
    }

    /// <summary>Favorites and Add to Collection.</summary>
    public void AppendLibrary(Gio.Menu model, Action<Gio.Menu, string, Action> add, Recording recording)
    {
        var library = Gio.Menu.New();
        AddFavorite(library, add, recording);
        library.AppendSubmenu(L.T("Add to Collection"), Collections(add, recording));
        model.AppendSection(null, library);
    }

    /// <summary>One flat list, for the Continue card and the player's title.</summary>
    public void Populate(Gio.Menu model, Action<Gio.Menu, string, Action> add, Recording recording, Action? play)
    {
        if (play != null) add(model, L.T("Play"), play);
        add(model, L.T("Go to Reciter"), () => OpenReciter(recording.Reciter));
        add(model, L.T("Go to Recording"), () => OpenRecording(recording.Edition, recording.ChapterId));
        AddFavorite(model, add, recording);
        model.AppendSubmenu(L.T("Add to Collection"), Collections(add, recording));
        if (Catalog.Resolve(recording) is { } track)
        {
            add(model, L.T("Play Next"), () => NowPlaying.Enqueue(track, true));
            add(model, L.T("Add to Queue"), () => NowPlaying.Enqueue(track, false));
        }
    }

    private void AddFavorite(Gio.Menu menu, Action<Gio.Menu, string, Action> add, Recording recording) =>
        add(menu, UserLibrary.IsFavorite(recording) ? L.T("Remove from Favorites") : L.T("Add to Favorites"),
            () => ChangeLibrary(() => UserLibrary.ToggleFavorite(recording)));

    private Gio.Menu Collections(Action<Gio.Menu, string, Action> add, Recording recording)
    {
        var destinations = Gio.Menu.New();
        foreach (var collection in UserLibrary.Collections.Where(c => !c.IsFavorites))
            if (collection.Items.Any(i => i.Recording.Key == recording.Key)) destinations.Append(collection.Name, null);
            else add(destinations, collection.Name, () => ChangeLibrary(() => UserLibrary.AddToCollection(collection.Id, recording)));
        add(destinations, L.T("New Collection…"), () => NewCollection(recording));
        return destinations;
    }
}
