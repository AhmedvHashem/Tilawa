using TilawaWindows.Features.Player;
using TilawaWindows.Shell;

namespace TilawaWindowsTests;

public static partial class Program
{
    private static void TestReader()
    {
        Assert(ReaderPane.Offset(top: 1000, height: 100, viewport: 600) == 750, "An ayah that fits is centred");
        Assert(ReaderPane.Offset(top: 1000, height: 561, viewport: 600) == 1000, "An ayah taller than the pane starts at its first line");

        var router = new AppRouter(null!);
        var toggles = 0;
        router.PanelToggled += () => toggles++;
        router.ShowsQueue = true;
        router.ShowsReader = true;
        Assert(router.ShowsReader && !router.ShowsQueue && toggles == 2, "Opening the reader closes the queue");
        router.ShowsQueue = true;
        Assert(router.ShowsQueue && !router.ShowsReader && toggles == 3, "Opening the queue closes the reader");
        router.ShowsQueue = false;
        router.ShowsQueue = false;
        Assert(!router.ShowsQueue && !router.ShowsReader && toggles == 4, "Closing the pane notifies once");
    }
}
