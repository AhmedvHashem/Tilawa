using System;
using System.Collections.Generic;
using System.IO;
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
#if TILAWA_VELOPACK
using Velopack;
using Velopack.Logging;
using Velopack.Sources;
#endif

namespace TilawaWindows.Core;

public enum UpdateChannel { None, AppInstaller, Store, Velopack }

public enum UpdateState { Idle, Checking, UpToDate, Available, Downloading, ReadyToRestart, Failed }

/// <summary>
/// Native Windows updates across all distribution channels:
/// - Velopack (`Tilawa-Setup.exe`) in-app delta downloads and restart,
/// - Direct signed MSIX `.appinstaller` (`Package.Current.CheckUpdateAvailabilityAsync`),
/// - Microsoft Store (`StoreContext`), without declaring the restricted `packageManagement` capability.
/// Unpackaged Debug builds not installed via Velopack stay quiet and hide update controls.
/// </summary>
public sealed class AppUpdater
{
    private readonly DispatcherQueue _dispatcher;
    private IntPtr _windowHandle;
    private StoreContext? _storeContext;
    private IReadOnlyList<StorePackageUpdate>? _pendingStoreUpdates;
#if TILAWA_VELOPACK
    private UpdateManager? _velopackManager;
    private UpdateInfo? _pendingVelopackUpdate;
    private VelopackAsset? _pendingVelopackRestart;
#endif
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
    /// Detects the active packaging or installer channel once the main window exists. Must be called on the UI thread.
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
            // Unpackaged Debug or Velopack install: no MSIX identity.
        }

        if (current != null)
        {
            var version = current.Id.Version;
            CurrentVersion = $"{version.Major}.{version.Minor}.{version.Build}";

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

#if TILAWA_VELOPACK
        if (current == null && TryGetFeedUri(out var feedUri) && feedUri != null)
        {
            try
            {
                var manager = new UpdateManager(
                    new TilawaVelopackSource(feedUri),
                    new UpdateOptions { ExplicitChannel = "win" });
                if (manager.IsInstalled)
                {
                    _velopackManager = manager;
                    CurrentVersion = manager.CurrentVersion?.ToNormalizedString()
                        ?? FormatAssemblyVersion();
                    Channel = UpdateChannel.Velopack;
                    if (manager.UpdatePendingRestart is { } pending)
                    {
                        _pendingVelopackRestart = pending;
                        SetState(UpdateState.ReadyToRestart, L.T("Update installed. Restart Tilawa to finish."));
                    }
                    return;
                }
            }
            catch (Exception error)
            {
                Diagnostics.Log($"Velopack UpdateManager init failed: {error.Message}");
            }
        }
#endif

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
#if TILAWA_VELOPACK
            else if (Channel == UpdateChannel.Velopack && _velopackManager != null)
            {
                if (_velopackManager.UpdatePendingRestart is { } pending)
                {
                    _pendingVelopackRestart = pending;
                    _pendingVelopackUpdate = null;
                    IsMandatory = false;
                    _dismissed = false;
                    SetState(UpdateState.ReadyToRestart, L.T("Update installed. Restart Tilawa to finish."));
                    return;
                }

                var info = await _velopackManager.CheckForUpdatesAsync().WaitAsync(cancellation);
                if (info != null)
                {
                    _pendingVelopackUpdate = info;
                    IsMandatory = false;
                    _dismissed = false;
                    var nextVersion = info.TargetFullRelease.Version.ToNormalizedString();
                    SetState(UpdateState.Available, L.F("Tilawa {0} is available.", nextVersion));
                }
                else
                {
                    _pendingVelopackUpdate = null;
                    IsMandatory = false;
                    SetState(UpdateState.UpToDate, L.T("Tilawa is up to date."));
                }
            }
#endif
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
    /// Applies an available update: downloads delta/full packages and restarts for Velopack installs,
    /// restarts into App Installer's OnLaunch prompt for `.appinstaller` installs, or invokes
    /// Microsoft Store's native download/install dialog for Store builds.
    /// </summary>
    public async Task ApplyUpdateAsync()
    {
        if (!IsAvailable) return;

#if TILAWA_VELOPACK
        if (Channel == UpdateChannel.Velopack && _velopackManager != null)
        {
            if (State == UpdateState.ReadyToRestart && _pendingVelopackRestart != null)
            {
                Services.SaveBeforeExit();
                _velopackManager.ApplyUpdatesAndRestart(_pendingVelopackRestart);
                return;
            }

            if (_pendingVelopackUpdate is not { } update) return;
            SetState(UpdateState.Downloading, L.T("Downloading update…"));
            var lastPercent = -1;
            try
            {
                await _velopackManager.DownloadUpdatesAsync(
                    update,
                    percent =>
                    {
                        var clamped = Math.Clamp(percent, 0, 100);
                        if (clamped == lastPercent) return;
                        lastPercent = clamped;
                        var text = clamped > 0 ? L.F("Downloading update… {0}%", clamped) : L.T("Downloading update…");
                        SetState(UpdateState.Downloading, text);
                    },
                    Services.ShutdownToken);
                _pendingVelopackRestart = update.TargetFullRelease;
                _pendingVelopackUpdate = null;
                _dismissed = false;
                SetState(UpdateState.ReadyToRestart, L.T("Update installed. Restart Tilawa to finish."));
            }
            catch (OperationCanceledException)
            {
                SetState(UpdateState.Idle, null);
            }
            catch (Exception error)
            {
                Diagnostics.Log($"Velopack update download failed: {error.Message}");
                SetState(UpdateState.Failed, L.T("Update couldn’t be installed. Try again later."));
            }
            return;
        }
#endif

        if (Channel == UpdateChannel.AppInstaller || State == UpdateState.ReadyToRestart)
        {
            RestartToUpdate();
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

#if TILAWA_VELOPACK
    private static string? FormatAssemblyVersion()
    {
        if (typeof(AppUpdater).Assembly.GetName().Version is not { } version) return null;
        return $"{version.Major}.{version.Minor}.{Math.Max(version.Build, 0)}";
    }

    private static bool TryGetFeedUri(out Uri? uri)
    {
        var raw = new[]
        {
            Environment.GetEnvironmentVariable("TILAWA_UPDATE_FEED_URL"),
            typeof(AppUpdater).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "UpdateFeedUrl")?.Value,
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
#endif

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

#if TILAWA_VELOPACK
/// <summary>
/// Reads Tilawa's GitHub Pages Velopack feed (`releases.win.json`) and downloads `.nupkg` assets
/// from their verified HTTPS GitHub Releases URLs, avoiding GitHub API rate limits while letting
/// Velopack verify SHA-256/SHA-1 checksums and apply binary deltas.
/// </summary>
internal sealed class TilawaVelopackSource : IUpdateSource
{
    private static readonly HttpClient Http = CreateHttpClient();

    private readonly Uri _feedUri;
    private readonly Dictionary<string, Uri> _assetUrls = new(StringComparer.OrdinalIgnoreCase);

    public TilawaVelopackSource(Uri feedUri)
    {
        _feedUri = feedUri;
    }

    public async Task<VelopackAssetFeed> GetReleaseFeed(
        IVelopackLogger logger,
        string? appId,
        string channel,
        Guid? stagingId = null,
        VelopackAsset? latestLocalRelease = null)
    {
        using var response = await Http.GetAsync(_feedUri, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync();

        var parsed = VelopackAssetFeed.FromJson(json);
        var urlFeed = JsonSerializer.Deserialize(json, VelopackFeedJson.Default.UrlFeed);

        _assetUrls.Clear();
        var baseUri = new Uri(_feedUri, ".");
        if (urlFeed?.Assets != null)
        {
            foreach (var entry in urlFeed.Assets)
            {
                if (string.IsNullOrWhiteSpace(entry.FileName)) continue;
                var resolved = ResolveDownloadUri(entry.DownloadUrl, entry.FileName, baseUri);
                if (resolved != null) _assetUrls[entry.FileName] = resolved;
            }
        }

        var validAssets = new List<VelopackAsset>();
        foreach (var asset in parsed.Assets)
        {
            if (string.IsNullOrWhiteSpace(asset.FileName)) continue;
            if (!_assetUrls.ContainsKey(asset.FileName))
            {
                var fallback = ResolveDownloadUri(null, asset.FileName, baseUri);
                if (fallback == null) continue;
                _assetUrls[asset.FileName] = fallback;
            }
            validAssets.Add(asset);
        }

        return new VelopackAssetFeed { Assets = validAssets.ToArray() };
    }

    public async Task DownloadReleaseEntry(
        IVelopackLogger logger,
        VelopackAsset releaseEntry,
        string localFile,
        Action<int> progress,
        CancellationToken cancelToken = default)
    {
        if (!_assetUrls.TryGetValue(releaseEntry.FileName, out var downloadUri))
        {
            var baseUri = new Uri(_feedUri, ".");
            downloadUri = ResolveDownloadUri(null, releaseEntry.FileName, baseUri)
                ?? throw new InvalidOperationException($"No HTTPS download URL for {releaseEntry.FileName}.");
        }

        using var response = await Http.GetAsync(downloadUri, HttpCompletionOption.ResponseHeadersRead, cancelToken);
        response.EnsureSuccessStatusCode();

        var totalBytes = response.Content.Headers.ContentLength ?? releaseEntry.Size;
        await using var source = await response.Content.ReadAsStreamAsync(cancelToken);
        await using var destination = new FileStream(localFile, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

        var buffer = new byte[81920];
        long downloaded = 0;
        var lastPercent = -1;
        progress(0);

        while (true)
        {
            var read = await source.ReadAsync(buffer, cancelToken);
            if (read == 0) break;
            await destination.WriteAsync(buffer.AsMemory(0, read), cancelToken);
            downloaded += read;
            if (totalBytes > 0)
            {
                var percent = (int)Math.Clamp(downloaded * 100 / totalBytes, 0, 100);
                if (percent != lastPercent)
                {
                    lastPercent = percent;
                    progress(percent);
                }
            }
        }

        progress(100);
    }

    private static Uri? ResolveDownloadUri(string? rawUrl, string fileName, Uri baseUri)
    {
        if (!string.IsNullOrWhiteSpace(rawUrl))
        {
            return Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var absolute) && absolute.Scheme == Uri.UriSchemeHttps
                ? absolute
                : null;
        }
        return Uri.TryCreate(baseUri, Uri.EscapeDataString(fileName), out var relative) && relative.Scheme == Uri.UriSchemeHttps
            ? relative
            : null;
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        var version = typeof(AppUpdater).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Tilawa/{version}");
        return client;
    }

    internal sealed record UrlFeed(
        [property: JsonPropertyName("Assets")] UrlFeedAsset[]? Assets);

    internal sealed record UrlFeedAsset(
        [property: JsonPropertyName("FileName")] string? FileName,
        [property: JsonPropertyName("DownloadUrl")] string? DownloadUrl);
}

/// <summary>The trimmed Release build disables reflection JSON, so feed URLs are source-generated.</summary>
[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(TilawaVelopackSource.UrlFeed))]
internal sealed partial class VelopackFeedJson : JsonSerializerContext;
#endif
