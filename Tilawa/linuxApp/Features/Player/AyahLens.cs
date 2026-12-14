using System.Runtime.InteropServices;
using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

/// <summary>A clock-local sliding timing rule. No animation source runs while paused.</summary>
internal sealed class AyahLens
{
    private static readonly Pango.FontDescription LabelFont = Pango.FontDescription.FromString("sans 8px");
    private static readonly Pango.FontDescription ActiveLabelFont = Pango.FontDescription.FromString("sans bold 8px");
    private static readonly (double X, double Y)[] OctagonVertices = CreateOctagonVertices();

    private readonly NowPlaying nowPlaying;
    private bool dragging;
    private double origin;
    private double pointerX;
    private double pointerY;
    private double? preview;
    private double? hover;
    private int lastHoverIdx = -1;
    private Guid? identity;
    private int? spokenAyah;
    private int lastTimingCount = -1;
    private int lastSelectedSpan = -1;
    private string lastAccessibleText = "";
    private bool? lastHasTiming;
    private long lastDrawnPosition = -1;
    private readonly Gtk.Scale accessible = Gtk.Scale.NewWithRange(Gtk.Orientation.Horizontal, 0, 1, 1);
    private readonly Gtk.Label accentProbe = Gtk.Label.New("");
    private readonly Gtk.Label surfaceProbe = Gtk.Label.New("");
    private bool updatingAccessible;
    public Gtk.Overlay View { get; } = Gtk.Overlay.New();
    public Gtk.DrawingArea Widget { get; } = Gtk.DrawingArea.New();
    public Gtk.Widget AccentProbe => accentProbe;

    private static (double X, double Y)[] CreateOctagonVertices()
    {
        var vertices = new (double X, double Y)[16];
        for (var i = 0; i < 16; i++)
        {
            var a = (i * 22.5 - 90) * Math.PI / 180;
            var r = i % 2 == 0 ? 11.35 : 8.69;
            vertices[i] = (Math.Cos(a) * r, Math.Sin(a) * r);
        }
        return vertices;
    }

    public AyahLens(NowPlaying nowPlaying)
    {
        this.nowPlaying = nowPlaying;
        Widget.Hexpand = true;
        Widget.Focusable = false;
        View.Hexpand = true;
        View.AddCssClass("tilawa-ayah-lens");
        accessible.Hexpand = true;
        accessible.DrawValue = false;
        accessible.SetDirection(Gtk.TextDirection.Ltr);
        accessible.AddCssClass("tilawa-lens-accessible");
        AccessibleName(accessible, L.T("Āyah"));
        accessible.OnValueChanged += (_, _) =>
        {
            var index = (int)Math.Round(accessible.GetValue());
            if (!updatingAccessible && index >= 0 && index < nowPlaying.Timing.Count)
                nowPlaying.Player.Seek(nowPlaying.Timing[index].StartMs);
        };
        var accessibleKeys = Gtk.EventControllerKey.New();
        accessibleKeys.PropagationPhase = Gtk.PropagationPhase.Capture;
        accessibleKeys.OnKeyPressed += (_, args) =>
        {
            if (args.Keyval == 0xff51) { nowPlaying.PreviousAyah(); return true; }
            if (args.Keyval == 0xff53) { nowPlaying.NextAyah(); return true; }
            return false;
        };
        accessible.AddController(accessibleKeys);

        accentProbe.AddCssClass("tilawa-lens-accent");
        surfaceProbe.AddCssClass("tilawa-lens-surface");
        accentProbe.Opacity = 0;
        surfaceProbe.Opacity = 0;
        accentProbe.CanTarget = false;
        surfaceProbe.CanTarget = false;
        View.Child = accessible;
        View.AddOverlay(accentProbe);
        View.AddOverlay(surfaceProbe);
        View.AddOverlay(Widget);
        Widget.ContentHeight = 36;
        Widget.SetDirection(Gtk.TextDirection.Ltr);
        AccessibleName(Widget, L.T("Āyah"));
        Widget.SetDrawFunc(Draw);
        var drag = Gtk.GestureDrag.New();
        drag.OnDragBegin += (_, args) =>
        {
            // Keep the bottom toolbar from turning a lens drag into a window move.
            drag.SetState(Gtk.EventSequenceState.Claimed);
            dragging = true;
            lastHoverIdx = -1;
            origin = nowPlaying.Player.Position;
            pointerX = args.StartX;
            pointerY = args.StartY;
            identity = nowPlaying.Current?.Id;
            accessible.GrabFocus();
        };
        drag.OnDragUpdate += (_, args) =>
        {
            if (Math.Abs(args.OffsetX) > 3 || preview != null)
                preview = Math.Clamp(origin - args.OffsetX / Scale() * 1000, 0, nowPlaying.Player.Duration * 0.999);
            Widget.QueueDraw();
        };
        drag.OnDragEnd += (_, args) =>
        {
            if (identity == nowPlaying.Current?.Id && nowPlaying.HasTiming)
            {
                var target = preview ?? Hit(pointerX + args.OffsetX, pointerY + args.OffsetY);
                nowPlaying.Player.Seek((long)Math.Clamp(target, 0, nowPlaying.Player.Duration * 0.999));
            }
            dragging = false;
            preview = null;
            Widget.QueueDraw();
        };
        Widget.AddController(drag);
        var motion = Gtk.EventControllerMotion.New();
        motion.OnMotion += (_, args) =>
        {
            var h = nowPlaying.Player.Position + (args.X - Widget.GetWidth() / 2.0) / Scale() * 1000;
            hover = h;
            var timing = nowPlaying.Timing;
            var idx = !dragging ? SpanIndex(timing, h) : -1;
            var validIdx = idx >= 0 && h < timing[idx].EndMs && timing[idx].Ayah > 0 ? idx : -1;
            if (validIdx != lastHoverIdx)
            {
                lastHoverIdx = validIdx;
                Widget.QueueDraw();
            }
        };
        motion.OnLeave += (_, _) =>
        {
            hover = null;
            if (lastHoverIdx != -1)
            {
                lastHoverIdx = -1;
                Widget.QueueDraw();
            }
        };
        Widget.AddController(motion);
        var keys = Gtk.EventControllerKey.New();
        keys.OnKeyPressed += (_, args) =>
        {
            if (args.Keyval == 0xff51) nowPlaying.PreviousAyah();
            else if (args.Keyval == 0xff53) nowPlaying.NextAyah();
            else return false;
            return true;
        };
        Widget.AddController(keys);
    }

    private double Scale() => nowPlaying.Player.Duration > 0 ? Math.Max(3, (Widget.GetWidth() / 2.0 - 28) * 1000 / nowPlaying.Player.Duration) : 3;

    private double Hit(double x, double y)
    {
        var scale = Scale();
        var at = nowPlaying.Player.Position + (x - Widget.GetWidth() / 2.0) / scale * 1000;
        if (y < 16)
            foreach (var span in nowPlaying.Timing)
                if (span.Ayah > 0 && Math.Abs(Widget.GetWidth() / 2.0 + (span.EndMs - nowPlaying.Player.Position) * scale / 1000 - x) <= 10)
                    return span.StartMs;
        var index = SpanIndex(nowPlaying.Timing, (long)at);
        return index >= 0 ? nowPlaying.Timing[index].StartMs : 0;
    }

    internal static int SpanIndex(IReadOnlyList<AyahSpan> spans, double ms)
    {
        int lo = 0, hi = spans.Count - 1, found = -1;
        while (lo <= hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (spans[mid].StartMs <= ms) { found = mid; lo = mid + 1; }
            else hi = mid - 1;
        }
        return found;
    }

    public void Refresh()
    {
        if (dragging && identity != nowPlaying.Current?.Id) { dragging = false; preview = null; }
        if (!nowPlaying.HasTiming)
        {
            if (lastHasTiming != false)
            {
                lastHasTiming = false;
                lastTimingCount = -1;
                lastSelectedSpan = -1;
                lastDrawnPosition = -1;
                accessible.Sensitive = false;
                Widget.Sensitive = false;
                Widget.QueueDraw();
            }
            return;
        }
        lastHasTiming = true;
        if (spokenAyah != nowPlaying.Ayah)
        {
            spokenAyah = nowPlaying.Ayah;
            var value = spokenAyah is { } ayah && nowPlaying.Current is { } entry
                ? L.F("Āyah {0} of {1}", ayah, entry.Item.Chapter.Ayahs) : Text.Time(nowPlaying.Player.Position);
            AccessibleText(Widget, Gtk.AccessibleProperty.ValueText, value);
        }
        var count = nowPlaying.Timing.Count;
        var selected = Math.Max(0, SpanIndex(nowPlaying.Timing, nowPlaying.Player.Position + 50));
        var accessibleValue = nowPlaying.Ayah is { } current && nowPlaying.Current is { } currentEntry
            ? L.F("Āyah {0} of {1}", current, currentEntry.Item.Chapter.Ayahs) : Text.Time(nowPlaying.Player.Position);
        if (count != lastTimingCount || selected != lastSelectedSpan || accessibleValue != lastAccessibleText || !accessible.Sensitive)
        {
            updatingAccessible = true;
            if (count != lastTimingCount)
            {
                lastTimingCount = count;
                accessible.SetRange(0, Math.Max(1, count - 1));
            }
            if (selected != lastSelectedSpan)
            {
                lastSelectedSpan = selected;
                accessible.SetValue(selected);
            }
            if (accessibleValue != lastAccessibleText)
            {
                lastAccessibleText = accessibleValue;
                AccessibleText(accessible, Gtk.AccessibleProperty.ValueText, accessibleValue);
            }
            accessible.Sensitive = true;
            updatingAccessible = false;
            Widget.Sensitive = true;
        }
        if (lastDrawnPosition != nowPlaying.Player.Position || preview != null)
        {
            lastDrawnPosition = nowPlaying.Player.Position;
            Widget.QueueDraw();
        }
    }

    public void ForceRedraw() => Widget.QueueDraw();

    private void Draw(Gtk.DrawingArea widget, Cairo.Context cr, int width, int height)
    {
        var ctx = cr.Handle.DangerousGetHandle();
        var scale = Scale();
        var time = preview ?? nowPlaying.Player.Position;
        var mid = width / 2.0;
        const double y = 18;
        SurahArtwork.GetWidgetColor(widget.Handle.DangerousGetHandle(), out var ink);
        SurahArtwork.GetWidgetColor(accentProbe.Handle.DangerousGetHandle(), out var accent);
        SurahArtwork.GetWidgetColor(surfaceProbe.Handle.DangerousGetHandle(), out var surface);
        double X(double ms) => mid + (ms - time) * scale / 1000;
        void Ink(double alpha) => cairo_set_source_rgba(ctx, ink.Red, ink.Green, ink.Blue, alpha);
        void Accent(double alpha) => cairo_set_source_rgba(ctx, accent.Red, accent.Green, accent.Blue, alpha);
        void Dot(double dx, bool isRead)
        {
            if (dx < 0 || dx > width) return;
            var dotFade = Math.Clamp(Math.Min(dx, width - dx) / 28, 0, 1);
            if (isRead) Accent(0.95 * dotFade); else Ink(0.45 * dotFade);
            cairo_arc(ctx, dx, y, 1.7, 0, Math.PI * 2);
            cairo_fill(ctx);
        }
        void Band(AyahSpan span, bool isActive)
        {
            var left = Math.Max(0, X(span.StartMs));
            var right = Math.Min(width, X(span.EndMs));
            if (right <= left) return;
            if (isActive) Accent(0.11); else Ink(0.06);
            cairo_rectangle(ctx, left, y - 6, right - left, 12);
            cairo_fill(ctx);
        }

        var timing = nowPlaying.Timing;
        var activeIdx = SpanIndex(timing, time + 50);
        if (activeIdx >= 0 && time < timing[activeIdx].EndMs && timing[activeIdx].Ayah > 0) Band(timing[activeIdx], true);
        if (!dragging && hover is { } h)
        {
            var hoverIdx = SpanIndex(timing, h);
            if (hoverIdx >= 0 && h < timing[hoverIdx].EndMs && timing[hoverIdx].Ayah > 0) Band(timing[hoverIdx], false);
        }

        var firstSpan = timing.FirstOrDefault(s => s.Ayah > 0);
        var firstMs = firstSpan.Ayah > 0 ? firstSpan.StartMs : 0L;
        var lineStart = Math.Max(X(firstMs), -2);
        var lineEnd = Math.Min(X(nowPlaying.Player.Duration), width + 2);
        if (lineStart < lineEnd)
        {
            Ink(0.32);
            cairo_set_line_width(ctx, 1);
            cairo_move_to(ctx, lineStart, y);
            cairo_line_to(ctx, lineEnd, y);
            cairo_stroke(ctx);
            if (lineStart < mid)
            {
                Accent(0.95);
                cairo_set_line_width(ctx, 1.6);
                cairo_move_to(ctx, lineStart, y);
                cairo_line_to(ctx, Math.Min(mid, lineEnd), y);
                cairo_stroke(ctx);
            }
        }
        if (firstMs > 500) Dot(X(firstMs), X(firstMs) <= mid);

        var reachMs = (mid / scale + 1) * 1000;
        var startIdx = Math.Max(0, SpanIndex(timing, time - reachMs));
        using var layout = widget.CreatePangoLayout("");
        for (var i = startIdx; i < timing.Count && timing[i].StartMs <= time + reachMs; i++)
        {
            var span = timing[i];
            if (span.Ayah <= 0) continue;
            var x = X(span.EndMs);
            if (x < 0 || x > width) continue;
            var isRead = x <= mid;
            Dot(x, isRead);
            if ((span.EndMs - span.StartMs) * scale / 1000 >= 18)
            {
                var fade = Math.Clamp(Math.Min(x, width - x) / 28, 0, 1);
                var labelColor = isRead ? accent : ink;
                DrawText(layout, ctx, L.Number(span.Ayah), x, y - 14, labelColor, fade);
            }
        }

        var mask = cairo_pattern_create_radial(mid, y, 0, mid, y, 22);
        cairo_pattern_add_color_stop_rgba(mask, 0, surface.Red, surface.Green, surface.Blue, 1);
        cairo_pattern_add_color_stop_rgba(mask, 0.55, surface.Red, surface.Green, surface.Blue, 1);
        cairo_pattern_add_color_stop_rgba(mask, 1, surface.Red, surface.Green, surface.Blue, 0);
        cairo_set_source(ctx, mask);
        cairo_arc(ctx, mid, y, 22, 0, Math.PI * 2);
        cairo_fill(ctx);
        cairo_pattern_destroy(mask);

        Accent(0.95);
        cairo_set_line_width(ctx, 1.2);
        for (var i = 0; i < OctagonVertices.Length; i++)
        {
            var (vx, vy) = OctagonVertices[i];
            if (i == 0) cairo_move_to(ctx, mid + vx, y + vy);
            else cairo_line_to(ctx, mid + vx, y + vy);
        }
        cairo_close_path(ctx);
        cairo_stroke(ctx);

        Accent(0.5);
        cairo_set_line_width(ctx, 0.9);
        cairo_arc(ctx, mid, y, 7.65, 0, Math.PI * 2);
        cairo_stroke(ctx);

        var active = activeIdx >= 0 && time < timing[activeIdx].EndMs && timing[activeIdx].Ayah > 0 ? timing[activeIdx] : default;
        if (active.Ayah > 0) DrawText(layout, ctx, L.Number(active.Ayah), mid, y - 5, accent, 1, bold: true);
    }

    private static void DrawText(Pango.Layout layout, nint cr, string text, double x, double y, SurahArtwork.GdkRgba color, double alpha, bool bold = false)
    {
        layout.SetFontDescription(bold ? ActiveLabelFont : LabelFont);
        layout.SetText(text, -1);
        layout.GetPixelSize(out var w, out _);
        color.Alpha = (float)alpha;
        SurahArtwork.ShowLayout(cr, layout.Handle.DangerousGetHandle(), x - w / 2.0, y, in color);
    }

    [DllImport("libcairo.so.2")] private static extern void cairo_set_source(nint cr, nint pattern);
    [DllImport("libcairo.so.2")] private static extern nint cairo_pattern_create_radial(double cx0, double cy0, double r0, double cx1, double cy1, double r1);
    [DllImport("libcairo.so.2")] private static extern void cairo_pattern_add_color_stop_rgba(nint pattern, double offset, double r, double g, double b, double a);
    [DllImport("libcairo.so.2")] private static extern void cairo_pattern_destroy(nint pattern);

    [DllImport("libcairo.so.2")] private static extern void cairo_set_source_rgba(nint cr, double r, double g, double b, double a);
    [DllImport("libcairo.so.2")] private static extern void cairo_set_line_width(nint cr, double width);
    [DllImport("libcairo.so.2")] private static extern void cairo_move_to(nint cr, double x, double y);
    [DllImport("libcairo.so.2")] private static extern void cairo_line_to(nint cr, double x, double y);
    [DllImport("libcairo.so.2")] private static extern void cairo_rectangle(nint cr, double x, double y, double w, double h);
    [DllImport("libcairo.so.2")] private static extern void cairo_arc(nint cr, double x, double y, double r, double a1, double a2);
    [DllImport("libcairo.so.2")] private static extern void cairo_close_path(nint cr);
    [DllImport("libcairo.so.2")] private static extern void cairo_stroke(nint cr);
    [DllImport("libcairo.so.2")] private static extern void cairo_fill(nint cr);
}
