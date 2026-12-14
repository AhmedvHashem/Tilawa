using Windows.UI;
using TilawaWindows;
using TilawaWindows.DesignSystem;

namespace TilawaWindowsTests;

public static partial class Program
{
    private static void TestThemeContrast()
    {
        var darkSurface = Color.FromArgb(0xFF, 0x2C, 0x2C, 0x2C);
        var darkRed = Color.FromArgb(0xFF, 0xA4, 0x26, 0x2C);
        Assert(ThemeService.ContrastRatio(darkRed, darkSurface) < 4.5, "Dark red starts below 4.5:1 against dark card");
        var raised = ThemeService.EnsureContrast(darkRed, darkSurface, lighten: true);
        Assert(ThemeService.ContrastRatio(raised, darkSurface) >= 4.5, "Lightened accent reaches >= 4.5:1 contrast");

        var lightSurface = Color.FromArgb(0xFF, 0xF9, 0xF9, 0xF9);
        var greenDark1 = Color.FromArgb(0xFF, 0x1B, 0x7A, 0x5A);
        var kept = ThemeService.EnsureContrast(greenDark1, lightSurface, lighten: false);
        Assert(kept == greenDark1, "Accessible accent stays unmodified");

        Color[] rampA = [Color.FromArgb(0xFF, 1, 2, 3), Color.FromArgb(0xFF, 4, 5, 6)];
        Color[] rampASame = [Color.FromArgb(0xFF, 1, 2, 3), Color.FromArgb(0xFF, 4, 5, 6)];
        Color[] rampB = [Color.FromArgb(0xFF, 1, 2, 3), Color.FromArgb(0xFF, 7, 8, 9)];
        Assert(ThemeService.RampsEqual(rampA, rampASame), "Equal accent ramps compare equal");
        Assert(!ThemeService.RampsEqual(null, rampA) && !ThemeService.RampsEqual(rampA, rampB), "Null or different accent ramps differ");
        Assert(!ThemeService.ShouldDoubleFlipTheme(false, null, rampA), "Initial apply skips RequestedTheme double-flip");
        Assert(!ThemeService.ShouldDoubleFlipTheme(true, rampA, rampASame), "Unchanged accent ramp skips double-flip");
        Assert(ThemeService.ShouldDoubleFlipTheme(true, rampA, rampB), "Changed accent ramp requests theme double-flip");
        Assert(ThemeService.ShouldNotifyAccent(false, 0x3FBF8Fu, 0x3FBF8Fu, false), "Initial apply notifies AccentChanged");
        Assert(!ThemeService.ShouldNotifyAccent(true, 0x3FBF8Fu, 0x3FBF8Fu, false), "Unchanged accent skips AccentChanged");
        Assert(ThemeService.ShouldNotifyAccent(true, 0x3FBF8Fu, 0xD8B463u, false), "Changed accent RGB notifies AccentChanged");
        Assert(ThemeService.ShouldNotifyAccent(true, 0x3FBF8Fu, 0x3FBF8Fu, true), "Changed accent ramp notifies AccentChanged");

        static Color AlphaOver(byte alpha, byte fgRgb, Color bg) => Color.FromArgb(
            0xFF,
            (byte)Math.Round(bg.R * (1 - alpha / 255.0) + fgRgb * (alpha / 255.0)),
            (byte)Math.Round(bg.G * (1 - alpha / 255.0) + fgRgb * (alpha / 255.0)),
            (byte)Math.Round(bg.B * (1 - alpha / 255.0) + fgRgb * (alpha / 255.0)));

        var lightPaneBase = Color.FromArgb(0xFF, 0xF3, 0xF3, 0xF3);
        var lightPaneHover = Color.FromArgb(0xFF, 0xEA, 0xEA, 0xEA);
        var lightMuted = AlphaOver(0x90, 0x00, lightPaneBase);
        var lightMutedHover = AlphaOver(0x90, 0x00, lightPaneHover);
        Assert(ThemeService.ContrastRatio(lightMuted, lightPaneBase) >= 4.5, "Light played muted ink reaches >= 4.5:1 on pane base");
        Assert(ThemeService.ContrastRatio(lightMutedHover, lightPaneHover) >= 4.5, "Light played muted ink reaches >= 4.5:1 on row hover");

        var darkPaneBase = Color.FromArgb(0xFF, 0x20, 0x20, 0x20);
        var darkPaneHover = Color.FromArgb(0xFF, 0x2D, 0x2D, 0x2D);
        var darkMuted = AlphaOver(0x87, 0xFF, darkPaneBase);
        var darkMutedHover = AlphaOver(0x87, 0xFF, darkPaneHover);
        Assert(ThemeService.ContrastRatio(darkMuted, darkPaneBase) >= 4.5, "Dark played muted ink reaches >= 4.5:1 on pane base");
        Assert(ThemeService.ContrastRatio(darkMutedHover, darkPaneHover) >= 4.5, "Dark played muted ink reaches >= 4.5:1 on row hover");
    }
}
