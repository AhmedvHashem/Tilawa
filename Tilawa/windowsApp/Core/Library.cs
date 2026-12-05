using System;
using System.Collections.Generic;
using System.Linq;
using Tilawa.Core.Api;

namespace TilawaWindows.Core;

/// <summary>
/// Listening history. The shared core owns the document and its rules; this republishes it
/// after every change. Kept apart from the collections because playback saves progress every
/// 10 seconds, and only History shows it.
/// </summary>
public sealed class ListeningHistory
{
    private readonly QuranLibrary _library;

    public ListeningHistory(QuranLibrary library)
    {
        _library = library;
        Sessions = Read();
    }

    public IReadOnlyList<Session> Sessions { get; private set; }

    public event Action? Changed;

    public void Record(Recording recording, long positionMs, long durationMs, int? ayah)
    {
        using var native = recording.ToNative();
        _library.RecordSession(native, positionMs, durationMs, ayah, Text.NowMs);
        Refresh();
    }

    public void Remove(Session session)
    {
        using var native = session.Recording.ToNative();
        _library.RemoveSession(native);
        Refresh();
    }

    public void Clear()
    {
        _library.ClearHistory();
        Refresh();
    }

    private void Refresh()
    {
        Sessions = Read();
        Changed?.Invoke();
    }

    private List<Session> Read()
    {
        var sessions = _library.Sessions();
        try { return sessions.Select(Session.From).ToList(); }
        finally { foreach (var session in sessions) session.Dispose(); }
    }
}

/// <summary>Favorites and the user's collections, republished after every change.</summary>
public sealed class UserLibrary
{
    private readonly QuranLibrary _library;

    public UserLibrary(QuranLibrary library)
    {
        _library = library;
        Collections = Read();
    }

    public IReadOnlyList<CollectionInfo> Collections { get; private set; }

    public event Action? Changed;

    public CollectionInfo Favorites => Collections[0];

    public IEnumerable<CollectionInfo> UserCollections => Collections.Skip(1);

    public CollectionInfo? Collection(string id) => Collections.FirstOrDefault(c => c.Id == id);

    public bool Contains(Recording recording, string collectionId) =>
        Collection(collectionId)?.Items.Any(i => i.Recording.SameTrack(recording)) ?? false;

    public bool IsFavorite(Recording recording) => Contains(recording, Favorites.Id);

    public void ToggleFavorite(Recording recording)
    {
        if (IsFavorite(recording)) Remove(recording, Favorites.Id);
        else Add(recording, Favorites.Id);
    }

    /// <summary>Favorites also keeps reciters.</summary>
    public bool IsFavorite(ReciterItem reciter) =>
        Favorites.Reciters.Any(r => r.Provider == reciter.Provider && r.ReciterId == reciter.Id);

    public void ToggleFavorite(ReciterItem reciter)
    {
        if (IsFavorite(reciter)) _library.RemoveFavoriteReciter(reciter.Provider, reciter.Id, Text.NowMs);
        else _library.AddFavoriteReciter(reciter.Provider, reciter.Id, reciter.Name, Text.NowMs);
        Refresh();
    }

    /// <summary>Removes by provider and id, which works for a reciter that has left the catalog too.</summary>
    public void RemoveFavoriteReciter(FavoriteReciterInfo favorite)
    {
        _library.RemoveFavoriteReciter(favorite.Provider, favorite.ReciterId, Text.NowMs);
        Refresh();
    }

    public CollectionInfo? Create(string name)
    {
        using var created = _library.CreateCollection(name, Text.NowMs);
        var id = created?.Id;
        Refresh();
        return id == null ? null : Collection(id);
    }

    public void Rename(string id, string name)
    {
        _library.RenameCollection(id, name, Text.NowMs);
        Refresh();
    }

    public void Delete(string id)
    {
        _library.DeleteCollection(id);
        Refresh();
    }

    public void Move(string id, int toIndex)
    {
        _library.MoveCollection(id, toIndex);
        Refresh();
    }

    public void Add(Recording recording, string id)
    {
        using var native = recording.ToNative();
        _library.AddToCollection(id, native, Text.NowMs);
        Refresh();
    }

    public void Remove(Recording recording, string id)
    {
        using var native = recording.ToNative();
        _library.RemoveFromCollection(id, native, Text.NowMs);
        Refresh();
    }

    public void MoveItem(string id, int from, int to)
    {
        _library.MoveCollectionItem(id, from, to, Text.NowMs);
        Refresh();
    }

    private void Refresh()
    {
        Collections = Read();
        Changed?.Invoke();
    }

    private List<CollectionInfo> Read()
    {
        var collections = _library.Collections();
        try { return collections.Select(CollectionInfo.From).ToList(); }
        finally { foreach (var collection in collections) collection.Dispose(); }
    }
}
