using Tilawa.Linux;
using static TilawaLinuxTests.Program;

namespace TilawaLinuxTests;

internal static class AyahLensTests
{
    public static void Run()
    {
        AyahSpan[] spans = [new(0, 0, 2500), new(1, 2500, 8000), new(2, 8000, 15000)];
        Assert(AyahLens.SpanIndex([], 1000) == -1, "AyahLens SpanIndex handles empty");
        Assert(AyahLens.SpanIndex(spans, 2550) == 1, "AyahLens SpanIndex resolves active segment");
    }
}
