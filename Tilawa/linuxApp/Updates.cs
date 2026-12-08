using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using GLib;

namespace Tilawa.Linux;

internal enum UpdateState { None, Available, SoftwareUpdateAvailable, DownloadAvailable, Installing, ReadyToRestart, Failed }

/// <summary>
/// Watches for Flatpak updates through the sandbox-safe `org.freedesktop.portal.Flatpak`
/// UpdateMonitor interface and spawns the latest installed commit on restart.
///
/// Native `.deb` and `.rpm` builds that embed `UpdateFeedUrl` also check `latest.json` once
/// on launch when no Flatpak portal update is active, opening the system Software Updater
/// when our APT/DNF repository is configured (or the HTTPS release page otherwise).
/// Local dev builds and Flathub builds omit `UpdateFeedUrl` and never contact an external feed.
/// </summary>
internal sealed class Updates : IDisposable
{
    private const string PortalBusName = "org.freedesktop.portal.Flatpak";
    private const string PortalObjectPath = "/org/freedesktop/portal/Flatpak";
    private const string PortalInterface = "org.freedesktop.portal.Flatpak";
    private const string UpdateMonitorInterface = "org.freedesktop.portal.Flatpak.UpdateMonitor";
    private const uint FlatpakSpawnFlagsLatestVersion = 2;
    private const string AptSourcePath = "/etc/apt/sources.list.d/tilawa.sources";
    private const string RpmRepoPath = "/etc/yum.repos.d/tilawa.repo";

    private static readonly HttpClient Http = CreateHttpClient();

    internal sealed record LatestRelease(
        [property: JsonPropertyName("version")] string? Version,
        [property: JsonPropertyName("releaseUrl")] string? ReleaseUrl,
        [property: JsonPropertyName("assets")] LatestAssets? Assets);

    internal sealed record LatestAssets(
        [property: JsonPropertyName("linuxDeb")] string? LinuxDeb,
        [property: JsonPropertyName("linuxRpm")] string? LinuxRpm,
        [property: JsonPropertyName("linuxFlatpak")] string? LinuxFlatpak);

    private readonly Gio.DBusConnection? connection;
    private Gio.DBusProxy? proxy;
    private string? monitorPath;
    private (string Command, string[] Args)? softwareUpdater;
    private bool disposed;

    public UpdateState State { get; private set; }
    public uint Progress { get; private set; }
    public string? Message { get; private set; }
    public string? DownloadUrl { get; private set; }

    public event System.Action? Changed;

    private Updates(Gio.DBusConnection? connection)
    {
        this.connection = connection;
    }

    public static Updates? Connect(CancellationToken cancellation)
    {
        var inFlatpak = File.Exists("/.flatpak-info");
        var feedUri = TryGetFeedUri();
        if (!inFlatpak && feedUri == null) return null;

        Gio.DBusConnection? connection = null;
        if (inFlatpak)
        {
            try
            {
                connection = Gio.Functions.BusGetSync(Gio.BusType.Session, null);
            }
            catch (Exception error)
            {
                Diagnostics.Log($"Flatpak update monitor could not connect to session bus: {error.Message}");
            }
        }

        if (connection == null && feedUri == null) return null;

        var updates = new Updates(connection);
        if (connection != null) _ = updates.StartAsync(cancellation);
        if (feedUri != null) _ = updates.CheckReleaseFeedAsync(feedUri, cancellation);
        return updates;
    }

    private async Task StartAsync(CancellationToken cancellation)
    {
        if (connection == null) return;
        try
        {
            var uniqueName = connection.GetUniqueName();
            if (string.IsNullOrWhiteSpace(uniqueName)) return;

            // Subscribe on the portal's predicted handle path before CreateUpdateMonitor returns
            // so an immediate UpdateAvailable signal is never missed.
            var sender = uniqueName.TrimStart(':').Replace('.', '_');
            var token = "tilawa_" + Guid.NewGuid().ToString("N");
            var expectedPath = $"/org/freedesktop/portal/Flatpak/update_monitor/{sender}/{token}";
            AttachProxy(expectedPath);

            using var optionsType = VariantType.New("a{sv}");
            using var builder = VariantBuilder.New(optionsType);
            AddString(builder, "handle_token", token);
            using var options = builder.End();
            using var parameters = Variant.NewTuple([options]);

            using var reply = await connection.CallAsync(
                PortalBusName,
                PortalObjectPath,
                PortalInterface,
                "CreateUpdateMonitor",
                parameters);
            if (disposed || cancellation.IsCancellationRequested)
            {
                CloseMonitor(ExtractObjectPath(reply));
                return;
            }

            var actualPath = ExtractObjectPath(reply);
            if (string.IsNullOrEmpty(actualPath))
            {
                DetachProxy();
                return;
            }
            monitorPath = actualPath;
            if (!string.Equals(actualPath, expectedPath, StringComparison.Ordinal))
            {
                AttachProxy(actualPath);
            }
        }
        catch (Exception error)
        {
            DetachProxy();
            if (!disposed && !cancellation.IsCancellationRequested)
                Diagnostics.Log($"Flatpak update monitor unavailable: {error.Message}");
        }
    }

    private async Task CheckReleaseFeedAsync(System.Uri feedUri, CancellationToken cancellation)
    {
        if (!TryGetCurrentVersion(out var currentVersion)) return;
        try
        {
            using var response = await Http.GetAsync(feedUri, HttpCompletionOption.ResponseHeadersRead, cancellation);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellation);
            var latest = await JsonSerializer.DeserializeAsync(stream, UpdatesJson.Default.LatestRelease, cancellation);
            if (disposed || cancellation.IsCancellationRequested) return;

            // Portal updates from an installed Flatpak remote always take precedence over the JSON feed.
            if (State is UpdateState.Available or UpdateState.Installing or UpdateState.ReadyToRestart or UpdateState.Failed)
                return;

            if (latest == null || !TryParseSemVer(latest.Version, out var latestVersion)) return;
            var downloadUri = ResolveDownloadUri(latest);
            if (latestVersion.CompareTo(currentVersion) > 0 && downloadUri != null)
            {
                DownloadUrl = downloadUri.AbsoluteUri;
                softwareUpdater = FindSoftwareUpdater();
                var nextState = softwareUpdater != null
                    ? UpdateState.SoftwareUpdateAvailable
                    : UpdateState.DownloadAvailable;
                SetState(nextState, L.F("Tilawa {0} is available.", latest.Version!.Trim()), 0);
            }
        }
        catch (OperationCanceledException)
        {
            // App shutting down.
        }
        catch (Exception error)
        {
            if (!disposed && !cancellation.IsCancellationRequested)
                Diagnostics.Log($"Release feed check skipped: {error.Message}");
        }
    }

    public bool TryLaunchSoftwareUpdater()
    {
        if (softwareUpdater is not { } updater) return false;
        try
        {
            var info = new ProcessStartInfo(updater.Command) { UseShellExecute = false };
            foreach (var arg in updater.Args) info.ArgumentList.Add(arg);
            Process.Start(info);
            Dismiss();
            return true;
        }
        catch (Exception error)
        {
            Diagnostics.Log($"Could not launch {updater.Command}: {error.Message}");
            return false;
        }
    }

    public async Task InstallUpdateAsync()
    {
        if (disposed || connection == null || monitorPath == null || State != UpdateState.Available) return;
        SetState(UpdateState.Installing, L.T("Installing update…"), 0);
        try
        {
            using var parentWindow = Variant.NewString("");
            using var optionsType = VariantType.New("a{sv}");
            using var builder = VariantBuilder.New(optionsType);
            using var options = builder.End();
            using var parameters = Variant.NewTuple([parentWindow, options]);
            using var _ = await connection.CallAsync(
                PortalBusName,
                monitorPath,
                UpdateMonitorInterface,
                "Update",
                parameters);
        }
        catch (Exception error)
        {
            if (disposed) return;
            Diagnostics.Log($"Flatpak update request failed: {error.Message}");
            var message = error.Message.Contains("NotSupported", StringComparison.Ordinal)
                ? L.T("Update requires new permissions. Update Tilawa in your Software app.")
                : L.T("Update couldn’t be installed. Try updating in your Software app.");
            SetState(UpdateState.Failed, message, 0);
        }
    }

    public void Dismiss()
    {
        if (disposed || State == UpdateState.None) return;
        DownloadUrl = null;
        softwareUpdater = null;
        SetState(UpdateState.None, null, 0);
    }

    /// <summary>
    /// Spawns the latest installed Flatpak commit after the current instance has released its
    /// D-Bus application ID and disposed the shared library.
    /// </summary>
    public static void SpawnLatest()
    {
        if (!File.Exists("/.flatpak-info")) return;
        try
        {
            var connection = Gio.Functions.BusGetSync(Gio.BusType.Session, null);
            using var cwdType = VariantType.New("ay");
            using var cwdBuilder = VariantBuilder.New(cwdType);
            using (var nul = Variant.NewByte(0)) cwdBuilder.AddValue(nul);
            using var cwd = cwdBuilder.End();

            using var argv = Variant.NewBytestringArray(["tilawa"]);

            using var fdsType = VariantType.New("a{uh}");
            using var fdsBuilder = VariantBuilder.New(fdsType);
            using var fds = fdsBuilder.End();

            using var envsType = VariantType.New("a{ss}");
            using var envsBuilder = VariantBuilder.New(envsType);
            using var envs = envsBuilder.End();

            using var flags = Variant.NewUint32(FlatpakSpawnFlagsLatestVersion);

            using var optionsType = VariantType.New("a{sv}");
            using var optionsBuilder = VariantBuilder.New(optionsType);
            using var options = optionsBuilder.End();

            using var parameters = Variant.NewTuple([cwd, argv, fds, envs, flags, options]);
            using var _ = connection.CallSync(
                PortalBusName,
                PortalObjectPath,
                PortalInterface,
                "Spawn",
                parameters,
                null,
                Gio.DBusCallFlags.None,
                5000,
                null);
        }
        catch (Exception error)
        {
            Diagnostics.Log($"Could not relaunch updated Flatpak: {error.Message}");
        }
    }

    private void AttachProxy(string objectPath)
    {
        if (connection == null) return;
        DetachProxy();
        var next = Gio.DBusProxy.NewSync(
            connection,
            Gio.DBusProxyFlags.DoNotLoadProperties | Gio.DBusProxyFlags.DoNotAutoStartAtConstruction,
            null,
            PortalBusName,
            objectPath,
            UpdateMonitorInterface,
            null);
        next.OnGSignal += OnMonitorSignal;
        proxy = next;
    }

    private void DetachProxy()
    {
        if (proxy == null) return;
        proxy.OnGSignal -= OnMonitorSignal;
        proxy.Dispose();
        proxy = null;
    }

    private void OnMonitorSignal(Gio.DBusProxy sender, Gio.DBusProxy.GSignalSignalArgs args)
    {
        if (disposed || args.Parameters == null) return;
        try
        {
            using var info = args.Parameters.GetChildValue(0);
            switch (args.SignalName)
            {
                case "UpdateAvailable":
                    HandleUpdateAvailable(info);
                    break;
                case "Progress":
                    HandleProgress(info);
                    break;
            }
        }
        catch (Exception error)
        {
            Diagnostics.Log($"Flatpak update signal handling failed: {error.Message}");
        }
    }

    private void HandleUpdateAvailable(Variant info)
    {
        var running = LookupString(info, "running-commit");
        var local = LookupString(info, "local-commit");
        var remote = LookupString(info, "remote-commit");
        if (string.IsNullOrEmpty(running)) return;

        if (!string.IsNullOrEmpty(local) && !string.Equals(local, running, StringComparison.Ordinal))
        {
            DownloadUrl = null;
            softwareUpdater = null;
            SetState(UpdateState.ReadyToRestart, L.T("Update ready. Restart Tilawa to use the new version."), 100);
        }
        else if (!string.IsNullOrEmpty(remote) && !string.Equals(remote, running, StringComparison.Ordinal)
            && State is not (UpdateState.Installing or UpdateState.ReadyToRestart))
        {
            DownloadUrl = null;
            softwareUpdater = null;
            SetState(UpdateState.Available, L.T("A new version of Tilawa is available."), 0);
        }
    }

    private void HandleProgress(Variant info)
    {
        var status = LookupUint32(info, "status") ?? 0;
        var progress = Math.Min(LookupUint32(info, "progress") ?? 0, 100u);
        switch (status)
        {
            case 0: // Running
                var text = progress > 0 ? L.F("Installing update… {0}%", (int)progress) : L.T("Installing update…");
                SetState(UpdateState.Installing, text, progress);
                break;
            case 1: // Empty (no update to install)
                SetState(UpdateState.None, null, 0);
                break;
            case 2: // Done
                SetState(UpdateState.ReadyToRestart, L.T("Update installed. Restart Tilawa to finish."), 100);
                break;
            case 3: // Failed
                var errorCode = LookupString(info, "error");
                var errorMessage = LookupString(info, "error_message");
                Diagnostics.Log($"Flatpak update failed ({errorCode}): {errorMessage}");
                var message = string.Equals(errorCode, "org.freedesktop.DBus.Error.NotSupported", StringComparison.Ordinal)
                    ? L.T("Update requires new permissions. Update Tilawa in your Software app.")
                    : L.T("Update couldn’t be installed. Try updating in your Software app.");
                SetState(UpdateState.Failed, message, 0);
                break;
        }
    }

    private void SetState(UpdateState state, string? message, uint progress)
    {
        if (State == state && Message == message && Progress == progress) return;
        State = state;
        Message = message;
        Progress = progress;
        Changed?.Invoke();
    }

    private static (string Command, string[] Args)? FindSoftwareUpdater()
    {
        if (File.Exists("/.flatpak-info")) return null;
        var hasAptRepo = File.Exists(AptSourcePath);
        var hasRpmRepo = File.Exists(RpmRepoPath);
        if (!hasAptRepo && !hasRpmRepo) return null;

        if (hasAptRepo && File.Exists("/usr/bin/update-manager"))
            return ("/usr/bin/update-manager", []);
        if (File.Exists("/usr/bin/gnome-software"))
            return ("/usr/bin/gnome-software", ["--mode=updates"]);
        if (File.Exists("/usr/bin/plasma-discover"))
            return ("/usr/bin/plasma-discover", ["--mode", "update"]);
        return null;
    }

    private static System.Uri? ResolveDownloadUri(LatestRelease latest)
    {
        if (File.Exists(AptSourcePath) && ResolveHttpsUri(latest.Assets?.LinuxDeb) is { } deb)
            return deb;
        if (File.Exists(RpmRepoPath) && ResolveHttpsUri(latest.Assets?.LinuxRpm) is { } rpm)
            return rpm;
        return ResolveHttpsUri(latest.ReleaseUrl)
            ?? ResolveHttpsUri(latest.Assets?.LinuxDeb)
            ?? ResolveHttpsUri(latest.Assets?.LinuxRpm)
            ?? ResolveHttpsUri(latest.Assets?.LinuxFlatpak);
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = System.TimeSpan.FromSeconds(15) };
        var version = typeof(Updates).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Tilawa/{version}");
        return client;
    }

    private static System.Uri? TryGetFeedUri()
    {
        var raw = new[]
        {
            Environment.GetEnvironmentVariable("TILAWA_UPDATE_FEED_URL"),
            typeof(Updates).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "UpdateFeedUrl")?.Value,
        }.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        return ResolveHttpsUri(raw);
    }

    private static System.Uri? ResolveHttpsUri(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        return System.Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == System.Uri.UriSchemeHttps
            ? uri
            : null;
    }

    private static bool TryGetCurrentVersion(out (int Major, int Minor, int Patch) version)
    {
        version = default;
        if (typeof(Updates).Assembly.GetName().Version is not { } assemblyVersion) return false;
        version = (assemblyVersion.Major, assemblyVersion.Minor, Math.Max(assemblyVersion.Build, 0));
        return true;
    }

    private static bool TryParseSemVer(string? raw, out (int Major, int Minor, int Patch) version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var clean = raw.Trim();
        if (clean.StartsWith('v') || clean.StartsWith('V')) clean = clean[1..];
        var suffix = clean.IndexOfAny(['-', '+']);
        if (suffix >= 0) clean = clean[..suffix];
        var parts = clean.Split('.');
        if (parts.Length < 3) return false;
        if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major) ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minor) ||
            !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var patch))
            return false;
        version = (major, minor, patch);
        return true;
    }

    private static string? ExtractObjectPath(Variant reply)
    {
        using var child = reply.GetChildValue(0);
        return child.GetString(out _);
    }

    private static string? LookupString(Variant dict, string key)
    {
        using var value = LookupEntry(dict, key);
        return value != null && value.GetTypeString() == "s" ? value.GetString(out _) : null;
    }

    private static uint? LookupUint32(Variant dict, string key)
    {
        using var value = LookupEntry(dict, key);
        return value != null && value.GetTypeString() == "u" ? value.GetUint32() : null;
    }

    // Gir.Core 0.8.1 wraps a NULL return from g_variant_lookup_value into a non-null Variant
    // handle, triggering a GLib-CRITICAL on missing optional keys (e.g. `progress` when Failed).
    // Iterate dict entries directly instead.
    private static Variant? LookupEntry(Variant dict, string key)
    {
        var count = dict.NChildren();
        for (nuint i = 0; i < count; i++)
        {
            using var entry = dict.GetChildValue(i);
            using var entryKey = entry.GetChildValue(0);
            if (!string.Equals(entryKey.GetString(out _), key, StringComparison.Ordinal)) continue;
            using var boxed = entry.GetChildValue(1);
            return boxed.GetVariant();
        }
        return null;
    }

    private static void AddString(VariantBuilder builder, string key, string value)
    {
        using var k = Variant.NewString(key);
        using var v = Variant.NewString(value);
        using var boxed = Variant.NewVariant(v);
        using var entry = Variant.NewDictEntry(k, boxed);
        builder.AddValue(entry);
    }

    private void CloseMonitor(string? path)
    {
        if (connection == null || string.IsNullOrEmpty(path)) return;
        try
        {
            using var _ = connection.CallSync(
                PortalBusName,
                path,
                UpdateMonitorInterface,
                "Close",
                null,
                null,
                Gio.DBusCallFlags.None,
                500,
                null);
        }
        catch (Exception)
        {
            // Closing on shutdown is best-effort.
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        DetachProxy();
        var path = monitorPath;
        monitorPath = null;
        CloseMonitor(path);
    }
}

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(Updates.LatestRelease))]
internal sealed partial class UpdatesJson : JsonSerializerContext;
