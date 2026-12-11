using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

internal sealed partial class MainWindow
{
    private Gtk.ListBoxRow? chapterToReveal;
    private readonly List<(Gtk.ListBoxRow Row, Gtk.Button Play, Recording Recording)> rowPlayers = [];
    private string Query => Names.SearchKey(CurrentPage.Query.Trim());

    private void RenderCatalog(bool featured, string? focusFilter)
    {
        if (featured) body.Append(Label(L.T("Home"), "title-1"));
        if (!library.Loaded)
        {
            body.Append(CatalogStatus());
            return;
        }
        var query = Query;
        var filtering = riwayah != null || style != null || timed;
        var reciters = library.Reciters.Where(reciter => featured
            ? library.Editions(reciter.Key).Any(e => e.Featured)
            : Names.MatchesPrecomputed(query, reciter.NameKey, reciter.ArabicKey) && (!filtering || library.Editions(reciter.Key).Any(e =>
                (riwayah == null || e.Riwayah == riwayah) && (style == null || e.Style == style) && (!timed || e.Timed))))
            .ToArray();
        body.Append(Section(featured ? L.T("Featured Reciters") : L.T("All Reciters"), featured ? L.Number(reciters.Length) :
            L.F("{0:N0} of {1:N0}", reciters.Length, library.Reciters.Length)));
        if (!featured) body.Append(FilterChips(focusFilter, filtering));
        if (reciters.Length == 0)
        {
            body.Append(library.Reciters.Length == 0 || featured
                ? Status("system-users-symbolic", L.T("No Reciters"), L.T("There are no reciters in the catalog yet."))
                : Status("system-search-symbolic", L.T("No Matching Reciters"), L.T("Try another name or clear the filters."),
                    Button(L.T("Clear Filters"), () => ClearFilters(clearSearch: true))));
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

    /// <summary>
    /// The filter bar as the other apps lay it out at this width: the riwayah chips on one row, then the style
    /// chips, Verse Sync and Clear. A chosen chip takes the accent.
    /// </summary>
    private Gtk.Widget FilterChips(string? focusFilter, bool filtering)
    {
        var bar = Vertical(8);
        var riwayat = ChipRow();
        AddChips(riwayat, L.T("All riwayat"), L.T("More riwayat"), riwayah, library.FilterRiwayat, library.MoreRiwayat,
            value => Names.ShortRiwayah(library.RiwayahLabel(value)), library.RiwayahLabel, value => riwayah = value);
        bar.Append(riwayat);

        var others = ChipRow();
        AddChips(others, L.T("All recordings"), L.T("More recordings"), style, library.FilterStyles, library.MoreStyles,
            library.StyleLabel, library.StyleLabel, value => style = value);
        var divider = Gtk.Separator.New(Gtk.Orientation.Vertical);
        divider.SetSizeRequest(1, 18);
        divider.Valign = Gtk.Align.Center;
        divider.MarginStart = divider.MarginEnd = 4;
        others.Append(divider);
        var syncLabel = Adw.ButtonContent.New();
        syncLabel.IconName = "tilawa-waveform-symbolic";
        syncLabel.Label = L.T("Verse Sync");
        var sync = Gtk.ToggleButton.New();
        sync.Child = syncLabel;
        sync.Active = timed;
        sync.TooltipText = L.T("Only reciters with verified ayah timing");
        sync.AddCssClass("tilawa-chip");
        sync.OnToggled += (_, _) => { timed = sync.Active; RenderBody(false, focusFilter: L.T("Verse Sync")); };
        RestoreFocus(sync, L.T("Verse Sync"));
        others.Append(sync);
        var clear = Gtk.Button.NewWithLabel(L.T("Clear"));
        clear.OnClicked += (_, _) => ClearFilters(clearSearch: false);
        clear.AddCssClass("flat");
        clear.AddCssClass("tilawa-chip");
        clear.Sensitive = filtering;
        others.Append(clear);
        bar.Append(others);
        return bar;

        static Adw.WrapBox ChipRow()
        {
            var row = Adw.WrapBox.New();
            row.ChildSpacing = row.LineSpacing = 6;
            row.Halign = Gtk.Align.Start;
            return row;
        }

        // One chip per choice. A group keeps at most one active, like radio buttons, and the rarer choices sit in
        // a More menu after it, which takes the chosen one's name.
        void AddChips(Adw.WrapBox row, string all, string moreName, string? selected, string[] options, string[] more,
            Func<string, string> label, Func<string, string> fullLabel, Action<string?> choose)
        {
            Gtk.ToggleButton? first = null;
            foreach (var option in options.Prepend(null))
            {
                var text = option == null ? all : label(option);
                var chip = Gtk.ToggleButton.NewWithLabel(text);
                chip.AddCssClass("tilawa-chip");
                if (first == null) first = chip; else chip.SetGroup(first);
                chip.Active = option == selected;
                chip.OnToggled += (_, _) =>
                {
                    if (!chip.Active) return;
                    choose(option);
                    RenderBody(false, focusFilter: text);
                };
                RestoreFocus(chip, text);
                row.Append(chip);
            }
            if (more.Length == 0) return;
            var holder = Horizontal();
            var button = MenuButton(holder, null!, moreName, (menu, item) =>
            {
                foreach (var option in more)
                    item(menu, fullLabel(option), () => { choose(option); RenderBody(false, focusFilter: moreName); });
            });
            var chosen = selected != null && more.Contains(selected);
            button.Label = chosen ? fullLabel(selected!) : L.T("More");
            AccessibleName(button, chosen ? fullLabel(selected!) : moreName);
            button.RemoveCssClass("flat");
            button.AddCssClass("tilawa-chip");
            if (chosen) button.AddCssClass("tilawa-chosen");
            RestoreFocus(button, moreName);
            holder.Append(button);
            row.Append(holder);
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
        RenderBody(false, focusFilter: L.T("All riwayat"));
    }

    private Gtk.Widget ReciterCard(ReciterInfo reciter)
    {
        var overlay = Gtk.Overlay.New();
        overlay.AddCssClass("tilawa-card");
        var button = Gtk.Button.New();
        AccessibleName(button, reciter.DisplayName);
        button.AddCssClass("card");
        button.AddCssClass("tilawa-card");
        button.SetSizeRequest(150, -1);
        var contents = Vertical();
        contents.Append(Avatar(reciter, 126, wide: true));
        var captions = Vertical(4);
        var name = Label(reciter.DisplayName, "heading");
        name.MaxWidthChars = 18;
        captions.Append(name);
        if (!string.IsNullOrEmpty(reciter.SecondaryName))
        {
            var arabic = ArabicLabel(reciter.SecondaryName);
            arabic.MaxWidthChars = 18;
            captions.Append(arabic);
        }
        var tags = Horizontal(6);
        var styles = Label(library.ReciterStyles(reciter.Key), "dimmed");
        styles.MaxWidthChars = 9;
        styles.Hexpand = true;
        tags.Append(styles);
        if (library.ReciterHasTiming(reciter.Key)) tags.Append(Label(L.T("Verse Sync"), "tilawa-sync-tag"));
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
        var menu = MenuButton(overlay, "view-more-symbolic", L.F("Actions for {0}", reciter.DisplayName), (m, item) =>
        {
            item(m, L.T("Open Reciter"), () => OpenReciter(reciter.Key));
            item(m, library.IsFavorite(reciter.Key) ? L.T("Remove from Favorites") : L.T("Add to Favorites"),
                () => ChangeLibrary(() => library.ToggleFavorite(reciter)));
            if (library.PreferredEdition(reciter.Key) is { } preferred)
            {
                item(m, L.T("Play Complete Muṣḥaf"), () => playback.PlayTracks(library.Queue(preferred)));
                item(m, L.T("Shuffle Surahs"), () => playback.Shuffle(library.Queue(preferred)));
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
            saved ? L.F("Remove from Favorites · {0}", reciter.DisplayName) : L.F("Add to Favorites · {0}", reciter.DisplayName),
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
            body.Append(library.Loaded ? Unavailable(L.T("This reciter is no longer in the catalog.")) : CatalogStatus());
            return;
        }
        var editions = library.Editions(reciter.Key).ToArray();
        var groups = editions.GroupBy(e => e.Riwayah).ToArray();
        var timedCount = editions.Count(e => e.Timed);
        var details = Vertical(6);
        details.Append(Label(reciter.DisplayName, "title-1", wrap: true));
        if (!string.IsNullOrEmpty(reciter.SecondaryName)) details.Append(ArabicLabel(reciter.SecondaryName, "title-3"));
        details.Append(Label(L.N(editions.Length, "{0} edition", "{0} editions") + " · " + L.N(groups.Length, "{0} riwayah", "{0} riwayat")
            + (timedCount > 0 ? " · " + L.N(timedCount, "Verse Sync in {0} edition", "Verse Sync in {0} editions") : ""), "dimmed", wrap: true));
        var actions = Horizontal(6);
        var preferred = library.PreferredEdition(reciter.Key);
        var play = Button(L.T("Play"), () => { if (preferred != null) playback.PlayTracks(library.Queue(preferred)); }, suggested: true);
        play.Sensitive = preferred != null;
        actions.Append(play);
        actions.Append(FavoriteButton(reciter));
        details.Append(actions);
        body.Append(Hero(Avatar(reciter, 102), details));

        if (editions.Length == 0)
            body.Append(Status("audio-x-generic-symbolic", L.T("No Recording Editions"), L.T("This reciter has no available recording editions.")));
        foreach (var group in groups)
        {
            body.Append(Section(group.First().DisplayRiwayah, L.N(group.Count(), "{0} style", "{0} styles")));
            var list = List(false);
            foreach (var edition in group.OrderByDescending(e => e.Featured).ThenBy(e => e.Style, StringComparer.CurrentCulture))
            {
                var row = Row(edition.DisplayStyle, edition.Timed
                    ? L.N(edition.Available.Count, "{0} surah · Follow the verified āyah timing", "{0} surahs · Follow the verified āyah timing")
                    : L.N(edition.Available.Count, "{0} surah · Continuous audio, no timing map", "{0} surahs · Continuous audio, no timing map"));
                if (edition.Featured) row.AddSuffix(Label(L.T("Featured"), "caption-heading"));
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
            body.Append(library.Loaded ? Unavailable(L.T("This recording is no longer in the catalog.")) : CatalogStatus());
            return;
        }
        var tracks = library.Queue(edition);
        var details = Vertical(6);
        details.Append(Label(L.T("Recording Edition"), "caption-heading"));
        var headings = Horizontal(12);
        headings.Append(Label(edition.DisplayStyle, "title-1", wrap: true));
        // The style's Arabic name beside it; none in the Arabic interface.
        if (!L.IsArabic) headings.Append(ArabicLabel(edition.ArabicStyle, "title-3"));
        details.Append(headings);
        details.Append(Label(string.Join(" · ", library.Reciter(edition.Reciter)?.DisplayName, edition.DisplayRiwayah,
                L.N(tracks.Length, "{0} surah", "{0} surahs"), L.N(tracks.Sum(t => t.Chapter.Ayahs), "{0} āyah", "{0} āyāt")),
            "dimmed", wrap: true));
        var actions = PlayActions(tracks);
        if (edition.Timed) actions.Append(Label(L.T("Verse Sync"), "tilawa-ayah-pill"));
        details.Append(actions);
        var reciter = library.Reciter(edition.Reciter);
        Gtk.Widget heroTile = reciter != null
            ? Avatar(reciter, 102)
            : Tile(edition.ArabicStyle.Length > 0 ? edition.ArabicStyle[..1] : "م", 102, 102, "tilawa-avatar", "tilawa-ornament-tile");
        body.Append(Hero(heroTile, details));

        var query = Query;
        var shown = new List<(Track Track, int Index)>(tracks.Length);
        for (var i = 0; i < tracks.Length; i++)
            if (MatchesChapter(tracks[i].Chapter, query)) shown.Add((tracks[i], i));
        if (shown.Count == 0)
        {
            body.Append(tracks.Length == 0 ? Unavailable(L.T("This edition has no available surahs.")) : NoMatches(L.T("No Matching Surahs"))
);
            return;
        }
        body.Append(Section(L.T("Surahs"), L.Number(shown.Count)));
        var list = List();
        foreach (var (track, index) in shown)
        {
            var recording = track.Recording;
            var row = SurahRow(recording, track.Chapter,
                L.N(track.Chapter.Ayahs, "{0} āyah", "{0} āyāt"),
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
        var playAll = Button(L.T("Play All"), () => playback.PlayTracks(tracks), suggested: true);
        var shuffle = Button(L.T("Shuffle"), () => playback.Shuffle(tracks));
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

    private static Gtk.Widget Capability(bool timed) => Label(timed ? L.T("Verse Sync") : L.T("Full Audio"), timed ? "tilawa-sync-tag" : "dimmed");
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
            return Status("network-offline-symbolic", L.T("Catalog Unavailable"), library.Failure, Button(L.T("Retry"), Retry, suggested: true));
        var spinner = Gtk.Spinner.New();
        spinner.Start();
        spinner.Halign = Gtk.Align.Center;
        return Status("system-users-symbolic", L.T("Loading Catalog"), L.T("Connecting to MP3Quran…"), spinner);
    }

    private static Gtk.Widget Unavailable(string description) => Status("dialog-warning-symbolic", L.T("Recording Unavailable"), description);
    private static Gtk.Widget NoMatches(string title) => Status("system-search-symbolic", title, L.T("Try another search."));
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

}
