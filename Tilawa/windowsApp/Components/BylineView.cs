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
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;
using TilawaWindows.Platform;

namespace TilawaWindows.Components;

/// <summary>Reusable "Reciter · Recording" row whose links and labels survive container recycling.</summary>
public sealed partial class BylineView : Grid
{
    private readonly TextBlock _reciterLinkText;
    private readonly LinkButton _reciterLink;
    private readonly TextBlock _reciterText;
    private readonly TextBlock _dot;
    private readonly TextBlock _editionLinkText;
    private readonly LinkButton _editionLink;
    private readonly TextBlock _editionText;
    private ReciterItem? _reciter;
    private EditionItem? _edition;
    private int _chapterId;
    private RecordingActions? _actions;

    public BylineView(double size = 11.5, string textStyle = "SecondaryText")
    {
        HorizontalAlignment = HorizontalAlignment.Left;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _reciterLinkText = V.Text("", size, textStyle);
        _reciterLink = new LinkButton(_reciterLinkText, () => { if (_reciter != null) _actions?.Router.OpenReciter(_reciter); }, "");
        _reciterText = V.Text("", size, textStyle);

        _dot = V.Text("·", size, textStyle);
        _dot.Margin = new Thickness(4, 0, 4, 0);

        _editionLinkText = V.Text("", size, textStyle);
        _editionLink = new LinkButton(_editionLinkText, () => { if (_edition != null) _actions?.Router.OpenRecording(_edition, _chapterId); }, "");
        _editionText = V.Text("", size, textStyle);

        this.Add(_reciterLink.At(0), _reciterText.At(0), _dot.At(1), _editionLink.At(2), _editionText.At(2));
    }

    public void Bind(Recording recording, RecordingActions actions)
    {
        _actions = actions;
        var catalog = actions.Catalog;
        var reciter = catalog.Reciter(recording);
        _reciter = reciter;
        if (reciter != null)
        {
            var name = reciter.DisplayName;
            if (_reciterLinkText.Text != name) _reciterLinkText.Text = name;
            AutomationProperties.SetName(_reciterLink, name);
            _reciterLink.Visibility = _dot.Visibility = Visibility.Visible;
            _reciterText.Visibility = Visibility.Collapsed;
        }
        else
        {
            var name = catalog.ReciterName(recording);
            if (_reciterText.Text != name) _reciterText.Text = name;
            _reciterLink.Visibility = Visibility.Collapsed;
            // An import with no reciter shows only its kind, with no dot before it.
            _reciterText.Visibility = _dot.Visibility = name.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        var edition = catalog.Edition(recording);
        _edition = edition;
        _chapterId = recording.ChapterId;
        if (edition != null)
        {
            var style = edition.RecordingName;
            if (_editionLinkText.Text != style) _editionLinkText.Text = style;
            AutomationProperties.SetName(_editionLink, style);
            _editionLink.Visibility = Visibility.Visible;
            _editionText.Visibility = Visibility.Collapsed;
        }
        else
        {
            var style = recording.DisplayStyle;
            if (_editionText.Text != style) _editionText.Text = style;
            _editionLink.Visibility = Visibility.Collapsed;
            _editionText.Visibility = Visibility.Visible;
        }
    }

    public void Unbind()
    {
        _reciter = null;
        _edition = null;
        _actions = null;
    }
}
