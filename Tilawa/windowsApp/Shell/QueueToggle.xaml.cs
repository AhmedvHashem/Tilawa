using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TilawaWindows.Core;
using TilawaWindows.Ui;

namespace TilawaWindows.Shell;

/// <summary>Opens and closes the queue pane. Lives in the player bar, beside the volume.</summary>
public sealed partial class QueueToggle : UserControl
{
    public QueueToggle()
    {
        InitializeComponent();
        Services.Router.QueueToggled += Update;
        Update();
    }

    private void OnClick(object sender, RoutedEventArgs e) => Services.Router.ShowsQueue = Toggle.IsChecked == true;

    private void Update()
    {
        var shows = Services.Router.ShowsQueue;
        Toggle.IsChecked = shows;
        Toggle.Tip(shows ? "Hide Queue" : "Show Queue");
    }
}
