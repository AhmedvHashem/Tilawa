using System.Security.Cryptography;
using System.Text;
using Tilawa.Desktop;

namespace Tilawa.Desktop.Tests;

/// <summary>The importer's pure checks, run by the Windows and the Linux tests.</summary>
internal static class ImportsTests
{
    public static void Run(Action<bool, string> assert)
    {
        // Share parameters are dropped: only the video's id is kept.
        var video = new ImportLink(ImportLinkKind.Video, "BaW_jenozKc");
        assert(Imports.Link("https://www.youtube.com/watch?v=BaW_jenozKc&t=10s&si=abc") == video, "A watch link names its video");
        assert(Imports.Link(" https://youtu.be/BaW_jenozKc?si=x ") == video, "A short link names its video");
        assert(Imports.Link("https://m.youtube.com/shorts/BaW_jenozKc") == video, "A shorts link names its video");
        assert(Imports.Link("https://www.youtube.com/watch?v=BaW_jenozKc&list=PL123") == video, "A video in a playlist is the video alone");
        assert(Imports.Link("https://www.youtube.com/playlist?list=PL123").Kind == ImportLinkKind.Playlist, "A playlist is told apart");
        foreach (var text in new[]
        {
            "http://www.youtube.com/watch?v=BaW_jenozKc", "https://youtube.com.example.invalid/watch?v=BaW_jenozKc",
            "https://user@youtube.com/watch?v=BaW_jenozKc", "https://www.youtube.com:8443/watch?v=BaW_jenozKc",
            "https://www.youtube.com:443/watch?v=BaW_jenozKc",
            "https://www.youtube.com/watch?v=--exec=rm", "https://www.youtube.com/watch?v=BaW_jenozKc;x",
            "https://youtu.be/BaW_jenoz%20", "file:///etc/hosts", "BaW_jenozKc", "https://example.invalid/watch?v=BaW_jenozKc", "",
        })
            assert(Imports.Link(text).Kind == ImportLinkKind.Invalid, $"Not a link to one video: {text}");

        // The helper's words never reach the listener.
        var message = Imports.Explain("ERROR: [youtube] BaW_jenozKc: Private video. Sign in if you've been granted access");
        assert(!message.Contains("BaW_jenozKc"), "The video's id is not shown");
        assert(message != Imports.Explain("ERROR: [youtube] BaW_jenozKc: Requested format is not available"), "A sign-in and a missing format read apart");
        assert(message != Imports.Explain("ERROR: unable to download webpage: timed out"), "A sign-in and a lost connection read apart");
        assert(!Imports.Explain("something C:\\Users\\name\\secret new").Contains("secret"), "Unknown words are not repeated");
        assert(Imports.Explain("ERROR: [youtube] aaaaaaaaaaa: This video is unavailable") != Imports.Explain("something new"), "A video that is gone is named");

        // A file's name never leads out of the imports folder.
        assert(Imports.FileName("6f1c.m4a") == "6f1c.m4a", "A plain name is kept");
        foreach (var name in new[] { "", ".staging", "../x.m4a", "a/b.m4a", "a\\b.m4a", "C:x.m4a" })
            assert(Imports.FileName(name) == null, $"Not a file in the folder: {name}");

        var root = Path.Combine(Path.GetTempPath(), $"tilawa-imports-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            (string, long)? Check(byte[] bytes)
            {
                var file = Path.Combine(root, "audio.m4a");
                File.WriteAllBytes(file, bytes);
                return Imports.CheckAudio(file);
            }
            var plain = Audio();
            assert(Check(plain) == (Convert.ToHexStringLower(SHA256.HashData(plain)), plain.Length), "Whole AAC-LC audio verifies with its hash");
            assert(Check(plain[..^1]) == null, "A file cut short is refused");
            assert(Check(plain[8..]) == null, "A file that doesn't start as MPEG-4 is refused");
            assert(Check(Audio(entry: "enca")) == null, "Protected audio is refused");
            assert(Check(Audio(objectType: 5)) == null, "Audio that isn't AAC-LC is refused");
            assert(Check(Audio(channels: 6)) == null, "Surround audio is refused");
            assert(Check(Audio(handler: "vide")) == null, "A video track is refused");
            assert(Check(Audio(tracks: 2)) == null, "A second track is refused");
            assert(Check(Encoding.ASCII.GetBytes("<html>Sign in</html>")) == null, "A page served as audio is refused");
            Check(plain);
            var isCancelled = false;
            try { Imports.CheckAudio(Path.Combine(root, "audio.m4a"), new CancellationToken(true)); }
            catch (OperationCanceledException) { isCancelled = true; }
            assert(isCancelled, "A cancelled check stops, and isn't mistaken for bad audio");

            // Launch deletes what the listener deleted, and never a recording no entry names.
            foreach (var name in new[] { "gone.m4a", "gone.m4a.deleted", "kept.m4a" }) File.WriteAllText(Path.Combine(root, name), "");
            Imports.FinishDeletions(root);
            assert(!File.Exists(Path.Combine(root, "gone.m4a")) && !File.Exists(Path.Combine(root, "gone.m4a.deleted")), "A marked file is deleted with its mark");
            assert(File.Exists(Path.Combine(root, "kept.m4a")), "An unmarked file stays");
        }
        finally { Directory.Delete(root, true); }
    }

    private static byte[] Box(string type, params byte[][] payload)
    {
        var body = payload.SelectMany(part => part).ToArray();
        var size = body.Length + 8;
        return [(byte)(size >> 24), (byte)(size >> 16), (byte)(size >> 8), (byte)size, .. Encoding.ASCII.GetBytes(type), .. body];
    }

    /// <summary>The smallest file shaped like the audio YouTube serves: one sound track described as AAC.</summary>
    private static byte[] Audio(string entry = "mp4a", int objectType = 2, int channels = 2, string handler = "soun", int tracks = 1)
    {
        // 44.1 kHz is rate 4 in the decoder's two configuration bytes.
        byte[] configuration = [(byte)(objectType << 3 | 4 >> 1), (byte)((4 & 1) << 7 | channels << 3)];
        byte[] esds =
        [
            0, 0, 0, 0,
            0x03, (byte)(3 + 2 + 13 + 2 + configuration.Length), 0, 1, 0,
            0x04, (byte)(13 + 2 + configuration.Length), 0x40, 0x15, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0x05, (byte)configuration.Length, .. configuration,
        ];
        var track = Box("trak", Box("mdia",
            Box("hdlr", [0, 0, 0, 0, 0, 0, 0, 0, .. Encoding.ASCII.GetBytes(handler), .. new byte[12]]),
            Box("minf", Box("stbl", Box("stsd", [0, 0, 0, 0, 0, 0, 0, 1], Box(entry, new byte[28], Box("esds", esds)))))));
        return
        [
            .. Box("ftyp", Encoding.ASCII.GetBytes("M4A "), new byte[4]),
            .. Box("moov", [Box("mvhd", new byte[100]), .. Enumerable.Repeat(track, tracks)]),
            .. Box("mdat", new byte[32]),
        ];
    }
}
