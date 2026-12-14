using Tilawa.Linux;
using static TilawaLinuxTests.Program;

namespace TilawaLinuxTests;

internal static class Mp3DurationProberTests
{
    public static async Task Run()
    {
        // MPEG-1 Layer III, 128 kbps, 44100 Hz, stereo, padding=0 (frame header 0xFF 0xFB 0x90 0x00, frameLen=417)
        static byte[] MakeMpegFrame(uint header, int length)
        {
            var buf = new byte[length];
            buf[0] = (byte)(header >> 24);
            buf[1] = (byte)(header >> 16);
            buf[2] = (byte)(header >> 8);
            buf[3] = (byte)header;
            return buf;
        }

        static void WriteBE32(Span<byte> dest, uint val)
        {
            dest[0] = (byte)(val >> 24);
            dest[1] = (byte)(val >> 16);
            dest[2] = (byte)(val >> 8);
            dest[3] = (byte)val;
        }

        // 1. MPEG-1 Layer III + Xing header (1000 frames @ 1152/44100 = 26122 ms)
        var xingFrame = MakeMpegFrame(0xFFFB9000, 417);
        var xing = xingFrame.AsSpan(4 + 32);
        "Xing"u8.CopyTo(xing);
        WriteBE32(xing[4..], 0x01); // frames flag
        WriteBE32(xing[8..], 1000);
        Assert(Mp3DurationProber.ParseMpegDurationMs(xingFrame, 0, null) == 26_122,
            "MPEG-1 Xing calculates exact VBR duration");

        // 2. MPEG-1 Layer III Mono + Info header (sideInfo=17, header 0xFF 0xFB 0x90 0xC0)
        var infoFrame = MakeMpegFrame(0xFFFB90C0, 417);
        var info = infoFrame.AsSpan(4 + 17);
        "Info"u8.CopyTo(info);
        WriteBE32(info[4..], 0x01);
        WriteBE32(info[8..], 2000);
        Assert(Mp3DurationProber.ParseMpegDurationMs(infoFrame, 0, null) == 52_245,
            "MPEG-1 Mono Info calculates duration");

        // 3. MPEG-1 Layer III + VBRI header (at +32 bytes past 4-byte header)
        var vbriFrame = MakeMpegFrame(0xFFFB9000, 417);
        var vbri = vbriFrame.AsSpan(4 + 32);
        "VBRI"u8.CopyTo(vbri);
        WriteBE32(vbri[14..], 1500);
        Assert(Mp3DurationProber.ParseMpegDurationMs(vbriFrame, 0, null) == 39_184,
            "MPEG-1 VBRI calculates duration");

        // 4. Raw CBR (2 consecutive frames, no Xing/VBRI, 128000 bytes -> 8000 ms @ 128 kbps)
        var cbr = new byte[417 * 2];
        MakeMpegFrame(0xFFFB9000, 417).CopyTo(cbr, 0);
        MakeMpegFrame(0xFFFB9000, 417).CopyTo(cbr, 417);
        Assert(Mp3DurationProber.ParseMpegDurationMs(cbr, 0, 128_000) == 8_000,
            "Raw CBR calculates duration across 2 consecutive matching frames");

        // 5. MPEG-2 Layer III (24000 Hz -> 576 samples/frame, header 0xFF 0xF3 0x84 0x00: 64 kbps, 24000 Hz -> frameLen 192)
        var mpeg2Frame = MakeMpegFrame(0xFFF38400, 192);
        var x2 = mpeg2Frame.AsSpan(4 + 17);
        "Xing"u8.CopyTo(x2);
        WriteBE32(x2[4..], 0x01);
        WriteBE32(x2[8..], 500);
        Assert(Mp3DurationProber.ParseMpegDurationMs(mpeg2Frame, 0, null) == 12_000,
            "MPEG-2 Layer III Xing uses 576 samples per frame");

        // 6. ID3v2 syncsafe skip + footer flag + large ID3v2 offset request
        var withId3 = new byte[20 + xingFrame.Length];
        "ID3"u8.CopyTo(withId3);
        withId3[3] = 4; // ID3v2.4
        withId3[5] = 0x10; // footer present (+10)
        withId3[9] = 0; // 0 payload -> 10 + 0 + 10 = 20
        xingFrame.CopyTo(withId3, 20);
        Assert(Mp3DurationProber.SkipId3v2(withId3, out var tagEnd) == 20 && tagEnd == 20,
            "ID3v2 with footer skips exact tag + footer bytes");
        Assert(Mp3DurationProber.InspectInitialBuffer(withId3, withId3.Length).DurationMs == 26_122,
            "InspectInitialBuffer finds Xing duration after ID3v2 header");

        var largeId3 = new byte[128];
        "ID3"u8.CopyTo(largeId3);
        largeId3[3] = 3;
        largeId3[7] = 0x08; // (8 << 14) = 131072 bytes + 10 = 131082
        var largeInspect = Mp3DurationProber.InspectInitialBuffer(largeId3, 500_000);
        Assert(largeInspect.DurationMs == null && largeInspect.NextOffset == 131_082,
            "Large ID3v2 requests exact follow-up range offset");

        // 7. Corrupt / false sync bytes reject cleanly
        byte[] junk = [0xFF, 0xFB, 0x90, 0x00, 0x11, 0x22, 0x33, 0x44, 0x55, 0x66];
        Assert(Mp3DurationProber.ParseMpegDurationMs(junk, 0, 128_000) == null,
            "Single isolated sync pattern without second valid frame is rejected");

        // 8. Local file:// round-trip
        var mp3Path = Path.Combine(Path.GetTempPath(), $"tilawa-test-{Guid.NewGuid():N}.mp3");
        try
        {
            await File.WriteAllBytesAsync(mp3Path, withId3);
            var localUri = new Uri(mp3Path).AbsoluteUri;
            var probed = await Mp3DurationProber.ProbeAsync(localUri);
            Assert(probed == 26_122, "Local file:// MP3 probe returns exact duration");
        }
        finally
        {
            try { File.Delete(mp3Path); } catch { }
        }
    }
}
