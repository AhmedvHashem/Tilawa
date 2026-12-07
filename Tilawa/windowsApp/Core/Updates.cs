using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Core;
using Windows.Services.Store;
using WinRT.Interop;

namespace TilawaWindows.Core;

public enum UpdateChannel { None, AppInstaller, Store }

public enum UpdateState { Idle, Checking, UpToDate, Available, Downloading, ReadyToRestart, Failed }

/// <summary>
/// Native MSIX update checks for both direct `.appinstaller` installs and Microsoft Store builds,
/// without requiring the restricted `packageManagement` capability. Unpackaged Debug and portable
/// builds report <see cref="IsAvailable"/> as false and hide update controls.
/// </summary>
public sealed class AppUpdater
{
    private readonly DispatcherQueue _dispatcher;
    private IntPtr _windowHandle;
    private StoreContext? _storeContext;
    private IReadOnlyList<StorePackageUpdate>? _pendingStoreUpdates;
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
    /// Detects the active packaging channel once the main window exists. Must be called on the UI thread.
    /// </summary>
    public void Initialize(IntPtr windowHandle)
    {
        _windowHandle = windowHandle;
        Package? current;
        try
        {
            current = Package.Current;
        }
        catch (Exception)
        {
            // Unpackaged Debug or portable build: no MSIX identity.
            Channel = UpdateChannel.None;
            return;
        }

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

        Channel = current.SignatureKind == PackageSignatureKind.Store
            ? UpdateChannel.Store
            : UpdateChannel.None;
    }

    public void DismissBanner()
    {
        if (_dismissed) return;
        _dismissed = true;
        Notify();
    }

    /// <summary>
    /// Checks the active MSIX channel for updates. Quiet on transient failures during automatic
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
    /// installs, or invokes Microsoft Store's native download/install dialog for Store builds.
    /// </summary>
    public async Task ApplyUpdateAsync()
    {
        if (!IsAvailable) return;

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
