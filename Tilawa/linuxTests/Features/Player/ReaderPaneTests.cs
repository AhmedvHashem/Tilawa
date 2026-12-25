using System.Text.Json;
using Tilawa.Linux;
using static TilawaLinuxTests.Program;

namespace TilawaLinuxTests;

internal static class ReaderPaneTests
{
    public static void Run()
    {
        Assert(ReaderPane.FollowTarget(top: 1000, height: 100, page: 600, upper: 5000) == 750, "An āyah that fits is centred");
        Assert(ReaderPane.FollowTarget(top: 1000, height: 580, page: 600, upper: 5000) == 1000, "An āyah taller than the panel starts at its first line");
        Assert(ReaderPane.FollowTarget(top: 100, height: 100, page: 600, upper: 5000) == 0, "The first āyāt stop at the top of the text");
        Assert(ReaderPane.FollowTarget(top: 4900, height: 100, page: 600, upper: 5000) == 4400, "The last āyāt stop at the end of the text");

        // Preferences saved before the reader existed open at its defaults, and its keys match the other apps'.
        var old = JsonSerializer.Deserialize("{\"Accent\":1}", PreferencesJson.Default.Preferences)!;
        Assert(old is { Accent: 1, ReaderTextSize: 2, ReaderDimsOthers: true }, "The reader defaults to its middle size with fading on");
        var saved = JsonSerializer.Serialize(old with { ReaderTextSize = 4, ReaderDimsOthers = false }, PreferencesJson.Default.Preferences);
        Assert(saved.Contains("\"reader.textSize\":4") && saved.Contains("\"reader.dimsOthers\":false"), "The reader's preferences keep their keys");
    }
}
