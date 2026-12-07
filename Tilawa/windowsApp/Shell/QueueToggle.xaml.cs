using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using TilawaWindows.Core;
using TilawaWindows.Ui;

namespace TilawaWindows.Shell;

/// <summary>Opens and closes the queue pane. Lives in the player bar, beside the volume.</summary>
public sealed partial class QueueToggle : UserControl, IDisposable
{
    public QueueToggle()
    {
        InitializeComponent();
        Services.Router.QueueToggled += Update;
        Update();
    }

    public void Dispose() => Services.Router.QueueToggled -= Update;

    private void OnClick(object sender, RoutedEventArgs e) => Services.Router.ShowsQueue = Toggle.IsChecked == true;

    private void Update()
    {
        var shows = Services.Router.ShowsQueue;
        Toggle.IsChecked = shows;
        Toggle.Tip(shows ? L.T("Hide Queue") : L.T("Show Queue"));
    }
}
