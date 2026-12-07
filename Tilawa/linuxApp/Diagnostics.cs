using System.Diagnostics;
using System.Reflection;
using Sentry;
using Sentry.Protocol;

namespace Tilawa.Linux;

/// <summary>
/// Local logs go to stderr, which the journal keeps when GNOME launches the app. Crash reports
/// and release health go to Sentry only when the listener agrees and the build carries a DSN (the
/// SentryDsn build property, else the SENTRY_DSN environment variable). Without one Tilawa never
/// asks and shows no setting.
/// </summary>
internal static class Diagnostics
{
    // One literal, so scripts/sync_strings.py reads it as one key.
    public static string ConsentMessage => L.T("Tilawa can send crash reports and anonymous launch counts, with your Linux distribution and version, so problems get fixed. They never include what you listen to or search for. You can change this in Preferences.");


    private static IDisposable? sentry;

    public static string? Dsn { get; } = new[]
    {
        typeof(Diagnostics).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "SentryDsn")?.Value,
        Environment.GetEnvironmentVariable("SENTRY_DSN"),
    }.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    public static bool IsAvailable => Dsn != null;

    /// <summary>Starts or stops Sentry to match the listener's answer.</summary>
    public static void Apply(bool sharing)
    {
        if (sharing && Dsn != null && sentry == null)
        {
            sentry = SentrySdk.Init(Configure);
        }
        else if (!sharing && sentry != null)
        {
            sentry.Dispose();
            sentry = null;
        }
    }

    private static void Configure(SentryOptions options)
    {
        options.Dsn = Dsn;
        options.Release = $"tilawa-linux@{typeof(Diagnostics).Assembly.GetName().Version?.ToString(3) ?? "dev"}";
        options.IsGlobalModeEnabled = true;
        options.AutoSessionTracking = true;
        // Crashes, sessions and the first-audio timing. Nothing that could carry what someone
        // listens to or who and where they are: no breadcrumbs, no request URLs, no host name,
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

    public static void Log(string message) => Console.Error.WriteLine(message);

    /// <summary>
    /// An exception about to end the app that Sentry doesn't see on its own: Gir.Core catches
    /// exceptions thrown in GLib callbacks and exits. Sentry captures AppDomain exceptions itself.
    /// </summary>
    public static void Crash(Exception error, string source)
    {
        Log($"{source}: {error}");
        if (sentry == null) return;
        error.Data[Mechanism.HandledKey] = false;
        error.Data[Mechanism.MechanismKey] = source;
        SentrySdk.CaptureException(error);
        SentrySdk.Flush(TimeSpan.FromSeconds(2));
    }
}

/// <summary>
/// The time from asking for a surah to hearing it: a log line, and a Sentry transaction when
/// sharing is on. Never which surah.
/// </summary>
internal sealed class FirstAudio
{
    private readonly long start = Stopwatch.GetTimestamp();
    private readonly ITransactionTracer? transaction =
        SentrySdk.IsEnabled ? SentrySdk.StartTransaction("first-audio", "playback.start") : null;

    public void End()
    {
        Diagnostics.Log($"First audio after {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F0} ms");
        transaction?.Finish();
    }
}
