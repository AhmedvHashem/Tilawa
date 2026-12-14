using Tilawa.Linux;
using static TilawaLinuxTests.Program;

namespace TilawaLinuxTests;

internal static class RecitersViewModelTests
{
    public static void Run()
    {
        var track = TestItem(1);
        var reciter = track.Reciter;
        var other = reciter with { Key = new("other", reciter.Key.Id) };
        ReciterInfo[] reciters = [reciter, other];
        var calls = 0;
        var model = new RecitersViewModel((riwayah, style, sync) =>
        {
            calls++;
            return (riwayah, style, sync) == ("1", "Murattal", false)
                ? new() { [reciter.Key] = track.Edition } : new();
        }) { Riwayah = "1", Style = "Murattal" };
        Assert(model.Filter(reciters, Text.SearchKey("Reciter")).Single() == reciter &&
            model.SelectedEdition(reciter.Key) == track.Edition && model.SelectedEdition(other.Key) == null,
            "Filter selects one recording by provider and reciter");
        Assert(model.Filter(reciters, Text.SearchKey("القارئ")).Single() == reciter && calls == 1,
            "Arabic search reuses the selected recordings");
        model.SyncOnly = true;
        Assert(!model.Filter(reciters, "").Any() && calls == 2, "Chip change replaces the old selection");
        model.Clear();
        Assert(model.Filter(reciters, "").Count() == 2 && model.SelectedEdition(reciter.Key) == null,
            "Clearing filters restores the catalog");
    }
}
