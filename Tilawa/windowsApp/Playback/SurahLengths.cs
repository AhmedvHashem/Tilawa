using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using TilawaWindows.Core;
using Windows.Media.Core;

namespace TilawaWindows.Playback;

/// <summary>
/// Surah lengths read from the audio files, since the provider lists none. Media Foundation
/// reads the same length the player shows; nothing is estimated here. Probes are capped at
/// two concurrent requests and support cancellation so navigating away cancels queued work.
/// </summary>
public static class SurahLengths
{
    private static readonly TimeSpan OpenTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan FailureCooldown = TimeSpan.FromSeconds(30);

    // shortcut: kept for the session only; persist it if re-reading on launch shows up.
    private static readonly ConcurrentDictionary<string, double> Known = new();
    private static readonly ConcurrentDictionary<string, DateTime> FailedUntil = new();
    private static readonly SemaphoreSlim Readers = new(2);

    /// <summary>Synchronous cache lookup so already-known rows skip async state machines.</summary>
    public static bool TryGetSeconds(string url, out double seconds) => Known.TryGetValue(url, out seconds);

    public static Task<double?> SecondsAsync(string url, CancellationToken cancellation = default)
    {
        if (Known.TryGetValue(url, out var cached)) return Task.FromResult<double?>(cached);
        if (FailedUntil.TryGetValue(url, out var until))
        {
            if (DateTime.UtcNow < until) return Task.FromResult<double?>(null);
            FailedUntil.TryRemove(url, out _);
        }
        if (cancellation.IsCancellationRequested || Services.ShutdownToken.IsCancellationRequested)
            return Task.FromResult<double?>(null);
        return ReadAsync(url, cancellation);
    }

    private static async Task<double?> ReadAsync(string url, CancellationToken cancellation)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
        var acquired = false;
        try
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellation, Services.ShutdownToken);
            await Readers.WaitAsync(linked.Token).ConfigureAwait(false);
            acquired = true;
            if (Known.TryGetValue(url, out var cached)) return cached;

            using var timeout = new CancellationTokenSource(OpenTimeout);
            using var openCts = CancellationTokenSource.CreateLinkedTokenSource(linked.Token, timeout.Token);
            using var source = MediaSource.CreateFromUri(uri);
            await source.OpenAsync().AsTask(openCts.Token).ConfigureAwait(false);
            var seconds = source.Duration?.TotalSeconds;
            if (seconds > 0)
            {
                Known[url] = seconds.Value;
                return seconds.Value;
            }
            FailedUntil[url] = DateTime.UtcNow + FailureCooldown;
            return null;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested && !Services.ShutdownToken.IsCancellationRequested)
        {
            // Caller scrolled away or left the page: don't poison the failure cooldown.
            return null;
        }
        catch (Exception)
        {
            // Offline, timed out or unreadable: stay blank and avoid retrying on every scroll tick.
            FailedUntil[url] = DateTime.UtcNow + FailureCooldown;
            return null;
        }
        finally
        {
            if (acquired) Readers.Release();
        }
    }
}
