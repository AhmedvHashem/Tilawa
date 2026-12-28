using Tilawa.Core.Api;

namespace Tilawa.Linux;

internal sealed class UserLibrary
{
    private readonly QuranLibrary core;
    private readonly Lock storeLock;

    public UserLibrary(QuranLibrary core, Lock storeLock)
    {
        this.core = core;
        this.storeLock = storeLock;
        ReadCollections();
    }

    private HashSet<CatalogKey> favoriteReciters = [];
    private HashSet<(CatalogKey Edition, int Chapter)> favoriteTracks = [];

    public Collection[] Collections { get; private set; } = [];
    public Collection Favorites => Collections[0];

    public event Action? CollectionsChanged;

    public bool IsFavorite(CatalogKey reciter) => favoriteReciters.Contains(reciter);
    public bool IsFavorite(Recording recording) => favoriteTracks.Contains(recording.Key);

    public void ToggleFavorite(ReciterInfo reciter)
    {
        lock (storeLock)
        {
            if (IsFavorite(reciter.Key)) core.RemoveFavoriteReciter(reciter.Key.Provider, reciter.Key.Id, CoreValues.Now);
            else core.AddFavoriteReciter(reciter.Key.Provider, reciter.Key.Id, reciter.Name, reciter.Arabic, CoreValues.Now);
        }
        RefreshCollections();
    }

    public void RemoveFavorite(CatalogKey reciter)
    {
        lock (storeLock) core.RemoveFavoriteReciter(reciter.Provider, reciter.Id, CoreValues.Now);
        RefreshCollections();
    }

    public string? CreateCollection(string name, Recording? recording)
    {
        string id;
        lock (storeLock)
        {
            using var created = core.CreateCollection(name, CoreValues.Now);
            if (created == null) return null;
            id = created.Id;
        }
        if (recording == null) RefreshCollections();
        else AddToCollection(id, recording);
        return id;
    }

    public void RenameCollection(string id, string name) => ChangeCollection(() => core.RenameCollection(id, name, CoreValues.Now));
    public void DeleteCollection(string id) => ChangeCollection(() => core.DeleteCollection(id));
    public void MoveCollection(string id, int index) => ChangeCollection(() => core.MoveCollection(id, index));
    public void MoveItem(string id, int from, int to) => ChangeCollection(() => core.MoveCollectionItem(id, from, to, CoreValues.Now));
    public void MoveRecordingItem(string id, Recording source, Recording target)
    {
        // Resolve against the latest store snapshot; Favorites' displayed order is reversed.
        var collection = Collections.FirstOrDefault(c => c.Id == id);
        if (collection == null) return;
        var from = Array.FindIndex(collection.Items, i => i.Recording.Key == source.Key);
        var to = Array.FindIndex(collection.Items, i => i.Recording.Key == target.Key);
        if (from >= 0 && to >= 0 && from != to) MoveItem(id, from, to);
    }

    public void ToggleFavorite(Recording recording)
    {
        if (IsFavorite(recording)) RemoveFromCollection(Favorites.Id, recording);
        else AddToCollection(Favorites.Id, recording);
    }

    public void AddToCollection(string id, Recording recording)
    {
        using var native = recording.ToCore();
        ChangeCollection(() => core.AddToCollection(id, native, CoreValues.Now));
    }

    public void RemoveFromCollection(string id, Recording recording)
    {
        using var native = recording.ToCore();
        ChangeCollection(() => core.RemoveFromCollection(id, native, CoreValues.Now));
    }

    private void ChangeCollection(Func<bool> change)
    {
        bool changed;
        lock (storeLock) changed = change();
        if (changed) RefreshCollections();
    }

    /// <summary>Reads the collections again after the core changed them itself, as when it drops a deleted import.</summary>
    public void Reload() => RefreshCollections();

    private void RefreshCollections()
    {
        ReadCollections();
        CollectionsChanged?.Invoke();
    }

    private void ReadCollections()
    {
        lock (storeLock)
        {
            Collections = CoreValues.Copy(core.Collections(), collection => new Collection(
                collection.Id, collection.Name, collection.UpdatedAtMs,
                CoreValues.Copy(collection.Items, item =>
                {
                    using var recording = item.Recording;
                    return new SavedTrack(Recording.Read(recording), item.AddedAtMs);
                }),
                CoreValues.Copy(collection.Reciters, reciter => new SavedReciter(new(reciter.Provider, reciter.ReciterId), reciter.Name, reciter.ArabicName, reciter.ArtworkName)).Reverse().ToArray()));
        }

        var favorites = Collections.Length > 0 ? Collections[0] : null;
        favoriteReciters = favorites == null ? [] : favorites.Reciters.Select(r => r.Key).ToHashSet();
        favoriteTracks = favorites == null ? [] : favorites.Items.Select(i => i.Recording.Key).ToHashSet();
    }
}
