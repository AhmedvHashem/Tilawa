using System;
using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using Windows.Storage.Streams;
using TilawaWindows.DesignSystem;
using TilawaWindows.Platform;

namespace TilawaWindows.Playback;

/// <summary>
/// Renders and caches 512×512 calligraphic surah artwork PNGs from the bundled
/// <c>surah-name-v4.ttf</c> for Windows System Media Transport Controls (SMTC).
/// Uses the flat GDI+ C API so there are no extra dependencies and Release trimming stays clean.
/// </summary>
internal static class SurahArtwork
{
    private const int ArtworkSize = 512;
    private const int PixelFormat32BppArgb = 0x26200A;
    private const int SmoothingModeAntiAlias = 4;
    private const int PixelOffsetModeHighQuality = 4;
    private const int WrapModeTileFlipXY = 3;
    private const int FillModeWinding = 1;
    private const uint ObsidianRgb = 0x121214u;
    private const string CacheVersion = "v3";

    private static readonly Guid PngEncoderClsid = new("557CF406-1A04-11D3-9A73-0000F81EF32E");
    private static readonly object RenderGate = new();
    private static readonly ConcurrentDictionary<(int ChapterId, uint AccentRgb), byte[]> MemoryCache = new();
    private static readonly ConcurrentDictionary<int, GlyphOutline?> Outlines = new();
    private static IntPtr _gdiplusToken;
    private static IntPtr _fontCollection;
    private static IntPtr _fontFamily;
    private static bool _gdiplusInitialized;

    public static RandomAccessStreamReference? Thumbnail(int chapterId) => Thumbnail(chapterId, ThemeService.CurrentAccentRgb());

    public static RandomAccessStreamReference? Thumbnail(int chapterId, uint accentRgb)
    {
        try
        {
            var png = RenderPngBytes(chapterId, accentRgb);
            if (png == null || png.Length == 0) return null;
            var stream = new InMemoryRandomAccessStream();
            var writer = stream.AsStreamForWrite(0);
            writer.Write(png, 0, png.Length);
            writer.Flush();
            stream.Seek(0);
            return RandomAccessStreamReference.CreateFromStream(stream);
        }
        catch (Exception error)
        {
            Diagnostics.Log($"Surah artwork failed for chapter {chapterId}: {error.GetType().Name}");
            return null;
        }
    }

    internal static string? EnsureCachedFile(int chapterId) => EnsureCachedFile(chapterId, ThemeService.CurrentAccentRgb());

    internal static string? EnsureCachedFile(int chapterId, uint accentRgb)
    {
        if (chapterId is < 1 or > 114) return null;
        var dir = CacheDirectory();
        var target = Path.Combine(dir, $"surah-{chapterId:D3}-{accentRgb:X6}.png");
        if (File.Exists(target) && new FileInfo(target).Length > 0) return target;

        lock (RenderGate)
        {
            if (File.Exists(target) && new FileInfo(target).Length > 0) return target;
            if (!EnsureGdiPlusAndFont()) return null;
            Directory.CreateDirectory(dir);
            var temp = Path.Combine(dir, $"surah-{chapterId:D3}-{accentRgb:X6}.{Guid.NewGuid():N}.tmp");
            try
            {
                if (!RenderToFileLocked(chapterId, accentRgb, temp)) return null;
                File.Move(temp, target, overwrite: true);
                return target;
            }
            catch
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                return null;
            }
        }
    }

    /// <summary>
    /// The outline of a surah's name in the artwork's calligraphy, as GDI+ path points and point types,
    /// with its bounds. The player bar draws it as a XAML path; null when the font is missing.
    /// </summary>
    internal sealed record GlyphOutline(Windows.Foundation.Point[] Points, byte[] Types, double Width, double Height);

    internal static GlyphOutline? Outline(int chapterId)
    {
        if (chapterId is < 1 or > 114) return null;
        if (Outlines.TryGetValue(chapterId, out var cached)) return cached;
        lock (RenderGate)
        {
            if (Outlines.TryGetValue(chapterId, out cached)) return cached;
            GlyphOutline? outline = null;
            IntPtr path = IntPtr.Zero;
            IntPtr format = IntPtr.Zero;
            try
            {
                if (EnsureGdiPlusAndFont() && GdipCreatePath(FillModeWinding, out path) == 0)
                {
                    GdipStringFormatGetGenericTypographic(out format);
                    var ch = ((char)(0xE000 + chapterId)).ToString();
                    var layoutRect = new RectF(0, 0, 0, 0);
                    if (GdipAddPathString(path, ch, ch.Length, _fontFamily, 0, 100f, in layoutRect, format) == 0 &&
                        GdipGetPathWorldBounds(path, out var bounds, IntPtr.Zero, IntPtr.Zero) == 0 &&
                        bounds.Width > 0 && bounds.Height > 0 &&
                        GdipGetPointCount(path, out var count) == 0 && count > 0)
                    {
                        var points = new PointF[count];
                        var types = new byte[count];
                        if (GdipGetPathPoints(path, points, count) == 0 && GdipGetPathTypes(path, types, count) == 0)
                            outline = new GlyphOutline(
                                Array.ConvertAll(points, p => new Windows.Foundation.Point(p.X, p.Y)), types, bounds.Width, bounds.Height);
                    }
                }
            }
            catch (Exception error)
            {
                Diagnostics.Log($"Surah calligraphy failed for chapter {chapterId}: {error.GetType().Name}");
            }
            finally
            {
                if (format != IntPtr.Zero) GdipDeleteStringFormat(format);
                if (path != IntPtr.Zero) GdipDeletePath(path);
            }
            Outlines[chapterId] = outline;
            return outline;
        }
    }

    private static string CacheDirectory() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Tilawa", "Cache", "Artwork", CacheVersion);

    private static byte[]? RenderPngBytes(int chapterId, uint accentRgb)
    {
        if (chapterId is < 1 or > 114) return null;
        var key = (chapterId, accentRgb);
        if (MemoryCache.TryGetValue(key, out var cached)) return cached;
        var path = EnsureCachedFile(chapterId, accentRgb);
        if (path == null) return null;
        var bytes = File.ReadAllBytes(path);
        MemoryCache[key] = bytes;
        return bytes;
    }

    private static bool EnsureGdiPlusInitialized()
    {
        if (_gdiplusInitialized) return true;
        var input = new GdiplusStartupInput { GdiplusVersion = 1 };
        if (GdiplusStartup(out _gdiplusToken, in input, IntPtr.Zero) != 0) return false;
        _gdiplusInitialized = true;
        return true;
    }

    private static bool EnsureGdiPlusAndFont()
    {
        if (!EnsureGdiPlusInitialized()) return false;
        if (_fontFamily != IntPtr.Zero) return true;

        var fontPath = Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts", "surah-name-v4.ttf");
        if (!File.Exists(fontPath)) return false;

        if (GdipNewPrivateFontCollection(out var collection) != 0 || collection == IntPtr.Zero) return false;
        if (GdipPrivateAddFontFile(collection, fontPath) != 0)
        {
            GdipDeletePrivateFontCollection(ref collection);
            return false;
        }
        var families = new IntPtr[1];
        if (GdipGetFontCollectionFamilyList(collection, 1, families, out var found) != 0 || found < 1 || families[0] == IntPtr.Zero)
        {
            GdipDeletePrivateFontCollection(ref collection);
            return false;
        }
        _fontCollection = collection;
        _fontFamily = families[0];
        return true;
    }

    private static int MixArgb(uint baseRgb, uint accentRgb, float t)
    {
        var br = (int)((baseRgb >> 16) & 0xFF);
        var bg = (int)((baseRgb >> 8) & 0xFF);
        var bb = (int)(baseRgb & 0xFF);
        var ar = (int)((accentRgb >> 16) & 0xFF);
        var ag = (int)((accentRgb >> 8) & 0xFF);
        var ab = (int)(accentRgb & 0xFF);
        var r = Math.Clamp((int)MathF.Round(br + (ar - br) * t), 0, 255);
        var g = Math.Clamp((int)MathF.Round(bg + (ag - bg) * t), 0, 255);
        var b = Math.Clamp((int)MathF.Round(bb + (ab - bb) * t), 0, 255);
        return unchecked((int)(0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b));
    }

    /// <summary>The obsidian glow's centre and edge, shared by the rendered artwork and the reciter tiles' XAML gradient.</summary>
    internal static (int Center, int Edge) BackdropArgb(uint accentRgb) =>
        (MixArgb(ObsidianRgb, accentRgb, 0.16f), MixArgb(ObsidianRgb, accentRgb, 0.03f));

    private static void DrawRadialBackdropLocked(IntPtr graphics, int size, uint accentRgb)
    {
        var (centerColor, edgeColor) = BackdropArgb(accentRgb);
        GdipGraphicsClear(graphics, edgeColor);

        IntPtr bgPath = IntPtr.Zero;
        IntPtr bgBrush = IntPtr.Zero;
        try
        {
            var radius = size * 0.72f;
            var offset = size / 2f - radius;
            if (GdipCreatePath(0, out bgPath) == 0 &&
                GdipAddPathEllipse(bgPath, offset, offset, radius * 2f, radius * 2f) == 0 &&
                GdipCreatePathGradientFromPath(bgPath, out bgBrush) == 0)
            {
                GdipSetPathGradientCenterColor(bgBrush, centerColor);
                var surround = new[] { edgeColor };
                var count = 1;
                GdipSetPathGradientSurroundColorsWithCount(bgBrush, surround, ref count);
                GdipFillRectangle(graphics, bgBrush, 0, 0, size, size);
            }
        }
        finally
        {
            if (bgBrush != IntPtr.Zero) GdipDeleteBrush(bgBrush);
            if (bgPath != IntPtr.Zero) GdipDeletePath(bgPath);
        }
    }

    private static bool RenderToFileLocked(int chapterId, uint accentRgb, string outputPath)
    {
        IntPtr bitmap = IntPtr.Zero;
        IntPtr graphics = IntPtr.Zero;
        IntPtr glyphPath = IntPtr.Zero;
        IntPtr format = IntPtr.Zero;
        IntPtr matrix = IntPtr.Zero;
        IntPtr goldBrush = IntPtr.Zero;

        try
        {
            if (GdipCreateBitmapFromScan0(ArtworkSize, ArtworkSize, 0, PixelFormat32BppArgb, IntPtr.Zero, out bitmap) != 0)
                return false;
            if (GdipGetImageGraphicsContext(bitmap, out graphics) != 0)
                return false;

            GdipSetSmoothingMode(graphics, SmoothingModeAntiAlias);
            GdipSetPixelOffsetMode(graphics, PixelOffsetModeHighQuality);
            DrawRadialBackdropLocked(graphics, ArtworkSize, accentRgb);

            if (GdipCreatePath(FillModeWinding, out glyphPath) != 0) return false;
            GdipStringFormatGetGenericTypographic(out format);

            var ch = ((char)(0xE000 + chapterId)).ToString();
            var layoutRect = new RectF(0, 0, 0, 0);
            if (GdipAddPathString(glyphPath, ch, ch.Length, _fontFamily, 0, 100f, in layoutRect, format) != 0)
                return false;
            if (GdipGetPathWorldBounds(glyphPath, out var bounds, IntPtr.Zero, IntPtr.Zero) != 0 ||
                bounds.Width <= 0 || bounds.Height <= 0)
                return false;

            var scale = Math.Min((ArtworkSize * 0.80f) / bounds.Width, (ArtworkSize * 0.62f) / bounds.Height);
            var midX = bounds.X + bounds.Width / 2f;
            var midY = bounds.Y + bounds.Height / 2f;

            var dx = ArtworkSize / 2f - midX * scale;
            var dy = ArtworkSize / 2f - midY * scale;
            if (GdipCreateMatrix2(scale, 0, 0, scale, dx, dy, out matrix) != 0) return false;
            if (GdipTransformPath(glyphPath, matrix) != 0) return false;
            if (GdipGetPathWorldBounds(glyphPath, out var fitted, IntPtr.Zero, IntPtr.Zero) != 0) return false;

            var p1 = new PointF(fitted.X, fitted.Y);
            var p2 = new PointF(fitted.X, fitted.Y + Math.Max(fitted.Height, 1f));
            if (GdipCreateLineBrush(in p1, in p2, unchecked((int)0xFFF0DEAE), unchecked((int)0xFFC9A45C), WrapModeTileFlipXY, out goldBrush) != 0)
                return false;
            if (GdipFillPath(graphics, goldBrush, glyphPath) != 0)
                return false;

            var clsid = PngEncoderClsid;
            return GdipSaveImageToFile(bitmap, outputPath, in clsid, IntPtr.Zero) == 0;
        }
        finally
        {
            if (goldBrush != IntPtr.Zero) GdipDeleteBrush(goldBrush);
            if (matrix != IntPtr.Zero) GdipDeleteMatrix(matrix);
            if (format != IntPtr.Zero) GdipDeleteStringFormat(format);
            if (glyphPath != IntPtr.Zero) GdipDeletePath(glyphPath);
            if (graphics != IntPtr.Zero) GdipDeleteGraphics(graphics);
            if (bitmap != IntPtr.Zero) GdipDisposeImage(bitmap);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GdiplusStartupInput
    {
        public uint GdiplusVersion;
        public IntPtr DebugEventCallback;
        public int SuppressBackgroundThread;
        public int SuppressExternalCodecs;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct RectF(float x, float y, float width, float height)
    {
        public readonly float X = x;
        public readonly float Y = y;
        public readonly float Width = width;
        public readonly float Height = height;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct PointF(float x, float y)
    {
        public readonly float X = x;
        public readonly float Y = y;
    }

    [DllImport("gdiplus.dll")]
    private static extern int GdiplusStartup(out IntPtr token, in GdiplusStartupInput input, IntPtr output);

    [DllImport("gdiplus.dll")]
    private static extern int GdipNewPrivateFontCollection(out IntPtr fontCollection);

    [DllImport("gdiplus.dll")]
    private static extern int GdipDeletePrivateFontCollection(ref IntPtr fontCollection);

    [DllImport("gdiplus.dll", CharSet = CharSet.Unicode)]
    private static extern int GdipPrivateAddFontFile(IntPtr fontCollection, string filename);

    [DllImport("gdiplus.dll")]
    private static extern int GdipGetFontCollectionFamilyList(IntPtr fontCollection, int numSought, [Out] IntPtr[] gpfamilies, out int numFound);

    [DllImport("gdiplus.dll")]
    private static extern int GdipCreateBitmapFromScan0(int width, int height, int stride, int format, IntPtr scan0, out IntPtr bitmap);

    [DllImport("gdiplus.dll")]
    private static extern int GdipDisposeImage(IntPtr image);

    [DllImport("gdiplus.dll")]
    private static extern int GdipGetImageGraphicsContext(IntPtr image, out IntPtr graphics);

    [DllImport("gdiplus.dll")]
    private static extern int GdipDeleteGraphics(IntPtr graphics);

    [DllImport("gdiplus.dll")]
    private static extern int GdipSetSmoothingMode(IntPtr graphics, int smoothingMode);

    [DllImport("gdiplus.dll")]
    private static extern int GdipSetPixelOffsetMode(IntPtr graphics, int pixelOffsetMode);

    [DllImport("gdiplus.dll")]
    private static extern int GdipGraphicsClear(IntPtr graphics, int color);

    [DllImport("gdiplus.dll")]
    private static extern int GdipCreatePath(int brushMode, out IntPtr path);

    [DllImport("gdiplus.dll")]
    private static extern int GdipDeletePath(IntPtr path);

    [DllImport("gdiplus.dll")]
    private static extern int GdipAddPathEllipse(IntPtr path, float x, float y, float width, float height);

    [DllImport("gdiplus.dll")]
    private static extern int GdipCreatePathGradientFromPath(IntPtr path, out IntPtr brush);

    [DllImport("gdiplus.dll")]
    private static extern int GdipSetPathGradientCenterColor(IntPtr brush, int argb);

    [DllImport("gdiplus.dll")]
    private static extern int GdipSetPathGradientSurroundColorsWithCount(IntPtr brush, int[] colors, ref int count);

    [DllImport("gdiplus.dll")]
    private static extern int GdipFillRectangle(IntPtr graphics, IntPtr brush, float x, float y, float width, float height);

    [DllImport("gdiplus.dll")]
    private static extern int GdipStringFormatGetGenericTypographic(out IntPtr format);

    [DllImport("gdiplus.dll")]
    private static extern int GdipDeleteStringFormat(IntPtr format);

    [DllImport("gdiplus.dll", CharSet = CharSet.Unicode)]
    private static extern int GdipAddPathString(IntPtr path, string text, int length, IntPtr family, int style, float emSize, in RectF layoutRect, IntPtr format);

    [DllImport("gdiplus.dll")]
    private static extern int GdipGetPathWorldBounds(IntPtr path, out RectF bounds, IntPtr matrix, IntPtr pen);

    [DllImport("gdiplus.dll")]
    private static extern int GdipGetPointCount(IntPtr path, out int count);

    [DllImport("gdiplus.dll")]
    private static extern int GdipGetPathPoints(IntPtr path, [Out] PointF[] points, int count);

    [DllImport("gdiplus.dll")]
    private static extern int GdipGetPathTypes(IntPtr path, [Out] byte[] types, int count);

    [DllImport("gdiplus.dll")]
    private static extern int GdipCreateMatrix2(float m11, float m12, float m21, float m22, float dx, float dy, out IntPtr matrix);

    [DllImport("gdiplus.dll")]
    private static extern int GdipTransformPath(IntPtr path, IntPtr matrix);

    [DllImport("gdiplus.dll")]
    private static extern int GdipDeleteMatrix(IntPtr matrix);

    [DllImport("gdiplus.dll")]
    private static extern int GdipCreateLineBrush(in PointF point1, in PointF point2, int color1, int color2, int wrapMode, out IntPtr brush);

    [DllImport("gdiplus.dll")]
    private static extern int GdipFillPath(IntPtr graphics, IntPtr brush, IntPtr path);

    [DllImport("gdiplus.dll")]
    private static extern int GdipDeleteBrush(IntPtr brush);

    [DllImport("gdiplus.dll", CharSet = CharSet.Unicode)]
    private static extern int GdipSaveImageToFile(IntPtr image, string filename, in Guid clsidEncoder, IntPtr encoderParams);
}
