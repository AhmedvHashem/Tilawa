using TilawaWindows;
using TilawaWindows.DesignSystem;
using TilawaWindows.Playback;

namespace TilawaWindowsTests;

public static partial class Program
{
    private static void TestSeekClock()
    {
        var clock = new PlaybackClock();
        var positions = new List<double>();
        clock.Tick += () => positions.Add(clock.Elapsed);
        clock.Seek(42);
        clock.Seek(57);
        Assert(positions.SequenceEqual(new[] { 42d, 57d }), "A second paused seek updates both controls immediately");
        clock.Resume();
        clock.Observe(42);
        Assert(clock.Elapsed == 57, "An old media sample cannot undo the latest seek");
        clock.Observe(57.1);
        clock.Observe(60);
        Assert(clock.Elapsed == 60, "Confirmed position follows the media clock");
        clock.Seek(90);
        clock.Reset();
        clock.Observe(1);
        Assert(clock.Elapsed == 1, "Changing tracks clears a pending seek");
    }
}
