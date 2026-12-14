using CoreQuranLibrary = Tilawa.Core.Api.QuranLibrary;
using CoreVerseTiming = Tilawa.Core.Domain.Model.VerseTiming;
using TilawaWindows;
using TilawaWindows.Features.Player;
using TilawaWindows.Playback;

namespace TilawaWindowsTests;

public static partial class Program
{
    private static void TestAyahLensLookup()
    {
        var spans = new[]
        {
            new AyahSpan(0, 0, 2.5),
            new AyahSpan(1, 2.5, 8.0),
            new AyahSpan(2, 8.0, 15.0),
        };
        Assert(AyahLens.SpanIndex([], 1.0) == -1, "Empty spans returns -1");
        Assert(AyahLens.SpanIndex(spans, 0) == 0, "Zero hits intro span");
        Assert(AyahLens.SpanAt(spans, 1.0).Ayah == 0, "Intro region has no verse number");
        Assert(AyahLens.SpanAt(spans, 2.46, margin: 0.05).Ayah == 1, "50 ms margin snaps across boundary to next ayah");
        Assert(AyahLens.SpanAt(spans, 8.0).Ayah == 2, "Second ayah span matches at start");
        Assert(AyahLens.SpanAt(spans, 16.0).Ayah == 0, "Past end returns empty span");

        AyahSpan[] gapped = [new(0, 0, 2.0), new(1, 2.0, 5.0), new(2, 7.0, 10.0)];
        Assert(AyahLens.SpanAt(gapped, 1.5).Ayah == 0, "Intro region resolves to ayah 0");
        Assert(AyahLens.SpanAt(gapped, 2.0).Ayah == 1, "Exact start resolves to ayah 1");
        Assert(AyahLens.SpanAt(gapped, 5.0).Ayah == 0, "Exact end returns empty span");
        Assert(AyahLens.SpanAt(gapped, 6.0).Ayah == 0, "Gap between spans returns empty span");
        Assert(AyahLens.SpanAt(gapped, 8.5).Ayah == 2, "Span after gap resolves to ayah 2");

        using var library = new CoreQuranLibrary();
        var nativeTiming = new CoreVerseTiming[] { new(0, 0, 2000), new(1, 2000, 5000), new(2, 7000, 10000) };
        try
        {
            foreach (var seconds in new[] { 0.0, 1.5, 2.0, 4.9, 5.0, 6.0, 7.0, 9.9, 10.0 })
            {
                var hit = AyahLens.SpanAt(gapped, seconds);
                int? local = hit.Ayah > 0 ? hit.Ayah : null;
                var core = library.VerseAt((long)(seconds * 1000), nativeTiming);
                int? coreNormalized = core is int v && v > 0 ? v : null;
                Assert(local == coreNormalized, $"Local SpanAt matches core VerseAt at {seconds}s");
            }
        }
        finally
        {
            foreach (var t in nativeTiming) t.Dispose();
        }

        AyahSpan[] repeated = [new(1, 2, 5), new(1, 5, 10), new(2, 12, 19)];
        Assert(AyahLens.AccessibleTarget(repeated, 0) == 0, "Lead-in remains reachable");
        Assert(AyahLens.AccessibleTarget(repeated, 1) == 2, "First occurrence starts after the lead-in");
        Assert(AyahLens.AccessibleTarget(repeated, 2) == 5, "Repeated ayah has a separate adjustment");
        Assert(AyahLens.AccessibleTarget(repeated, 3) == 12, "Adjustment skips the timing gap");
        Assert(AyahLens.AccessibleTarget(repeated, 4) == null && AyahLens.AccessibleTarget([], 0) == null,
            "Missing and out-of-range timing cannot seek");
    }
}
