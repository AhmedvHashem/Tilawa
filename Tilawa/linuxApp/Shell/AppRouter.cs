namespace Tilawa.Linux;

/// <summary>
/// Where the window is: a sidebar destination, the reciters opened on top of it, and what each page last showed,
/// so Back and switching destinations return to the same search and scroll position.
/// </summary>
internal sealed class AppRouter
{
    public const string Home = "home";
    public const string Reciters = "reciters";
    public const string History = "history";
    public const string Downloads = "downloads";
    public const string Imports = "imports";
    private const string CollectionPrefix = "collection:";

    public sealed record Route(CatalogKey Key);

    public sealed class PageState
    {
        public string Query = "";
        public bool Search;
        public double Scroll;
        public CatalogKey? Edition;
    }

    private readonly Dictionary<string, List<Route>> paths = [];
    private readonly Dictionary<(string, Route?), PageState> pages = [];

    public string Destination { get; private set; } = Home;
    public Route? Current => Path.LastOrDefault();
    public PageState Page => pages.TryGetValue((Destination, Current), out var page) ? page : pages[(Destination, Current)] = new PageState();
    public bool IsCollection => Destination.StartsWith(CollectionPrefix, StringComparison.Ordinal);
    public bool IsDownloads => Destination == Downloads;
    public string CollectionId => Destination[CollectionPrefix.Length..];
    public bool Searchable => Current != null || Destination is Reciters or History or Imports || IsCollection;
    private List<Route> Path => paths.TryGetValue(Destination, out var path) ? path : paths[Destination] = [];

    public static string Collection(string id) => CollectionPrefix + id;
    public static string? CollectionIdOf(string destination) =>
        destination.StartsWith(CollectionPrefix, StringComparison.Ordinal) ? destination[CollectionPrefix.Length..] : null;

    /// <summary>Whether <paramref name="destination"/> shows with no reciter open on it.</summary>
    public bool At(string destination) => Destination == destination && Current == null;

    /// <summary>Shows <paramref name="destination"/>, or returns the current one to its root.</summary>
    public void Select(string destination)
    {
        if (Destination == destination) Path.Clear();
        else Destination = destination;
    }

    /// <summary>Opens a reciter, or returns to it if it is already on the path. Returns whether it is new on the path.</summary>
    public bool Push(CatalogKey key)
    {
        var route = new Route(key);
        var path = Path;
        var existing = path.LastIndexOf(route);
        if (existing >= 0)
        {
            path.RemoveRange(existing + 1, path.Count - existing - 1);
            return false;
        }
        path.Add(route);
        return true;
    }

    public bool Back()
    {
        var path = Path;
        if (path.Count == 0) return false;
        path.RemoveAt(path.Count - 1);
        return true;
    }
}
