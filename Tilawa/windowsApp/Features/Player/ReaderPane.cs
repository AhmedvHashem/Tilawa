using System;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.UI.ViewManagement;
using TilawaWindows.DesignSystem;
using TilawaWindows.Platform;
using TilawaWindows.Playback;
using TilawaWindows.Shell;

namespace TilawaWindows.Features.Player;

/// <summary>
/// The read-along pane, in the queue's slot beside the page. It keeps the recited āyah in view and in
/// focus until the listener scrolls by hand; Return to Recitation resumes that. Clicking the text never seeks.
/// </summary>
public sealed partial class ReaderPane : UserControl, IDisposable
{
    public static readonly double[] Sizes = [22, 26, 30, 36, 44];

    // The font's own line is 1.76 of its size; the rest is the room between lines.
    private const double LineHeight = 2.05;
    // The width, in ems, of the font's marker for āyah 1. No other font draws U+FC00 that wide.
    private const double MarkerWidth = 1595.0 / 2048;
    private static readonly SolidColorBrush Clear = new(Colors.Transparent);
    private static readonly FontFamily DotFont = new("Segoe UI");
    private static readonly UISettings Motion = new();

    private readonly NowPlaying _nowPlaying;
    private readonly AppRouter _router;
    private readonly Preferences _preferences;
    private readonly List<TextBlock> _text = [];
    private readonly StackPanel _rows = new() { FlowDirection = FlowDirection.RightToLeft, Padding = new Thickness(14, 0, 14, 0) };
    private readonly Border _room;
    private readonly ScrollViewer _scroller;
    private readonly StackPanel _credits;
    private readonly ContentControl _message = new() { IsTabStop = false, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly Button _return;
    private readonly ReaderTextMenu _textMenu;
    private readonly TextBlock _accentProbe = new() { Style = V.Style("AccentText"), Width = 0, Height = 0, Opacity = 0, IsHitTestVisible = false };
    private ReaderSurah? _shown;
    private int _messageShown;
    private bool _follows = true;
    private bool _timed;
    // An animated scroll is on its way. A jump during it would send the view to an end of the text.
    private bool _gliding;

    public ReaderPane(NowPlaying nowPlaying, AppRouter router, Preferences preferences)
    {
        _nowPlaying = nowPlaying;
        _router = router;
        _preferences = preferences;

        // WinUI falls back to another font in silence, and any other font draws this text with wrong marks
        // and no āyah markers, so a font that did not load must not pass unseen.
        var marker = new TextBlock { Text = "\uFC00", Style = V.Style("ReaderText"), FontSize = 100 };
        marker.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        if (Math.Abs(marker.DesiredSize.Width - MarkerWidth * 100) > 1)
        {
            Diagnostics.Log("The Quran font did not load");
            Debug.Fail("The Quran font did not load");
        }

        _scroller = V.Scroller(_rows, default);
        _room = (Border)_scroller.Content;
        // The text is the pane's tab stop, where the arrow keys scroll it. Without one, Tab went straight to the
        // link after the last āyah and threw the view to the end of the surah.
        _scroller.IsTabStop = true;
        _scroller.UseSystemFocusVisuals = true;
        // Scrolling by hand suspends following. Only input does: the pane's own scrolling raises none of these.
        _scroller.AddHandler(PointerWheelChangedEvent, new PointerEventHandler((_, _) => Browse()), true);
        _scroller.DirectManipulationStarted += (_, _) => Browse();
        _scroller.ViewChanged += (_, e) =>
        {
            // The animated scroll ended. Whatever it kept waiting follows now.
            if (e.IsIntermediate || !_gliding) return;
            _gliding = false;
            Jump();
        };
        _scroller.AddHandler(PointerPressedEvent, new PointerEventHandler((_, e) =>
        {
            if (V.Ancestor<ScrollBar>(e.OriginalSource as DependencyObject) != null) Browse();
        }), true);
        _scroller.AddHandler(KeyDownEvent, new KeyEventHandler((_, e) =>
        {
            if (e.Key is VirtualKey.Up or VirtualKey.Down or VirtualKey.PageUp or VirtualKey.PageDown or VirtualKey.Home or VirtualKey.End) Browse();
        }), true);
        _scroller.SizeChanged += (_, _) =>
        {
            Pad();
            Jump();
        };

        // Who the text and its font belong to, and where to report a mistake, after the last āyah.
        var report = new HyperlinkButton
        {
            Content = L.T("Report a Mistake"), NavigateUri = new Uri("https://github.com/AhmedvHashem/Tilawa/issues/new"),
            FontSize = 11, Padding = new Thickness(6, 3, 6, 3), HorizontalAlignment = HorizontalAlignment.Center,
        };
        // Focus scrolls the link into view at the end of the text, so reaching it is browsing.
        report.GotFocus += (_, _) => Browse();
        _credits = V.VStack(0,
            new TextBlock
            {
                Text = L.T("Text and font by the King Fahd Glorious Quran Printing Complex (Uthmanic Hafs 2.0, 2023)."),
                Style = V.Style("SecondaryText"), FontSize = 11, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
            },
            report);
        _credits.FlowDirection = L.IsArabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        _credits.Margin = new Thickness(0, 12, 0, 0);

        _return = V.Button(L.T("Return to Recitation"), "\uE81D", Resume, accent: true);
        _return.FontSize = 13;
        _return.FontWeight = FontWeights.SemiBold;
        _return.Padding = new Thickness(16, 8, 16, 8);
        _return.CornerRadius = new CornerRadius(18);
        _return.HorizontalAlignment = HorizontalAlignment.Center;
        _return.VerticalAlignment = VerticalAlignment.Bottom;
        _return.Margin = new Thickness(0, 0, 0, 16);
        _return.Visibility = Visibility.Collapsed;

        // The text fades out under the title bar, as the queue does.
        var fade = new Border { Style = V.Style("TitleBarFade"), Height = 12, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
        // Text size and fading, at the leading end of the pane's own header, as on Linux.
        _textMenu = new ReaderTextMenu(preferences) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(8, 4, 8, 4) };
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        root.Add(_textMenu, _scroller, fade, _message, _return, _accentProbe);
        foreach (var below in new FrameworkElement[] { _scroller, fade, _message, _return, _accentProbe }) Grid.SetRow(below, 1);
        Content = root;
        AutomationProperties.SetAccessibilityView(_accentProbe, AccessibilityView.Raw);

        ActualThemeChanged += OnThemeChanged;
        ThemeService.AccentChanged += Refresh;
        _nowPlaying.Changed += Update;
        _nowPlaying.Player.Clock.RecitedChanged += OnRecitedChanged;
        _preferences.ReaderChanged += OnPreferencesChanged;
        _router.PanelToggled += OnPanelToggled;
    }

    public void Dispose()
    {
        ActualThemeChanged -= OnThemeChanged;
        ThemeService.AccentChanged -= Refresh;
        _nowPlaying.Changed -= Update;
        _nowPlaying.Player.Clock.RecitedChanged -= OnRecitedChanged;
        _preferences.ReaderChanged -= OnPreferencesChanged;
        _router.PanelToggled -= OnPanelToggled;
        _textMenu.Dispose();
    }

    private void OnThemeChanged(FrameworkElement sender, object args) => Refresh();

    /// <summary>The pane opens following, at the recited āyah. Closed, it keeps no text up to date.</summary>
    private void OnPanelToggled()
    {
        if (!_router.ShowsReader) return;
        _follows = true;
        Update();
        Jump();
    }

    /// <summary>
    /// The āyah whose recitation started last. Unlike the lens's āyah it lasts through the silence that follows
    /// almost every āyah, so the focus does not blink at each boundary. Null before the first āyah.
    /// </summary>
    private int? Ayah => _timed ? _nowPlaying.Recited : null;

    private void OnRecitedChanged()
    {
        if (!_router.ShowsReader) return;
        Refresh();
        Follow(animated: true);
    }

    private void OnPreferencesChanged()
    {
        if (!_router.ShowsReader) return;
        Resize();
        Refresh();
        Jump();
    }

    private void Update()
    {
        if (!_router.ShowsReader) return;
        var text = _nowPlaying.Reader;
        if (!ReferenceEquals(text, _shown))
        {
            // A new surah starts from its top, following again.
            _shown = text;
            _follows = true;
            // The text is a tab stop, named for a screen reader by its surah.
            AutomationProperties.SetName(_scroller, _nowPlaying.Current?.Chapter.DisplayName ?? "");
            Build(text);
            _scroller.ChangeView(null, 0, null, disableAnimation: true);
        }
        // A surah that failed to load says so itself; the last message is for a recording the text does not follow.
        var waits = _nowPlaying.Current != null && (_nowPlaying.IsLoading || _nowPlaying.ErrorMessage != null);
        var message = text != null || waits ? 0 : _nowPlaying.Current == null ? 1 : 2;
        if (message != _messageShown)
        {
            _messageShown = message;
            _message.Content = message switch
            {
                1 => V.StateMessage(V.ReaderIcon(32, "TertiaryPathIcon"), L.T("Nothing Is Playing"), L.T("Play a surah to read along.")),
                2 => V.StateMessage(V.ReaderIcon(32, "TertiaryPathIcon"), L.T("No Text for This Recording"), L.T("The text follows Hafs recordings only.")),
                _ => null,
            };
        }
        if (_timed != _nowPlaying.HasTiming)
        {
            _timed = _nowPlaying.HasTiming;
            Pad();
            Jump();
        }
        Refresh();
    }

    private void Build(ReaderSurah? text)
    {
        _rows.Children.Clear();
        _text.Clear();
        if (text == null) return;
        // The basmalah is the unnumbered opening row. The core hands it over as display text only.
        if (text.Basmalah is { } basmalah) _text.Add(Row(0, basmalah, L.T("Basmalah") + ". بسم الله الرحمن الرحيم"));
        foreach (var ayah in text.Ayat) _text.Add(Row(ayah.Number, ayah.Text, L.F("Ayah {0}", ayah.Number) + ". " + ayah.Plain));
        // ponytail: every āyah is a live row, 286 at most. Virtualize if building Al-Baqarah shows in a profile.
        foreach (var row in _text) _rows.Children.Add(row);
        _rows.Children.Add(_credits);
        Resize();
    }

    /// <summary>One āyah: a right-to-left paragraph in the Quran font, one element to a screen reader.</summary>
    private static TextBlock Row(int number, string text, string label)
    {
        var row = new TextBlock { Tag = number, Style = V.Style("ReaderText") };
        if (Motion.AnimationsEnabled) row.OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromSeconds(0.35) };
        // The dot is always laid out, so marking a row never moves its words.
        row.Inlines.Add(new Run { Text = "·", FontFamily = DotFont, FontWeight = FontWeights.Bold, Foreground = Clear });
        row.Inlines.Add(new Run { Text = text });
        AutomationProperties.SetName(row, label);
        // The plain spelling is Arabic in either interface language, so a screen reader takes an Arabic voice.
        AutomationProperties.SetCulture(row, 0x0001);
        return row;
    }

    private void Resize()
    {
        var size = Sizes[Math.Clamp(_preferences.ReaderTextSize, 0, Sizes.Length - 1)];
        // 0.9 of the size between āyāt, less the room each line already carries.
        _rows.Spacing = size * (0.9 - (LineHeight - 1.76));
        foreach (var row in _text)
        {
            row.FontSize = (int)row.Tag == 0 ? size * 0.9 : size;
            row.LineHeight = row.FontSize * LineHeight;
        }
    }

    /// <summary>Room for the first and last āyāt to reach the centre. An untimed surah reads from its top.</summary>
    private void Pad()
    {
        var room = _timed ? Math.Max(_scroller.ViewportHeight / 2, 24) : 24;
        // Around the rows, not inside them, which would lay out every āyah again at each step of a window resize.
        _room.Padding = new Thickness(0, room, 0, room);
    }

    private void Refresh()
    {
        var ayah = Ayah;
        // Only the followed āyah is in focus, and before the first āyah the basmalah, where the surah has that row.
        // Browsing shows every row in full ink.
        var focus = _preferences.ReaderDimsOthers && _follows && _timed && (ayah != null || _shown?.Basmalah != null);
        foreach (var row in _text)
        {
            var number = (int)row.Tag;
            var distance = focus ? Math.Abs(number - (ayah ?? 0)) : 0;
            // shortcut: opacity alone; macOS also blurs the faded rows, which WinUI text cannot do cheaply.
            var opacity = distance == 0 ? 1 : distance == 1 ? 0.36 : 0.22;
            if (row.Opacity != opacity) row.Opacity = opacity;
            // A dot before the first word marks the recited āyah when nothing is dimmed.
            var dot = (Run)row.Inlines[0];
            var ink = !focus && number == ayah ? _accentProbe.Foreground : Clear;
            if (!ReferenceEquals(dot.Foreground, ink)) dot.Foreground = ink;
        }
        _return.Visibility = _timed && !_follows ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Browse()
    {
        if (!_follows || !_timed) return;
        _follows = false;
        Refresh();
    }

    private void Resume()
    {
        // The button hides once following resumes; a key press on it leaves focus on the text, not the title bar.
        if (_return.FocusState != FocusState.Unfocused) _scroller.Focus(FocusState.Keyboard);
        _follows = true;
        Refresh();
        Follow(animated: true);
    }

    /// <summary>Follows without animation once a change to the text's layout has been arranged.</summary>
    private void Jump() => DispatcherQueue.TryEnqueue(() =>
    {
        _scroller.UpdateLayout();
        Follow(animated: false);
    });

    /// <summary>
    /// Scrolls to the recited āyah. Before the first āyah that is the surah's opening row, so a surah that starts
    /// again shows its top again.
    /// </summary>
    private void Follow(bool animated)
    {
        // A jump waits for an animated scroll to end, which follows again.
        if (_gliding && !animated) return;
        if (!_follows || !_timed || _text.Count == 0 || _scroller.ViewportHeight <= 0) return;
        if ((Ayah is int ayah ? _text.Find(row => (int)row.Tag == ayah) : _text[0]) is not { } recited) return;
        var glide = animated && Motion.AnimationsEnabled;
        if (_scroller.ChangeView(null, Offset(_rows.ActualOffset.Y + recited.ActualOffset.Y, recited.ActualHeight, _scroller.ViewportHeight), null, disableAnimation: !glide))
            _gliding = glide;
    }

    /// <summary>The scroll offset that centres a row, or starts it at its first line when it is taller than the pane.</summary>
    internal static double Offset(double top, double height, double viewport) =>
        height > viewport - 40 ? top : top + (height - viewport) / 2;
}
