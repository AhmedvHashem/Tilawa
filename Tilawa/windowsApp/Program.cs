using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
#if TILAWA_VELOPACK
using Velopack;
#endif

namespace TilawaWindows;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
#if TILAWA_VELOPACK
        // Must run first so Velopack install/update/uninstall fast hooks exit cleanly before WinUI starts.
        VelopackApp.Build()
            .SetAppUserModelId("com.hashem.Tilawa")
            .Run();
#endif
        XamlCheckProcessRequirements();
        WinRT.ComWrappersSupport.InitializeComWrappers();
        // One instance: a second launch hands its activation to the first, which shows its window.
        var main = AppInstance.FindOrRegisterForKey("main");
        if (!main.IsCurrent)
        {
            // This process was launched by the user, so it may let the first one take the foreground.
            AllowSetForegroundWindow(main.ProcessId);
            var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
            // Off the STA thread, as the Windows App SDK requires; the STA wait pumps COM meanwhile.
            Task.Run(() => main.RedirectActivationToAsync(activation).AsTask()).Wait();
            return;
        }
        Application.Start(p =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            new App();
        });
    }

    [DllImport("Microsoft.ui.xaml.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern void XamlCheckProcessRequirements();

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(uint processId);
}
