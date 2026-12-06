using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

internal sealed partial class MainWindow
{
    private Gtk.ListBoxRow? chapterToReveal;
    private readonly List<(Gtk.ListBoxRow Row, Gtk.Button Play, Recording Recording)> rowPlayers = [];
    private string Query => Names.SearchKey(CurrentPage.Query.Trim());

    private void RenderCatalog(bool featured, string? focusFilter)
    {
        if (featured) body.Append(Label("Home", "title-1"));
        if (!library.Loaded)
        {
            body.Append(CatalogStatus());
            return;
        }
        if (!featured) body.Append(FilterChips(focusFilter));

        var query = Query;
        var filtering = riwayah != null || style != null || timed;
        var reciters = library.Reciters.Where(reciter => featured
            ? library.Editions(reciter.Key).Any(e => e.Featured)
            : Names.MatchesPrecomputed(query, reciter.NameKey, reciter.ArabicKey) && (!filtering || library.Editions(reciter.Key).Any(e =>
                (riwayah == null || e.Riwayah == riwayah) && (style == null || e.Style == style) && (!timed || e.Timed))))
            .ToArray();
        body.Append(Section(featured ? "Featured Reciters" : "All Reciters", featured ? reciters.Length.ToString() :
            $"{reciters.Length} of {library.Reciters.Length}"));
        if (reciters.Length == 0)
        {
            body.Append(library.Reciters.Length == 0 || featured
                ? Status("system-users-symbolic", "No Reciters", "There are no reciters in the catalog yet.")
                : Status("system-search-symbolic", "No Matching Reciters", "Try another name or clear the filters.",
                    Button("Clear Filters", () => ClearFilters(clearSearch: true))));
            return;
        }
        var cards = Gtk.FlowBox.New();
        cards.AddCssClass("tilawa-reciter-grid");
        cards.SelectionMode = Gtk.SelectionMode.None;
        cards.Homogeneous = true;
        cards.ColumnSpacing = cards.RowSpacing = 16;
        cards.MinChildrenPerLine = 1;
        cards.MaxChildrenPerLine = 4;
        foreach (var reciter in reciters) cards.Append(ReciterCard(reciter));
        body.Append(cards);
    }

    private Gtk.Widget FilterChips(string? focusFilter)
    {
        var chips = WrapControls();
        AddFilter("Riwayah", riwayah, library.DistinctRiwayat, Names.ShortRiwayah, value => riwayah = value);
        AddFilter("Style", style, library.DistinctStyles, value => value, value => style = value);
        var sync = Gtk.ToggleButton.NewWithLabel("Verse Sync");
        sync.Active = timed;
        sync.AddCssClass("pill");
        sync.OnToggled += (_, _) => { timed = sync.Active; RenderBody(false, focusFilter: "Verse Sync"); };
        RestoreFocus(sync, "Verse Sync");
        chips.Append(sync);
        if (riwayah != null || style != null || timed)
        {
            var clear = Button("Clear Filters", () => ClearFilters(clearSearch: false));
            clear.AddCssClass("flat");
            chips.Append(clear);
        }
        return chips;

        void AddFilter(string name, string? selected, string[] options, Func<string, string> shortName, Action<string?> choose)
        {
            var holder = Horizontal();
            var filter = MenuButton(holder, null!, $"Filter by {name}", (menu, item) =>
            {
                item(menu, "All " + name, () => { choose(null); RenderBody(false, focusFilter: name); });
                foreach (var option in options)
                    item(menu, option, () => { choose(option); RenderBody(false, focusFilter: name); });
            });
            filter.Label = selected == null ? name : shortName(selected);
            filter.AddCssClass("pill");
            filter.RemoveCssClass("flat");
            if (selected != null) filter.AddCssClass("suggested-action");
            RestoreFocus(filter, name);
            holder.Append(filter);
            chips.Append(holder);
        }

        void RestoreFocus(Gtk.Widget control, string name)
        {
            if (focusFilter == name) control.OnMap += (_, _) => control.GrabFocus();
        }
    }

    private void ClearFilters(bool clearSearch)
    {
        (riwayah, style, timed) = (null, null, false);
        if (clearSearch) CurrentPage.Query = search.Text_ = "";
        RenderBody(false, focusFilter: "Riwayah");
    }

    private Gtk.Widget ReciterCard(ReciterInfo reciter)
    {
        var overlay = Gtk.Overlay.New();
        overlay.AddCssClass("tilawa-card");
        var button = Gtk.Button.New();
        AccessibleName(button, reciter.Name);
        button.AddCssClass("card");
        button.AddCssClass("tilawa-card");
        button.SetSizeRequest(150, -1);
        var contents = Vertical();
        contents.Append(Avatar(reciter, 126, wide: true));
        var captions = Vertical(4);
        var name = Label(reciter.Name, "heading");
        name.MaxWidthChars = 18;
        captions.Append(name);
        if (!string.IsNullOrEmpty(reciter.Arabic))
        {
            var arabic = ArabicLabel(reciter.Arabic);
            arabic.MaxWidthChars = 18;
            captions.Append(arabic);
        }
        var tags = Horizontal(6);
        var styles = Label(library.ReciterStyles(reciter.Key), "dimmed");
        styles.MaxWidthChars = 9;
        styles.Hexpand = true;
        tags.Append(styles);
        if (library.ReciterHasTiming(reciter.Key)) tags.Append(Label("Verse Sync", "tilawa-sync-tag"));
        captions.Append(tags);
        contents.Append(Pad(captions, 10, 10));
        button.Child = contents;
        button.OnClicked += (_, _) => OpenReciter(reciter.Key);
        overlay.Child = button;
        var controls = Pad(Horizontal(2), 5, 5);
        controls.Halign = Gtk.Align.End;
        controls.Valign = Gtk.Align.Start;
        var favorite = FavoriteButton(reciter);
        favorite.AddCssClass("tilawa-card-action");
        controls.Append(favorite);
        var menu = MenuButton(overlay, "view-more-symbolic", $"Actions for {reciter.Name}", (m, item) =>
        {
            item(m, "Open Reciter", () => OpenReciter(reciter.Key));
            item(m, library.IsFavorite(reciter.Key) ? "Remove from Favorites" : "Add to Favorites",
                () => ChangeLibrary(() => library.ToggleFavorite(reciter)));
            if (library.PreferredEdition(reciter.Key) is { } preferred)
            {
                item(m, "Play Complete Muṣḥaf", () => playback.PlayTracks(library.Queue(preferred)));
                item(m, "Shuffle Surahs", () => playback.Shuffle(library.Queue(preferred)));
            }
        });
        menu.AddCssClass("tilawa-card-action");
        menu.AddCssClass("circular");
        controls.Append(menu);
        overlay.AddOverlay(controls);
        Context(overlay, menu);
        return overlay;
    }

    private Gtk.Button FavoriteButton(ReciterInfo reciter)
    {
        var saved = library.IsFavorite(reciter.Key);
        var button = Icon(saved ? "tilawa-heart-filled-symbolic" : "tilawa-heart-symbolic",
            $"{(saved ? "Remove from" : "Add to")} Favorites · {reciter.Name}",
            () => ChangeLibrary(() => library.ToggleFavorite(reciter)));
        button.Valign = Gtk.Align.Center;
        button.AddCssClass("circular");
        if (saved) button.AddCssClass("accent");
        return button;
    }

    private void RenderReciter(ReciterInfo? reciter)
    {
        if (reciter == null)
        {
            body.Append(library.Loaded ? Unavailable("This reciter is no longer in the catalog.") : CatalogStatus());
            return;
        }
        var editions = library.Editions(reciter.Key).ToArray();
        var groups = editions.GroupBy(e => e.Riwayah).ToArray();
        var timedCount = editions.Count(e => e.Timed);
        var details = Vertical(6);
        details.Append(Label(reciter.Name, "title-1", wrap: true));
        if (!string.IsNullOrEmpty(reciter.Arabic)) details.Append(ArabicLabel(reciter.Arabic, "title-3"));
        details.Append(Label($"{editions.Length} {Plural(editions.Length, "edition")} · {groups.Length} {Plural(groups.Length, "riwayah")}"
            + (timedCount > 0 ? $" · Verse Sync in {timedCount} {Plural(timedCount, "edition")}" : ""), "dimmed", wrap: true));
        var actions = Horizontal(6);
        var preferred = library.PreferredEdition(reciter.Key);
        var play = Button("Play", () => { if (preferred != null) playback.PlayTracks(library.Queue(preferred)); }, suggested: true);
        play.Sensitive = preferred != null;
        actions.Append(play);
        actions.Append(FavoriteButton(reciter));
        details.Append(actions);
        body.Append(Hero(Avatar(reciter, 102), details));

        if (editions.Length == 0)
            body.Append(Status("audio-x-generic-symbolic", "No Recording Editions", "This reciter has no available recording editions."));
        foreach (var group in groups)
        {
            body.Append(Section(group.Key, $"{group.Count()} {Plural(group.Count(), "style")}"));
            var list = List(false);
            foreach (var edition in group.OrderByDescending(e => e.Featured).ThenBy(e => e.Style, StringComparer.CurrentCulture))
            {
                var row = Row(edition.Style, $"{edition.Available.Count} {Plural(edition.Available.Count, "surah")} · " +
                    (edition.Timed ? "Follow the verified āyah timing" : "Continuous audio, no timing map"));
                if (edition.Featured) row.AddSuffix(Label("Featured", "caption-heading"));
                row.AddSuffix(Capability(edition.Timed));
                row.AddSuffix(Gtk.Image.NewFromIconName("go-next-symbolic"));
                row.Activatable = true;
                row.OnActivated += (_, _) => OpenEdition(edition.Key);
                list.Append(row);
            }
            list.ActivateOnSingleClick = true;
            body.Append(list);
        }
    }

    private void RenderEdition(EditionInfo? edition)
    {
        if (edition == null)
        {
            body.Append(library.Loaded ? Unavailable("This recording is no longer in the catalog.") : CatalogStatus());
            return;
        }
        var tracks = library.Queue(edition);
        var details = Vertical(6);
        details.Append(Label("Recording Edition", "caption-heading"));
        var headings = Horizontal(12);
        headings.Append(Label(edition.Style, "title-1", wrap: true));
        var arabic = Names.ArabicStyle(edition.Style);
        if (arabic.Length > 0) headings.Append(ArabicLabel(arabic, "title-3"));
        details.Append(headings);
        details.Append(Label($"{library.Reciter(edition.Reciter)?.Name} · {edition.Riwayah} · {tracks.Length} surahs · {tracks.Sum(t => t.Chapter.Ayahs):N0} āyāt",
            "dimmed", wrap: true));
        var actions = PlayActions(tracks);
        if (edition.Timed) actions.Append(Label("Verse Sync", "tilawa-ayah-pill"));
        details.Append(actions);
        body.Append(Hero(Tile(arabic.Length > 0 ? arabic[..1] : "م", 102, 102, "tilawa-avatar", "tilawa-ornament-tile"), details));

        var query = Query;
        var shown = new List<(Track Track, int Index)>(tracks.Length);
        for (var i = 0; i < tracks.Length; i++)
            if (MatchesChapter(tracks[i].Chapter, query)) shown.Add((tracks[i], i));
        if (shown.Count == 0)
        {
            body.Append(tracks.Length == 0 ? Unavailable("This edition has no available surahs.") : NoMatches("Surahs"));
            return;
        }
        body.Append(Section("Surahs", shown.Count.ToString()));
        var list = List();
        foreach (var (track, index) in shown)
        {
            var recording = track.Recording;
            var row = SurahRow(recording, track.Chapter,
                $"{track.Chapter.Ayahs} {Plural(track.Chapter.Ayahs, "āyah", "āyāt")}",
                () => PlayOrToggle(recording, () => playback.PlayTracks(tracks, index)), editionRow: true);
            list.Append(row);
            if (selectedChapter == track.Chapter.Id)
            {
                list.SelectRow(row);
                chapterToReveal = row;
            }
        }
        body.Append(list);
    }

    private Adw.WrapBox PlayActions(Track[] tracks)
    {
        var actions = WrapControls();
        var playAll = Button("Play All", () => playback.PlayTracks(tracks), suggested: true);
        var shuffle = Button("Shuffle", () => playback.Shuffle(tracks));
        playAll.Sensitive = shuffle.Sensitive = tracks.Length > 0;
        actions.Append(playAll);
        actions.Append(shuffle);
        return actions;
    }

    private static Adw.WrapBox WrapControls()
    {
        var controls = Adw.WrapBox.New();
        controls.ChildSpacing = 12;
        controls.LineSpacing = 10;
        controls.Halign = Gtk.Align.Start;
        return controls;
    }

    private static Gtk.Widget Hero(Gtk.Widget tile, Gtk.Box details)
    {
        var hero = Horizontal(18);
        details.Hexpand = true;
        hero.Append(tile);
        hero.Append(details);
        return hero;
    }

    private static Gtk.Widget Capability(bool timed) => Label(timed ? "Verse Sync" : "Full Audio", timed ? "tilawa-sync-tag" : "dimmed");
    private static Gtk.Widget Section(string title, string detail)
    {
        var row = Horizontal(9);
        var heading = Label(title, "title-3");
        heading.Hexpand = true;
        row.Append(heading);
        row.Append(Label(detail, "dimmed"));
        return row;
    }

    private Gtk.Widget CatalogStatus()
    {
        if (library.Failure != null)
            return Status("network-offline-symbolic", "Catalog Unavailable", library.Failure, Button("Retry", Retry, suggested: true));
        var spinner = Gtk.Spinner.New();
        spinner.Start();
        spinner.Halign = Gtk.Align.Center;
        return Status("system-users-symbolic", "Loading Catalog", "Connecting to MP3Quran…", spinner);
    }

    private static Gtk.Widget Unavailable(string description) => Status("dialog-warning-symbolic", "Recording Unavailable", description);
    private static Gtk.Widget NoMatches(string what) => Status("system-search-symbolic", $"No Matching {what}", "Try another search.");
    private static bool MatchesChapter(ChapterInfo chapter, string query)
    {
        if (query.Length == 0) return true;
        var allDigits = true;
        var parsed = 0;
        foreach (var c in query)
        {
            var digit = char.GetNumericValue(c);
            if (!char.IsDigit(c) || digit < 0 || digit > 9)
            {
                allDigits = false;
                break;
            }
            parsed = parsed * 10 + (int)digit;
            if (parsed > 999) { allDigits = false; break; }
        }
        if (allDigits) return chapter.Id == parsed;
        return Names.MatchesPrecomputed(query, chapter.NameKey, chapter.ArabicKey, chapter.TranslationKey);
    }
    private static string Plural(int count, string singular, string? plural = null) => count == 1 ? singular : plural ?? singular + "s";
}
