using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.System;
using TilawaWindows.DesignSystem;
using TilawaWindows.Platform;

namespace TilawaWindows.Components;

/// <summary>The shared number slot becomes a direct transport button on hover or keyboard focus.</summary>
public sealed partial class NumberPlayButton : Button
{
    private static readonly Microsoft.UI.Xaml.Media.SolidColorBrush TransparentBrush = new(Microsoft.UI.Colors.Transparent);
    private readonly FontIcon _icon;
    public const double Size = 34;
    private readonly TextBlock _number;
    private readonly Border _tile;
    private StackPanel? _playing;
    private bool _hovered;

    public NumberPlayButton(FontIcon icon, FrameworkElement row)
    {
        _icon = icon;
        _number = V.Text("", 13, "AccentText");
        Style = V.Style("SubtleButton");
        Width = Height = Size;
        CornerRadius = new CornerRadius(8);
        Padding = new Thickness(0);
        _number.HorizontalAlignment = HorizontalAlignment.Center;
        _number.VerticalAlignment = VerticalAlignment.Center;
        var grid = new Grid();
        // Let the presenter round the available size at fractional display scales.
        // A second fixed-size square can lose its trailing and bottom strokes.
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        _tile = new Border { Style = V.Style("NumberTile"), Margin = new Thickness(1), Child = _number };
        grid.Add(_tile, icon);
        Content = grid;
        if (row is Grid gridRow) gridRow.Background = TransparentBrush;
        row.PointerEntered += (_, _) => { _hovered = true; Refresh(); };
        row.PointerExited += (_, _) => { _hovered = false; Refresh(); };
        row.Unloaded += (_, _) => { _hovered = false; Refresh(); };
        IsEnabledChanged += (_, _) => Refresh();
        GotFocus += (_, _) => Refresh();
        LostFocus += (_, _) => Refresh();
        Refresh();
    }
    public void ResetHover()
    {
        _hovered = false;
        Refresh();
    }
    public void SetCurrent(bool current)
    {
        if (current && _playing == null)
        {
            _playing = V.HStack(2);
            _playing.HorizontalAlignment = HorizontalAlignment.Center;
            _playing.VerticalAlignment = VerticalAlignment.Center;
            foreach (var height in new[] { 6, 11, 8 })
                _playing.Children.Add(new Rectangle
                {
                    Style = V.Style("AccentBar"), Width = 2, Height = height,
                    VerticalAlignment = VerticalAlignment.Bottom,
                });
        }
        _tile.Child = current ? _playing : _number;
    }

    public void SetNumber(int number)
    {
        // An import has no surah number.
        var text = number > 0 ? L.Number(number) : "♪";
        if (_number.Text != text) _number.Text = text;
        Refresh();
    }
    private void Refresh()
    {
        var show = IsEnabled && (_hovered || FocusState == FocusState.Keyboard);
        var iconVis = show ? Visibility.Visible : Visibility.Collapsed;
        var numberVis = show ? Visibility.Collapsed : Visibility.Visible;
        if (_icon.Visibility != iconVis) _icon.Visibility = iconVis;
        if (_tile.Visibility != numberVis) _tile.Visibility = numberVis;
    }
}
