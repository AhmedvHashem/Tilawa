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
        // Before any text loads. WinUI's own text, such as a switch's On and Off, follows it too.
        L.Start(Services.Preferences.Language);
        // An unpackaged process rejects "" and keeps no override between launches; a packaged
        // one keeps it, so following the system again clears it there.
        if (Services.Preferences.Language is { } language)
            Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = language;
        else if (Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride.Length > 0)
            Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = "";
        // First, so a crash while the library loads is reported too.
        Diagnostics.Apply(Services.Preferences.ShareDiagnostics == true);
        Services.Start(DispatcherQueue.GetForCurrentThread());
        // Before any view exists, so every brush starts in the chosen accent.
        ThemeService.ApplyAccent();
        var window = new MainWindow();
        _window = window;
        // A second launch redirects here (Program.Main), including while closing hid the window.
        var dispatcher = DispatcherQueue.GetForCurrentThread();
        Microsoft.Windows.AppLifecycle.AppInstance.GetCurrent().Activated += (_, _) => dispatcher.Enqueue(window.Reveal);
        window.Activate();
        _ = Services.Catalog.LoadAsync(Services.ShutdownToken);
    }
}
