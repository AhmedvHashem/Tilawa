using System.Runtime.InteropServices;

namespace Tilawa.Linux;

/// <summary>
/// Renders vector calligraphic surah names from the bundled <c>surah-name-v4.ttf</c> font
/// via PangoCairo for GTK tiles (Player Bar and Continue Listening) and caches 512×512 PNG
/// thumbnails for MPRIS <c>mpris:artUrl</c>.
/// </summary>
internal static class SurahArtwork
{
    private const int ArtworkSize = 512;
    private const int CairoFormatArgb32 = 0;
    private const int CairoFillRuleWinding = 0;
    private const string CacheVersion = "v3";

    private sealed record GlyphBounds(double X1, double Y1, double Width, double Height);

    private static readonly object RenderGate = new();
    private static readonly Dictionary<(int ChapterId, uint AccentRgb), string> UriCache = [];
    private static readonly HashSet<(int ChapterId, uint AccentRgb)> PendingRenders = [];
    private static readonly Lazy<IntPtr> SurahFontDesc = new(() => PangoFontDescriptionFromString("surah-name-v4 100px"));
    private static readonly Lazy<IntPtr> IdleFontDesc = new(() => PangoFontDescriptionFromString("serif 16px"));
    private static readonly string[] SurahGlyphs = Enumerable.Range(0, 115)
        .Select(i => i == 0 ? "" : char.ConvertFromUtf32(0xE000 + i))
        .ToArray();
    private static readonly GlyphBounds?[] CachedGlyphBounds = new GlyphBounds?[115];

    /// <summary>Active 24-bit sRGB accent used to tint MPRIS artwork thumbnails.</summary>
    public static uint ActiveAccentRgb { get; set; } = 0x3584E4u;

    /// <summary>Draws the calligraphic surah artwork tile matching the MPRIS thumbnail.</summary>
    public static void DrawTile(IntPtr cairoContext, int width, int height, int? chapterId, in GdkRgba accentColor)
    {
        if (width <= 0 || height <= 0) return;

        if (chapterId is not int id || id < 1 || id > 114)
        {
            DrawIdle(cairoContext, width, height);
            return;
        }

        var layout = PangoCairoCreateLayout(cairoContext);
        try
        {
            if (!DrawArtwork(cairoContext, layout, width, height, id, accentColor.Red, accentColor.Green, accentColor.Blue))
                DrawFallbackNumber(cairoContext, width, height, id);
        }
        finally
        {
            GObjectUnref(layout);
        }
    }

    /// <summary>Draws a single calligraphic surah name scaled inside <paramref name="width"/>×<paramref name="height"/>.</summary>
    public static void DrawCalligraphyGlyph(IntPtr cr, int width, int height, int chapterId, in GdkRgba color, int align = 0)
    {
        if (width <= 0 || height <= 0 || chapterId < 1 || chapterId > 114) return;
        var layout = PangoCairoCreateLayout(cr);
        try
        {
            var glyph = SurahGlyphs[chapterId];
            PangoLayoutSetFontDescription(layout, SurahFontDesc.Value);
            PangoLayoutSetText(layout, glyph, -1);

            if (!MeasureGlyph(cr, layout, chapterId, out var x1, out var y1, out var bw, out var bh)) return;

            var scale = Math.Min((double)width / bw, (double)height / bh);
            var scaledWidth = bw * scale;
            var cx = align < 0 ? scaledWidth / 2.0 : align > 0 ? width - scaledWidth / 2.0 : width / 2.0;
            CairoSave(cr);
            CairoSetFillRule(cr, CairoFillRuleWinding);
            CairoTranslate(cr, cx, height / 2.0);
            CairoScale(cr, scale, scale);
            CairoTranslate(cr, -(x1 + bw / 2.0), -(y1 + bh / 2.0));
            CairoNewPath(cr);
            PangoCairoLayoutPath(cr, layout);
            CairoSetSourceRgba(cr, color.Red, color.Green, color.Blue, color.Alpha);
            CairoFill(cr);
            CairoRestore(cr);
        }
        finally
        {
            GObjectUnref(layout);
        }
    }

    private static bool MeasureGlyph(IntPtr cr, IntPtr layout, int chapterId, out double x1, out double y1, out double bw, out double bh)
    {
        if (Volatile.Read(ref CachedGlyphBounds[chapterId]) is { } cached)
        {
            x1 = cached.X1;
            y1 = cached.Y1;
            bw = cached.Width;
            bh = cached.Height;
            return true;
        }

        CairoSave(cr);
        CairoNewPath(cr);
        PangoCairoLayoutPath(cr, layout);
        CairoPathExtents(cr, out x1, out y1, out var x2, out var y2);
        CairoNewPath(cr);
        CairoRestore(cr);

        bw = x2 - x1;
        bh = y2 - y1;
        if (bw <= 0 || bh <= 0) return false;
        Volatile.Write(ref CachedGlyphBounds[chapterId], new GlyphBounds(x1, y1, bw, bh));
        return true;
    }

    /// <summary>Shared Option 3 radial obsidian + accent glow + gold-leaf surah calligraphy renderer.</summary>
    private static bool DrawArtwork(IntPtr cr, IntPtr layout, double width, double height, int chapterId, double ar, double ag, double ab)
    {
        var bgPattern = IntPtr.Zero;
        var goldPattern = IntPtr.Zero;
        try
        {
            var cx = width / 2.0;
            var cy = height / 2.0;
            var radius = Math.Max(width, height) * 0.72;
            const double obsR = 0x12 / 255.0;
            const double obsG = 0x12 / 255.0;
            const double obsB = 0x14 / 255.0;

            bgPattern = CairoPatternCreateRadial(cx, cy, 0, cx, cy, radius);
            CairoPatternAddColorStopRgb(bgPattern, 0, obsR + (ar - obsR) * 0.16, obsG + (ag - obsG) * 0.16, obsB + (ab - obsB) * 0.16);
            CairoPatternAddColorStopRgb(bgPattern, 1, obsR + (ar - obsR) * 0.03, obsG + (ag - obsG) * 0.03, obsB + (ab - obsB) * 0.03);
            CairoSave(cr);
            CairoSetSource(cr, bgPattern);
            CairoPaint(cr);
            CairoRestore(cr);

            var glyph = SurahGlyphs[chapterId];
            PangoLayoutSetFontDescription(layout, SurahFontDesc.Value);
            PangoLayoutSetText(layout, glyph, -1);

            if (!MeasureGlyph(cr, layout, chapterId, out var x1, out var y1, out var bw, out var bh)) return false;

            var scale = Math.Min((width * 0.80) / bw, (height * 0.62) / bh);
            CairoSave(cr);
            CairoSetFillRule(cr, CairoFillRuleWinding);
            CairoTranslate(cr, cx, cy);
            CairoScale(cr, scale, scale);
            CairoTranslate(cr, -(x1 + bw / 2.0), -(y1 + bh / 2.0));
            CairoNewPath(cr);
            PangoCairoLayoutPath(cr, layout);

            goldPattern = CairoPatternCreateLinear(0, y1, 0, y1 + bh);
            CairoPatternAddColorStopRgb(goldPattern, 0, 0xF0 / 255.0, 0xDE / 255.0, 0xAE / 255.0);
            CairoPatternAddColorStopRgb(goldPattern, 1, 0xC9 / 255.0, 0xA4 / 255.0, 0x5C / 255.0);
            CairoSetSource(cr, goldPattern);
            CairoFill(cr);
            CairoRestore(cr);
            return true;
        }
        finally
        {
            if (goldPattern != IntPtr.Zero) CairoPatternDestroy(goldPattern);
            if (bgPattern != IntPtr.Zero) CairoPatternDestroy(bgPattern);
        }
    }

    private static void DrawIdle(IntPtr cr, int width, int height)
    {
        var layout = PangoCairoCreateLayout(cr);
        try
        {
            PangoLayoutSetFontDescription(layout, IdleFontDesc.Value);
            PangoLayoutSetText(layout, "–", -1);
            PangoLayoutGetPixelSize(layout, out var tw, out var th);
            CairoSave(cr);
            CairoSetSourceRgba(cr, 0xC9 / 255.0, 0xA4 / 255.0, 0x5C / 255.0, 0.55);
            CairoMoveTo(cr, (width - tw) / 2.0, (height - th) / 2.0);
            PangoCairoShowLayout(cr, layout);
            CairoRestore(cr);
        }
        finally
        {
            GObjectUnref(layout);
        }
    }

    private static void DrawFallbackNumber(IntPtr cr, int width, int height, int chapterId)
    {
        var text = L.Number(chapterId);
        var layout = PangoCairoCreateLayout(cr);
        var font = Names.IsArabic(text) ? $"Noto Naskh Arabic {Math.Max(14, width / 2)}px" : $"serif {Math.Max(13, width * 2 / 5)}px";
        var desc = PangoFontDescriptionFromString(font);
        try
        {
            PangoLayoutSetFontDescription(layout, desc);
            PangoLayoutSetText(layout, text, -1);
            PangoLayoutGetPixelSize(layout, out var tw, out var th);
            CairoSave(cr);
            CairoSetSourceRgba(cr, 0xE2 / 255.0, 0xC8 / 255.0, 0x8E / 255.0, 1.0);
            CairoMoveTo(cr, (width - tw) / 2.0, (height - th) / 2.0);
            PangoCairoShowLayout(cr, layout);
            CairoRestore(cr);
        }
        finally
        {
            PangoFontDescriptionFree(desc);
            GObjectUnref(layout);
        }
    }

    /// <summary>Returns a <c>file://</c> URI to a cached 512×512 surah artwork PNG for MPRIS <c>mpris:artUrl</c>.</summary>
    public static string? ArtworkUri(int chapterId) => ArtworkUri(chapterId, ActiveAccentRgb);

    public static string? ArtworkUri(int chapterId, uint accentRgb)
    {
        if (chapterId is < 1 or > 114) return null;
        var key = (chapterId, accentRgb);
        lock (RenderGate)
        {
            if (UriCache.TryGetValue(key, out var cached)) return cached;

            var target = CacheFilePath(chapterId, accentRgb);
            if (File.Exists(target) && new FileInfo(target).Length > 0)
            {
                var uri = new Uri(target).AbsoluteUri;
                UriCache[key] = uri;
                return uri;
            }
        }

        var path = EnsureCachedFile(chapterId, accentRgb);
        if (path == null) return null;
        var generatedUri = new Uri(path).AbsoluteUri;
        lock (RenderGate) UriCache[key] = generatedUri;
        return generatedUri;
    }

    /// <summary>
    /// Returns a cached artwork URI immediately if already rendered, otherwise schedules off-thread
    /// PNG generation and invokes <paramref name="onReady"/> on the GLib main loop once available.
    /// </summary>
    public static string? TryArtworkUri(int chapterId, Action onReady)
    {
        if (chapterId is < 1 or > 114) return null;
        var accentRgb = ActiveAccentRgb;
        var key = (chapterId, accentRgb);
        lock (RenderGate)
        {
            if (UriCache.TryGetValue(key, out var cached)) return cached;

            var target = CacheFilePath(chapterId, accentRgb);
            if (File.Exists(target) && new FileInfo(target).Length > 0)
            {
                var uri = new Uri(target).AbsoluteUri;
                UriCache[key] = uri;
                return uri;
            }

            if (!PendingRenders.Add(key)) return null;
        }

        _ = Task.Run(() =>
        {
            var ready = false;
            try
            {
                var path = EnsureCachedFile(chapterId, accentRgb);
                lock (RenderGate)
                {
                    if (UriCache.ContainsKey(key)) ready = true;
                    else if (path != null)
                    {
                        UriCache[key] = new Uri(path).AbsoluteUri;
                        ready = true;
                    }
                }
            }
            finally
            {
                lock (RenderGate) PendingRenders.Remove(key);
            }
            if (ready) GLib.Functions.IdleAdd(200, () => { onReady(); return false; });
        });
        return null;
    }

    private static string CacheFilePath(int chapterId, uint accentRgb)
    {
        var cacheBase = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
        if (string.IsNullOrWhiteSpace(cacheBase))
            cacheBase = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache");

        return Path.Combine(cacheBase, "tilawa", "artwork", CacheVersion, $"surah-{chapterId:D3}-{accentRgb:X6}.png");
    }

    private static string? EnsureCachedFile(int chapterId, uint accentRgb)
    {
        var target = CacheFilePath(chapterId, accentRgb);
        var dir = Path.GetDirectoryName(target)!;
        if (File.Exists(target) && new FileInfo(target).Length > 0) return target;

        try
        {
            Directory.CreateDirectory(dir);
            var temp = Path.Combine(dir, $"surah-{chapterId:D3}-{accentRgb:X6}.{Guid.NewGuid():N}.tmp.png");
            try
            {
                if (!RenderThumbnailToFile(chapterId, accentRgb, temp)) return null;
                File.Move(temp, target, overwrite: true);
                return target;
            }
            catch
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                return null;
            }
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Could not write MPRIS artwork for surah {chapterId}: {error.Message}");
            return null;
        }
    }

    private static bool RenderThumbnailToFile(int chapterId, uint accentRgb, string outputPath)
    {
        var surface = CairoImageSurfaceCreate(CairoFormatArgb32, ArtworkSize, ArtworkSize);
        var cr = CairoCreate(surface);
        var fontMap = IntPtr.Zero;
        var context = IntPtr.Zero;
        var layout = IntPtr.Zero;
        try
        {
            // Use a private PangoCairoFontMap so background thumbnail generation never mutates the UI thread's global font map.
            fontMap = PangoCairoFontMapNew();
            context = PangoFontMapCreateContext(fontMap);
            PangoCairoUpdateContext(cr, context);
            layout = PangoLayoutNew(context);

            var ar = ((accentRgb >> 16) & 0xFF) / 255.0;
            var ag = ((accentRgb >> 8) & 0xFF) / 255.0;
            var ab = (accentRgb & 0xFF) / 255.0;
            return DrawArtwork(cr, layout, ArtworkSize, ArtworkSize, chapterId, ar, ag, ab)
                && CairoSurfaceWriteToPng(surface, outputPath) == 0;
        }
        finally
        {
            if (layout != IntPtr.Zero) GObjectUnref(layout);
            if (context != IntPtr.Zero) GObjectUnref(context);
            if (fontMap != IntPtr.Zero) GObjectUnref(fontMap);
            CairoDestroy(cr);
            CairoSurfaceDestroy(surface);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct GdkRgba
    {
        public float Red;
        public float Green;
        public float Blue;
        public float Alpha;
    }

    /// <summary>
    /// Draws a Pango layout at (x, y) in a solid colour. Cairo inks a colour font's foreground layers with it;
    /// GTK's own text rendering leaves them white.
    /// </summary>
    internal static void ShowLayout(IntPtr cr, IntPtr layout, double x, double y, in GdkRgba color)
    {
        CairoSave(cr);
        CairoSetSourceRgba(cr, color.Red, color.Green, color.Blue, color.Alpha);
        CairoMoveTo(cr, x, y);
        PangoCairoShowLayout(cr, layout);
        CairoRestore(cr);
    }

    [DllImport("libgtk-4.so.1", EntryPoint = "gtk_widget_get_color")]
    internal static extern void GetWidgetColor(IntPtr widget, out GdkRgba color);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_image_surface_create")]
    private static extern IntPtr CairoImageSurfaceCreate(int format, int width, int height);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_surface_destroy")]
    private static extern void CairoSurfaceDestroy(IntPtr surface);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_surface_write_to_png")]
    private static extern int CairoSurfaceWriteToPng(IntPtr surface, [MarshalAs(UnmanagedType.LPUTF8Str)] string filename);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_create")]
    private static extern IntPtr CairoCreate(IntPtr surface);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_destroy")]
    private static extern void CairoDestroy(IntPtr cr);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_save")]
    private static extern void CairoSave(IntPtr cr);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_restore")]
    private static extern void CairoRestore(IntPtr cr);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_new_path")]
    private static extern void CairoNewPath(IntPtr cr);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_path_extents")]
    private static extern void CairoPathExtents(IntPtr cr, out double x1, out double y1, out double x2, out double y2);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_translate")]
    private static extern void CairoTranslate(IntPtr cr, double tx, double ty);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_scale")]
    private static extern void CairoScale(IntPtr cr, double sx, double sy);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_move_to")]
    private static extern void CairoMoveTo(IntPtr cr, double x, double y);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_set_fill_rule")]
    private static extern void CairoSetFillRule(IntPtr cr, int fillRule);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_set_source_rgba")]
    private static extern void CairoSetSourceRgba(IntPtr cr, double r, double g, double b, double a);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_set_source")]
    private static extern void CairoSetSource(IntPtr cr, IntPtr pattern);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_paint")]
    private static extern void CairoPaint(IntPtr cr);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_fill")]
    private static extern void CairoFill(IntPtr cr);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_pattern_create_radial")]
    private static extern IntPtr CairoPatternCreateRadial(double cx0, double cy0, double r0, double cx1, double cy1, double r1);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_pattern_create_linear")]
    private static extern IntPtr CairoPatternCreateLinear(double x0, double y0, double x1, double y1);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_pattern_add_color_stop_rgb")]
    private static extern void CairoPatternAddColorStopRgb(IntPtr pattern, double offset, double r, double g, double b);

    [DllImport("libcairo.so.2", EntryPoint = "cairo_pattern_destroy")]
    private static extern void CairoPatternDestroy(IntPtr pattern);

    [DllImport("libpangocairo-1.0.so.0", EntryPoint = "pango_cairo_create_layout")]
    private static extern IntPtr PangoCairoCreateLayout(IntPtr cr);

    [DllImport("libpangocairo-1.0.so.0", EntryPoint = "pango_cairo_font_map_new")]
    private static extern IntPtr PangoCairoFontMapNew();

    [DllImport("libpangocairo-1.0.so.0", EntryPoint = "pango_cairo_update_context")]
    private static extern void PangoCairoUpdateContext(IntPtr cr, IntPtr context);

    [DllImport("libpangocairo-1.0.so.0", EntryPoint = "pango_cairo_layout_path")]
    private static extern void PangoCairoLayoutPath(IntPtr cr, IntPtr layout);

    [DllImport("libpangocairo-1.0.so.0", EntryPoint = "pango_cairo_show_layout")]
    private static extern void PangoCairoShowLayout(IntPtr cr, IntPtr layout);

    [DllImport("libpango-1.0.so.0", EntryPoint = "pango_font_map_create_context")]
    private static extern IntPtr PangoFontMapCreateContext(IntPtr fontMap);

    [DllImport("libpango-1.0.so.0", EntryPoint = "pango_layout_new")]
    private static extern IntPtr PangoLayoutNew(IntPtr context);

    [DllImport("libpango-1.0.so.0", EntryPoint = "pango_font_description_from_string")]
    private static extern IntPtr PangoFontDescriptionFromString([MarshalAs(UnmanagedType.LPUTF8Str)] string str);

    [DllImport("libpango-1.0.so.0", EntryPoint = "pango_font_description_free")]
    private static extern void PangoFontDescriptionFree(IntPtr desc);

    [DllImport("libpango-1.0.so.0", EntryPoint = "pango_layout_set_font_description")]
    private static extern void PangoLayoutSetFontDescription(IntPtr layout, IntPtr desc);

    [DllImport("libpango-1.0.so.0", EntryPoint = "pango_layout_set_text")]
    private static extern void PangoLayoutSetText(IntPtr layout, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, int length);

    [DllImport("libpango-1.0.so.0", EntryPoint = "pango_layout_get_pixel_size")]
    private static extern void PangoLayoutGetPixelSize(IntPtr layout, out int width, out int height);

    [DllImport("libgobject-2.0.so.0", EntryPoint = "g_object_unref")]
    private static extern void GObjectUnref(IntPtr obj);
}
