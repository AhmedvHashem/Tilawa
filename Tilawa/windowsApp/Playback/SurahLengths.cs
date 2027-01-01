using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Windows.Media.Core;

namespace TilawaWindows.Playback;

/// <summary>
/// Surah lengths read from the audio files, since the provider lists none. Media Foundation
/// reads the same length the player shows; nothing is estimated here. Probes are capped at
/// two concurrent requests, deduplicated per URL, and support caller cancellation so
/// navigating away cancels waiting without aborting shared probes.
/// </summary>
public static class SurahLengths
{
    private static readonly TimeSpan OpenTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan FailureCooldown = TimeSpan.FromSeconds(30);

    // shortcut: kept for the session only; persist it if re-reading on launch shows up.
    private static readonly ConcurrentDictionary<string, double> Known = new();
    private static readonly ConcurrentDictionary<string, DateTime> FailedUntil = new();
    private static readonly ConcurrentDictionary<string, Task<double?>> InFlight = new();
    private static readonly SemaphoreSlim Readers = new(2);
    private static readonly CancellationTokenSource Shutdown = new();

    /// <summary>Stops every probe as Tilawa closes.</summary>
    public static void Cancel() => Shutdown.Cancel();

    /// <summary>A length already measured, such as an import's.</summary>
    public static void Remember(string url, double seconds) => Known[url] = seconds;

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
        if (cancellation.IsCancellationRequested || Shutdown.IsCancellationRequested)
            return Task.FromResult<double?>(null);

        if (!InFlight.TryGetValue(url, out var probe))
        {
            var tcs = new TaskCompletionSource<double?>(TaskCreationOptions.RunContinuationsAsynchronously);
            probe = InFlight.GetOrAdd(url, tcs.Task);
            if (ReferenceEquals(probe, tcs.Task))
                _ = CompleteProbeAsync(url, tcs);
        }

        return cancellation.CanBeCanceled ? WaitWithCancellationAsync(probe, cancellation) : probe;
    }

    private static async Task CompleteProbeAsync(string url, TaskCompletionSource<double?> tcs)
    {
        try
        {
            var result = await ReadAsync(url).ConfigureAwait(false);
            tcs.TrySetResult(result);
        }
        catch (Exception)
        {
            tcs.TrySetResult(null);
        }
        finally
        {
            InFlight.TryRemove(new KeyValuePair<string, Task<double?>>(url, tcs.Task));
        }
    }

    private static async Task<double?> WaitWithCancellationAsync(Task<double?> probe, CancellationToken cancellation)
    {
        try
        {
            return await probe.WaitAsync(cancellation).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested && !Shutdown.IsCancellationRequested)
        {
            // Caller scrolled away or left the page: return null without poisoning the shared probe.
            return null;
        }
    }

    private static async Task<double?> ReadAsync(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
        var acquired = false;
        var shutdown = Shutdown.Token;
        try
        {
            await Readers.WaitAsync(shutdown).ConfigureAwait(false);
            acquired = true;
            if (Known.TryGetValue(url, out var cached)) return cached;

            using var timeout = new CancellationTokenSource(OpenTimeout);
            using var openCts = CancellationTokenSource.CreateLinkedTokenSource(shutdown, timeout.Token);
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
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
        {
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
