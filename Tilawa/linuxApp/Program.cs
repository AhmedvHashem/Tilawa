using System.Runtime.InteropServices;
using Tilawa.Linux;

// Gir.Core catches exceptions thrown in GLib callbacks and exits; report them first.
GLib.UnhandledException.SetHandler(error =>
{
    Diagnostics.Crash(error, "GLib.UnhandledException");
    Environment.Exit(1);
});

// Keep Kotlin/Native's coroutine pool modest on high-core hosts so idle polling overhead stays low.
SetEnv("KOTLIN_NATIVE_AVAILABLE_PROCESSORS", "2", 0);

var language = PreferencesStore.SavedLanguage;
L.Start(language);
// GTK and libadwaita translate their own text by LANGUAGE, when the runtime has that translation.
if (language != null) SetEnv("LANGUAGE", language, 1);

foreach (var fontFile in new[] { "NotoNaskhArabic-Regular.ttf", "TilawaRuqaaInk-Regular.ttf", "surah-name-v4.ttf" })
{
    var fontPath = Path.Combine(AppContext.BaseDirectory, "fonts", fontFile);
    if (AddApplicationFont(IntPtr.Zero, fontPath) == 0)
        Console.Error.WriteLine($"The bundled font {fontFile} could not be loaded.");
}

Gio.Module.Initialize();
Adw.Module.Initialize();

using var resources = Gio.Resource.Load(Path.Combine(AppContext.BaseDirectory, "tilawa.gresource"));
resources.Register();
var application = Adw.Application.New("com.hashem.Tilawa", Gio.ApplicationFlags.FlagsNone);
MainWindow? window = null;
var gstreamerWarmupScheduled = false;
application.OnActivate += (_, _) =>
{
    if (window == null)
    {
        // GTK sets the default direction from the system language when it starts.
        Gtk.Widget.SetDefaultDirection(L.IsArabic ? Gtk.TextDirection.Rtl : Gtk.TextDirection.Ltr);
        window = new MainWindow(application);
    }
    window.Present();
    window.AskToShare();
    if (!gstreamerWarmupScheduled)
    {
        gstreamerWarmupScheduled = true;
        GLib.Functions.IdleAdd(200, () => { GStreamerRuntime.EnsureInitialized(); return false; });
    }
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

// Environment.SetEnvironmentVariable does not reach native code on Linux.
[DllImport("libc", EntryPoint = "setenv")]
static extern int SetEnv([MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value, int overwrite);

namespace Tilawa.Linux
{
    internal static class GStreamerRuntime
    {
        private static bool initialized;

        public static void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;
            Gst.Module.Initialize();
            string[]? gstArgs = [];
            Gst.Functions.Init(ref gstArgs);
            GstPbutils.Module.Initialize();
            GstPbutils.Functions.PbUtilsInit();
        }
    }
}
