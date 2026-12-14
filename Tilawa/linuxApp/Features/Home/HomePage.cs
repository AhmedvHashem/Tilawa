using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

/// <summary>
/// Home, as on the phones: Continue Listening, Recently Played and Favorites above the featured reciters. The window
/// keeps one and calls it only while Home shows; each part rebuilds only when what it shows changes.
/// </summary>
internal sealed class HomePage
{
    private readonly RecordingActions app;
    private readonly ReciterCardActions cardActions;
    private readonly Action<string> open;
    private readonly Action retry;
    private readonly Gtk.Box body = Vertical(24);
    private readonly ContinueCard continueCard;
    private readonly Gtk.Box recent = Vertical(9);
    private readonly Gtk.Box favorites = Vertical(12);
    private readonly Gtk.Box featured = Vertical(18);
    private readonly List<ReciterCard> cards = [];
    private readonly List<HistoryRow> historyRows = [];
    private readonly List<CollectionRow> surahRows = [];
    private bool built;
    private bool catalogDirty = true;
    private string? recentSignature;
    private string? favoritesSignature;
    private long showVersion;

    public Gtk.ScrolledWindow Root { get; } = Gtk.ScrolledWindow.New();

    /// <param name="open">Shows a destination: History or a collection.</param>
    public HomePage(RecordingActions app, ReciterCardActions cardActions, Action<string> open, Action retry)
    {
        this.app = app;
        this.cardActions = cardActions;
        this.open = open;
        this.retry = retry;
        continueCard = new ContinueCard(app);
        Root.SetPolicy(Gtk.PolicyType.Never, Gtk.PolicyType.Automatic);
        Root.Vexpand = true;
    }

    public void Show(double initialScroll)
    {
        if (!built)
        {
            built = true;
            body.Append(Label(L.T("Home"), "title-1"));
            body.Append(continueCard.Root);
            body.Append(recent);
            body.Append(favorites);
            body.Append(featured);
            var clamp = Adw.Clamp.New();
            clamp.MaximumSize = 1200;
            clamp.Child = Pad(body, 24, 28);
            Root.Child = clamp;
        }
        RenderListening();
        if (!catalogDirty) return;
        catalogDirty = false;
        cards.Clear();
        RemoveAll(featured);
        RenderCatalog();
        var version = ++showVersion;
        if (Root.Vadjustment is { } adj)
        {
            GLib.Functions.IdleAdd(200, () =>
            {
                if (version != showVersion || !Root.GetMapped()) return false;
                adj.Value = Math.Clamp(initialScroll, 0, Math.Max(0, adj.Upper - adj.PageSize));
                return false;
            });
        }
    }

    /// <summary>The catalog changed, so the next <see cref="Show"/> rebuilds everything.</summary>
    public void ResetCatalog()
    {
        catalogDirty = true;
        recentSignature = favoritesSignature = null;
    }

    public void RefreshFavorites()
    {
        foreach (var card in cards)
            if (card.IsBound) card.RefreshFavorite();
        foreach (var row in historyRows) row.RefreshFavorite();
        foreach (var row in surahRows) row.RefreshFavorite();
    }

    public void UpdateClock() => continueCard.UpdateClock();

    /// <summary>Continue Listening, Recently Played, then Favorites (surahs, then reciters).</summary>
    public void RenderListening()
    {
        var catalog = app.Catalog;
        var (continuing, unfinished) = catalog.Loaded ? ContinueCard.Target(app) : default;
        Session[] sessions = catalog.Loaded ? app.History.Sessions.Where(s => s.Recording.Key != continuing?.Key).Take(3).ToArray() : [];
        var signature = $"{continuing?.Key}|{unfinished?.Position}|{app.NowPlaying.Current?.Id}|"
            + string.Join(";", sessions.Select(s => $"{s.Recording.Key}@{s.PlayedAt}:{s.Position}"));
        if (signature != recentSignature)
        {
            recentSignature = signature;
            if (continuing != null) continueCard.Show(continuing, unfinished);
            else continueCard.Clear();
            continueCard.Root.Visible = continuing != null;
            RemoveAll(recent);
            historyRows.Clear();
            recent.Visible = sessions.Length > 0;
            if (sessions.Length > 0)
            {
                recent.Append(Section(L.T("Recently Played"), SeeAll(L.T("Show History"), () => open(AppRouter.History))));
                var rows = Vertical(0);
                for (var i = 0; i < sessions.Length; i++)
                {
                    var row = new HistoryRow(app);
                    row.Bind(new HistoryRowItem(sessions[i], catalog.Resolve(sessions[i].Recording), null, true, i == 0, i == sessions.Length - 1));
                    historyRows.Add(row);
                    rows.Append(row.Root);
                }
                recent.Append(rows);
            }
        }
        continueCard.UpdateClock();

        var saved = app.UserLibrary.Favorites;
        SavedTrack[] surahs = catalog.Loaded ? saved.Items.Reverse().Take(3).ToArray() : [];
        SavedReciter[] reciters = catalog.Loaded ? saved.Reciters.Take(4).ToArray() : [];
        var favoritesState = string.Join(";", surahs.Select(i => i.Recording.Key)) + "|" + string.Join(";", reciters.Select(r => r.Key))
            + $"|{saved.Items.Length}|{saved.Reciters.Length}";
        if (favoritesState != favoritesSignature)
        {
            favoritesSignature = favoritesState;
            RemoveAll(favorites);
            surahRows.Clear();
            favorites.Visible = surahs.Length + reciters.Length > 0;
            if (favorites.Visible)
                favorites.Append(Section(L.T("Favorites"), SeeAll(L.T("Show Favorites"), () => open(AppRouter.Collection(saved.Id)))));
            if (surahs.Length > 0)
            {
                favorites.Append(Section(L.T("Surahs"), L.Number(saved.Items.Length), "heading"));
                // Play continues through Favorites, newest first, as on the Favorites page.
                var queue = saved.Items.Reverse().Select(item => catalog.Resolve(item.Recording)).OfType<QueueItem>().ToArray();
                var columns = new CollectionColumns(showsAdded: false);
                var rows = Vertical(0);
                for (var i = 0; i < surahs.Length; i++)
                {
                    var track = catalog.Resolve(surahs[i].Recording);
                    var row = new CollectionRow(app, columns);
                    row.Bind(new CollectionRowItem(saved.Id, false, surahs[i], i, track, queue,
                        track == null ? -1 : Array.FindIndex(queue, t => t.Recording.Key == track.Recording.Key),
                        null, i == 0, i == surahs.Length - 1), null);
                    surahRows.Add(row);
                    rows.Append(row.Root);
                }
                favorites.Append(rows);
            }
            if (reciters.Length > 0)
            {
                favorites.Append(Section(L.T("Reciters"), L.Number(saved.Reciters.Length), "heading"));
                favorites.Append(FavoriteReciterList.New(app, reciters));
            }
        }
        foreach (var row in historyRows) row.RefreshPlayback();
        foreach (var row in surahRows) row.RefreshPlayback();
    }

    private static Gtk.Button SeeAll(string accessibleName, Action action)
    {
        var link = Link(L.T("See All"), action);
        link.AddCssClass("accent");
        link.Valign = Gtk.Align.Center;
        AccessibleName(link, accessibleName);
        return link;
    }

    private void RenderCatalog()
    {
        var catalog = app.Catalog;
        if (!catalog.Loaded)
        {
            featured.Append(CatalogStatus(catalog.Failure, retry));
            return;
        }
        var reciters = catalog.Reciters.Where(reciter => catalog.Editions(reciter.Key).Any(e => e.Featured)).ToArray();
        featured.Append(Section(L.T("Featured Reciters"), L.Number(reciters.Length)));
        if (reciters.Length == 0)
        {
            featured.Append(Status("system-users-symbolic", L.T("No Reciters"), L.T("There are no reciters in the catalog yet.")));
            return;
        }
        var grid = Gtk.FlowBox.New();
        grid.AddCssClass("tilawa-reciter-grid");
        grid.SelectionMode = Gtk.SelectionMode.None;
        grid.Homogeneous = true;
        grid.ColumnSpacing = grid.RowSpacing = 16;
        grid.MinChildrenPerLine = 1;
        grid.MaxChildrenPerLine = 4;
        foreach (var reciter in reciters)
        {
            var card = new ReciterCard(cardActions);
            card.Bind(reciter);
            cards.Add(card);
            grid.Append(card.Root);
        }
        featured.Append(grid);
    }
}
