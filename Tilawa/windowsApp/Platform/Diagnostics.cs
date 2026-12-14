using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Sentry;
using Sentry.Protocol;

namespace TilawaWindows.Platform;

/// <summary>
/// The local log always: %LOCALAPPDATA%\Tilawa\windows.log, beside the library documents, so a
/// failure in the field can be read back. Crash reports and release health go to Sentry only when
/// the listener agrees and the build carries a DSN (the SentryDsn build property, else the
/// SENTRY_DSN environment variable). Without one Tilawa never asks and shows no setting.
/// </summary>
public static class Diagnostics
{
    // One literal: the English text is the translation key.
    public static string ConsentMessage => L.T("Tilawa can send crash reports and anonymous launch counts, with your Windows version, so problems get fixed. They never include what you listen to or search for. You can change this in Settings.");



    private static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tilawa", "windows.log");
    private static readonly object Gate = new();
    private static Task _pendingLog = Task.CompletedTask;
    private static IDisposable? _sentry;

    public static string? Dsn { get; } = new[]
    {
        typeof(Diagnostics).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "SentryDsn")?.Value,
        Environment.GetEnvironmentVariable("SENTRY_DSN"),
    }.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    public static bool IsAvailable => Dsn != null;

    /// <summary>Starts or stops Sentry to match the listener's answer.</summary>
    public static void Apply(bool sharing)
    {
        if (sharing && Dsn != null && _sentry == null)
        {
            _sentry = SentrySdk.Init(Configure);
        }
        else if (!sharing && _sentry != null)
        {
            _sentry.Dispose();
            _sentry = null;
        }
    }

    private static void Configure(SentryOptions options)
    {
        options.Dsn = Dsn;
        options.Release = $"tilawa-windows@{typeof(Diagnostics).Assembly.GetName().Version?.ToString(3) ?? "dev"}";
        options.IsGlobalModeEnabled = true;
        options.AutoSessionTracking = true;
        // App.UnhandledException reports through Crash. Sentry's own hook would report the same
        // exception again where it works (untrimmed builds) and can't work trimmed.
        options.DisableWinUiUnhandledExceptionIntegration();
        // Crashes, sessions and the first-audio timing. Nothing that could carry what someone
        // listens to or who and where they are: no breadcrumbs, no request URLs, no machine name,
        // time zone or locale.
        options.SendDefaultPii = false;
        options.MaxBreadcrumbs = 0;
        options.CaptureFailedRequests = false;
        options.TracesSampleRate = 1;
        options.SetBeforeSend((sentryEvent, _) =>
        {
            sentryEvent.ServerName = null;
            Scrub(sentryEvent.Contexts);
            return sentryEvent;
        });
        options.SetBeforeSendTransaction((transaction, _) =>
        {
            Scrub(transaction.Contexts);
            return transaction;
        });
    }

    private static void Scrub(SentryContexts contexts)
    {
        contexts.Device.Name = null;
        contexts.Device.Timezone = null;
        contexts.Remove("Current Culture");
    }

    public static void Log(string message)
    {
        var line = $"{DateTime.Now:O} {message}{Environment.NewLine}";
        lock (Gate)
        {
            _pendingLog = _pendingLog.ContinueWith(_ => WriteLineLocked(line),
                CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }

    public static void Flush(int timeoutMs = 2000)
    {
        Task pending;
        lock (Gate) pending = _pendingLog;
        try { pending.Wait(timeoutMs); } catch (Exception) { }
    }

    private static void WriteLineLocked(string line)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
                // ponytail: one rollover keeps about 2 MB, plenty to read back a field failure.
                if (new FileInfo(LogPath) is { Exists: true, Length: > 1_000_000 })
                    File.Move(LogPath, LogPath + ".old", overwrite: true);
                File.AppendAllText(LogPath, line);
            }
        }
        catch (Exception)
        {
            // Logging must never become the failure.
        }
    }

    /// <summary>
    /// An exception about to end the app that Sentry doesn't see on its own: WinUI's
    /// Application.UnhandledException. Sentry captures AppDomain and unobserved-task exceptions itself.
    /// </summary>
    public static void Crash(Exception error, string source)
    {
        Flush(1000);
        WriteLineLocked($"{DateTime.Now:O} {source}: {error}{Environment.NewLine}");
        if (_sentry == null) return;
        error.Data[Mechanism.HandledKey] = false;
        error.Data[Mechanism.MechanismKey] = source;
        SentrySdk.CaptureException(error);
        SentrySdk.Flush(TimeSpan.FromSeconds(2));
    }

    /// <summary>
    /// Queues work on the UI thread. WinUI fails fast on an exception in a DispatcherQueue callback
    /// without raising Application.UnhandledException, so every TryEnqueue and timer Tick runs
    /// through Guard, which reports the crash before the process ends.
    /// </summary>
    public static bool Enqueue(this DispatcherQueue queue, DispatcherQueueHandler work) =>
        queue.TryEnqueue(() => Guard(work.Invoke));

    public static bool Enqueue(this DispatcherQueue queue, DispatcherQueuePriority priority, DispatcherQueueHandler work) =>
        queue.TryEnqueue(priority, () => Guard(work.Invoke));

    public static void Guard(Action work)
    {
        try
        {
            work();
        }
        catch (Exception error)
        {
            Crash(error, "DispatcherQueue");
            throw;
        }
    }
}

/// <summary>
/// The time from asking for a surah to hearing it: a log line, and a Sentry transaction when
/// sharing is on. Never which surah.
/// </summary>
public sealed class FirstAudio
{
    private readonly long _start = Stopwatch.GetTimestamp();
    private readonly ITransactionTracer? _transaction =
        SentrySdk.IsEnabled ? SentrySdk.StartTransaction("first-audio", "playback.start") : null;

    public void End()
    {
        Diagnostics.Log($"First audio after {Stopwatch.GetElapsedTime(_start).TotalMilliseconds:F0} ms");
        _transaction?.Finish();
    }
}
