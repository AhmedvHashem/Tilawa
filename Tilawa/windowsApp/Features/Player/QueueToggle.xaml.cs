using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using TilawaWindows.DesignSystem;
using TilawaWindows.Platform;
using TilawaWindows.Playback;
using TilawaWindows.Shell;

namespace TilawaWindows.Features.Player;

/// <summary>
/// Opens and closes the queue pane and the reader, which share one slot, with the reader's text menu
/// while it is open. Follows the trailing edge of the title bar.
/// </summary>
public sealed partial class QueueToggle : UserControl, IDisposable
{
    private readonly AppRouter _router;
    private readonly NowPlaying _nowPlaying;
    private readonly Preferences _preferences;

    public QueueToggle(AppRouter router, NowPlaying nowPlaying, Preferences preferences)
    {
        _router = router;
        _nowPlaying = nowPlaying;
        _preferences = preferences;
        InitializeComponent();
        TextSize.Tip(L.T("Text Size"));
        // Right to left the buttons sit at the left window edge, and Windows keeps its caption buttons on the right.
        if (L.IsArabic) Divider.Visibility = Visibility.Collapsed;
        // One name whether open or closed: a screen reader adds the toggle's state, and "Hide Queue, on" says the opposite.
        AutomationProperties.SetName(Toggle, L.T("Show Queue"));
        AutomationProperties.SetName(Reader, L.T("Show Reader"));
        Larger.Tip(L.T("Larger Text"));
        Smaller.Tip(L.T("Smaller Text"));
        Size.Maximum = ReaderPane.Sizes.Length - 1;
        AutomationProperties.SetName(Size, L.T("Text Size"));
        DimLabel.Text = L.T("Dim Other Ayat");
        AutomationProperties.SetName(Dim, L.T("Dim Other Ayat"));
        router.PanelToggled += Update;
        nowPlaying.Changed += Update;
        preferences.ReaderChanged += Update;
        Update();
    }

    public void Dispose()
    {
        _router.PanelToggled -= Update;
        _nowPlaying.Changed -= Update;
        _preferences.ReaderChanged -= Update;
    }

    /// <summary>Returns keyboard focus to the reader's button once the reader has closed.</summary>
    public void FocusReader() => Reader.Focus(FocusState.Keyboard);

    private void OnClick(object sender, RoutedEventArgs e) => _router.ShowsQueue = Toggle.IsChecked == true;

    private void OnReaderClick(object sender, RoutedEventArgs e) => _router.ShowsReader = Reader.IsChecked == true;

    /// <summary>A press beside a round button, inside its cell, is a press on the button.</summary>
    private void OnCellTapped(object sender, TappedRoutedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, sender)) return;
        if (ReferenceEquals(sender, ToggleCell)) _router.ShowsQueue = !_router.ShowsQueue;
        else if (ReferenceEquals(sender, ReaderCell) && Reader.IsEnabled) _router.ShowsReader = !_router.ShowsReader;
        else if (ReferenceEquals(sender, TextSizeCell) && _router.ShowsReader) TextSize.Flyout.ShowAt(TextSize);
    }

    private void OnLarger(object sender, RoutedEventArgs e) => _preferences.ReaderTextSize = Math.Min(_preferences.ReaderTextSize + 1, ReaderPane.Sizes.Length - 1);

    private void OnSmaller(object sender, RoutedEventArgs e) => _preferences.ReaderTextSize = Math.Max(_preferences.ReaderTextSize - 1, 0);

    private void OnSizeChanged(object sender, RangeBaseValueChangedEventArgs e) => _preferences.ReaderTextSize = (int)Math.Round(e.NewValue);

    private void OnDim(object sender, RoutedEventArgs e) => _preferences.ReaderDimsOthers = Dim.IsOn;

    private void Update()
    {
        var shows = _router.ShowsQueue;
        Toggle.IsChecked = shows;
        ToolTipService.SetToolTip(Toggle, shows ? L.T("Hide Queue") : L.T("Show Queue"));

        var reads = _router.ShowsReader;
        Reader.IsChecked = reads;
        ToolTipService.SetToolTip(Reader, reads ? L.T("Hide Reader") : L.T("Show Reader"));
        // Only a compatible Hafs recording has text. An open reader can always be closed.
        Reader.IsEnabled = reads || _nowPlaying.Reader != null;
        // Its cell stays laid out: the title bar takes presses only where its content was when it last measured.
        TextSize.Visibility = reads ? Visibility.Visible : Visibility.Collapsed;
        Larger.IsEnabled = _preferences.ReaderTextSize < ReaderPane.Sizes.Length - 1;
        Smaller.IsEnabled = _preferences.ReaderTextSize > 0;
        Size.Value = _preferences.ReaderTextSize;
        Dim.IsOn = _preferences.ReaderDimsOthers;
    }
}
