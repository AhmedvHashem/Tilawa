using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using TilawaWindows.DesignSystem;
using TilawaWindows.Platform;

namespace TilawaWindows.Features.Player;

/// <summary>The reader's text size and fading switch, in a flyout from a round button in the pane's header.</summary>
public sealed partial class ReaderTextMenu : UserControl, IDisposable
{
    private readonly Preferences _preferences;

    public ReaderTextMenu(Preferences preferences)
    {
        _preferences = preferences;
        InitializeComponent();
        TextSize.Tip(L.T("Text Size"));
        Larger.Tip(L.T("Larger Text"));
        Smaller.Tip(L.T("Smaller Text"));
        Size.Maximum = ReaderPane.Sizes.Length - 1;
        AutomationProperties.SetName(Size, L.T("Text Size"));
        DimLabel.Text = L.T("Dim Other Ayat");
        AutomationProperties.SetName(Dim, L.T("Dim Other Ayat"));
        preferences.ReaderChanged += Update;
        Update();
    }

    public void Dispose() => _preferences.ReaderChanged -= Update;

    private void OnLarger(object sender, RoutedEventArgs e) => _preferences.ReaderTextSize = Math.Min(_preferences.ReaderTextSize + 1, ReaderPane.Sizes.Length - 1);

    private void OnSmaller(object sender, RoutedEventArgs e) => _preferences.ReaderTextSize = Math.Max(_preferences.ReaderTextSize - 1, 0);

    private void OnSizeChanged(object sender, RangeBaseValueChangedEventArgs e) => _preferences.ReaderTextSize = (int)Math.Round(e.NewValue);

    private void OnDim(object sender, RoutedEventArgs e) => _preferences.ReaderDimsOthers = Dim.IsOn;

    private void Update()
    {
        Larger.IsEnabled = _preferences.ReaderTextSize < ReaderPane.Sizes.Length - 1;
        Smaller.IsEnabled = _preferences.ReaderTextSize > 0;
        Size.Value = _preferences.ReaderTextSize;
        Dim.IsOn = _preferences.ReaderDimsOthers;
    }
}
