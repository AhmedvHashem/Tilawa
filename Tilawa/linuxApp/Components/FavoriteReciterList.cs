using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

/// <summary>Favorite reciters as rows that open the reciter, on Home and in Favorites.</summary>
internal static class FavoriteReciterList
{
    public static Gtk.ListBox New(RecordingActions app, IEnumerable<SavedReciter> favorites)
    {
        var weakApp = new WeakReference<RecordingActions>(app);
        var list = List(false);
        list.ActivateOnSingleClick = true;
        foreach (var favorite in favorites)
        {
            var reciter = app.Catalog.Reciter(favorite.Key);
            var row = Row(reciter?.DisplayName ?? favorite.DisplayName,
                reciter == null ? app.AvailabilityLabel : app.Catalog.ReciterStyles(reciter.Key));
            row.AddPrefix(Avatar(reciter?.ArtworkName ?? favorite.ArtworkName, 38));
            row.Activatable = reciter != null;
            row.OnActivated += (_, _) =>
            {
                if (reciter != null && weakApp.TryGetTarget(out var a)) a.OpenReciter(reciter.Key);
            };
            var key = favorite.Key;
            row.AddSuffix(Icon("starred-symbolic", L.F("Remove from Favorites · {0}", reciter?.DisplayName ?? favorite.DisplayName),
                () => { if (weakApp.TryGetTarget(out var a)) a.ChangeLibrary(() => a.UserLibrary.RemoveFavorite(key)); }));
            list.Append(row);
        }
        return list;
    }
}
