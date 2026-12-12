using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Tilawa.Core.Api;

namespace TilawaWindows.Core;

/// <summary>
/// Listening history. The shared core owns the document and its rules; this mirrors changes
/// immediately in memory and persists them off the UI thread on a serialized queue so the
/// 10-second periodic saves never stall rendering.
/// </summary>
public sealed class ListeningHistory(DispatcherQueue dispatcher)
{
    private readonly object _writeGate = new();
    private QuranLibrary? _library;
    private Task _pendingWrites = Task.CompletedTask;
    private List<Session> _sessions = [];

    public IReadOnlyList<Session> Sessions => _sessions;

    public event Action? Changed;

    /// <summary>Hydrates sessions from the shared store (called on background startup).</summary>
    internal void Attach(QuranLibrary library)
    {
        List<Session> loaded;
        lock (_writeGate)
        {
            _library = library;
            loaded = ReadLocked(library);
        }
        dispatcher.Enqueue(() =>
        {
            // Preserve any session recorded before hydration finished.
            if (_sessions.Count == 0)
            {
                _sessions = loaded;
            }
            else
            {
                var merged = new List<Session>(_sessions);
                foreach (var item in loaded)
                    if (!merged.Any(existing => existing.Recording.SameTrack(item.Recording))) merged.Add(item);
                merged.Sort((a, b) => b.LastPlayedAtMs.CompareTo(a.LastPlayedAtMs));
                _sessions = merged;
            }
            Changed?.Invoke();
        });
    }

    public void Record(Recording recording, long positionMs, long durationMs, int? ayah)
    {
        if (durationMs <= 0) return;
        var nowMs = Text.NowMs;
        var position = Math.Clamp(positionMs, 0, durationMs);
        var previous = _sessions.FirstOrDefault(s => s.Recording.SameTrack(recording));
        var sameRevision = previous != null && (
            string.IsNullOrWhiteSpace(previous.Recording.Revision) ||
            string.IsNullOrWhiteSpace(recording.Revision) ||
            previous.Recording.Revision == recording.Revision);
        var previousHeard = sameRevision ? previous!.HeardFraction : 0.0;
        var heard = Math.Clamp(Math.Max(previousHeard, (double)position / durationMs), 0.0, 1.0);
        var mergedRecording = recording.Revision == null && previous?.Recording.Revision != null
            ? recording with { Revision = previous.Recording.Revision }
            : recording;
        var session = new Session(mergedRecording, position, durationMs, ayah, heard, nowMs);

        var next = new List<Session>(_sessions.Count + 1) { session };
        foreach (var item in _sessions)
            if (!item.Recording.SameTrack(recording)) next.Add(item);
        _sessions = next;
        Changed?.Invoke();

        EnqueueWrite(library =>
        {
            using var native = recording.ToNative();
            library.RecordSession(native, positionMs, durationMs, ayah, nowMs);
        });
    }

    public void Remove(Session session)
    {
        var recording = session.Recording;
        var next = _sessions.Where(s => !s.Recording.SameTrack(recording)).ToList();
        if (next.Count == _sessions.Count) return;
        _sessions = next;
        Changed?.Invoke();

        EnqueueWrite(library =>
        {
            using var native = recording.ToNative();
            library.RemoveSession(native);
        });
    }

    public void Clear()
    {
        if (_sessions.Count == 0) return;
        _sessions = [];
        Changed?.Invoke();

        EnqueueWrite(library => library.ClearHistory());
    }

    /// <summary>Drains pending background writes before the shared library disposes on shutdown.</summary>
    public void Flush(int timeoutMs = 2000)
    {
        Task pending;
        lock (_writeGate) pending = _pendingWrites;
        try { pending.Wait(timeoutMs); } catch (Exception) { }
    }

    private void EnqueueWrite(Action<QuranLibrary> write)
    {
        lock (_writeGate)
        {
            _pendingWrites = _pendingWrites.ContinueWith(_ =>
            {
                lock (_writeGate)
                {
                    if (_library is not { } lib) return;
                    try { write(lib); }
                    catch (Exception error) { Diagnostics.Log($"History write failed: {error.GetType().Name}"); }
                }
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }

    private static List<Session> ReadLocked(QuranLibrary library)
    {
        var sessions = library.Sessions();
        try { return sessions.Select(Session.From).ToList(); }
        finally { foreach (var session in sessions) session.Dispose(); }
    }
}

/// <summary>Favorites and the user's collections, republished after every change with O(1) lookup caches.</summary>
public sealed class UserLibrary(DispatcherQueue dispatcher)
{
    private static readonly CollectionInfo EmptyFavorites = new(
        RecitationCollection.FavoritesId, "Favorites", [], 0, [], IsFavorites: true);

    private QuranLibrary? _library;
    private Dictionary<string, CollectionInfo> _byId = new() { [EmptyFavorites.Id] = EmptyFavorites };
    private HashSet<(string Provider, int EditionId, int ChapterId)> _favoriteTracks = [];
    private HashSet<(string Provider, int ReciterId)> _favoriteReciters = [];

    public IReadOnlyList<CollectionInfo> Collections { get; private set; } = new[] { EmptyFavorites };

    public event Action? Changed;

    internal void Attach(QuranLibrary library)
    {
        var loaded = Read(library);
        dispatcher.Enqueue(() =>
        {
            _library = library;
            Apply(loaded);
            Changed?.Invoke();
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
        if (EnsureLibrary() is not { } library) return;
        if (IsFavorite(reciter)) library.RemoveFavoriteReciter(reciter.Provider, reciter.Id, Text.NowMs);
        else library.AddFavoriteReciter(reciter.Provider, reciter.Id, reciter.Name, reciter.ArabicName, Text.NowMs);
        Refresh(library);
    }

    /// <summary>Removes by provider and id, which works for a reciter that has left the catalog too.</summary>
    public void RemoveFavoriteReciter(FavoriteReciterInfo favorite)
    {
        if (EnsureLibrary() is not { } library) return;
        library.RemoveFavoriteReciter(favorite.Provider, favorite.ReciterId, Text.NowMs);
        Refresh(library);
    }

    public CollectionInfo? Create(string name)
    {
        if (EnsureLibrary() is not { } library) return null;
        using var created = library.CreateCollection(name, Text.NowMs);
        var id = created?.Id;
        Refresh(library);
        return id == null ? null : Collection(id);
    }

    public void Rename(string id, string name)
    {
        if (EnsureLibrary() is not { } library) return;
        library.RenameCollection(id, name, Text.NowMs);
        Refresh(library);
    }

    public void Delete(string id)
    {
        if (EnsureLibrary() is not { } library) return;
        library.DeleteCollection(id);
        Refresh(library);
    }

    public void Move(string id, int toIndex)
    {
        if (EnsureLibrary() is not { } library) return;
        library.MoveCollection(id, toIndex);
        Refresh(library);
    }

    public void Add(Recording recording, string id)
    {
        if (EnsureLibrary() is not { } library) return;
        using var native = recording.ToNative();
        library.AddToCollection(id, native, Text.NowMs);
        Refresh(library);
    }

    public void Remove(Recording recording, string id)
    {
        if (EnsureLibrary() is not { } library) return;
        using var native = recording.ToNative();
        library.RemoveFromCollection(id, native, Text.NowMs);
        Refresh(library);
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
        if (EnsureLibrary() is not { } library) return;
        library.MoveCollectionItem(id, from, to, Text.NowMs);
        Refresh(library);
    }

    private QuranLibrary? EnsureLibrary()
    {
        if (_library != null) return _library;
        // Rare case: user mutates a collection within the first ~300 ms before background init finishes.
        try { _library = Services.GetLibraryAsync(Services.ShutdownToken).GetAwaiter().GetResult(); }
        catch (Exception) { return null; }
        return _library;
    }

    private void Refresh(QuranLibrary library)
    {
        Apply(Read(library));
        Changed?.Invoke();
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
