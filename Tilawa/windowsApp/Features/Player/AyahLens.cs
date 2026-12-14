using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.System;
using TilawaWindows.DesignSystem;
using TilawaWindows.Platform;
using TilawaWindows.Playback;

namespace TilawaWindows.Features.Player;

/// <summary>A local-clock sliding āyah rule. Dragging the rule left advances playback.</summary>
public sealed partial class AyahLens : UserControl, IDisposable
{
    private static readonly SolidColorBrush TransparentBrush = new(Microsoft.UI.Colors.Transparent);

    private readonly Canvas _canvas = new() { Background = TransparentBrush, Height = 36 };
    private readonly Rectangle _trackBg = new() { Height = 1, Opacity = 0.35, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly Rectangle _trackPlayed = new() { Height = 1.6, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly Rectangle _activeBand = new() { Height = 12, RadiusX = 6, RadiusY = 6, Opacity = 0.11, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly Rectangle _hoverBand = new() { Height = 12, RadiusX = 6, RadiusY = 6, Opacity = 0.06, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly Ellipse _firstDot = new() { Width = 3.5, Height = 3.5, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly List<Ellipse> _dotPool = [];
    private readonly List<TextBlock> _labelPool = [];
    private int _usedDots;
    private int _usedLabels;

    private readonly TextBlock _number = new()
    {
        Style = V.Style("AccentText"),
        FontSize = 8,
        FontWeight = FontWeights.Bold,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        TextLineBounds = TextLineBounds.Tight,
    };
    private readonly TextBlock _accentProbe = new() { Style = V.Style("AccentText"), Width = 0, Height = 0, Opacity = 0, IsHitTestVisible = false };
    private readonly TextBlock _secondaryProbe = new() { Style = V.Style("SecondaryText"), Width = 0, Height = 0, Opacity = 0, IsHitTestVisible = false };
    private readonly Border _backdrop = new() { Style = V.Style("LensMushafBackdrop") };
    private readonly Ellipse _fadeDisc = new() { Width = 44, Height = 36 };
    private readonly Polygon _octagram = new() { Width = 24, Height = 24, StrokeThickness = 1.2 };
    private readonly Ellipse _innerCircle = new() { Width = 15.3, Height = 15.3, StrokeThickness = 0.9, Opacity = 0.5 };
    private readonly Grid _medallion;
    private readonly Button _previous;
    private readonly Button _next;
    private QueueItem? _shownTrack;
    private string _lastStatus = "";
    private bool _dragging;
    private double _downX;
    private double _downTime;
    private double _dragTime;
    private double? _hoverX;
    private double _lastDrawnWidth = -1;
    private IReadOnlyList<AyahSpan>? _lastDrawnSpans;
    private double _lastDrawnDuration = -1;
    private double? _lastDrawnHoverX;
    private bool _lastDrawnDragging;
    private double _lastDrawnTime = double.NaN;

    private readonly NowPlaying _nowPlaying;

    public AyahLens(NowPlaying nowPlaying)
    {
        _nowPlaying = nowPlaying;
        Height = 36;
        FlowDirection = FlowDirection.LeftToRight;
        IsTabStop = true;
        UseSystemFocusVisuals = true;
        this.Named(L.T("Āyah"));
        AutomationProperties.SetHelpText(this, L.T("Use Left and Right to move between āyāt"));
        AutomationProperties.SetAccessibilityView(_accentProbe, AccessibilityView.Raw);
        AutomationProperties.SetAccessibilityView(_secondaryProbe, AccessibilityView.Raw);
        _previous = V.IconButton("\uE76B", L.T("Previous Āyah (Ctrl+Shift+Left)"), _nowPlaying.PreviousAyah, 26, 10);
        _next = V.IconButton("\uE76C", L.T("Next Āyah (Ctrl+Shift+Right)"), _nowPlaying.NextAyah, 26, 10);

        const double center = 12, outer = 11.35, inner = 8.69;
        for (var i = 0; i < 16; i++)
        {
            var angle = (i * 22.5 - 90) * Math.PI / 180;
            var r = i % 2 == 0 ? outer : inner;
            _octagram.Points.Add(new Windows.Foundation.Point(center + r * Math.Cos(angle), center + r * Math.Sin(angle)));
        }

        _medallion = new Grid
        {
            Width = 44,
            Height = 36,
            IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _medallion.Add(_fadeDisc, _octagram, _innerCircle, _number);

        var rule = new Grid { Height = 36 };
        _canvas.Add(_trackBg, _trackPlayed, _activeBand, _hoverBand, _firstDot);
        rule.Add(_canvas, _medallion);
        var grid = V.Columns(4, 26, "*", 26);
        grid.Margin = new Thickness(16, 0, 16, 0);
        grid.Add(_previous.At(0), rule.At(1), _next.At(2));
        var band = new Grid();
        band.Add(_backdrop, grid, _accentProbe, _secondaryProbe);
        Content = new Border { Style = V.Style("LensBandBorder"), Height = 36, Child = band };
        UpdateMedallionTheme();

        _canvas.SizeChanged += (_, e) =>
        {
            _canvas.Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
            Draw(force: true);
        };
        Loaded += (_, _) => { UpdateMedallionTheme(); Draw(force: true); };
        ActualThemeChanged += (_, _) => { UpdateMedallionTheme(); Draw(force: true); };
        ThemeService.AccentChanged += OnThemeChanged;
        _canvas.PointerPressed += (_, e) =>
        {
            if (!_nowPlaying.HasTiming || !e.GetCurrentPoint(_canvas).Properties.IsLeftButtonPressed) return;
            Focus(FocusState.Pointer);
            _downX = e.GetCurrentPoint(_canvas).Position.X;
            _downTime = ShownTime;
            _dragTime = _downTime;
            _dragging = _canvas.CapturePointer(e.Pointer);
            e.Handled = true;
        };
        _canvas.PointerMoved += (_, e) =>
        {
            var x = e.GetCurrentPoint(_canvas).Position.X;
            _hoverX = x;
            if (_dragging) _dragTime = Math.Clamp(_downTime - (x - _downX) / PixelsPerSecond, 0, _nowPlaying.Player.Duration * 0.999);
            Draw();
        };
        _canvas.PointerExited += (_, _) => { _hoverX = null; if (!_dragging) Draw(); };
        _canvas.PointerReleased += (_, e) =>
        {
            if (!_dragging) return;
            var x = e.GetCurrentPoint(_canvas).Position.X;
            var target = _dragTime;
            if (Math.Abs(x - _downX) < 4)
            {
                var time = _downTime + (x - _canvas.ActualWidth / 2) / PixelsPerSecond;
                var spans = _nowPlaying.Spans;
                // A number labels the end of its āyah; clicking it seeks back to that āyah's start.
                var number = spans.FirstOrDefault(s => e.GetCurrentPoint(_canvas).Position.Y < 16 && s.Ayah > 0 && Math.Abs(_canvas.ActualWidth / 2 + (s.End - _downTime) * PixelsPerSecond - x) < 9);
                var span = number.End > number.Start ? number : SpanAt(spans, time);
                target = span.End > span.Start ? span.Start : Math.Clamp(time, 0, _nowPlaying.Player.Duration * 0.999);
            }
            _dragging = false;
            _canvas.ReleasePointerCaptures();
            _nowPlaying.Player.Seek(target);
            e.Handled = true;
        };
        _canvas.PointerCaptureLost += (_, _) => { if (_dragging) { _dragging = false; Draw(); } };
        KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Left) { _nowPlaying.PreviousAyah(); e.Handled = true; }
            else if (e.Key == VirtualKey.Right) { _nowPlaying.NextAyah(); e.Handled = true; }
        };
        _nowPlaying.Player.Clock.Tick += Tick;
    }

    private double PixelsPerSecond => Math.Max(3, (_canvas.ActualWidth / 2 - 20) / Math.Max(_nowPlaying.Player.Duration, 1));
    private double ShownTime => _dragging ? _dragTime : _nowPlaying.Player.Elapsed;

    private void Tick()
    {
        if (Visibility == Visibility.Visible) Draw();
    }

    public void Refresh()
    {
        var currentTrack = _nowPlaying.Current;
        if (!ReferenceEquals(currentTrack, _shownTrack))
        {
            _shownTrack = currentTrack;
            _dragging = false;
            _hoverX = null;
        }
        _previous.IsEnabled = _next.IsEnabled = _nowPlaying.HasTiming;
        if (!_nowPlaying.HasTiming)
        {
            _dragging = false;
            HideVisuals();
            _lastDrawnSpans = null;
            _lastDrawnTime = double.NaN;
            _number.Text = _lastStatus = "";
            AutomationProperties.SetItemStatus(this, "");
            return;
        }
        Draw(force: true);
    }

    public void Dispose()
    {
        ThemeService.AccentChanged -= OnThemeChanged;
        _nowPlaying.Player.Clock.Tick -= Tick;
    }

    private void OnThemeChanged()
    {
        UpdateMedallionTheme();
        Draw(force: true);
    }

    private void UpdateMedallionTheme()
    {
        var accent = _accentProbe.Foreground;
        _octagram.Stroke = accent;
        _innerCircle.Stroke = accent;
        var surface = (_backdrop.Background as SolidColorBrush)?.Color ?? Microsoft.UI.Colors.Transparent;
        var clear = Microsoft.UI.ColorHelper.FromArgb(0, surface.R, surface.G, surface.B);
        var fade = new RadialGradientBrush { RadiusX = 0.5, RadiusY = 0.5 };
        fade.GradientStops.Add(new GradientStop { Color = surface, Offset = 0.45 });
        fade.GradientStops.Add(new GradientStop { Color = clear, Offset = 1.0 });
        _fadeDisc.Fill = fade;
    }

    internal static int SpanIndex(IReadOnlyList<AyahSpan> spans, double time)
    {
        int lo = 0, hi = spans.Count - 1, found = -1;
        while (lo <= hi)
        {
            var mid = lo + (hi - lo) / 2;
            if (spans[mid].Start <= time) { found = mid; lo = mid + 1; }
            else hi = mid - 1;
        }
        return found;
    }

    internal static AyahSpan SpanAt(IReadOnlyList<AyahSpan> spans, double time, double margin = 0)
    {
        var i = SpanIndex(spans, time + margin);
        return i >= 0 && time < spans[i].End && spans[i].Ayah > 0 ? spans[i] : default;
    }

    private void HideVisuals()
    {
        _trackBg.Visibility = Visibility.Collapsed;
        _trackPlayed.Visibility = Visibility.Collapsed;
        _activeBand.Visibility = Visibility.Collapsed;
        _hoverBand.Visibility = Visibility.Collapsed;
        _firstDot.Visibility = Visibility.Collapsed;
        for (var i = 0; i < _usedDots; i++) _dotPool[i].Visibility = Visibility.Collapsed;
        _usedDots = 0;
        for (var i = 0; i < _usedLabels; i++) _labelPool[i].Visibility = Visibility.Collapsed;
        _usedLabels = 0;
    }

    private Ellipse ObtainDot(int index)
    {
        if (index < _dotPool.Count) return _dotPool[index];
        var dot = new Ellipse { Width = 3.5, Height = 3.5, IsHitTestVisible = false };
        _dotPool.Add(dot);
        _canvas.Children.Add(dot);
        return dot;
    }

    private TextBlock ObtainLabel(int index)
    {
        if (index < _labelPool.Count) return _labelPool[index];
        var label = V.Text("", 9);
        label.Width = 26;
        label.TextAlignment = TextAlignment.Center;
        label.TextLineBounds = TextLineBounds.Tight;
        label.IsHitTestVisible = false;
        _labelPool.Add(label);
        _canvas.Children.Add(label);
        return label;
    }

    private void Draw(bool force = false)
    {
        var width = _canvas.ActualWidth;
        if (width <= 0 || !_nowPlaying.HasTiming)
        {
            HideVisuals();
            _lastDrawnWidth = width;
            return;
        }
        var spans = _nowPlaying.Spans;
        var duration = _nowPlaying.Player.Duration;
        var time = ShownTime;
        var scale = PixelsPerSecond;
        var hoverChanged = !_dragging && _hoverX != _lastDrawnHoverX;
        if (!force &&
            width == _lastDrawnWidth &&
            ReferenceEquals(spans, _lastDrawnSpans) &&
            duration == _lastDrawnDuration &&
            !hoverChanged &&
            _dragging == _lastDrawnDragging &&
            !double.IsNaN(_lastDrawnTime) &&
            Math.Abs((time - _lastDrawnTime) * scale) < 0.25)
        {
            return;
        }
        _lastDrawnWidth = width;
        _lastDrawnSpans = spans;
        _lastDrawnDuration = duration;
        _lastDrawnHoverX = _hoverX;
        _lastDrawnDragging = _dragging;
        _lastDrawnTime = time;

        var middle = width / 2;
        const double y = 18;
        var accent = _accentProbe.Foreground;
        var secondary = _secondaryProbe.Foreground;
        var current = SpanAt(spans, time, 0.05);
        var numberText = current.End > current.Start ? L.Number(current.Ayah) : "";
        if (_number.Text != numberText) _number.Text = numberText;
        var status = current.End > current.Start && _nowPlaying.Current is { } item
            ? L.F("Ayah {0} of {1}", current.Ayah, item.Chapter.VersesCount)
            : Text.ClockTime(time);
        if (status != _lastStatus)
        {
            _lastStatus = status;
            AutomationProperties.SetItemStatus(this, status);
        }
        double X(double seconds) => middle + (seconds - time) * scale;
        static void Place(FrameworkElement element, double x, double top)
        {
            Canvas.SetLeft(element, x);
            Canvas.SetTop(element, top);
            if (element.Visibility != Visibility.Visible) element.Visibility = Visibility.Visible;
        }

        double first = 0;
        for (var i = 0; i < spans.Count; i++)
        {
            if (spans[i].Ayah > 0) { first = spans[i].Start; break; }
        }

        var lineStart = Math.Max(X(first), -2);
        var lineEnd = Math.Min(X(duration), width + 2);
        if (lineStart < lineEnd)
        {
            if (!ReferenceEquals(_trackBg.Fill, secondary)) _trackBg.Fill = secondary;
            _trackBg.Width = lineEnd - lineStart;
            Place(_trackBg, lineStart, y - 0.5);

            if (middle > lineStart)
            {
                if (!ReferenceEquals(_trackPlayed.Fill, accent)) _trackPlayed.Fill = accent;
                _trackPlayed.Width = Math.Min(middle, lineEnd) - lineStart;
                Place(_trackPlayed, lineStart, y - 0.8);
            }
            else
            {
                _trackPlayed.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            _trackBg.Visibility = Visibility.Collapsed;
            _trackPlayed.Visibility = Visibility.Collapsed;
        }

        if (first > 0.5)
        {
            var firstX = X(first);
            if (firstX >= 0 && firstX <= width)
            {
                var firstFill = firstX <= middle ? accent : secondary;
                if (!ReferenceEquals(_firstDot.Fill, firstFill)) _firstDot.Fill = firstFill;
                _firstDot.Opacity = Math.Clamp(Math.Min(firstX, width - firstX) / 20, 0, 1);
                Place(_firstDot, firstX - 1.75, y - 1.75);
            }
            else
            {
                _firstDot.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            _firstDot.Visibility = Visibility.Collapsed;
        }

        var dotIndex = 0;
        var labelIndex = 0;
        var showActive = false;
        var showHover = false;
        var reach = middle / scale + 1;
        var startIndex = Math.Max(0, SpanIndex(spans, time - reach));
        var hoverTime = _hoverX is double hx ? time + (hx - middle) / scale : -1;
        var hovered = hoverTime >= 0 && !_dragging ? SpanAt(spans, hoverTime) : default;
        for (var i = startIndex; i < spans.Count && spans[i].Start <= time + reach; i++)
        {
            var span = spans[i];
            if (span.Ayah <= 0) continue;
            var start = X(span.Start);
            var end = X(span.End);
            if (end < 0 || start > width) continue;
            if (span == current || span == hovered)
            {
                var left = Math.Max(0, start);
                var right = Math.Min(width, end);
                if (right > left)
                {
                    var band = span == current ? _activeBand : _hoverBand;
                    if (!ReferenceEquals(band.Fill, accent)) band.Fill = accent;
                    band.Width = right - left;
                    Place(band, left, y - 6);
                    if (span == current) showActive = true;
                    else showHover = true;
                }
            }
            if (end < 0 || end > width) continue;
            var isRead = end <= middle;
            var dotFill = isRead ? accent : secondary;
            var dot = ObtainDot(dotIndex++);
            if (!ReferenceEquals(dot.Fill, dotFill)) dot.Fill = dotFill;
            dot.Opacity = Math.Clamp(Math.Min(end, width - end) / 20, 0, 1);
            Place(dot, end - 1.75, y - 1.75);

            if ((span.End - span.Start) * scale >= 18)
            {
                var label = ObtainLabel(labelIndex++);
                var num = L.Number(span.Ayah);
                if (label.Text != num) label.Text = num;
                if (!ReferenceEquals(label.Foreground, dotFill)) label.Foreground = dotFill;
                label.Opacity = Math.Clamp(Math.Min(end, width - end) / 20, 0, 1);
                Place(label, end - 13, y - 15);
            }
        }
        if (!showActive) _activeBand.Visibility = Visibility.Collapsed;
        if (!showHover) _hoverBand.Visibility = Visibility.Collapsed;
        for (var i = dotIndex; i < _usedDots; i++) _dotPool[i].Visibility = Visibility.Collapsed;
        _usedDots = dotIndex;
        for (var i = labelIndex; i < _usedLabels; i++) _labelPool[i].Visibility = Visibility.Collapsed;
        _usedLabels = labelIndex;
    }

    // A position identifies an occurrence, even when two spans share an āyah number.
    // Zero represents the lead-in before a delayed first span.
    internal static double? AccessibleTarget(IReadOnlyList<AyahSpan> spans, double position)
    {
        if (!double.IsFinite(position) || spans.Count == 0 || position < 0 || position > spans.Count) return null;
        var occurrence = (int)Math.Round(position);
        return occurrence == 0 ? 0 : spans[occurrence - 1].Start;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new LensPeer(this);
    private sealed partial class LensPeer(AyahLens owner) : FrameworkElementAutomationPeer(owner), IRangeValueProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;
        protected override string GetClassNameCore() => nameof(AyahLens);
        protected override object GetPatternCore(PatternInterface patternInterface) => patternInterface == PatternInterface.RangeValue ? this : base.GetPatternCore(patternInterface);
        public bool IsReadOnly => !owner._nowPlaying.HasTiming;
        public double LargeChange => 1;
        public double SmallChange => 1;
        public double Maximum => owner._nowPlaying.Spans.Count;
        public double Minimum => owner._nowPlaying.Spans is [{ Start: 0 }, ..] ? 1 : 0;
        public double Value => SpanIndex(owner._nowPlaying.Spans, owner.ShownTime + 0.05) + 1;
        public void SetValue(double value)
        {
            var spans = owner._nowPlaying.Spans;
            if (AccessibleTarget(spans, value) is not double target) return;
            owner.DispatcherQueue.Enqueue(() =>
            {
                if (ReferenceEquals(spans, owner._nowPlaying.Spans)) owner._nowPlaying.Player.Seek(target);
            });
        }
    }
}
