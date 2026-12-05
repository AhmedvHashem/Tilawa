using System;
using System.Collections.Generic;
using System.Linq;

namespace TilawaWindows.Core;

/// <summary>A navigation pane destination. Each keeps its own stack of pages.</summary>
public sealed record Destination(string Kind, string? CollectionId = null)
{
    public static readonly Destination Home = new("home");
    public static readonly Destination Reciters = new("reciters");
    public static readonly Destination History = new("history");
    public static readonly Destination Settings = new("settings");
    public static Destination Collection(string id) => new("collection", id);
}

/// <summary>A page pushed onto a destination's stack.</summary>
public sealed record Route(ReciterItem? Reciter = null, EditionItem? Edition = null);

/// <summary>A surah to select and reveal when an edition opens from a link.</summary>
public sealed record EditionLink(Destination Destination, string Provider, int EditionId, int ChapterId)
{
    public Guid Id { get; } = Guid.NewGuid();
}

/// <summary>
/// Where the window is: the pane destination, one stack per destination, and the requests
/// for the collection dialogs.
/// </summary>
public sealed class Router
{
    private readonly Dictionary<Destination, List<Route>> _paths = new();
    private Destination _destination = Destination.Home;
    private bool _showsQueue;

    public Destination Destination
    {
        get => _destination;
        set
        {
            if (_destination == value) return;
            _destination = value;
            Changed?.Invoke();
        }
    }

    public bool ShowsQueue
    {
        get => _showsQueue;
        set
        {
            if (_showsQueue == value) return;
            _showsQueue = value;
            QueueToggled?.Invoke();
        }
    }

    public EditionLink? PendingEditionLink { get; private set; }

    /// <summary>The destination or its stack changed.</summary>
    public event Action? Changed;
    public event Action? QueueToggled;
    /// <summary>Name a new collection, optionally adding a recording to it.</summary>
    public event Action<Recording?>? NewCollectionRequested;
    public event Action<CollectionInfo>? RenameRequested;
    public event Action<CollectionInfo>? DeleteRequested;

    public IReadOnlyList<Route> Path => _paths.TryGetValue(Destination, out var path) ? path : [];

    public bool CanGoBack => Path.Count > 0;

    public void Open(Route route) => Open(route, notifyIfTop: false);

    private void Open(Route route, bool notifyIfTop)
    {
        // Settings keeps no pages of its own; links from the player bar open in Home.
        var destinationChanged = _destination == Destination.Settings;
        if (destinationChanged) _destination = Destination.Home;
        if (!_paths.TryGetValue(_destination, out var path)) _paths[_destination] = path = [];
        var index = path.LastIndexOf(route);
        if (index >= 0)
        {
            if (index == path.Count - 1)
            {
                if (destinationChanged || notifyIfTop) Changed?.Invoke();
                return;
            }
            path.RemoveRange(index + 1, path.Count - index - 1);
        }
        else
        {
            path.Add(route);
        }
        Changed?.Invoke();
    }

    public void OpenReciter(ReciterItem reciter) => Open(new Route(Reciter: reciter));

    public void OpenRecording(EditionItem edition, int? chapterId = null)
    {
        var target = _destination == Destination.Settings ? Destination.Home : _destination;
        PendingEditionLink = chapterId is int id ? new EditionLink(target, edition.Provider, edition.Id, id) : null;
        Open(new Route(Edition: edition), notifyIfTop: PendingEditionLink != null);
    }

    /// <summary>The link the edition page should reveal, taken once.</summary>
    public EditionLink? TakeEditionLink(EditionItem edition)
    {
        var link = PendingEditionLink;
        if (link == null || link.Destination != Destination || link.Provider != edition.Provider || link.EditionId != edition.Id)
            return null;
        PendingEditionLink = null;
        return link;
    }

    public void GoBack()
    {
        if (!_paths.TryGetValue(Destination, out var path) || path.Count == 0) return;
        path.RemoveAt(path.Count - 1);
        Changed?.Invoke();
    }

    /// <summary>Returns the current destination to its root page.</summary>
    public void PopToRoot()
    {
        if (!_paths.TryGetValue(Destination, out var path) || path.Count == 0) return;
        path.Clear();
        Changed?.Invoke();
    }

    /// <summary>Switches to <paramref name="destination"/> at its root page in one step.</summary>
    public void OpenRoot(Destination destination)
    {
        var changed = _destination != destination;
        _destination = destination;
        if (_paths.TryGetValue(destination, out var path) && path.Count > 0)
        {
            path.Clear();
            changed = true;
        }
        if (changed) Changed?.Invoke();
    }

    /// <summary>Forgets a destination that no longer exists, such as a deleted collection.</summary>
    public void Forget(Destination destination)
    {
        _paths.Remove(destination);
        if (Destination == destination) Destination = Destination.Home;
    }

    public void NewCollection(Recording? adding = null) => NewCollectionRequested?.Invoke(adding);

    public void Rename(CollectionInfo collection) => RenameRequested?.Invoke(collection);

    public void Delete(CollectionInfo collection) => DeleteRequested?.Invoke(collection);

    public IEnumerable<Destination> Destinations => _paths.Keys.ToList();
}
