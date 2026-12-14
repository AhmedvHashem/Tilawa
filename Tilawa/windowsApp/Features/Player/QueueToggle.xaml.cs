using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TilawaWindows.DesignSystem;
using TilawaWindows.Shell;

namespace TilawaWindows.Features.Player;

/// <summary>Opens and closes the queue pane. Follows the trailing edge of the title bar.</summary>
public sealed partial class QueueToggle : UserControl, IDisposable
{
    private readonly AppRouter _router;

    public QueueToggle(AppRouter router)
    {
        _router = router;
        InitializeComponent();
        router.QueueToggled += Update;
        Update();
    }

    public void Dispose() => _router.QueueToggled -= Update;

    private void OnClick(object sender, RoutedEventArgs e) => _router.ShowsQueue = Toggle.IsChecked == true;

    private void Update()
    {
        var shows = _router.ShowsQueue;
        Toggle.IsChecked = shows;
        Toggle.Tip(shows ? L.T("Hide Queue") : L.T("Show Queue"));
    }
}
