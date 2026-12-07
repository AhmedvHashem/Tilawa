using System.Runtime.InteropServices;
using Tilawa.Linux;

// Gir.Core catches exceptions thrown in GLib callbacks and exits; report them first.
GLib.UnhandledException.SetHandler(error =>
{
    Diagnostics.Crash(error, "GLib.UnhandledException");
    Environment.Exit(1);
});

var arabicFont = Path.Combine(AppContext.BaseDirectory, "fonts", "NotoNaskhArabic-Regular.ttf");
if (AddApplicationFont(IntPtr.Zero, arabicFont) == 0)
    Console.Error.WriteLine("The bundled Arabic font could not be loaded.");

Gio.Module.Initialize();
Adw.Module.Initialize();
Gst.Module.Initialize();
string[]? gstArgs = [];
Gst.Functions.Init(ref gstArgs);
GstPbutils.Module.Initialize();
GstPbutils.Functions.PbUtilsInit();

using var resources = Gio.Resource.Load(Path.Combine(AppContext.BaseDirectory, "tilawa.gresource"));
resources.Register();
var application = Adw.Application.New("com.hashem.Tilawa", Gio.ApplicationFlags.FlagsNone);
MainWindow? window = null;
application.OnActivate += (_, _) =>
{
    window ??= new MainWindow(application);
    window.Present();
    window.AskToShare();
};
application.OnShutdown += (_, _) => window?.Shutdown();
var exitCode = application.RunWithSynchronizationContext(args);
var restart = window?.RestartRequested == true;
if (window != null) await window.DisposeLibraryAsync();
resources.Unregister();
if (restart) Updates.SpawnLatest();
return exitCode;

[DllImport("libfontconfig.so.1", EntryPoint = "FcConfigAppFontAddFile")]
static extern int AddApplicationFont(IntPtr config, [MarshalAs(UnmanagedType.LPUTF8Str)] string file);
