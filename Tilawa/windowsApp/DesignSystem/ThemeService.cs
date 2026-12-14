using System;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Windows.UI;
using Windows.UI.ViewManagement;
using TilawaWindows.Platform;

namespace TilawaWindows.DesignSystem;

/// <summary>
/// Settings › General applied to the window: the app theme on the root element, and Green or
/// Gold as overrides of the SystemAccentColor ramp that Fluent controls and the Tilawa accent
/// tints read.
/// </summary>
public static class ThemeService
{
    private static readonly string[] Keys =
        ["SystemAccentColorDark3", "SystemAccentColorDark2", "SystemAccentColorDark1", "SystemAccentColor",
         "SystemAccentColorLight1", "SystemAccentColorLight2", "SystemAccentColorLight3"];

    // Dark1 is the light theme's accent and Light2 the dark theme's, matching design/tokens.json.
    private static readonly Color[] Green =
        [Hex(0x0B3A29), Hex(0x12573F), Hex(0x1B7A5A), Hex(0x2A9A72), Hex(0x34AD81), Hex(0x3FBF8F), Hex(0x7AD9B5)];
    private static readonly Color[] Gold =
        [Hex(0x4A3A12), Hex(0x6E571F), Hex(0x97762B), Hex(0xB08A3E), Hex(0xC49E4F), Hex(0xD8B463), Hex(0xE8CF95)];

    private static readonly UISettings Settings = new();
    private static readonly AccessibilitySettings Accessibility = new();
    private static DispatcherQueue? _dispatcher;
    private static bool _watching;
    private static bool _hasApplied;
    private static Color[]? _resourceRamp;
    private static Color[]? _appliedRamp;
    private static ElementTheme _appliedTheme;
    private static uint _appliedAccentRgb;
    private static AccentChoice _accent;

    /// <summary>Counts accent changes applied to a running window, so pages kept out of sight can tell theirs is stale.</summary>
    public static int RampVersion { get; private set; }

    /// <summary>Raised on the UI thread when Windows' accent color or high-contrast mode changes.</summary>
    public static event Action? SystemColorsChanged;
    /// <summary>Raised on the UI thread after the app accent or theme is applied.</summary>
    public static event Action? AccentChanged;

    public static bool IsHighContrast => Accessibility.HighContrast;

    /// <summary>Vibrant 24-bit RGB accent used to tint the dark obsidian radial artwork glow.</summary>
    public static uint CurrentAccentRgb() => _accent switch
    {
        AccentChoice.Green => 0x3FBF8Fu,
        AccentChoice.Gold => 0xD8B463u,
        _ => ToRgb(Settings.GetColorValue(UIColorType.Accent)),
    };

    private static uint ToRgb(Color c) => ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;

    /// <summary>Watches Windows accent color and high-contrast changes for the session.</summary>
    public static void WatchSystem(DispatcherQueue dispatcher)
    {
        _dispatcher = dispatcher;
        if (_watching) return;
        _watching = true;
        // UISettings.ColorValuesChanged also fires on High Contrast changes; AccessibilitySettings.HighContrastChanged
        // requires a UWP CoreWindow and throws COMException (0x80070490) in WinUI 3 desktop apps.
        Settings.ColorValuesChanged += OnSystemColorsChanged;
    }

    public static void UnwatchSystem()
    {
        if (!_watching) return;
        _watching = false;
        Settings.ColorValuesChanged -= OnSystemColorsChanged;
        _dispatcher = null;
    }

    private static void OnSystemColorsChanged(UISettings sender, object args) =>
        _dispatcher?.Enqueue(() => SystemColorsChanged?.Invoke());

    private static Color[] ResolveRamp() => _accent switch
    {
        AccentChoice.Green => Green,
        AccentChoice.Gold => Gold,
        _ => SystemRamp(),
    };

    internal static bool RampsEqual(Color[]? a, Color[] b)
    {
        if (a == null || a.Length != b.Length) return false;
        for (var i = 0; i < b.Length; i++)
            if (a[i] != b[i]) return false;
        return true;
    }

    internal static bool ShouldDoubleFlipTheme(bool hasApplied, Color[]? previousRamp, Color[] nextRamp) =>
        hasApplied && !RampsEqual(previousRamp, nextRamp);

    internal static bool ShouldNotifyAccent(bool hasApplied, uint previousRgb, uint nextRgb, bool rampChanged) =>
        !hasApplied || previousRgb != nextRgb || rampChanged;

    private static void WriteRampResources(Color[] ramp)
    {
        if (RampsEqual(_resourceRamp, ramp)) return;
        var resources = Application.Current.Resources;
        for (var i = 0; i < Keys.Length; i++) resources[Keys[i]] = ramp[i];
        _resourceRamp = ramp;
    }

    /// <summary>Sets the accent ramp before any view exists, so every brush starts in it.</summary>
    public static void ApplyAccent(AccentChoice accent)
    {
        _accent = accent;
        WriteRampResources(ResolveRamp());
    }

    /// <summary>Applies the theme and accent to a running window.</summary>
    public static void Apply(Window window, FrameworkElement root, AppearanceChoice appearance, AccentChoice accent)
    {
        _accent = accent;
        var ramp = ResolveRamp();
        var rampChanged = !RampsEqual(_appliedRamp, ramp);
        WriteRampResources(ramp);

        var theme = appearance switch
        {
            AppearanceChoice.Light => ElementTheme.Light,
            AppearanceChoice.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };
        var accentRgb = CurrentAccentRgb();
        if (ShouldDoubleFlipTheme(_hasApplied, _appliedRamp, ramp))
        {
            // Switching away and back makes every ThemeResource re-resolve, so an accent
            // changed at run time reaches brushes that already exist.
            root.RequestedTheme = root.ActualTheme == ElementTheme.Dark ? ElementTheme.Light : ElementTheme.Dark;
            root.RequestedTheme = theme;
            RampVersion++;
        }
        else if (root.RequestedTheme != theme)
        {
            root.RequestedTheme = theme;
        }

        if (!_hasApplied || _appliedTheme != theme)
        {
            window.AppWindow.TitleBar.PreferredTheme = theme switch
            {
                ElementTheme.Light => Microsoft.UI.Windowing.TitleBarTheme.Light,
                ElementTheme.Dark => Microsoft.UI.Windowing.TitleBarTheme.Dark,
                _ => Microsoft.UI.Windowing.TitleBarTheme.UseDefaultAppMode,
            };
        }
        ColorCaptions(window, root.ActualTheme);

        var notifyAccent = ShouldNotifyAccent(_hasApplied, _appliedAccentRgb, accentRgb, rampChanged);
        _hasApplied = true;
        _appliedRamp = ramp;
        _appliedTheme = theme;
        _appliedAccentRgb = accentRgb;
        if (notifyAccent) AccentChanged?.Invoke();
    }

    /// <summary>
    /// The system draws the caption buttons, and with content in the title bar it drew them in
    /// Windows' theme, not the app's: white glyphs on a Light app over a Dark system. Fluent's
    /// caption colours for the app's actual theme. Glyph colours ignore alpha, so they are opaque.
    /// High Contrast leaves the caption colours to Windows so system contrast tokens stay intact.
    /// </summary>
    public static void ColorCaptions(Window window, ElementTheme theme)
    {
        var bar = window.AppWindow.TitleBar;
        if (Accessibility.HighContrast)
        {
            bar.ButtonForegroundColor = bar.ButtonHoverForegroundColor = bar.ButtonPressedForegroundColor = null;
            bar.ButtonInactiveForegroundColor = null;
            bar.ButtonBackgroundColor = bar.ButtonInactiveBackgroundColor = null;
            bar.ButtonHoverBackgroundColor = bar.ButtonPressedBackgroundColor = null;
            return;
        }
        var dark = theme == ElementTheme.Dark;
        var ink = dark ? Hex(0xFFFFFF) : Hex(0x1B1B1B);
        bar.ButtonForegroundColor = bar.ButtonHoverForegroundColor = bar.ButtonPressedForegroundColor = ink;
        bar.ButtonInactiveForegroundColor = dark ? Hex(0x717171) : Hex(0xA0A0A0);
        bar.ButtonBackgroundColor = bar.ButtonInactiveBackgroundColor = Colors.Transparent;
        bar.ButtonHoverBackgroundColor = dark ? ColorHelper.FromArgb(0x0F, 0xFF, 0xFF, 0xFF) : ColorHelper.FromArgb(0x09, 0, 0, 0);
        bar.ButtonPressedBackgroundColor = dark ? ColorHelper.FromArgb(0x0A, 0xFF, 0xFF, 0xFF) : ColorHelper.FromArgb(0x06, 0, 0, 0);
    }

    /// <summary>The swatch colour shown in Settings for each choice.</summary>
    public static Color Swatch(AccentChoice choice, ElementTheme theme = ElementTheme.Light) => choice switch
    {
        AccentChoice.Green => theme == ElementTheme.Dark ? Green[5] : Green[2],
        AccentChoice.Gold => theme == ElementTheme.Dark ? Gold[5] : Gold[2],
        _ => Settings.GetColorValue(UIColorType.Accent),
    };

    private static Color[] SystemRamp()
    {
        var dark1 = EnsureContrast(Settings.GetColorValue(UIColorType.AccentDark1), Hex(0xF9F9F9), lighten: false);
        var light2 = EnsureContrast(Settings.GetColorValue(UIColorType.AccentLight2), Hex(0x2C2C2C), lighten: true);
        var light3 = EnsureContrast(Settings.GetColorValue(UIColorType.AccentLight3), Hex(0x2C2C2C), lighten: true);
        return
        [
            Settings.GetColorValue(UIColorType.AccentDark3), Settings.GetColorValue(UIColorType.AccentDark2),
            dark1, Settings.GetColorValue(UIColorType.Accent),
            Settings.GetColorValue(UIColorType.AccentLight1), light2, light3,
        ];
    }

    /// <summary>
    /// Ensures system accent text colours meet WCAG AA (4.5:1) even when Windows chooses a dark
    /// system accent (such as dark red) whose light ramp sits near 2.2:1 against dark surfaces.
    /// </summary>
    internal static Color EnsureContrast(Color color, Color surface, bool lighten, double minimumRatio = 4.5)
    {
        if (ContrastRatio(color, surface) >= minimumRatio) return color;
        var target = lighten ? Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xFF, 0, 0, 0);
        double low = 0, high = 1;
        for (var i = 0; i < 16; i++)
        {
            var mid = (low + high) / 2;
            var candidate = Blend(color, target, mid);
            if (ContrastRatio(candidate, surface) >= minimumRatio) high = mid;
            else low = mid;
        }
        return Blend(color, target, high);
    }

    internal static double ContrastRatio(Color a, Color b)
    {
        var l1 = RelativeLuminance(a);
        var l2 = RelativeLuminance(b);
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    private static double RelativeLuminance(Color c)
    {
        static double Linear(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
    }

    private static Color Blend(Color a, Color b, double t) => Color.FromArgb(
        0xFF,
        (byte)Math.Round(a.R + (b.R - a.R) * t),
        (byte)Math.Round(a.G + (b.G - a.G) * t),
        (byte)Math.Round(a.B + (b.B - a.B) * t));

    private static Color Hex(uint rgb) => Color.FromArgb(0xFF, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
}
