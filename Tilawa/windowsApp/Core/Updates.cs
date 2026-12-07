using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Core;
using Windows.Services.Store;
using WinRT.Interop;

namespace TilawaWindows.Core;

public enum UpdateChannel { None, AppInstaller, Store, ReleaseFeed }

public enum UpdateState { Idle, Checking, UpToDate, Available, Downloading, ReadyToRestart, Failed }

/// <summary>
/// Native MSIX update checks for both direct `.appinstaller` installs and Microsoft Store builds,
/// without requiring the restricted `packageManagement` capability, plus an optional `latest.json`
/// download-link check for portable Release builds carrying `UpdateFeedUrl` metadata.
/// Unpackaged Debug builds without a feed stay quiet and hide update controls.
/// </summary>
public sealed class AppUpdater
{
    private static readonly HttpClient Http = CreateHttpClient();

    internal sealed record LatestRelease(
        [property: JsonPropertyName("version")] string? Version,
        [property: JsonPropertyName("releaseUrl")] string? ReleaseUrl,
        [property: JsonPropertyName("assets")] LatestAssets? Assets);

    internal sealed record LatestAssets(
        [property: JsonPropertyName("windowsPortable")] string? WindowsPortable,
        [property: JsonPropertyName("windowsMsix")] string? WindowsMsix);

    private readonly DispatcherQueue _dispatcher;
    private IntPtr _windowHandle;
    private StoreContext? _storeContext;
    private IReadOnlyList<StorePackageUpdate>? _pendingStoreUpdates;
    private Uri? _feedUri;
    private Uri? _downloadUri;
    private (int Major, int Minor, int Patch) _currentSemVer;
    private bool _hasCurrentSemVer;
    private bool _dismissed;

    public AppUpdater(DispatcherQueue dispatcher)
    {
        _dispatcher = dispatcher;
    }

    public UpdateChannel Channel { get; private set; }
    public bool IsAvailable => Channel != UpdateChannel.None;
    public UpdateState State { get; private set; }
    public string? StatusMessage { get; private set; }
    public string? CurrentVersion { get; private set; }
    public bool IsMandatory { get; private set; }
    public bool ShouldShowBanner => IsAvailable && !_dismissed && State is UpdateState.Available or UpdateState.Downloading or UpdateState.ReadyToRestart;

    public event Action? Changed;

    /// <summary>
    /// Detects the active packaging or feed channel once the main window exists. Must be called on the UI thread.
    /// </summary>
    public void Initialize(IntPtr windowHandle)
    {
        _windowHandle = windowHandle;
        Package? current = null;
        try
        {
            current = Package.Current;
        }
        catch (Exception)
        {
            // Unpackaged Debug or portable build: no MSIX identity.
        }

        if (current != null)
        {
            var version = current.Id.Version;
            CurrentVersion = $"{version.Major}.{version.Minor}.{version.Build}";
            _currentSemVer = (version.Major, version.Minor, version.Build);
            _hasCurrentSemVer = true;

            try
            {
                if (current.GetAppInstallerInfo()?.Uri != null)
                {
                    Channel = UpdateChannel.AppInstaller;
                    return;
                }
            }
            catch (Exception error)
            {
                Diagnostics.Log($"GetAppInstallerInfo failed: {error.Message}");
            }

            if (current.SignatureKind == PackageSignatureKind.Store)
            {
                Channel = UpdateChannel.Store;
                return;
            }
        }
        else if (typeof(AppUpdater).Assembly.GetName().Version is { } assemblyVersion)
        {
            var patch = Math.Max(assemblyVersion.Build, 0);
            CurrentVersion = $"{assemblyVersion.Major}.{assemblyVersion.Minor}.{patch}";
            _currentSemVer = (assemblyVersion.Major, assemblyVersion.Minor, patch);
            _hasCurrentSemVer = true;
        }

        if (_hasCurrentSemVer && TryGetFeedUri(out var feedUri))
        {
            _feedUri = feedUri;
            Channel = UpdateChannel.ReleaseFeed;
            return;
        }

        Channel = UpdateChannel.None;
    }

    public void DismissBanner()
    {
        if (_dismissed) return;
        _dismissed = true;
        Notify();
    }

    /// <summary>
    /// Checks the active channel for updates. Quiet on transient failures during automatic
    /// startup checks; reports status when initiated by the user from Settings.
    /// </summary>
    public async Task CheckAsync(bool userInitiated, CancellationToken cancellation = default)
    {
        if (!IsAvailable || State is UpdateState.Checking or UpdateState.Downloading) return;
        if (userInitiated) _dismissed = false;

        SetState(UpdateState.Checking, L.T("Checking for updates…"));
        try
        {
            if (Channel == UpdateChannel.AppInstaller)
            {
                var result = await Package.Current.CheckUpdateAvailabilityAsync().AsTask(cancellation);
                if (result.ExtendedError != null)
                {
                    Diagnostics.Log($"CheckUpdateAvailabilityAsync error: {result.ExtendedError.Message}");
                }
                switch (result.Availability)
                {
                    case PackageUpdateAvailability.Available:
                    case PackageUpdateAvailability.Required:
                        IsMandatory = result.Availability == PackageUpdateAvailability.Required;
                        _dismissed = false;
                        SetState(UpdateState.Available, L.T("Restart Tilawa to install the latest update."));
                        break;
                    case PackageUpdateAvailability.NoUpdates:
                        IsMandatory = false;
                        SetState(UpdateState.UpToDate, L.T("Tilawa is up to date."));
                        break;
                    default:
                        if (userInitiated) SetState(UpdateState.Failed, L.T("Couldn’t check for updates right now."));
                        else SetState(UpdateState.Idle, null);
                        break;
                }
            }
            else if (Channel == UpdateChannel.Store)
            {
                var context = GetStoreContext();
                var updates = await context.GetAppAndOptionalStorePackageUpdatesAsync().AsTask(cancellation);
                if (updates.Count > 0)
                {
                    _pendingStoreUpdates = updates;
                    IsMandatory = updates.Any(u => u.Mandatory);
                    _dismissed = false;
                    SetState(UpdateState.Available, L.T("A new version of Tilawa is available from Microsoft Store."));
                }
                else
                {
                    _pendingStoreUpdates = null;
                    IsMandatory = false;
                    SetState(UpdateState.UpToDate, L.T("Tilawa is up to date."));
                }
            }
            else if (Channel == UpdateChannel.ReleaseFeed && _feedUri != null)
            {
                using var response = await Http.GetAsync(_feedUri, HttpCompletionOption.ResponseHeadersRead, cancellation);
                response.EnsureSuccessStatusCode();
                await using var stream = await response.Content.ReadAsStreamAsync(cancellation);
                var latest = await JsonSerializer.DeserializeAsync(stream, UpdatesJson.Default.LatestRelease, cancellation);
                if (latest == null || !TryParseSemVer(latest.Version, out var latestVersion))
                {
                    _downloadUri = null;
                    IsMandatory = false;
                    SetState(UpdateState.UpToDate, L.T("Tilawa is up to date."));
                    return;
                }

                var downloadUri = ResolveHttpsUri(latest.ReleaseUrl) ?? ResolveHttpsUri(latest.Assets?.WindowsPortable);
                if (latestVersion.CompareTo(_currentSemVer) > 0 && downloadUri != null)
                {
                    _downloadUri = downloadUri;
                    IsMandatory = false;
                    _dismissed = false;
                    SetState(UpdateState.Available, L.F("Tilawa {0} is available to download.", latest.Version!.Trim()));
                }
                else
                {
                    _downloadUri = null;
                    IsMandatory = false;
                    SetState(UpdateState.UpToDate, L.T("Tilawa is up to date."));
                }
            }
        }
        catch (OperationCanceledException)
        {
            SetState(UpdateState.Idle, null);
        }
        catch (Exception error)
        {
            Diagnostics.Log($"Update check failed: {error.Message}");
            if (userInitiated) SetState(UpdateState.Failed, L.T("Couldn’t check for updates right now."));
            else SetState(UpdateState.Idle, null);
        }
    }

    /// <summary>
    /// Applies an available update: restarts into App Installer's OnLaunch prompt for `.appinstaller`
    /// installs, invokes Microsoft Store's native download/install dialog for Store builds, or opens
    /// the HTTPS release page in the browser for portable builds.
    /// </summary>
    public async Task ApplyUpdateAsync()
    {
        if (!IsAvailable) return;

        if (Channel == UpdateChannel.AppInstaller || State == UpdateState.ReadyToRestart)
        {
            RestartToUpdate();
            return;
        }

        if (Channel == UpdateChannel.ReleaseFeed)
        {
            if (_downloadUri == null) return;
            try
            {
                if (!await Windows.System.Launcher.LaunchUriAsync(_downloadUri).AsTask())
                {
                    Diagnostics.Log($"Launcher.LaunchUriAsync returned false for {_downloadUri}");
                    SetState(UpdateState.Failed, L.T("Couldn’t open the download page."));
                }
            }
            catch (Exception error)
            {
                Diagnostics.Log($"Launcher.LaunchUriAsync failed: {error.Message}");
                SetState(UpdateState.Failed, L.T("Couldn’t open the download page."));
            }
            return;
        }

        if (Channel != UpdateChannel.Store || _pendingStoreUpdates is not { Count: > 0 } updates) return;

        SetState(UpdateState.Downloading, L.T("Downloading update from Microsoft Store…"));
        try
        {
            var context = GetStoreContext();
            var result = await context.RequestDownloadAndInstallStorePackageUpdatesAsync(updates).AsTask();
            switch (result.OverallState)
            {
                case StorePackageUpdateState.Completed:
                    _pendingStoreUpdates = null;
                    SetState(UpdateState.ReadyToRestart, L.T("Update installed. Restart Tilawa to finish."));
                    break;
                case StorePackageUpdateState.Canceled:
                    SetState(UpdateState.Available, L.T("A new version of Tilawa is available from Microsoft Store."));
                    break;
                default:
                    Diagnostics.Log($"Store update ended in state {result.OverallState}");
                    SetState(UpdateState.Failed, L.T("Update couldn’t be installed. Try updating in Microsoft Store."));
                    break;
            }
        }
        catch (Exception error)
        {
            Diagnostics.Log($"Store update failed: {error.Message}");
            SetState(UpdateState.Failed, L.T("Update couldn’t be installed. Try updating in Microsoft Store."));
        }
    }

    private void RestartToUpdate()
    {
        Services.SaveBeforeExit();
        var reason = Microsoft.Windows.AppLifecycle.AppInstance.Restart("");
        if (reason != AppRestartFailureReason.RestartPending)
        {
            Diagnostics.Log($"AppInstance.Restart returned {reason}");
            SetState(UpdateState.Failed, L.T("Close and reopen Tilawa to finish installing the update."));
        }
    }

    private StoreContext GetStoreContext()
    {
        if (_storeContext != null) return _storeContext;
        var context = StoreContext.GetDefault();
        if (_windowHandle != IntPtr.Zero) InitializeWithWindow.Initialize(context, _windowHandle);
        _storeContext = context;
        return context;
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        var version = typeof(AppUpdater).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Tilawa/{version}");
        return client;
    }

    private static bool TryGetFeedUri(out Uri? uri)
    {
        var raw = new[]
        {
            typeof(AppUpdater).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "UpdateFeedUrl")?.Value,
            Environment.GetEnvironmentVariable("TILAWA_UPDATE_FEED_URL"),
        }.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        uri = ResolveHttpsUri(raw);
        return uri != null;
    }

    private static Uri? ResolveHttpsUri(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        return Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            ? uri
            : null;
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

    private void SetState(UpdateState state, string? message)
    {
        State = state;
        StatusMessage = message;
        Notify();
    }

    private void Notify()
    {
        if (_dispatcher.HasThreadAccess) Changed?.Invoke();
        else _dispatcher.TryEnqueue(() => Changed?.Invoke());
    }
}

/// <summary>The trimmed Release build disables reflection JSON, so the feed shape is source-generated.</summary>
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(AppUpdater.LatestRelease))]
internal sealed partial class UpdatesJson : JsonSerializerContext;
