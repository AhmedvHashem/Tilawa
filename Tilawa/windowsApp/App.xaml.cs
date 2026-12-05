using System;
using System.IO;
using System.Threading;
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
        UnhandledException += (_, e) =>
        {
            // Kept beside the library documents, so a failure in the field can be read back.
            try
            {
                var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tilawa");
                Directory.CreateDirectory(directory);
                var log = Path.Combine(directory, "windows-errors.log");
                File.AppendAllText(log, $"{DateTime.Now:O} {e.Exception}\n\n");
            }
            catch (Exception)
            {
                // Logging must never become the failure.
            }
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Services.Start(DispatcherQueue.GetForCurrentThread());
        // Before any view exists, so every brush starts in the chosen accent.
        ThemeService.ApplyAccent();
        _window = new MainWindow();
        _window.Activate();
        _ = Services.Catalog.LoadAsync(Services.ShutdownToken);
    }
}
