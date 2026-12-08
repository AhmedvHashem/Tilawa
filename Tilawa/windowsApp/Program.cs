using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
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
}
