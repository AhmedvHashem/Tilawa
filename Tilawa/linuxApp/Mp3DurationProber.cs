using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;

namespace Tilawa.Linux;

/// <summary>
/// Reads MP3 track durations off the GTK main thread via bounded HTTP range requests and MPEG/Xing/VBRI header parsing.
/// </summary>
internal static class Mp3DurationProber
{
    private const int InitialProbeBytes = 65_536;
    private const int FollowUpProbeBytes = 16_384;
    private const long MaxReasonableId3Bytes = 16L * 1024 * 1024;

    private static readonly int[] Mpeg1SampleRates = [44_100, 48_000, 32_000];
    private static readonly int[] Mpeg2SampleRates = [22_050, 24_000, 16_000];
    private static readonly int[] Mpeg25SampleRates = [11_025, 12_000, 8_000];

    private static readonly int[] Mpeg1Layer1Bitrates = [0, 32, 64, 96, 128, 160, 192, 224, 256, 288, 320, 352, 384, 416, 448];
    private static readonly int[] Mpeg1Layer2Bitrates = [0, 32, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 384];
    private static readonly int[] Mpeg1Layer3Bitrates = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];
    private static readonly int[] Mpeg2Layer1Bitrates = [0, 32, 48, 56, 64, 80, 96, 112, 128, 144, 160, 176, 192, 224, 256];
    private static readonly int[] Mpeg2Layer23Bitrates = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];

    private static readonly SocketsHttpHandler Handler = new()
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        ConnectTimeout = TimeSpan.FromSeconds(6),
        MaxConnectionsPerServer = 4,
        AutomaticDecompression = DecompressionMethods.None,
    };

    private static readonly HttpClient Client = new(Handler)
    {
        Timeout = TimeSpan.FromSeconds(8),
    };

    private static readonly SemaphoreSlim Gate = new(2, 2);
    private static readonly ConcurrentDictionary<string, Task<long?>> InFlight = new(StringComparer.Ordinal);

    internal readonly record struct MpegFrameHeader(
        int VersionBits,
        int LayerBits,
        int BitrateBps,
        int SampleRate,
        int FrameLength,
        int SamplesPerFrame,
        bool IsMono);

    internal readonly record struct BufferInspection(long? DurationMs, long? NextOffset);

    public static Task<long?> ProbeAsync(string uri, CancellationToken shutdown = default)
    {
        if (string.IsNullOrWhiteSpace(uri) || shutdown.IsCancellationRequested)
            return Task.FromResult<long?>(null);

        if (InFlight.TryGetValue(uri, out var active))
            return active;

        var task = ProbeCoreAsync(uri, shutdown);
        if (!InFlight.TryAdd(uri, task))
            return InFlight.TryGetValue(uri, out var existing) ? existing : task;

        _ = task.ContinueWith(
            static (completed, state) =>
            {
                var key = (string)state!;
                InFlight.TryRemove(new KeyValuePair<string, Task<long?>>(key, completed));
            },
            uri,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        return task;
    }

    private static async Task<long?> ProbeCoreAsync(string uri, CancellationToken shutdown)
    {
        if (TryGetLocalPath(uri, out var localPath))
            return await Task.Run(() => ProbeLocalFile(localPath), shutdown).ConfigureAwait(false);

        if (!Uri.TryCreate(uri, UriKind.Absolute, out var parsed)
            || (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
            return null;

        var acquired = false;
        try
        {
            await Gate.WaitAsync(shutdown).ConfigureAwait(false);
            acquired = true;

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(shutdown);
            cts.CancelAfter(TimeSpan.FromSeconds(8));

            var (initial, totalBytes) = await FetchRangeAsync(parsed, 0, InitialProbeBytes, cts.Token).ConfigureAwait(false);
            if (initial.Length == 0) return null;

            var first = InspectInitialBuffer(initial, totalBytes);
            if (first.DurationMs is > 0) return first.DurationMs;

            if (first.NextOffset is { } nextOffset
                && (totalBytes == null || nextOffset < totalBytes.Value)
                && nextOffset <= MaxReasonableId3Bytes)
            {
                var (followUp, followTotal) = await FetchRangeAsync(parsed, nextOffset, FollowUpProbeBytes, cts.Token).ConfigureAwait(false);
                if (followUp.Length == 0) return null;
                return ParseMpegDurationMs(followUp, nextOffset, followTotal ?? totalBytes);
            }

            return null;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        finally
        {
            if (acquired) Gate.Release();
        }
    }

    private static bool TryGetLocalPath(string uri, out string localPath)
    {
        if (Uri.TryCreate(uri, UriKind.Absolute, out var parsed) && parsed.IsFile)
        {
            localPath = parsed.LocalPath;
            return true;
        }
        if (Path.IsPathRooted(uri))
        {
            localPath = uri;
            return true;
        }
        localPath = "";
        return false;
    }

    internal static long? ProbeLocalFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var totalBytes = stream.Length;
            if (totalBytes <= 0) return null;

            var initial = new byte[(int)Math.Min(InitialProbeBytes, totalBytes)];
            var read = ReadFully(stream, initial);
            if (read == 0) return null;

            var first = InspectInitialBuffer(initial.AsSpan(0, read), totalBytes);
            if (first.DurationMs is > 0) return first.DurationMs;

            if (first.NextOffset is { } nextOffset && nextOffset < totalBytes && nextOffset <= MaxReasonableId3Bytes)
            {
                stream.Seek(nextOffset, SeekOrigin.Begin);
                var followUp = new byte[(int)Math.Min(FollowUpProbeBytes, totalBytes - nextOffset)];
                var followRead = ReadFully(stream, followUp);
                if (followRead == 0) return null;
                return ParseMpegDurationMs(followUp.AsSpan(0, followRead), nextOffset, totalBytes);
            }

            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static int ReadFully(Stream stream, Span<byte> buffer)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var n = stream.Read(buffer[total..]);
            if (n == 0) break;
            total += n;
        }
        return total;
    }

    private static async Task<(byte[] Bytes, long? TotalBytes)> FetchRangeAsync(Uri uri, long start, int maxBytes, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Range = new RangeHeaderValue(start, start + maxBytes - 1);

        using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode) return ([], null);

        var totalBytes = response.Content.Headers.ContentRange?.Length
            ?? (start == 0 ? response.Content.Headers.ContentLength : null);

        // If the origin ignored Range on a non-zero offset and returned 200 OK from byte 0, avoid misinterpreting offsets.
        if (start > 0 && response.StatusCode != HttpStatusCode.PartialContent)
            return ([], totalBytes);

        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        var buffer = new byte[maxBytes];
        var totalRead = 0;
        while (totalRead < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(totalRead, buffer.Length - totalRead), token).ConfigureAwait(false);
            if (n == 0) break;
            totalRead += n;
        }
        if (totalRead < buffer.Length)
            Array.Resize(ref buffer, totalRead);
        return (buffer, totalBytes);
    }

    internal static BufferInspection InspectInitialBuffer(ReadOnlySpan<byte> data, long? totalBytes)
    {
        var startIndex = SkipId3v2(data, out var tagEndOffset);
        if (tagEndOffset > data.Length)
            return new BufferInspection(null, tagEndOffset);
        return new BufferInspection(ParseMpegDurationMs(data[startIndex..], startIndex, totalBytes), null);
    }

    internal static int SkipId3v2(ReadOnlySpan<byte> data, out long tagEndOffset)
    {
        tagEndOffset = 0;
        if (data.Length < 10 || data[0] != (byte)'I' || data[1] != (byte)'D' || data[2] != (byte)'3')
            return 0;

        if (data[3] == 0xFF || data[4] == 0xFF)
            return 0;

        for (var i = 6; i < 10; i++)
            if ((data[i] & 0x80) != 0) return 0;

        var size = ((long)(data[6] & 0x7F) << 21)
            | ((long)(data[7] & 0x7F) << 14)
            | ((long)(data[8] & 0x7F) << 7)
            | (uint)(data[9] & 0x7F);
        var footer = (data[5] & 0x10) != 0 ? 10L : 0L;
        tagEndOffset = 10L + size + footer;
        return (int)Math.Min(tagEndOffset, data.Length);
    }

    internal static bool TryParseFrameHeader(ReadOnlySpan<byte> data, out MpegFrameHeader frame)
    {
        frame = default;
        if (data.Length < 4) return false;
        if (data[0] != 0xFF || (data[1] & 0xE0) != 0xE0) return false;

        var header = BinaryPrimitives.ReadUInt32BigEndian(data);
        var versionBits = (int)((header >> 19) & 0x3);
        var layerBits = (int)((header >> 17) & 0x3);
        var bitrateIndex = (int)((header >> 12) & 0xF);
        var sampleRateIndex = (int)((header >> 10) & 0x3);
        var padding = (int)((header >> 9) & 0x1);
        var channelMode = (int)((header >> 6) & 0x3);

        if (versionBits == 1 || layerBits == 0 || bitrateIndex == 0 || bitrateIndex == 15 || sampleRateIndex == 3)
            return false;

        var sampleRate = versionBits switch
        {
            3 => Mpeg1SampleRates[sampleRateIndex],
            2 => Mpeg2SampleRates[sampleRateIndex],
            _ => Mpeg25SampleRates[sampleRateIndex],
        };

        var bitrateKbps = (versionBits == 3, layerBits) switch
        {
            (true, 3) => Mpeg1Layer1Bitrates[bitrateIndex],
            (true, 2) => Mpeg1Layer2Bitrates[bitrateIndex],
            (true, 1) => Mpeg1Layer3Bitrates[bitrateIndex],
            (false, 3) => Mpeg2Layer1Bitrates[bitrateIndex],
            _ => Mpeg2Layer23Bitrates[bitrateIndex],
        };
        if (bitrateKbps <= 0) return false;

        var bitrateBps = bitrateKbps * 1000;
        var frameLength = layerBits switch
        {
            3 => (12 * bitrateBps / sampleRate + padding) * 4,
            1 when versionBits != 3 => 72 * bitrateBps / sampleRate + padding,
            _ => 144 * bitrateBps / sampleRate + padding,
        };
        if (frameLength < 4) return false;

        var samplesPerFrame = layerBits switch
        {
            3 => 384,
            2 => 1152,
            _ => versionBits == 3 ? 1152 : 576,
        };

        frame = new MpegFrameHeader(versionBits, layerBits, bitrateBps, sampleRate, frameLength, samplesPerFrame, channelMode == 3);
        return true;
    }

    internal static long? ParseMpegDurationMs(ReadOnlySpan<byte> data, long bufferFileOffset, long? totalBytes)
    {
        for (var i = 0; i + 4 <= data.Length; i++)
        {
            if (data[i] != 0xFF || (data[i + 1] & 0xE0) != 0xE0) continue;
            if (!TryParseFrameHeader(data[i..], out var frame)) continue;

            // Check Xing / Info VBR header inside Layer III frames.
            if (frame.LayerBits == 1)
            {
                var sideInfoSize = frame.VersionBits == 3
                    ? (frame.IsMono ? 17 : 32)
                    : (frame.IsMono ? 9 : 17);
                var xingOffset = i + 4 + sideInfoSize;
                if (xingOffset + 12 <= data.Length && xingOffset + 12 <= i + frame.FrameLength)
                {
                    var tag = BinaryPrimitives.ReadUInt32BigEndian(data[xingOffset..]);
                    if (tag is 0x58696E67 or 0x496E666F) // "Xing" or "Info"
                    {
                        var flags = BinaryPrimitives.ReadUInt32BigEndian(data[(xingOffset + 4)..]);
                        if ((flags & 0x1u) != 0)
                        {
                            var frames = BinaryPrimitives.ReadUInt32BigEndian(data[(xingOffset + 8)..]);
                            if (frames > 0)
                                return (long)Math.Round(frames * (double)frame.SamplesPerFrame * 1000.0 / frame.SampleRate);
                        }
                    }
                }

                // Check Fraunhofer VBRI header at fixed +32 bytes past the 4-byte MPEG header.
                var vbriOffset = i + 4 + 32;
                if (vbriOffset + 18 <= data.Length && vbriOffset + 18 <= i + frame.FrameLength)
                {
                    var tag = BinaryPrimitives.ReadUInt32BigEndian(data[vbriOffset..]);
                    if (tag == 0x56425249) // "VBRI"
                    {
                        var frames = BinaryPrimitives.ReadUInt32BigEndian(data[(vbriOffset + 14)..]);
                        if (frames > 0)
                            return (long)Math.Round(frames * (double)frame.SamplesPerFrame * 1000.0 / frame.SampleRate);
                    }
                }
            }

            // Confirm at least two consecutive matching frames before trusting a sync candidate for CBR estimation.
            var nextOffset = i + frame.FrameLength;
            if (nextOffset + 4 > data.Length) continue;
            if (!TryParseFrameHeader(data[nextOffset..], out var nextFrame)) continue;
            if (nextFrame.VersionBits != frame.VersionBits
                || nextFrame.LayerBits != frame.LayerBits
                || nextFrame.SampleRate != frame.SampleRate)
                continue;

            if (totalBytes is > 0)
            {
                var audioBytes = totalBytes.Value - (bufferFileOffset + i);
                if (audioBytes > 0)
                    return (long)Math.Round(audioBytes * 8000.0 / frame.BitrateBps);
            }
        }
        return null;
    }
}
