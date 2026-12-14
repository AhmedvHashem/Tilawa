using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Tilawa.Core.Api;
using TilawaWindows.DesignSystem;
using TilawaWindows.Platform;

namespace TilawaWindows.Library;

/// <summary>
/// Favorites and the user's collections, updated immediately in memory with O(1) lookup caches
/// and persisted off the UI thread through the shared write coordinator.
/// </summary>
public sealed class UserLibrary
{
    private static readonly CollectionInfo EmptyFavorites = new(
        RecitationCollection.FavoritesId, "Favorites", [], 0, [], IsFavorites: true);

    private readonly DispatcherQueue _dispatcher;
    private readonly LibraryWriteQueue _writes;
    private QuranLibrary? _library;
    private bool _hasLocalMutations;
    private Dictionary<string, CollectionInfo> _byId = new() { [EmptyFavorites.Id] = EmptyFavorites };
    private HashSet<(string Provider, int EditionId, int ChapterId)> _favoriteTracks = [];
    private HashSet<(string Provider, int ReciterId)> _favoriteReciters = [];

    internal UserLibrary(DispatcherQueue dispatcher, LibraryWriteQueue writes)
    {
        _dispatcher = dispatcher;
        _writes = writes;
    }

    public IReadOnlyList<CollectionInfo> Collections { get; private set; } = new[] { EmptyFavorites };

    public event Action? Changed;

    internal void Attach(QuranLibrary library)
    {
        var loaded = _writes.AttachAndRead(library, Read);
        _dispatcher.Enqueue(() =>
        {
            _library = library;
            if (!_hasLocalMutations)
            {
                Apply(loaded);
                Changed?.Invoke();
            }
            else
            {
                // Re-read after any early pre-attach mutations flush through the coordinator.
                _writes.Enqueue(lib =>
                {
                    var synced = Read(lib);
                    _dispatcher.Enqueue(() =>
                    {
                        Apply(synced);
                        Changed?.Invoke();
                    });
                }, "Library");
            }
        });
    }

    public CollectionInfo Favorites => Collections[0];

    public IEnumerable<CollectionInfo> UserCollections => Collections.Skip(1);

    public CollectionInfo? Collection(string id) => _byId.GetValueOrDefault(id);

    public bool Contains(Recording recording, string collectionId)
    {
        if (collectionId == Favorites.Id) return IsFavorite(recording);
        return Collection(collectionId)?.Items.Any(i => i.Recording.SameTrack(recording)) ?? false;
    }

    public bool IsFavorite(Recording recording) =>
        _favoriteTracks.Contains((recording.Provider, recording.EditionId, recording.ChapterId));

    public void ToggleFavorite(Recording recording)
    {
        if (IsFavorite(recording)) Remove(recording, Favorites.Id);
        else Add(recording, Favorites.Id);
    }

    /// <summary>Favorites also keeps reciters.</summary>
    public bool IsFavorite(ReciterItem reciter) =>
        _favoriteReciters.Contains((reciter.Provider, reciter.Id));

    public void ToggleFavorite(ReciterItem reciter)
    {
        if (IsFavorite(reciter))
        {
            RemoveFavoriteReciterCore(reciter.Provider, reciter.Id);
            return;
        }
        var fav = Favorites;
        if (fav.Reciters.Any(r => r.Provider == reciter.Provider && r.ReciterId == reciter.Id)) return;
        var nowMs = Text.NowMs;
        var entry = new FavoriteReciterInfo(reciter.Provider, reciter.Id, reciter.Name, nowMs, reciter.ArabicName, reciter.ArtworkName);
        var updated = fav with { Reciters = fav.Reciters.Append(entry).ToArray(), UpdatedAtMs = nowMs };
        _hasLocalMutations = true;
        ReplaceCollection(updated);
        Changed?.Invoke();

        _writes.Enqueue(library =>
            library.AddFavoriteReciter(reciter.Provider, reciter.Id, reciter.Name, reciter.ArabicName, nowMs), "Library");
    }

    /// <summary>Removes by provider and id, which works for a reciter that has left the catalog too.</summary>
    public void RemoveFavoriteReciter(FavoriteReciterInfo favorite) =>
        RemoveFavoriteReciterCore(favorite.Provider, favorite.ReciterId);

    private void RemoveFavoriteReciterCore(string provider, int reciterId)
    {
        var fav = Favorites;
        var remaining = fav.Reciters.Where(r => !(r.Provider == provider && r.ReciterId == reciterId)).ToList();
        if (remaining.Count == fav.Reciters.Count) return;
        var nowMs = Text.NowMs;
        var updated = fav with { Reciters = remaining, UpdatedAtMs = nowMs };
        _hasLocalMutations = true;
        ReplaceCollection(updated);
        Changed?.Invoke();

        _writes.Enqueue(library => library.RemoveFavoriteReciter(provider, reciterId, nowMs), "Library");
    }

    public CollectionInfo? Create(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (EnsureLibrary() is not { } library) return null;
        var nowMs = Text.NowMs;
        var (id, snapshot) = _writes.RunSync(library, lib =>
        {
            using var created = lib.CreateCollection(name, nowMs);
            return (created?.Id, Read(lib));
        });
        _hasLocalMutations = true;
        Apply(snapshot);
        Changed?.Invoke();
        return id == null ? null : Collection(id);
    }

    public void Rename(string id, string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length == 0 || id == EmptyFavorites.Id) return;
        if (Collection(id) is not { } current) return;
        var nowMs = Text.NowMs;
        var updated = current with { Name = trimmed, UpdatedAtMs = nowMs };
        _hasLocalMutations = true;
        ReplaceCollection(updated);
        Changed?.Invoke();

        _writes.Enqueue(library => library.RenameCollection(id, name, nowMs), "Library");
    }

    public void Delete(string id)
    {
        if (id == EmptyFavorites.Id || Collection(id) == null) return;
        var next = Collections.Where(c => c.Id != id).ToList();
        _hasLocalMutations = true;
        Apply(next);
        Changed?.Invoke();

        _writes.Enqueue(library => library.DeleteCollection(id), "Library");
    }

    public void Move(string id, int toIndex)
    {
        var users = Collections.Where(c => !c.IsFavorites).ToList();
        var from = users.FindIndex(c => c.Id == id);
        if (from < 0) return;
        var clamped = Math.Clamp(toIndex, 0, users.Count - 1);
        if (from != clamped)
        {
            var moved = users[from];
            users.RemoveAt(from);
            users.Insert(clamped, moved);
            _hasLocalMutations = true;
            Apply([Favorites, .. users]);
            Changed?.Invoke();
        }

        _writes.Enqueue(library => library.MoveCollection(id, toIndex), "Library");
    }

    public void Add(Recording recording, string id)
    {
        if (Collection(id) is not { } current) return;
        if (current.Items.Any(i => i.Recording.SameTrack(recording))) return;
        var nowMs = Text.NowMs;
        var updated = current with { Items = current.Items.Append(new CollectionEntry(recording, nowMs)).ToArray(), UpdatedAtMs = nowMs };
        _hasLocalMutations = true;
        ReplaceCollection(updated);
        Changed?.Invoke();

        _writes.Enqueue(library =>
        {
            using var native = recording.ToNative();
            library.AddToCollection(id, native, nowMs);
        }, "Library");
    }

    public void Remove(Recording recording, string id)
    {
        if (Collection(id) is not { } current) return;
        var remaining = current.Items.Where(i => !i.Recording.SameTrack(recording)).ToList();
        if (remaining.Count == current.Items.Count) return;
        var nowMs = Text.NowMs;
        var updated = current with { Items = remaining, UpdatedAtMs = nowMs };
        _hasLocalMutations = true;
        ReplaceCollection(updated);
        Changed?.Invoke();

        _writes.Enqueue(library =>
        {
            using var native = recording.ToNative();
            library.RemoveFromCollection(id, native, nowMs);
        }, "Library");
    }

    public void MoveDisplayedItem(string id, Recording source, Recording target)
    {
        if (Collection(id) is not { } collection) return;
        var order = collection.Items.Select(i => i.Recording).ToArray();
        if (CollectionOrder.Move(order, source, target, (a, b) => a.SameTrack(b)) is { } move)
            MoveItem(id, move.From, move.To);
    }

    public void MoveItem(string id, int from, int to)
    {
        if (Collection(id) is not { } current || from < 0 || from >= current.Items.Count) return;
        var nowMs = Text.NowMs;
        var items = current.Items.ToList();
        var moved = items[from];
        items.RemoveAt(from);
        items.Insert(Math.Clamp(to, 0, items.Count), moved);
        var updated = current with { Items = items, UpdatedAtMs = nowMs };
        _hasLocalMutations = true;
        ReplaceCollection(updated);
        Changed?.Invoke();

        _writes.Enqueue(library => library.MoveCollectionItem(id, from, to, nowMs), "Library");
    }

    /// <summary>Drains pending background writes before the shared library disposes on shutdown.</summary>
    public void Flush(int timeoutMs = 2000) => _writes.Flush(timeoutMs);

    private QuranLibrary? EnsureLibrary()
    {
        if (_library != null) return _library;
        // Rare case: user creates a collection within the first ~300 ms before background init finishes.
        return _library = _writes.WaitForLibrary();
    }

    private void ReplaceCollection(CollectionInfo updated)
    {
        var next = new List<CollectionInfo>(Collections.Count);
        foreach (var collection in Collections) next.Add(collection.Id == updated.Id ? updated : collection);
        Apply(next);
    }

    private void Apply(List<CollectionInfo> next)
    {
        Collections = next.Count > 0 ? next : [EmptyFavorites];
        var byId = new Dictionary<string, CollectionInfo>(Collections.Count);
        foreach (var collection in Collections) byId[collection.Id] = collection;
        _byId = byId;

        var fav = Collections[0];
        var tracks = new HashSet<(string, int, int)>(fav.Items.Count);
        foreach (var item in fav.Items)
            tracks.Add((item.Recording.Provider, item.Recording.EditionId, item.Recording.ChapterId));
        _favoriteTracks = tracks;

        var reciters = new HashSet<(string, int)>(fav.Reciters.Count);
        foreach (var reciter in fav.Reciters)
            reciters.Add((reciter.Provider, reciter.ReciterId));
        _favoriteReciters = reciters;
    }

    private static List<CollectionInfo> Read(QuranLibrary library)
    {
        var collections = library.Collections();
        try { return collections.Select(CollectionInfo.From).ToList(); }
        finally { foreach (var collection in collections) collection.Dispose(); }
    }
}
