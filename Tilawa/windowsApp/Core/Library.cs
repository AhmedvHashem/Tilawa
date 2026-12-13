using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Tilawa.Core.Api;

namespace TilawaWindows.Core;

/// <summary>
/// Serializes all durable writes to <see cref="QuranLibrary"/> across history and user collections
/// on a single background queue so neither store ever blocks rendering or races the shared store.
/// </summary>
internal sealed class LibraryWriteCoordinator
{
    private readonly object _gate = new();
    private QuranLibrary? _library;
    private Task _pending = Task.CompletedTask;

    public T AttachAndRead<T>(QuranLibrary library, Func<QuranLibrary, T> read)
    {
        lock (_gate)
        {
            _library = library;
            return read(library);
        }
    }

    public void Enqueue(Action<QuranLibrary> write, string source)
    {
        lock (_gate)
        {
            _pending = _pending.ContinueWith(_ =>
            {
                var library = _library ?? WaitForLibrary();
                if (library == null) return;
                lock (_gate)
                {
                    _library ??= library;
                    try { write(_library); }
                    catch (Exception error) { Diagnostics.Log($"{source} write failed: {error.GetType().Name}"); }
                }
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }

    public T RunSync<T>(QuranLibrary library, Func<QuranLibrary, T> action)
    {
        Task<T> task;
        lock (_gate)
        {
            _library ??= library;
            task = _pending.ContinueWith(_ =>
            {
                lock (_gate) return action(_library!);
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            _pending = task;
        }
        return task.GetAwaiter().GetResult();
    }

    public void Flush(int timeoutMs = 2000)
    {
        Task pending;
        lock (_gate) pending = _pending;
        try { pending.Wait(timeoutMs); } catch (Exception) { }
    }

    private static QuranLibrary? WaitForLibrary()
    {
        try { return Services.GetLibraryAsync(Services.ShutdownToken).GetAwaiter().GetResult(); }
        catch (Exception) { return null; }
    }
}

/// <summary>
/// Listening history. The shared core owns the document and its rules; this mirrors changes
/// immediately in memory and persists them off the UI thread on a serialized queue so the
/// 10-second periodic saves never stall rendering.
/// </summary>
public sealed class ListeningHistory
{
    private readonly DispatcherQueue _dispatcher;
    private readonly LibraryWriteCoordinator _coordinator;
    private List<Session> _sessions = [];

    internal ListeningHistory(DispatcherQueue dispatcher, LibraryWriteCoordinator? coordinator = null)
    {
        _dispatcher = dispatcher;
        _coordinator = coordinator ?? new LibraryWriteCoordinator();
    }

    public IReadOnlyList<Session> Sessions => _sessions;

    public event Action? Changed;

    /// <summary>Hydrates sessions from the shared store (called on background startup).</summary>
    internal void Attach(QuranLibrary library)
    {
        var loaded = _coordinator.AttachAndRead(library, ReadLocked);
        _dispatcher.Enqueue(() =>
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

        _coordinator.Enqueue(library =>
        {
            using var native = recording.ToNative();
            library.RecordSession(native, positionMs, durationMs, ayah, nowMs);
        }, "History");
    }

    public void Remove(Session session)
    {
        var recording = session.Recording;
        var next = _sessions.Where(s => !s.Recording.SameTrack(recording)).ToList();
        if (next.Count == _sessions.Count) return;
        _sessions = next;
        Changed?.Invoke();

        _coordinator.Enqueue(library =>
        {
            using var native = recording.ToNative();
            library.RemoveSession(native);
        }, "History");
    }

    public void Clear()
    {
        if (_sessions.Count == 0) return;
        _sessions = [];
        Changed?.Invoke();

        _coordinator.Enqueue(library => library.ClearHistory(), "History");
    }

    /// <summary>Drains pending background writes before the shared library disposes on shutdown.</summary>
    public void Flush(int timeoutMs = 2000) => _coordinator.Flush(timeoutMs);

    private static List<Session> ReadLocked(QuranLibrary library)
    {
        var sessions = library.Sessions();
        try { return sessions.Select(Session.From).ToList(); }
        finally { foreach (var session in sessions) session.Dispose(); }
    }
}

/// <summary>
/// Favorites and the user's collections, updated immediately in memory with O(1) lookup caches
/// and persisted off the UI thread through the shared write coordinator.
/// </summary>
public sealed class UserLibrary
{
    private static readonly CollectionInfo EmptyFavorites = new(
        RecitationCollection.FavoritesId, "Favorites", [], 0, [], IsFavorites: true);

    private readonly DispatcherQueue _dispatcher;
    private readonly LibraryWriteCoordinator _coordinator;
    private QuranLibrary? _library;
    private bool _hasLocalMutations;
    private Dictionary<string, CollectionInfo> _byId = new() { [EmptyFavorites.Id] = EmptyFavorites };
    private HashSet<(string Provider, int EditionId, int ChapterId)> _favoriteTracks = [];
    private HashSet<(string Provider, int ReciterId)> _favoriteReciters = [];

    internal UserLibrary(DispatcherQueue dispatcher, LibraryWriteCoordinator? coordinator = null)
    {
        _dispatcher = dispatcher;
        _coordinator = coordinator ?? new LibraryWriteCoordinator();
    }

    public IReadOnlyList<CollectionInfo> Collections { get; private set; } = new[] { EmptyFavorites };

    public event Action? Changed;

    internal void Attach(QuranLibrary library)
    {
        var loaded = _coordinator.AttachAndRead(library, Read);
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
                _coordinator.Enqueue(lib =>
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

        _coordinator.Enqueue(library =>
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

        _coordinator.Enqueue(library => library.RemoveFavoriteReciter(provider, reciterId, nowMs), "Library");
    }

    public CollectionInfo? Create(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        if (EnsureLibrary() is not { } library) return null;
        var nowMs = Text.NowMs;
        var (id, snapshot) = _coordinator.RunSync(library, lib =>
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

        _coordinator.Enqueue(library => library.RenameCollection(id, name, nowMs), "Library");
    }

    public void Delete(string id)
    {
        if (id == EmptyFavorites.Id || Collection(id) == null) return;
        var next = Collections.Where(c => c.Id != id).ToList();
        _hasLocalMutations = true;
        Apply(next);
        Changed?.Invoke();

        _coordinator.Enqueue(library => library.DeleteCollection(id), "Library");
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

        _coordinator.Enqueue(library => library.MoveCollection(id, toIndex), "Library");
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

        _coordinator.Enqueue(library =>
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

        _coordinator.Enqueue(library =>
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

        _coordinator.Enqueue(library => library.MoveCollectionItem(id, from, to, nowMs), "Library");
    }

    /// <summary>Drains pending background writes before the shared library disposes on shutdown.</summary>
    public void Flush(int timeoutMs = 2000) => _coordinator.Flush(timeoutMs);

    private QuranLibrary? EnsureLibrary()
    {
        if (_library != null) return _library;
        // Rare case: user creates a collection within the first ~300 ms before background init finishes.
        try { _library = Services.GetLibraryAsync(Services.ShutdownToken).GetAwaiter().GetResult(); }
        catch (Exception) { return null; }
        return _library;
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
