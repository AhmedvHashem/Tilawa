using System.Security.Cryptography;
using Tilawa.Desktop;

namespace Tilawa.Desktop.Tests;

/// <summary>The downloads engine's pure checks, run by the Windows and the Linux tests.</summary>
internal static class DownloadsTests
{
    public static void Run(Action<bool, string> assert)
    {
        // A part grows only from a response that starts where it ends.
        assert(Downloads.Resumption(200, null, 100).Kind == Downloads.ResumptionKind.Whole, "200 replaces the part");
        assert(Downloads.Resumption(206, "bytes 100-999/1000", 100) == new Downloads.ResumptionResult(Downloads.ResumptionKind.Append, 1000), "206 continues the part");
        assert(Downloads.Resumption(206, "bytes 0-999/1000", 100).Kind == Downloads.ResumptionKind.Restart, "206 from another offset restarts");
        assert(Downloads.Resumption(206, "bytes 100-899/1000", 100).Kind == Downloads.ResumptionKind.Restart, "206 that stops short restarts");
        assert(Downloads.Resumption(206, "bytes 100-999/1000", 100, 2000).Kind == Downloads.ResumptionKind.Restart, "206 of a file that changed length restarts");
        assert(Downloads.Resumption(206, "bytes 0-999/1000", 0).Kind == Downloads.ResumptionKind.Reject, "206 without a part is rejected");
        assert(Downloads.Resumption(416, null, 100).Kind == Downloads.ResumptionKind.Restart, "416 restarts");
        assert(Downloads.Resumption(404, null, 0).Kind == Downloads.ResumptionKind.Reject, "404 is rejected");

        // Paths come from ids and a hash, and never leave the root.
        var path = Downloads.RelativePath(new TrackKey("mp3quran.net", 123, 2), "https://server/../x?y");
        assert(path != null && path.StartsWith("audio/v1/mp3quran.net/123/", StringComparison.Ordinal) && path.EndsWith("/002.mp3", StringComparison.Ordinal)
            && path.Split('/')[4].Length == 64 && !path.Contains(".."), "Path is built from ids and a hash");
        assert(Downloads.RelativePath(new TrackKey("import:1", 1, 1), "r") == null, "Only catalog audio has a path");
        var root = Path.Combine(Path.GetTempPath(), $"tilawa-downloads-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            assert(Downloads.FilePath(root, path!) == Path.GetFullPath(Path.Combine(root, path!)), "A saved path resolves under the root");
            assert(Downloads.FilePath(root, "../outside.mp3") == null, "A path above the root is refused");
            assert(Downloads.FilePath(root, Path.Combine(Path.GetTempPath(), "elsewhere.mp3")) == null, "An absolute path elsewhere is refused");

            // Only whole MPEG audio counts as saved.
            var audio = Path.Combine(root, "a.mp3");
            byte[] bytes = [(byte)'I', (byte)'D', (byte)'3', 4, 0, 0, 0, 0, 0, 0, 1, 2, 3];
            File.WriteAllBytes(audio, bytes);
            assert(Downloads.Check(audio, bytes.Length) == (Convert.ToHexStringLower(SHA256.HashData(bytes)), bytes.Length), "Whole audio verifies with its hash");
            assert(Downloads.Check(audio, bytes.Length + 1) == null, "A short file is refused");
            var page = Path.Combine(root, "b.mp3");
            File.WriteAllText(page, "<html>Sign in</html>");
            assert(Downloads.Check(page, -1) == null, "A page served as audio is refused");
        }
        finally { Directory.Delete(root, true); }
    }
}
