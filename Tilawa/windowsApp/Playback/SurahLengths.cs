using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using TilawaWindows.Core;
using Windows.Media.Core;

namespace TilawaWindows.Playback;

/// <summary>
/// Surah lengths read from the audio files, since the provider lists none. Media Foundation
/// reads the same length the player shows; nothing is estimated here.
/// </summary>
public static class SurahLengths
{
    private static readonly TimeSpan OpenTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan FailureCooldown = TimeSpan.FromSeconds(30);

    // shortcut: kept for the session only; persist it if re-reading on launch shows up.
    private static readonly ConcurrentDictionary<string, Lazy<Task<double?>>> Known = new();
    private static readonly ConcurrentDictionary<string, DateTime> FailedUntil = new();
    private static readonly SemaphoreSlim Readers = new(4);

    public static Task<double?> SecondsAsync(string url)
    {
        if (FailedUntil.TryGetValue(url, out var until))
        {
            if (DateTime.UtcNow < until) return Task.FromResult<double?>(null);
            FailedUntil.TryRemove(url, out _);
        }
        var entry = Known.GetOrAdd(url, static key =>
        {
            Lazy<Task<double?>>? self = null;
            self = new Lazy<Task<double?>>(() => ReadAsync(key, self!));
            return self;
        });
        return entry.Value;
    }

    private static async Task<double?> ReadAsync(string url, Lazy<Task<double?>> entry)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
        var acquired = false;
        try
        {
            using var timeout = new CancellationTokenSource(OpenTimeout);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, Services.ShutdownToken);
            await Readers.WaitAsync(linked.Token);
            acquired = true;
            using var source = MediaSource.CreateFromUri(uri);
            await source.OpenAsync().AsTask(linked.Token);
            var seconds = source.Duration?.TotalSeconds;
            if (seconds > 0) return seconds;
            MarkFailed(url, entry);
            return null;
        }
        catch (Exception)
        {
            // Offline, timed out or unreadable: stay blank and avoid retrying on every scroll tick.
            MarkFailed(url, entry);
            return null;
        }
        finally
        {
            if (acquired) Readers.Release();
        }
    }

    private static void MarkFailed(string url, Lazy<Task<double?>> entry)
    {
        FailedUntil[url] = DateTime.UtcNow + FailureCooldown;
        Known.TryRemove(new KeyValuePair<string, Lazy<Task<double?>>>(url, entry));
    }
}
