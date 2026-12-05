using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media.Core;

namespace TilawaWindows.Playback;

/// <summary>
/// Surah lengths read from the audio files, since the provider lists none. Media Foundation
/// reads the same length the player shows; nothing is estimated here.
/// </summary>
public static class SurahLengths
{
    // shortcut: kept for the session only; persist it if re-reading on launch shows up.
    private static readonly ConcurrentDictionary<string, Task<double?>> Known = new();
    private static readonly SemaphoreSlim Readers = new(4);

    public static Task<double?> SecondsAsync(string url) => Known.GetOrAdd(url, ReadAsync);

    private static async Task<double?> ReadAsync(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
        await Readers.WaitAsync();
        try
        {
            using var source = MediaSource.CreateFromUri(uri);
            await source.OpenAsync();
            var seconds = source.Duration?.TotalSeconds;
            return seconds > 0 ? seconds : null;
        }
        catch (Exception)
        {
            // Offline or unreadable: the length stays blank, and a later row may try again.
            Known.TryRemove(url, out _);
            return null;
        }
        finally
        {
            Readers.Release();
        }
    }
}
