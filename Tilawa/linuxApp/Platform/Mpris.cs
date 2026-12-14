using Gio.Internal;
using System.Runtime.InteropServices;
using GLib;
using Action = System.Action;

namespace Tilawa.Linux;

internal sealed class Mpris : IDisposable
{
    internal const string BusName = "org.mpris.MediaPlayer2.com.hashem.Tilawa";
    internal const string ObjectPath = "/org/mpris/MediaPlayer2";
    internal const string Player = "org.mpris.MediaPlayer2.Player";
    private const string Root = "org.mpris.MediaPlayer2";
    private const string Properties = "org.freedesktop.DBus.Properties";

    private readonly NowPlaying nowPlaying;
    private readonly Action raise;
    private readonly Action quit;
    private readonly Gio.DBusConnection connection;
    // Gir.Core 0.8.1's vtable delegates use SafeHandle parameters, which cannot
    // be marshalled from native callbacks. Keep the rest of the API in Gio.
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void MethodHandler(IntPtr connection, IntPtr sender, IntPtr path, IntPtr name, IntPtr method,
        IntPtr arguments, IntPtr invocation, IntPtr data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr GetHandler(IntPtr connection, IntPtr sender, IntPtr path, IntPtr name, IntPtr property,
        IntPtr error, IntPtr data);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private delegate bool SetHandler(IntPtr connection, IntPtr sender, IntPtr path, IntPtr name, IntPtr property,
        IntPtr value, IntPtr error, IntPtr data);

    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct VTable
    {
        public IntPtr Method;
        public IntPtr Get;
        public IntPtr Set;
        public fixed long Padding[8];
    }

    [DllImport("libgio-2.0.so.0", EntryPoint = "g_dbus_connection_register_object")]
    private static extern uint RegisterObject(IntPtr connection, [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        IntPtr info, in VTable vtable, IntPtr data, IntPtr destroy, out IntPtr error);

    private readonly MethodHandler method;
    private readonly GetHandler getter;
    private readonly SetHandler setter;
    private readonly Action refreshArtwork;
    private uint rootId;
    private uint playerId;
    private uint ownerId;
    private bool disposed;
    private bool hasPublished;
    private string lastStatus = "";
    private Guid? lastId;
    private long lastDuration;
    private uint lastAccentRgb;
    private string? lastArtUri;
    private (int ChapterId, uint AccentRgb)? cachedArtKey;
    private string? cachedArtUri;
    private double lastVolume;
    private bool lastCanNext;
    private bool lastCanPrevious;
    private bool lastCanPlay;
    private bool lastCanPause;
    private bool lastCanSeek;

    private Mpris(NowPlaying nowPlaying, Action raise, Action quit)
    {
        this.nowPlaying = nowPlaying;
        this.raise = raise;
        this.quit = quit;
        refreshArtwork = () => { if (!disposed) RefreshArtwork(); };
        connection = Gio.Functions.BusGetSync(Gio.BusType.Session, null);
        method = MethodCall;
        getter = GetProperty;
        setter = SetProperty;
        try
        {
            using var node = Gio.DBusNodeInfo.NewForXml(InterfaceXml);
            var vtable = new VTable
            {
                Method = Marshal.GetFunctionPointerForDelegate(method),
                Get = Marshal.GetFunctionPointerForDelegate(getter),
                Set = Marshal.GetFunctionPointerForDelegate(setter)
            };
            rootId = Register(node, Root, vtable);
            playerId = Register(node, Player, vtable);
            ownerId = Gio.Functions.BusOwnNameOnConnection(connection, BusName, Gio.BusNameOwnerFlags.None, null, null);
            nowPlaying.Changed += Publish;
            nowPlaying.ClockChanged += Publish;
            nowPlaying.Seeked += Seeked;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public static Mpris? Connect(NowPlaying nowPlaying, Action raise, Action quit)
    {
        try { return new Mpris(nowPlaying, raise, quit); }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Desktop media controls could not be registered: {error.Message}");
            return null;
        }
    }

    private uint Register(Gio.DBusNodeInfo node, string name, VTable vtable)
    {
        using var info = node.LookupInterface(name) ?? throw new InvalidOperationException($"Missing D-Bus interface {name}");
        var id = RegisterObject(connection.Handle.DangerousGetHandle(), ObjectPath, info.Handle.DangerousGetHandle(), in vtable,
            IntPtr.Zero, IntPtr.Zero, out var error);
        if (id == 0)
        {
            using var failure = new Error(new GLib.Internal.ErrorOwnedHandle(error));
            throw new InvalidOperationException(failure.Message);
        }
        return id;
    }

    private void MethodCall(IntPtr connection, IntPtr sender, IntPtr path, IntPtr name, IntPtr methodName,
        IntPtr arguments, IntPtr invocation, IntPtr userData)
    {
        try
        {
            using var parameters = new Variant(GLib.Internal.VariantOwnedHandle.FromUnowned(arguments));
            switch (Marshal.PtrToStringUTF8(methodName))
            {
                case "Raise": raise(); break;
                case "Quit": quit(); break;
                case "Play": nowPlaying.Play(); break;
                case "Pause": nowPlaying.Pause(); break;
                case "PlayPause": nowPlaying.Toggle(); break;
                case "Stop": nowPlaying.Stop(); break;
                // Next and Previous move by surah, as the bar's buttons do.
                case "Next": nowPlaying.NextSurah(); break;
                case "Previous": nowPlaying.PreviousSurah(); break;
                case "Seek":
                    if (!nowPlaying.Player.CanSeek) break;
                    using (var offset = parameters.GetChildValue(0))
                    {
                        var seek = nowPlaying.Player.Position + offset.GetInt64() / 1000;
                        if (seek > nowPlaying.Player.Duration) nowPlaying.NextSurah();
                        else nowPlaying.Player.Seek(seek);
                    }
                    break;
                case "SetPosition":
                    using (var trackId = parameters.GetChildValue(0))
                    using (var position = parameters.GetChildValue(1))
                    {
                        var target = position.GetInt64() / 1000;
                        if (trackId.GetString(out _) == TrackPath && target >= 0 && target < nowPlaying.Player.Duration)
                            nowPlaying.Player.Seek(target);
                    }
                    break;
                default:
                    ReturnError(invocation, "org.freedesktop.DBus.Error.NotSupported", "Use Tilawa to select a recording from the catalog.");
                    return;
            }
            DBusMethodInvocation.ReturnValue(invocation, GLib.Internal.VariantUnownedHandle.NullHandle);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            ReturnError(invocation, "org.freedesktop.DBus.Error.Failed", "The player command could not be completed.");
        }
    }

    private static void ReturnError(IntPtr invocation, string code, string message)
    {
        using var nativeCode = GLib.Internal.NonNullableUtf8StringOwnedHandle.Create(code);
        using var nativeMessage = GLib.Internal.NonNullableUtf8StringOwnedHandle.Create(message);
        DBusMethodInvocation.ReturnDbusError(invocation, nativeCode, nativeMessage);
    }

    private IntPtr GetProperty(IntPtr connection, IntPtr sender, IntPtr path, IntPtr name, IntPtr property, IntPtr error, IntPtr userData)
    {
        try
        {
            var key = Marshal.PtrToStringUTF8(property) ?? "";
            using var value = Marshal.PtrToStringUTF8(name) == Root ? RootProperty(key) : PlayerProperty(key);
            if (value == null) return IntPtr.Zero;
            using var owned = GLib.Internal.Variant.Ref(value.Handle);
            var handle = owned.DangerousGetHandle();
            owned.SetHandleAsInvalid();
            return handle;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return IntPtr.Zero;
        }
    }

    private bool SetProperty(IntPtr connection, IntPtr sender, IntPtr path, IntPtr name, IntPtr property,
        IntPtr value, IntPtr error, IntPtr userData)
    {
        try
        {
            using var input = new Variant(GLib.Internal.VariantOwnedHandle.FromUnowned(value));
            switch (Marshal.PtrToStringUTF8(property))
            {
                case "Volume" when double.IsFinite(input.GetDouble()): nowPlaying.Player.Volume = input.GetDouble(); return true;
                case "Rate" when input.GetDouble() == 1: return true;
                case "Rate" when input.GetDouble() == 0: nowPlaying.Pause(); return true;
                default: return false;
            }
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine(exception);
            return false;
        }
    }

    private static Variant? RootProperty(string property) => property switch
    {
        "CanQuit" or "CanRaise" => Variant.NewBoolean(true),
        "HasTrackList" => Variant.NewBoolean(false),
        "Identity" => Variant.NewString("Tilawa"),
        "DesktopEntry" => Variant.NewString("com.hashem.Tilawa"),
        "SupportedUriSchemes" or "SupportedMimeTypes" => Variant.NewStrv([]),
        _ => null
    };

    private string TrackPath => nowPlaying.Current is { } entry ? ObjectPath + "/track/" + entry.Id.ToString("N")
        : "/org/mpris/MediaPlayer2/TrackList/NoTrack";
    private string PlayStatus => nowPlaying.Player.State switch
    {
        PlaybackState.Playing => "Playing",
        PlaybackState.Preparing or PlaybackState.Buffering or PlaybackState.Paused or PlaybackState.Interrupted => "Paused",
        _ => "Stopped"
    };

    private Variant? PlayerProperty(string property) => property switch
    {
        "PlaybackStatus" => Variant.NewString(PlayStatus),
        "Rate" or "MinimumRate" or "MaximumRate" => Variant.NewDouble(1),
        "Metadata" => Metadata(),
        "Volume" => Variant.NewDouble(nowPlaying.Player.Volume),
        "Position" => Variant.NewInt64(nowPlaying.Player.Position * 1000),
        "CanGoNext" => Variant.NewBoolean(nowPlaying.CanNextSurah),
        "CanGoPrevious" => Variant.NewBoolean(nowPlaying.CanPreviousSurah),
        "CanPlay" => Variant.NewBoolean(nowPlaying.CanPlay && (nowPlaying.Player.State != PlaybackState.Failed || nowPlaying.Player.Retryable)),
        "CanPause" => Variant.NewBoolean(nowPlaying.Current != null),
        "CanSeek" => Variant.NewBoolean(nowPlaying.Player.CanSeek),
        "CanControl" => Variant.NewBoolean(true),
        _ => null
    };

    private Variant Metadata()
    {
        using var type = VariantType.New("a{sv}");
        using var builder = VariantBuilder.New(type);
        Add(builder, "mpris:trackid", Variant.NewObjectPath(TrackPath));
        if (nowPlaying.Current is { Item: var track })
        {
            Add(builder, "xesam:title", Variant.NewString(track.Chapter.DisplayName));
            Add(builder, "xesam:artist", Variant.NewStrv([track.Reciter.DisplayName]));
            Add(builder, "xesam:album", Variant.NewString($"{track.Edition.DisplayRiwayah} · {track.Edition.RecordingName}"));
            Add(builder, "xesam:trackNumber", Variant.NewInt32(track.Chapter.Id));
            if (CurrentArtUri(track.Chapter.Id) is { } artUrl)
                Add(builder, "mpris:artUrl", Variant.NewString(artUrl));
            if (nowPlaying.Player.Duration > 0) Add(builder, "mpris:length", Variant.NewInt64(nowPlaying.Player.Duration * 1000));
        }
        return builder.End();
    }

    private string? CurrentArtUri(int chapterId)
    {
        var accentRgb = SurahArtwork.ActiveAccentRgb;
        var key = (chapterId, accentRgb);
        if (cachedArtKey == key && cachedArtUri != null) return cachedArtUri;
        var uri = SurahArtwork.TryArtworkUri(chapterId, refreshArtwork);
        if (uri != null)
        {
            cachedArtKey = key;
            cachedArtUri = uri;
        }
        return uri;
    }

    private static void Add(VariantBuilder builder, string property, Variant value)
    {
        using (value)
        using (var key = Variant.NewString(property))
        using (var inner = Variant.NewVariant(value))
        using (var entry = Variant.NewDictEntry(key, inner))
            builder.AddValue(entry);
    }

    public void RefreshArtwork() => Publish();

    private void Publish()
    {
        if (disposed) return;
        var status = PlayStatus;
        var id = nowPlaying.Current?.Id;
        var duration = nowPlaying.Player.Duration;
        var accentRgb = SurahArtwork.ActiveAccentRgb;
        var artUri = nowPlaying.Current is { Item: var track } ? CurrentArtUri(track.Chapter.Id) : null;
        var volume = nowPlaying.Player.Volume;
        var canNext = nowPlaying.CanNextSurah;
        var canPrevious = nowPlaying.CanPreviousSurah;
        var canPlay = nowPlaying.CanPlay && (nowPlaying.Player.State != PlaybackState.Failed || nowPlaying.Player.Retryable);
        var canPause = nowPlaying.Current != null;
        var canSeek = nowPlaying.Player.CanSeek;

        var statusChanged = !hasPublished || status != lastStatus;
        var idChanged = id != lastId;
        var durationChanged = duration != lastDuration && (lastDuration <= 0 || duration <= 0 || Math.Abs(duration - lastDuration) >= 1000);
        var metadataChanged = !hasPublished || idChanged || durationChanged || accentRgb != lastAccentRgb || artUri != lastArtUri;
        var volumeChanged = !hasPublished || volume != lastVolume;
        var canNextChanged = !hasPublished || canNext != lastCanNext;
        var canPreviousChanged = !hasPublished || canPrevious != lastCanPrevious;
        var canPlayChanged = !hasPublished || canPlay != lastCanPlay;
        var canPauseChanged = !hasPublished || canPause != lastCanPause;
        var canSeekChanged = !hasPublished || canSeek != lastCanSeek;

        if (!statusChanged && !metadataChanged && !volumeChanged && !canNextChanged && !canPreviousChanged
            && !canPlayChanged && !canPauseChanged && !canSeekChanged)
            return;

        hasPublished = true;
        lastStatus = status;
        lastId = id;
        if (idChanged || durationChanged) lastDuration = duration;
        lastAccentRgb = accentRgb;
        lastArtUri = artUri;
        lastVolume = volume;
        lastCanNext = canNext;
        lastCanPrevious = canPrevious;
        lastCanPlay = canPlay;
        lastCanPause = canPause;
        lastCanSeek = canSeek;

        using var type = VariantType.New("a{sv}");
        using var builder = VariantBuilder.New(type);
        Changed("PlaybackStatus", statusChanged);
        Changed("Metadata", metadataChanged);
        Changed("Volume", volumeChanged);
        Changed("CanGoNext", canNextChanged);
        Changed("CanGoPrevious", canPreviousChanged);
        Changed("CanPlay", canPlayChanged);
        Changed("CanPause", canPauseChanged);
        Changed("CanSeek", canSeekChanged);

        using var values = builder.End();
        using var @interface = Variant.NewString(Player);
        using var invalidated = Variant.NewStrv([]);
        using var args = Variant.NewTuple([@interface, values, invalidated]);
        Emit(Properties, "PropertiesChanged", args);

        void Changed(string property, bool changed)
        {
            if (changed && PlayerProperty(property) is { } value) Add(builder, property, value);
        }
    }

    private void Seeked(long position)
    {
        using var value = Variant.NewInt64(position * 1000);
        using var args = Variant.NewTuple([value]);
        Emit(Player, "Seeked", args);
    }

    private void Emit(string name, string signal, Variant args)
    {
        try { connection.EmitSignal(null, ObjectPath, name, signal, args); }
        catch (Exception error) { Console.Error.WriteLine(error.Message); }
    }

    public void Dispose()
    {
        disposed = true;
        nowPlaying.Changed -= Publish;
        nowPlaying.ClockChanged -= Publish;
        nowPlaying.Seeked -= Seeked;
        if (ownerId != 0) Gio.Functions.BusUnownName(ownerId);
        if (playerId != 0) connection.UnregisterObject(playerId);
        if (rootId != 0) connection.UnregisterObject(rootId);
    }

    private const string InterfaceXml = """
        <node>
          <interface name="org.mpris.MediaPlayer2">
            <method name="Raise"/>
            <method name="Quit"/>
            <property name="CanQuit" type="b" access="read"/>
            <property name="CanRaise" type="b" access="read"/>
            <property name="HasTrackList" type="b" access="read"/>
            <property name="Identity" type="s" access="read"/>
            <property name="DesktopEntry" type="s" access="read"/>
            <property name="SupportedUriSchemes" type="as" access="read"/>
            <property name="SupportedMimeTypes" type="as" access="read"/>
          </interface>
          <interface name="org.mpris.MediaPlayer2.Player">
            <method name="Next"/>
            <method name="Previous"/>
            <method name="Pause"/>
            <method name="PlayPause"/>
            <method name="Stop"/>
            <method name="Play"/>
            <method name="Seek"><arg name="Offset" type="x" direction="in"/></method>
            <method name="SetPosition"><arg name="TrackId" type="o" direction="in"/><arg name="Position" type="x" direction="in"/></method>
            <method name="OpenUri"><arg name="Uri" type="s" direction="in"/></method>
            <signal name="Seeked"><arg name="Position" type="x"/></signal>
            <property name="PlaybackStatus" type="s" access="read"/>
            <property name="Rate" type="d" access="readwrite"/>
            <property name="Metadata" type="a{sv}" access="read"/>
            <property name="Volume" type="d" access="readwrite"/>
            <property name="Position" type="x" access="read"><annotation name="org.freedesktop.DBus.Property.EmitsChangedSignal" value="false"/></property>
            <property name="MinimumRate" type="d" access="read"/>
            <property name="MaximumRate" type="d" access="read"/>
            <property name="CanGoNext" type="b" access="read"/>
            <property name="CanGoPrevious" type="b" access="read"/>
            <property name="CanPlay" type="b" access="read"/>
            <property name="CanPause" type="b" access="read"/>
            <property name="CanSeek" type="b" access="read"/>
            <property name="CanControl" type="b" access="read"/>
          </interface>
        </node>
        """;
}
