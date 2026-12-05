using Microsoft.UI.Dispatching;
using Tilawa.Core.Api;
using TilawaWindows.Playback;

namespace TilawaWindows.Core;

/// <summary>The app-lifetime models every view reads. Created once at launch.</summary>
public static class Services
{
    public static QuranLibrary Library { get; private set; } = null!;
    public static Catalog Catalog { get; private set; } = null!;
    public static ListeningHistory History { get; private set; } = null!;
    public static UserLibrary UserLibrary { get; private set; } = null!;
    public static PlaybackController Player { get; private set; } = null!;
    public static NowPlaying NowPlaying { get; private set; } = null!;
    public static Router Router { get; } = new();
    public static Preferences Preferences { get; } = new();

    public static void Start(DispatcherQueue dispatcher)
    {
        Library = new QuranLibrary();
        Catalog = new Catalog(Library);
        History = new ListeningHistory(Library);
        UserLibrary = new UserLibrary(Library);
        Player = new PlaybackController(dispatcher);
        NowPlaying = new NowPlaying(Library, Player, History);
    }
}
