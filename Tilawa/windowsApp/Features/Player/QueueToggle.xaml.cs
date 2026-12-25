using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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
        Larger.Text = L.T("Larger Text");
        Smaller.Text = L.T("Smaller Text");
        Dim.Text = L.T("Dim Other Ayat");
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

    private void OnClick(object sender, RoutedEventArgs e) => _router.ShowsQueue = Toggle.IsChecked == true;

    private void OnReaderClick(object sender, RoutedEventArgs e) => _router.ShowsReader = Reader.IsChecked == true;

    private void OnLarger(object sender, RoutedEventArgs e) => _preferences.ReaderTextSize = Math.Min(_preferences.ReaderTextSize + 1, ReaderPane.Sizes.Length - 1);

    private void OnSmaller(object sender, RoutedEventArgs e) => _preferences.ReaderTextSize = Math.Max(_preferences.ReaderTextSize - 1, 0);

    private void OnDim(object sender, RoutedEventArgs e) => _preferences.ReaderDimsOthers = !_preferences.ReaderDimsOthers;

    private void Update()
    {
        var shows = _router.ShowsQueue;
        Toggle.IsChecked = shows;
        Toggle.Tip(shows ? L.T("Hide Queue") : L.T("Show Queue"));

        var reads = _router.ShowsReader;
        Reader.IsChecked = reads;
        Reader.Tip(reads ? L.T("Hide Reader") : L.T("Show Reader"));
        // Only a compatible Hafs recording has text. An open reader can always be closed.
        Reader.IsEnabled = reads || _nowPlaying.Reader != null;
        TextSize.Visibility = reads ? Visibility.Visible : Visibility.Collapsed;
        Larger.IsEnabled = _preferences.ReaderTextSize < ReaderPane.Sizes.Length - 1;
        Smaller.IsEnabled = _preferences.ReaderTextSize > 0;
        Dim.IsChecked = _preferences.ReaderDimsOthers;
    }
}
