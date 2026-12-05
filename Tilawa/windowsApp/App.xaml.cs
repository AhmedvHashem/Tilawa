using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using TilawaWindows.Core;
using TilawaWindows.Ui;

namespace TilawaWindows;

public partial class App : Application
{
    private Window? _window;

    public App()
    {
        InitializeComponent();
        // WinUI's own exceptions never reach the AppDomain handler; Sentry sees those two itself.
        UnhandledException += (_, e) => Diagnostics.Crash(e.Exception, "Application.UnhandledException");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Diagnostics.Log($"AppDomain.UnhandledException: {e.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, e) => Diagnostics.Log($"TaskScheduler.UnobservedTaskException: {e.Exception}");
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        // First, so a crash while the library loads is reported too.
        Diagnostics.Apply(Services.Preferences.ShareDiagnostics == true);
        Services.Start(DispatcherQueue.GetForCurrentThread());
        // Before any view exists, so every brush starts in the chosen accent.
        ThemeService.ApplyAccent();
        _window = new MainWindow();
        _window.Activate();
        _ = Services.Catalog.LoadAsync(Services.ShutdownToken);
    }
}
