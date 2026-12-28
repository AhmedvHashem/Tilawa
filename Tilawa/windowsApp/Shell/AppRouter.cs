using System;
using System.Collections.Generic;
using System.Linq;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;

namespace TilawaWindows.Shell;

/// <summary>A navigation pane destination. Each keeps its own stack of pages.</summary>
public sealed record Destination(string Kind, string? CollectionId = null)
{
    public static readonly Destination Home = new("home");
    public static readonly Destination Reciters = new("reciters");
    public static readonly Destination History = new("history");
    public static readonly Destination Settings = new("settings");
    public static readonly Destination Downloads = new("downloads");
    public static readonly Destination Imports = new("imports");
    public static Destination Collection(string id) => new("collection", id);
}

/// <summary>A page pushed onto a destination's stack.</summary>
public sealed record Route(ReciterItem Reciter);

/// <summary>A recording to open in its reciter's page, optionally at a particular surah.</summary>
public sealed record RecordingLink(Destination Destination, EditionItem Edition, int? ChapterId);

/// <summary>
/// Where the window is: the pane destination, one stack per destination, and the requests
/// for the collection dialogs.
/// </summary>
public sealed class AppRouter(Catalog catalog)
{
    private readonly Dictionary<Destination, List<Route>> _paths = new();
    private Destination _destination = Destination.Home;
    private bool _showsQueue;
    private bool _showsReader;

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

    /// <summary>The queue and the reader share one side panel, so opening either closes the other.</summary>
    public bool ShowsQueue
    {
        get => _showsQueue;
        set => ShowPanel(queue: value, reader: !value && _showsReader);
    }

    public bool ShowsReader
    {
        get => _showsReader;
        set => ShowPanel(queue: !value && _showsQueue, reader: value);
    }

    private void ShowPanel(bool queue, bool reader)
    {
        if (_showsQueue == queue && _showsReader == reader) return;
        _showsQueue = queue;
        _showsReader = reader;
        PanelToggled?.Invoke();
    }

    private RecordingLink? _recordingLink;

    /// <summary>The destination or its stack changed.</summary>
    public event Action? Changed;
    /// <summary>The queue or the reader opened or closed.</summary>
    public event Action? PanelToggled;
    /// <summary>Name a new collection, optionally adding a recording to it.</summary>
    public event Action<Recording?>? NewCollectionRequested;
    public event Action<CollectionInfo>? RenameRequested;
    public event Action<CollectionInfo>? DeleteRequested;

    public IReadOnlyList<Route> Path => _paths.TryGetValue(Destination, out var path) ? path : [];

    public bool CanGoBack => Path.Count > 0;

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

    public void OpenReciter(ReciterItem reciter)
    {
        _recordingLink = null;
        Open(new Route(reciter), notifyIfTop: false);
    }

    public void OpenRecording(EditionItem edition, int? chapterId = null)
    {
        // An import's place is the Imports page.
        if (edition.Provider.StartsWith(LibraryModels.ImportProvider, StringComparison.Ordinal))
        {
            OpenRoot(Destination.Imports);
            return;
        }
        if (catalog.Reciter(edition) is not { } reciter) return;
        var target = _destination == Destination.Settings ? Destination.Home : _destination;
        _recordingLink = new RecordingLink(target, edition, chapterId);
        Open(new Route(reciter), notifyIfTop: true);
    }

    /// <summary>The link the edition page should reveal without consuming it.</summary>
    public RecordingLink? PeekRecordingLink(ReciterItem reciter)
    {
        var link = _recordingLink;
        if (link == null || link.Destination != Destination || link.Edition.Provider != reciter.Provider || link.Edition.ReciterId != reciter.Id)
            return null;
        return link;
    }

    /// <summary>The link the edition page should reveal, taken once.</summary>
    public RecordingLink? TakeRecordingLink(ReciterItem reciter)
    {
        var link = PeekRecordingLink(reciter);
        if (link != null) _recordingLink = null;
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
