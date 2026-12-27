using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Shapes;
using Windows.UI.Text;
using TilawaWindows.Platform;
using TilawaWindows.Playback;

namespace TilawaWindows.DesignSystem;

/// <summary>Segoe Fluent Icons code points.</summary>
public static class Glyph
{
    public const string Play = "", Pause = "", StarOutline = "\uE734", RepeatOne = "\uE8ED", More = "",
        Close = "", Chevron = "", Download = "", Previous = "", Next = "",
        Volume = "", Add = "", Home = "", Person = "", History = "",
        List = "", Star = "", Search = "", Warning = "", Music = "",
        Grip = "", Folder = "", ChevronDown = "";
}

/// <summary>Builders for the small views every page shares.</summary>
public static class V
{
    private static readonly Dictionary<string, Style> Styles = new(StringComparer.Ordinal);

    public static Style Style(string key) =>
        Styles.TryGetValue(key, out var style) ? style : Styles[key] = (Style)Application.Current.Resources[key];

    public static TextBlock Text(string text, double size = 13, string style = "PrimaryText", bool semibold = false)
    {
        var block = new TextBlock { Text = text, FontSize = size, Style = Style(style) };
        if (semibold) block.FontWeight = FontWeights.SemiBold;
        return block;
    }

    public static TextBlock Secondary(string text, double size = 12) => Text(text, size, "SecondaryText");

    public static TextBlock Arabic(string text, double size = 14) => Text(text, size, "ArabicText");

    public static FontIcon Icon(string glyph, double size = 12, string? style = null)
    {
        var icon = new FontIcon { Glyph = glyph, FontSize = size };
        if (style != null) icon.Style = Style(style);
        return icon;
    }

    public static StackPanel HStack(double spacing, params UIElement?[] children) => Stack(Orientation.Horizontal, spacing, children);

    public static StackPanel VStack(double spacing, params UIElement?[] children) => Stack(Orientation.Vertical, spacing, children);

    private static StackPanel Stack(Orientation orientation, double spacing, UIElement?[] children)
    {
        var stack = new StackPanel { Orientation = orientation, Spacing = spacing };
        foreach (var child in children)
            if (child != null) stack.Children.Add(child);
        if (orientation == Orientation.Horizontal) stack.VerticalAlignment = VerticalAlignment.Center;
        return stack;
    }

    /// <summary>A grid with the given column widths: a number is pixels, "*" fills, "auto" sizes to content.</summary>
    public static Grid Columns(double spacing, params object[] widths)
    {
        var grid = new Grid { ColumnSpacing = spacing };
        foreach (var width in widths)
            grid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = width switch
                {
                    "*" => new GridLength(1, GridUnitType.Star),
                    "auto" => GridLength.Auto,
                    double d => new GridLength(d),
                    int i => new GridLength(i),
                    _ => GridLength.Auto,
                },
            });
        return grid;
    }

    public static T At<T>(this T element, int column, int row = 0) where T : FrameworkElement
    {
        Grid.SetColumn(element, column);
        Grid.SetRow(element, row);
        return element;
    }

    public static void Add(this Panel panel, params UIElement?[] children)
    {
        foreach (var child in children)
            if (child != null) panel.Children.Add(child);
    }

    public static T Named<T>(this T element, string name) where T : DependencyObject
    {
        AutomationProperties.SetName(element, name);
        return element;
    }

    public static T Tip<T>(this T element, string tip) where T : DependencyObject
    {
        ToolTipService.SetToolTip(element, tip);
        AutomationProperties.SetName(element, tip);
        return element;
    }

    public static Button IconButton(string glyph, string label, Action click, double size = 32, double glyphSize = 12)
    {
        var button = new Button { Style = Style("SubtleButton"), Width = size, Height = size, Content = Icon(glyph, glyphSize) };
        button.Tip(label).Click += (_, _) => click();
        return button;
    }

    public static Button Button(string title, string? glyph, Action click, bool accent = false)
    {
        var button = new Button
        {
            Content = glyph == null ? title : HStack(8, Icon(glyph, 12), new TextBlock { Text = title }),
        };
        if (accent) button.Style = Style("AccentButtonStyle");
        button.Named(title).Click += (_, _) => click();
        return button;
    }

    /// <summary>A placeholder until downloads exist: an icon button shaped like the favorite star, always disabled.</summary>
    public static Button DownloadButton() =>
        new Button { Style = Style("StarButton"), Width = 32, Height = 32, Content = Icon(Glyph.Download, 13), IsEnabled = false }
            .Tip(L.T("Download"));

    /// <summary>A 4px capability tag: Verse Sync in the accent, Full Audio neutral.</summary>
    public static Border Tag(string text, bool accent = true, UIElement? icon = null)
    {
        var label = new TextBlock { Text = text, Style = Style(accent ? "TagText" : "NeutralTagText") };
        UIElement child = icon == null ? label : HStack(5, icon, label);
        return new Border { Style = Style(accent ? "TagBorder" : "NeutralTagBorder"), Child = child };
    }

    /// <summary>The pill for the āyah position and verified timing.</summary>
    public static Border Pill(string text) =>
        new() { Style = Style("PillBorder"), Child = new TextBlock { Text = text, Style = Style("TagText") } };

    /// <summary>The design's Verse Sync waveform, which Segoe Fluent Icons lacks: five round-capped strokes on a 12-unit grid.</summary>
    public static PathIcon Waveform(double size, string? style = null)
    {
        var k = size / 12;
        var strokes = new GeometryGroup();
        foreach (var (x, y, w, h) in new[] { (0.4, 5.4, 2.2, 1.2), (2.9, 2.4, 1.2, 7.2), (5.4, 0.6, 1.2, 10.8), (7.9, 2.8, 1.2, 6.4), (9.4, 5.4, 2.2, 1.2) })
            strokes.Children.Add(new RectangleGeometry { Rect = new Windows.Foundation.Rect(x * k, y * k, w * k, h * k) });
        var icon = new PathIcon { Data = strokes, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        if (style != null) icon.Style = Style(style);
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        return icon;
    }

    /// <summary>
    /// The reader's mark, which Segoe Fluent Icons lacks: one line in focus between two faded ones, on a
    /// 16-unit grid. Each icon is as large as its own lines, so nothing depends on where a PathIcon puts its path.
    /// </summary>
    public static Grid ReaderIcon(double size, string? style = null)
    {
        var k = size / 16;
        PathIcon Lines(double width, double thickness, double opacity, params double[] tops)
        {
            var lines = new GeometryGroup();
            foreach (var top in tops)
                lines.Children.Add(new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, top * k, width * k, thickness * k) });
            var icon = new PathIcon
            {
                Data = lines, Width = width * k, Height = (tops[^1] + thickness) * k, Opacity = opacity,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            };
            if (style != null) icon.Style = Style(style);
            return icon;
        }
        var mark = new Grid { Width = size, Height = size };
        mark.Children.Add(Lines(6, 1.5, 0.4, 0, 8));
        mark.Children.Add(Lines(12, 2, 1, 0));
        AutomationProperties.SetAccessibilityView(mark, AccessibilityView.Raw);
        return mark;
    }

    private static readonly FontFamily TileSerif = new("Sitka Display");

    /// <summary>
    /// A tile's letter or number, in the interface language. The tile styles draw Arabic in the
    /// Quran font; anything else takes Windows' reading serif, a size smaller to match.
    /// </summary>
    public static TextBlock TileText(TextBlock block, string text, double size)
    {
        block.Text = text;
        if (Platform.Text.IsArabic(text))
        {
            block.ClearValue(TextBlock.FontFamilyProperty);
            block.FontSize = size;
        }
        else
        {
            block.FontFamily = TileSerif;
            block.FontSize = size * 0.8;
        }
        return block;
    }

    /// <summary>Sets calligraphic reciter artwork on a tile's TextBlock, wrapping long multi-word names.</summary>
    public static TextBlock BindReciterArtwork(TextBlock block, string artworkName, double fontSize, bool compact = false)
    {
        var wraps = !compact && artworkName.Length > 12 && artworkName.Contains(' ');
        var effective = wraps ? fontSize * 0.72 : fontSize;
        block.Text = artworkName;
        block.FontSize = effective;
        block.FlowDirection = Platform.Text.IsArabic(artworkName) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        block.TextWrapping = wraps ? TextWrapping.Wrap : TextWrapping.NoWrap;
        block.MaxLines = wraps ? 2 : 1;
        block.MaxWidth = wraps ? 240 : double.PositiveInfinity;
        block.LineHeight = wraps ? effective * 1.1 : 0;
        block.LineStackingStrategy = wraps ? LineStackingStrategy.BlockLineHeight : LineStackingStrategy.MaxHeight;
        // Aref Ruqaa's tall ascender shifts bare strokes downward; lift slightly to optically center.
        block.Margin = new Thickness(0, 0, 0, effective * 0.14);
        return block;
    }

    private static (uint Rgb, RadialGradientBrush Brush)? _backdrop;

    /// <summary>
    /// The glow as a XAML gradient, one brush for every tile. An ImageBrush of a rendered PNG
    /// went blank on every theme switch, and showed the card's gray until it decoded.
    /// </summary>
    private static RadialGradientBrush Backdrop(uint accentRgb)
    {
        if (_backdrop?.Rgb != accentRgb)
        {
            var (center, edge) = SurahArtwork.BackdropArgb(accentRgb);
            var brush = new RadialGradientBrush { RadiusX = 0.72, RadiusY = 0.72 };
            brush.GradientStops.Add(new GradientStop { Color = Argb(center), Offset = 0 });
            brush.GradientStops.Add(new GradientStop { Color = Argb(edge), Offset = 1 });
            _backdrop = (accentRgb, brush);
        }
        return _backdrop.Value.Brush;
    }

    private static Windows.UI.Color Argb(int argb) =>
        Microsoft.UI.ColorHelper.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    /// <summary>
    /// Applies the Option 3 accent-tinted dark obsidian radial glow backdrop to a reciter tile,
    /// keeping it synced when the user switches accents in Settings.
    /// </summary>
    public static void ApplyArtworkBackdrop(Border tile, bool withHairlineBorder = false)
    {
        if (withHairlineBorder) tile.Style = Style("SurahTileBorder");
        var subscribed = false;
        void Refresh()
        {
            if (ThemeService.IsHighContrast)
            {
                tile.ClearValue(Border.BackgroundProperty);
            }
            else
            {
                tile.Background = Backdrop(ThemeService.CurrentAccentRgb());
            }
            if (withHairlineBorder && tile.XamlRoot is { } root && root.RasterizationScale > 0)
                tile.BorderThickness = new Thickness(ThemeService.IsHighContrast ? 1 : 1 / root.RasterizationScale);
        }
        Refresh();
        tile.Loaded += (_, _) =>
        {
            Refresh();
            if (!subscribed)
            {
                subscribed = true;
                ThemeService.AccentChanged += Refresh;
            }
        };
        tile.Unloaded += (_, _) =>
        {
            if (subscribed)
            {
                subscribed = false;
                ThemeService.AccentChanged -= Refresh;
            }
        };
    }

    public static Border ReciterTile(string artworkName, double fontSize, double? size = null, double radius = 0)
    {
        var compact = size is double sideLen && sideLen < 96;
        var text = BindReciterArtwork(new TextBlock { Style = Style("ReciterTileInk") }, artworkName, fontSize, compact);
        var tile = new Border
        {
            Style = Style("ReciterTileBorder"),
            CornerRadius = new CornerRadius(radius),
            Padding = compact ? new Thickness(5, 4, 5, 4) : new Thickness(14, 10, 14, 10),
            Child = new Viewbox
            {
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                Child = text,
            },
        };
        ApplyArtworkBackdrop(tile, withHairlineBorder: radius > 0);
        if (size is double side) { tile.Width = side; tile.Height = side; }
        AutomationProperties.SetAccessibilityView(tile, AccessibilityView.Raw);
        return tile;
    }

    public static Border NumberTile(int number, double size, double fontSize, double radius = 8)
    {
        var tile = new Border
        {
            Style = Style("NumberTileBorder"),
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(radius),
            Child = TileText(new TextBlock { Style = Style("OrnamentInk") }, L.Number(number), fontSize),
        };
        AutomationProperties.SetAccessibilityView(tile, AccessibilityView.Raw);
        return tile;
    }

    /// <summary>
    /// Calligraphic surah artwork tile matching the SMTC thumbnail (dark obsidian base, accent-tinted
    /// radial glow, and gold-leaf surah-name calligraphy). Shared by PlayerBar and History.
    /// </summary>
    public static FrameworkElement SurahTile(int? chapterId, double size, double radius = 10)
    {
        if (chapterId is not int id)
        {
            var empty = new Grid { Width = size, Height = size };
            empty.Add(
                new Rectangle { Style = Style("EmptyTile"), RadiusX = radius, RadiusY = radius },
                Icon(Glyph.Music, Math.Round(size * 0.30), "TertiaryIcon"));
            AutomationProperties.SetAccessibilityView(empty, AccessibilityView.Raw);
            return empty;
        }
        if (id is < 1 or > 114) return NumberTile(id, size, size * 0.42, radius);

        var decodePx = (int)Math.Ceiling(size * 2);
        var tile = new Border
        {
            Style = Style("SurahTileBorder"),
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(radius),
            // The calligraphy is a picture of Arabic script; right-to-left layout must not mirror it.
            FlowDirection = FlowDirection.LeftToRight,
            Background = Backdrop(ThemeService.CurrentAccentRgb()),
        };
        var generation = 0;
        uint? requestedAccent = null;
        var hasBitmap = false;
        var subscribed = false;
        var isLoaded = false;
        ImageBrush? imageBrush = null;

        void UpdateBorder()
        {
            if (tile.XamlRoot is { } root && root.RasterizationScale > 0)
                tile.BorderThickness = new Thickness(ThemeService.IsHighContrast ? 1 : 1 / root.RasterizationScale);
        }

        void UpdateImage()
        {
            UpdateBorder();
            var accentRgb = ThemeService.CurrentAccentRgb();
            if (requestedAccent == accentRgb && hasBitmap) return;
            requestedAccent = accentRgb;
            hasBitmap = false;
            var gen = ++generation;
            var dispatcher = tile.DispatcherQueue;
            _ = LoadSurahTileAsync(id, accentRgb, dispatcher, path =>
            {
                if (gen != generation || !isLoaded)
                {
                    if (requestedAccent == accentRgb && !hasBitmap) requestedAccent = null;
                    return;
                }
                if (path != null)
                {
                    hasBitmap = true;
                    var source = new BitmapImage(new Uri(path))
                    {
                        DecodePixelWidth = decodePx,
                        DecodePixelType = DecodePixelType.Physical,
                    };
                    if (imageBrush == null)
                    {
                        imageBrush = new ImageBrush { ImageSource = source, Stretch = Stretch.UniformToFill };
                        tile.Background = imageBrush;
                    }
                    else
                    {
                        imageBrush.ImageSource = source;
                        if (!ReferenceEquals(tile.Background, imageBrush)) tile.Background = imageBrush;
                    }
                }
                else
                {
                    requestedAccent = null;
                    tile.Style = Style("NumberTileBorder");
                    tile.ClearValue(Border.BackgroundProperty);
                    tile.Child ??= TileText(new TextBlock { Style = Style("OrnamentInk") }, L.Number(id), size * 0.42);
                }
            });
        }

        tile.Loaded += (_, _) =>
        {
            isLoaded = true;
            if (!subscribed)
            {
                subscribed = true;
                ThemeService.AccentChanged += UpdateImage;
            }
            UpdateImage();
        };
        tile.Unloaded += (_, _) =>
        {
            isLoaded = false;
            generation++;
            if (!hasBitmap) requestedAccent = null;
            if (subscribed)
            {
                subscribed = false;
                ThemeService.AccentChanged -= UpdateImage;
            }
        };
        AutomationProperties.SetAccessibilityView(tile, AccessibilityView.Raw);
        return tile;
    }

    private static async Task LoadSurahTileAsync(int chapterId, uint accentRgb, DispatcherQueue dispatcher, Action<string?> apply)
    {
        string? path = null;
        try
        {
            path = await Task.Run(() => SurahArtwork.EnsureCachedFile(chapterId, accentRgb)).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            Diagnostics.Log($"Surah tile load failed for chapter {chapterId}: {error.GetType().Name}");
        }
        dispatcher.Enqueue(() => apply(path));
    }

    /// <summary>The edition and collection hero tile: a centred glyph over a short rule.</summary>
    public static Border OrnamentTile(UIElement glyph, bool favorites = false)
    {
        var grid = new Grid();
        grid.Children.Add(glyph);
        // Favorites shows its star alone; an edition or collection sits over the ornament rule.
        if (!favorites)
            grid.Children.Add(new Rectangle
            {
                Style = Style("OrnamentRule"),
                Width = 44,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 26),
            });
        var tile = new Border { Style = Style("OrnamentTileBorder"), Child = grid };
        AutomationProperties.SetAccessibilityView(tile, AccessibilityView.Raw);
        return tile;
    }

    /// <summary>A centred status: loading, empty, no results, failure.</summary>
    public static FrameworkElement StateMessage(string glyph, string title, string? message = null, string? action = null, Action? onAction = null) =>
        StateMessage(Icon(glyph, 32, "TertiaryIcon"), title, message, action, onAction);

    public static FrameworkElement StateMessage(UIElement icon, string title, string? message = null, string? action = null, Action? onAction = null)
    {
        var stack = VStack(6,
            icon,
            Text(title, 15, semibold: true),
            message == null ? null : new TextBlock
            {
                Text = message, Style = Style("SecondaryText"), TextWrapping = TextWrapping.Wrap, MaxWidth = 300,
                TextAlignment = TextAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
            },
            action == null || onAction == null ? null : Button(action, null, onAction, accent: true));
        foreach (var child in stack.Children.OfType<FrameworkElement>()) child.HorizontalAlignment = HorizontalAlignment.Center;
        if (stack.Children.Count > 1) ((FrameworkElement)stack.Children[1]).Margin = new Thickness(0, 6, 0, 0);
        if (action != null) ((FrameworkElement)stack.Children[^1]).Margin = new Thickness(0, 8, 0, 0);
        stack.HorizontalAlignment = HorizontalAlignment.Center;
        stack.VerticalAlignment = VerticalAlignment.Center;
        stack.Padding = new Thickness(24, 40, 24, 40);
        AutomationProperties.SetLiveSetting(stack, AutomationLiveSetting.Polite);
        return stack;
    }

    public static FrameworkElement Loading(string title)
    {
        var stack = VStack(10, new ProgressRing { IsActive = true, Width = 24, Height = 24 }, Secondary(title));
        foreach (var child in stack.Children.OfType<FrameworkElement>()) child.HorizontalAlignment = HorizontalAlignment.Center;
        stack.HorizontalAlignment = HorizontalAlignment.Center;
        stack.VerticalAlignment = VerticalAlignment.Center;
        return stack;
    }

    /// <summary>A page heading: the 24px title, a quiet count, and trailing actions.</summary>
    public static Grid Heading(string title, out TextBlock detail, UIElement? trailing = null)
    {
        var grid = Columns(10, "auto", "auto", "*", "auto");
        var heading = Text(title, 24, semibold: true);
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level1);
        detail = Secondary("");
        detail.VerticalAlignment = VerticalAlignment.Bottom;
        detail.Margin = new Thickness(0, 0, 0, 5);
        grid.Add(heading.At(0), detail.At(1));
        if (trailing is FrameworkElement element) grid.Add(element.At(3));
        return grid;
    }

    public static StackPanel Section(string title, string? detail = null)
    {
        var heading = Text(title, 14, semibold: true);
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        return HStack(8, heading, detail == null ? null : Secondary(detail));
    }

    public static Border Card(UIElement child) => new() { Style = Style("CardBorder"), Child = child };

    /// <summary>A row's bottom divider, one physical pixel tall: 1 epx spans two pixels at 125% and reads heavy.</summary>
    public static Rectangle RowDivider()
    {
        var line = new Rectangle { Style = Style("Hairline"), VerticalAlignment = VerticalAlignment.Bottom };
        // shortcut: keeps the scale it loaded at; a move to a monitor with another scale needs XamlRoot.Changed.
        line.Loaded += (_, _) => line.Height = 1 / line.XamlRoot.RasterizationScale;
        return line;
    }

    public static ScrollViewer Scroller(UIElement content, Thickness padding) => new()
    {
        Content = new Border { Padding = padding, Child = content },
        HorizontalScrollMode = ScrollMode.Disabled,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
    };

    /// <summary>A surah's names, English then Arabic on one line; the Arabic name shows whole or not at all.</summary>
    public static WholePairPanel SurahTitle(string title, string? arabic, out TextBlock english, double size = 13, double arabicSize = 14)
    {
        english = Text(title, size);
        return WholePair(english, arabic == null ? null : Arabic(arabic, arabicSize), 8);
    }

    /// <summary>Places <paramref name="secondary"/> beside <paramref name="primary"/> only when both fit whole.</summary>
    public static WholePairPanel WholePair(FrameworkElement primary, TextBlock? secondary, double spacing = 8)
    {
        var panel = new WholePairPanel(spacing);
        panel.Children.Add(primary);
        if (secondary != null)
        {
            secondary.TextTrimming = TextTrimming.None;
            panel.Children.Add(secondary);
        }
        return panel;
    }

    /// <summary>A name that opens its page, underlined under the pointer.</summary>
    public static LinkButton Link(UIElement content, Action open, string name) => new(content, open, name);

    public static LinkButton Link(string text, Action open, double size = 12, string style = "SecondaryText") =>
        new(Text(text, size, style), open, text);

    /// <summary>A name with its Arabic name after it, if any. The Arabic name shows whole or not at all.</summary>
    public static WholePairPanel WithArabic(FrameworkElement name, string? arabic, double size) =>
        WholePair(name, arabic == null ? null : Arabic(arabic, size), 6);

    public static T? Ancestor<T>(DependencyObject? element) where T : DependencyObject
    {
        while (element != null && element is not T) element = VisualTreeHelper.GetParent(element);
        return element as T;
    }

    /// <summary>A menu built lazily each time it opens, so unopened rows allocate no menu items.</summary>
    public static MenuFlyout Menu(Action<IList<MenuFlyoutItemBase>> build)
    {
        var flyout = new MenuFlyout();
        flyout.Opening += (_, _) =>
        {
            flyout.Items.Clear();
            build(flyout.Items);
        };
        return flyout;
    }

    public static MenuFlyoutItem Item(string text, Action? click, bool enabled = true)
    {
        var item = new MenuFlyoutItem { Text = text, IsEnabled = enabled && click != null };
        if (click != null) item.Click += (_, _) => click();
        return item;
    }

    /// <summary>The ⋯ button that opens a row's menu.</summary>
    public static Button MoreButton(MenuFlyout menu, string label)
    {
        var button = IconButton(Glyph.More, label, () => { }, 28, 14);
        ToolTipService.SetToolTip(button, L.T("More actions"));
        button.Flyout = menu;
        return button;
    }

    public static bool IsInsideButton(object? source, DependencyObject stop)
    {
        for (var element = source as DependencyObject; element != null && element != stop; element = VisualTreeHelper.GetParent(element))
            if (element is ButtonBase) return true;
        return false;
    }
}

/// <summary>Shows a primary label and an optional Arabic companion only when the companion fits completely.</summary>
public sealed partial class WholePairPanel(double spacing = 8) : Panel
{
    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        if (Children.Count == 0) return new Windows.Foundation.Size(0, 0);
        var primary = Children[0];
        var secondary = Children.Count > 1 ? Children[1] : null;
        var hasSecondary = secondary is { Visibility: Visibility.Visible } && (secondary is not TextBlock tb || tb.Text.Length > 0);
        var maxWidth = double.IsInfinity(availableSize.Width) ? double.MaxValue : availableSize.Width;

        primary.Measure(new Windows.Foundation.Size(maxWidth, availableSize.Height));
        if (!hasSecondary || secondary == null)
            return new Windows.Foundation.Size(Math.Min(primary.DesiredSize.Width, maxWidth), primary.DesiredSize.Height);

        secondary.Measure(new Windows.Foundation.Size(double.PositiveInfinity, availableSize.Height));
        var combined = primary.DesiredSize.Width + spacing + secondary.DesiredSize.Width;
        if (combined <= maxWidth + 0.5)
            return new Windows.Foundation.Size(combined, Math.Max(primary.DesiredSize.Height, secondary.DesiredSize.Height));

        return new Windows.Foundation.Size(Math.Min(primary.DesiredSize.Width, maxWidth), primary.DesiredSize.Height);
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        if (Children.Count == 0) return finalSize;
        var primary = Children[0];
        var secondary = Children.Count > 1 ? Children[1] : null;
        var hasSecondary = secondary is { Visibility: Visibility.Visible } && (secondary is not TextBlock tb || tb.Text.Length > 0);
        var fitsSecondary = hasSecondary && secondary != null && primary.DesiredSize.Width + spacing + secondary.DesiredSize.Width <= finalSize.Width + 0.5;
        var primaryWidth = fitsSecondary ? primary.DesiredSize.Width : Math.Min(primary.DesiredSize.Width, finalSize.Width);
        primary.Arrange(new Windows.Foundation.Rect(0, Math.Max(0, (finalSize.Height - primary.DesiredSize.Height) / 2), primaryWidth, primary.DesiredSize.Height));

        if (secondary != null)
        {
            if (fitsSecondary)
            {
                if (secondary.Opacity != 1) secondary.Opacity = 1;
                secondary.Arrange(new Windows.Foundation.Rect(primaryWidth + spacing, Math.Max(0, (finalSize.Height - secondary.DesiredSize.Height) / 2), secondary.DesiredSize.Width, secondary.DesiredSize.Height));
            }
            else
            {
                if (secondary.Opacity != 0) secondary.Opacity = 0;
                secondary.Arrange(new Windows.Foundation.Rect(0, 0, 0, 0));
            }
        }
        return finalSize;
    }
}

/// <summary>Flows children horizontally and wraps onto new lines when width runs out.</summary>
public sealed partial class WrapPanel : Panel
{
    public double HorizontalSpacing { get; set; } = 6;
    public double VerticalSpacing { get; set; } = 8;

    /// <summary>The width of every child on one line, as of the last measure.</summary>
    public double NaturalWidth { get; private set; }

    protected override Windows.Foundation.Size MeasureOverride(Windows.Foundation.Size availableSize)
    {
        var maxWidth = double.IsInfinity(availableSize.Width) ? double.MaxValue : availableSize.Width;
        double x = 0, y = 0, lineHeight = 0, width = 0;
        NaturalWidth = 0;
        foreach (var child in Children)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            child.Measure(new Windows.Foundation.Size(maxWidth, double.PositiveInfinity));
            var size = child.DesiredSize;
            NaturalWidth += (NaturalWidth > 0 ? HorizontalSpacing : 0) + size.Width;
            if (x > 0 && x + HorizontalSpacing + size.Width > maxWidth)
            {
                y += lineHeight + VerticalSpacing;
                x = 0;
                lineHeight = 0;
            }
            if (x > 0) x += HorizontalSpacing;
            x += size.Width;
            lineHeight = Math.Max(lineHeight, size.Height);
            width = Math.Max(width, x);
        }
        return new Windows.Foundation.Size(width, y + lineHeight);
    }

    protected override Windows.Foundation.Size ArrangeOverride(Windows.Foundation.Size finalSize)
    {
        // Layout rounding can arrange the panel a fraction narrower than it measured. Without the
        // slack the last child wrapped onto a line below the panel, under whatever comes next.
        var maxWidth = finalSize.Width + 1;
        double x = 0, y = 0, lineHeight = 0;
        var line = new List<(UIElement Element, double X, Windows.Foundation.Size Size)>();
        void Flush()
        {
            foreach (var (element, left, size) in line)
                element.Arrange(new Windows.Foundation.Rect(left, y + (lineHeight - size.Height) / 2, size.Width, size.Height));
            line.Clear();
        }
        foreach (var child in Children)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            var size = child.DesiredSize;
            if (x > 0 && x + HorizontalSpacing + size.Width > maxWidth)
            {
                Flush();
                y += lineHeight + VerticalSpacing;
                x = 0;
                lineHeight = 0;
            }
            if (x > 0) x += HorizontalSpacing;
            line.Add((child, x, size));
            x += size.Width;
            lineHeight = Math.Max(lineHeight, size.Height);
        }
        Flush();
        return new Windows.Foundation.Size(finalSize.Width, y + lineHeight);
    }
}

/// <summary>A name link: plain text, a hand cursor and an underline under the pointer.</summary>
public sealed partial class LinkButton : Button
{
    private static InputSystemCursor? _handCursor;

    public LinkButton(UIElement content, Action open, string name)
    {
        Style = V.Style("NameLinkStyle");
        Content = content;
        ProtectedCursor = _handCursor ??= InputSystemCursor.Create(InputSystemCursorShape.Hand);
        AutomationProperties.SetName(this, name);
        PointerEntered += (_, _) => Underline(true);
        PointerExited += (_, _) => Underline(false);
        Unloaded += (_, _) => Underline(false);
        Click += (_, _) => open();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new LinkPeer(this);

    /// <summary>Narrator reads a name link as a link, not a button.</summary>
    private sealed partial class LinkPeer(Button owner) : ButtonAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Hyperlink;
    }

    private void Underline(bool on)
    {
        var decoration = on ? TextDecorations.Underline : TextDecorations.None;
        if (Content is TextBlock text)
        {
            if (text.TextDecorations != decoration) text.TextDecorations = decoration;
        }
        else if (Content is Panel panel)
        {
            foreach (var block in panel.Children.OfType<TextBlock>())
                if (block.TextDecorations != decoration) block.TextDecorations = decoration;
        }
    }
}
