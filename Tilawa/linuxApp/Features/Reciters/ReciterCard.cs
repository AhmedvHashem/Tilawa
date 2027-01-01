using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

/// <summary>What reciter cards need from the screen that shows them. <c>Edition</c> picks the recording Open and Play use.</summary>
internal sealed record ReciterCardActions(
    Catalog Catalog,
    UserLibrary UserLibrary,
    NowPlaying NowPlaying,
    Func<CatalogKey, EditionInfo?> Edition,
    Action<CatalogKey, EditionInfo?> Open,
    Action<Action> ChangeLibrary,
    Action<Gtk.Widget, ReciterInfo> Download);

/// <summary>A reciter card that grids and Home bind and rebind. Cards hold their actions weakly, so the host owns them.</summary>
internal sealed class ReciterCard
{
    private sealed class CardState
    {
        public required WeakReference<ReciterCardActions> Actions;
        public ReciterInfo? Current;
    }

    private readonly CardState state;
    private readonly Gtk.Button button;
    private readonly AvatarTile avatar;
    private readonly Gtk.Label name;
    private readonly Gtk.Label arabic;
    private readonly Gtk.Label styles;
    private readonly Gtk.Label syncTag;
    private readonly Gtk.Button favorite;

    public Gtk.Overlay Root { get; }
    public bool IsBound { get; private set; }

    public ReciterCard(ReciterCardActions actions)
    {
        state = new CardState { Actions = new WeakReference<ReciterCardActions>(actions) };
        Root = Gtk.Overlay.New();
        Root.AddCssClass("tilawa-card");

        button = Gtk.Button.New();
        button.AddCssClass("card");
        button.AddCssClass("tilawa-card");
        button.SetSizeRequest(150, -1);
        var contents = Vertical();
        avatar = new AvatarTile(126, wide: true);
        contents.Append(avatar.Widget);

        var captions = Vertical(4);
        name = Label("", "heading");
        name.MaxWidthChars = 18;
        captions.Append(name);
        arabic = ArabicLabel("");
        arabic.MaxWidthChars = 18;
        captions.Append(arabic);
        var tags = Horizontal(6);
        styles = Label("", "dimmed");
        styles.MaxWidthChars = 9;
        styles.Hexpand = true;
        tags.Append(styles);
        syncTag = Label(L.T("Verse Sync"), "tilawa-sync-tag");
        tags.Append(syncTag);
        captions.Append(tags);
        contents.Append(Pad(captions, 10, 10));
        button.Child = contents;
        var cardState = state;
        button.OnClicked += (_, _) =>
        {
            if (cardState.Current is { } reciter && cardState.Actions.TryGetTarget(out var host))
                host.Open(reciter.Key, host.Edition(reciter.Key));
        };
        Root.Child = button;

        var controls = Pad(Horizontal(2), 5, 5);
        controls.Halign = Gtk.Align.End;
        controls.Valign = Gtk.Align.Start;
        favorite = Icon("non-starred-symbolic", "", () =>
        {
            if (cardState.Current is { } reciter && cardState.Actions.TryGetTarget(out var host))
                host.ChangeLibrary(() => host.UserLibrary.ToggleFavorite(reciter));
        });
        favorite.Valign = Gtk.Align.Center;
        favorite.AddCssClass("circular");
        favorite.AddCssClass("tilawa-card-action");
        controls.Append(favorite);

        ContextMenu(Root, (m, item) =>
        {
            if (cardState.Current is not { } reciter || !cardState.Actions.TryGetTarget(out var host)) return;
            var edition = host.Edition(reciter.Key);
            item(m, L.T("Open Reciter"), () => host.Open(reciter.Key, edition));
            item(m, host.UserLibrary.IsFavorite(reciter.Key) ? L.T("Remove from Favorites") : L.T("Add to Favorites"),
                () => host.ChangeLibrary(() => host.UserLibrary.ToggleFavorite(reciter)));
            if (edition is { Available.Count: > 0 })
            {
                item(m, edition.Available.Count == 114 ? L.T("Play Complete Muṣḥaf") : L.T("Start"),
                    () => host.NowPlaying.Play(host.Catalog.Queue(edition)));
                // The card anchors a popover that asks which recording before anything transfers.
                item(m, L.T("Download…"), () => { if (cardState.Actions.TryGetTarget(out var target)) target.Download(Root, reciter); });
            }
        });
        Root.AddOverlay(controls);
    }

    public void Bind(ReciterInfo reciter)
    {
        state.Current = reciter;
        IsBound = true;
        AccessibleName(button, reciter.DisplayName);
        avatar.Bind(reciter.ArtworkName);
        UpdateLabel(name, reciter.DisplayName);
        var hasSecondary = !string.IsNullOrEmpty(reciter.SecondaryName);
        arabic.Visible = hasSecondary;
        if (hasSecondary) UpdateLabel(arabic, reciter.SecondaryName!);
        if (state.Actions.TryGetTarget(out var host))
        {
            UpdateLabel(styles, host.Catalog.ReciterStyles(reciter.Key));
            syncTag.Visible = host.Catalog.ReciterHasTiming(reciter.Key);
        }
        RefreshFavorite();
    }

    public void Unbind()
    {
        IsBound = false;
        state.Current = null;
    }

    public void RefreshFavorite()
    {
        if (state.Current is not { } reciter || !state.Actions.TryGetTarget(out var host)) return;
        var saved = host.UserLibrary.IsFavorite(reciter.Key);
        var icon = saved ? "starred-symbolic" : "non-starred-symbolic";
        if (favorite.IconName != icon) favorite.IconName = icon;
        favorite.TooltipText = saved
            ? L.F("Remove from Favorites · {0}", reciter.DisplayName)
            : L.F("Add to Favorites · {0}", reciter.DisplayName);
        if (saved) favorite.AddCssClass("accent");
        else favorite.RemoveCssClass("accent");
    }
}
