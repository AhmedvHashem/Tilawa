using System.Runtime.InteropServices;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using WinRT;

namespace WinCapture;

internal static class Program
{
    private static readonly Guid IidDxgiDevice = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
    private static readonly Guid IidGraphicsCaptureItemInterop = new("3628e81b-3cac-4c60-b7f4-23ce0e0c3356");
    private static readonly Guid IidGraphicsCaptureItem = new("79c3f95b-31f7-4ec2-a464-632ef5d30760");

    public static async Task<int> Main(string[] args)
    {
        nint hwnd = 0;
        string? outApp = null;
        string? outFull = null;
        var minSpread = 8;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--hwnd" when i + 1 < args.Length:
                    hwnd = (nint)long.Parse(args[++i]);
                    break;
                case "--out-app" when i + 1 < args.Length:
                    outApp = args[++i];
                    break;
                case "--out-full" when i + 1 < args.Length:
                    outFull = args[++i];
                    break;
                case "--min-spread" when i + 1 < args.Length:
                    minSpread = int.Parse(args[++i]);
                    break;
            }
        }

        if (hwnd == 0 || string.IsNullOrWhiteSpace(outApp))
        {
            Console.Error.WriteLine("Usage: WinCapture --hwnd <handle> --out-app <path> [--out-full <path>] [--min-spread <n>]");
            return 2;
        }

        SetProcessDpiAwarenessContext((nint)(-4));
        WakeAndRaise(hwnd);
        Thread.Sleep(500);

        using var d3dDevice = CreateDirect3DDevice();

        var windowItem = CreateItemForWindow(hwnd);
        using var windowBitmap = await CaptureItemAsync(d3dDevice, windowItem);
        var crop = ComputeExtendedFrameCrop(hwnd, windowBitmap.PixelWidth, windowBitmap.PixelHeight);

        var (minV, maxV, spread, nonDarkSamples) = MeasureClientInterior(windowBitmap, crop);
        Console.WriteLine($"Captured {crop.Width}x{crop.Height} client interior stats: min={minV} max={maxV} spread={spread} nonDark={nonDarkSamples}/256");
        if (spread < minSpread || nonDarkSamples == 0)
        {
            Console.Error.WriteLine($"Window client area looks flat/blank (min={minV} max={maxV} spread={spread} nonDark={nonDarkSamples}).");
            return 3;
        }

        if (!string.IsNullOrWhiteSpace(outFull))
        {
            var monitor = MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
            var monitorItem = CreateItemForMonitor(monitor);
            using var monitorBitmap = await CaptureItemAsync(d3dDevice, monitorItem);
            await SavePngAsync(monitorBitmap, outFull, null);
        }

        await SavePngAsync(windowBitmap, outApp, crop);
        return 0;
    }

    private static void WakeAndRaise(nint hwnd)
    {
        SetThreadExecutionState(0x80000003u); // ES_CONTINUOUS | ES_DISPLAY_REQUIRED | ES_SYSTEM_REQUIRED
        var input = new INPUT { Type = 0, Mouse = new MOUSEINPUT { Flags = 0x0001 } };
        _ = SendInput(1, [input], Marshal.SizeOf<INPUT>());

        if (IsIconic(hwnd)) ShowWindow(hwnd, 9); // SW_RESTORE
        SetWindowPos(hwnd, (nint)(-1), 0, 0, 0, 0, 0x0043); // TOPMOST
        SetWindowPos(hwnd, (nint)(-2), 0, 0, 0, 0, 0x0043); // NOTOPMOST
        SetForegroundWindow(hwnd);
    }

    private static IDirect3DDevice CreateDirect3DDevice()
    {
        var flags = 0x20u; // D3D11_CREATE_DEVICE_BGRA_SUPPORT
        var hr = D3D11CreateDevice(0, 1 /* HARDWARE */, 0, flags, 0, 0, 7, out var d3d, out _, out _);
        if (hr < 0) hr = D3D11CreateDevice(0, 5 /* WARP */, 0, flags, 0, 0, 7, out d3d, out _, out _);
        Marshal.ThrowExceptionForHR(hr);

        try
        {
            var dxgiGuid = IidDxgiDevice;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(d3d, in dxgiGuid, out var dxgi));
            try
            {
                Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out var winrtDevice));
                try
                {
                    return MarshalInterface<IDirect3DDevice>.FromAbi(winrtDevice);
                }
                finally
                {
                    Marshal.Release(winrtDevice);
                }
            }
            finally
            {
                Marshal.Release(dxgi);
            }
        }
        finally
        {
            Marshal.Release(d3d);
        }
    }

    private static unsafe GraphicsCaptureItem CreateItemForWindow(nint hwnd)
    {
        var factory = GetCaptureInteropFactory();
        try
        {
            var itemGuid = IidGraphicsCaptureItem;
            var vtable = *(nint**)factory;
            var createForWindow = (delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)vtable[3];
            nint itemAbi = 0;
            Marshal.ThrowExceptionForHR(createForWindow(factory, hwnd, &itemGuid, &itemAbi));
            try
            {
                return GraphicsCaptureItem.FromAbi(itemAbi);
            }
            finally
            {
                if (itemAbi != 0) Marshal.Release(itemAbi);
            }
        }
        finally
        {
            Marshal.Release(factory);
        }
    }

    private static unsafe GraphicsCaptureItem CreateItemForMonitor(nint monitor)
    {
        var factory = GetCaptureInteropFactory();
        try
        {
            var itemGuid = IidGraphicsCaptureItem;
            var vtable = *(nint**)factory;
            var createForMonitor = (delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)vtable[4];
            nint itemAbi = 0;
            Marshal.ThrowExceptionForHR(createForMonitor(factory, monitor, &itemGuid, &itemAbi));
            try
            {
                return GraphicsCaptureItem.FromAbi(itemAbi);
            }
            finally
            {
                if (itemAbi != 0) Marshal.Release(itemAbi);
            }
        }
        finally
        {
            Marshal.Release(factory);
        }
    }

    private static nint GetCaptureInteropFactory()
    {
        const string className = "Windows.Graphics.Capture.GraphicsCaptureItem";
        Marshal.ThrowExceptionForHR(WindowsCreateString(className, className.Length, out var hString));
        try
        {
            var iid = IidGraphicsCaptureItemInterop;
            Marshal.ThrowExceptionForHR(RoGetActivationFactory(hString, ref iid, out var factory));
            return factory;
        }
        finally
        {
            _ = WindowsDeleteString(hString);
        }
    }

    private static async Task<SoftwareBitmap> CaptureItemAsync(IDirect3DDevice device, GraphicsCaptureItem item)
    {
        using var frameReady = new ManualResetEventSlim(false);
        Direct3D11CaptureFrame? captured = null;

        using var pool = Direct3D11CaptureFramePool.CreateFreeThreaded(
            device,
            DirectXPixelFormat.B8G8R8A8UIntNormalized,
            1,
            item.Size);
        pool.FrameArrived += (sender, _) =>
        {
            var frame = sender.TryGetNextFrame();
            if (frame == null) return;
            if (Interlocked.CompareExchange(ref captured, frame, null) != null)
            {
                frame.Dispose();
                return;
            }
            frameReady.Set();
        };

        using var session = pool.CreateCaptureSession(item);
        try { session.IsCursorCaptureEnabled = false; } catch { }
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348))
        {
            try { session.IsBorderRequired = false; } catch { }
        }
        session.StartCapture();

        if (!frameReady.Wait(TimeSpan.FromSeconds(5)) || captured == null)
            throw new TimeoutException("Windows Graphics Capture timed out waiting for a rendered frame.");

        using (captured)
        {
            return await SoftwareBitmap.CreateCopyFromSurfaceAsync(captured.Surface, BitmapAlphaMode.Ignore);
        }
    }

    private static BitmapBounds ComputeExtendedFrameCrop(nint hwnd, int bitmapW, int bitmapH)
    {
        if (!GetWindowRect(hwnd, out var windowRect) ||
            DwmGetWindowAttribute(hwnd, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out var extRect, Marshal.SizeOf<RECT>()) != 0)
        {
            return new BitmapBounds { X = 0, Y = 0, Width = (uint)bitmapW, Height = (uint)bitmapH };
        }

        var left = Math.Clamp(extRect.Left - windowRect.Left, 0, Math.Max(0, bitmapW - 1));
        var top = Math.Clamp(extRect.Top - windowRect.Top, 0, Math.Max(0, bitmapH - 1));
        var width = Math.Clamp(extRect.Right - extRect.Left, 1, bitmapW - left);
        var height = Math.Clamp(extRect.Bottom - extRect.Top, 1, bitmapH - top);
        return new BitmapBounds { X = (uint)left, Y = (uint)top, Width = (uint)width, Height = (uint)height };
    }

    private static unsafe (int Min, int Max, int Spread, int NonDark) MeasureClientInterior(SoftwareBitmap bitmap, BitmapBounds crop)
    {
        using var buffer = bitmap.LockBuffer(BitmapBufferAccessMode.Read);
        using var reference = buffer.CreateReference();
        var memAccess = reference.As<IMemoryBufferByteAccess>();
        memAccess.GetBuffer(out var dataPtr, out _);
        var desc = buffer.GetPlaneDescription(0);

        var minVal = 255;
        var maxVal = 0;
        var nonDark = 0;

        for (var yi = 0; yi < 16; yi++)
        {
            var y = (int)(crop.Y + crop.Height * (0.14 + 0.72 * yi / 15.0));
            y = Math.Clamp(y, 0, bitmap.PixelHeight - 1);
            for (var xi = 0; xi < 16; xi++)
            {
                var x = (int)(crop.X + crop.Width * (0.08 + 0.84 * xi / 15.0));
                x = Math.Clamp(x, 0, bitmap.PixelWidth - 1);
                var offset = desc.StartIndex + y * desc.Stride + x * 4;
                var b = dataPtr[offset];
                var g = dataPtr[offset + 1];
                var r = dataPtr[offset + 2];
                var peak = Math.Max(r, Math.Max(g, b));
                if (peak < minVal) minVal = peak;
                if (peak > maxVal) maxVal = peak;
                if (peak > 12) nonDark++;
            }
        }

        return (minVal, maxVal, maxVal - minVal, nonDark);
    }

    private static async Task SavePngAsync(SoftwareBitmap bitmap, string path, BitmapBounds? crop)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var stream = File.Open(path, FileMode.Create, FileAccess.ReadWrite);
        using IRandomAccessStream ras = stream.AsRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, ras);
        encoder.SetSoftwareBitmap(bitmap);
        if (crop is { } bounds &&
            (bounds.X != 0 || bounds.Y != 0 || bounds.Width != bitmap.PixelWidth || bounds.Height != bitmap.PixelHeight))
        {
            encoder.BitmapTransform.Bounds = bounds;
        }
        await encoder.FlushAsync();
    }

    [ComImport]
    [Guid("5b0d3235-4dba-4d44-865e-8f1d0e4fd04d")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private unsafe interface IMemoryBufferByteAccess
    {
        void GetBuffer(out byte* value, out uint capacity);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint Type; public MOUSEINPUT Mouse; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int X, Y;
        public uint MouseData, Flags, Time;
        public nint ExtraInfo;
    }

    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(nint context);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int cmd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int attr, out RECT rect, int size);
    [DllImport("d3d11.dll")] private static extern int D3D11CreateDevice(nint adapter, int driverType, nint software, uint flags, nint featureLevels, uint featureLevelsCount, uint sdkVersion, out nint device, out int featureLevel, out nint context);
    [DllImport("d3d11.dll")] private static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgiDevice, out nint graphicsDevice);
    [DllImport("api-ms-win-core-winrt-l1-1-0.dll")] private static extern int RoGetActivationFactory(nint activatableClassId, ref Guid iid, out nint factory);
    [DllImport("api-ms-win-core-winrt-string-l1-1-0.dll", CharSet = CharSet.Unicode)] private static extern int WindowsCreateString(string sourceString, int length, out nint hstring);
    [DllImport("api-ms-win-core-winrt-string-l1-1-0.dll")] private static extern int WindowsDeleteString(nint hstring);
}
