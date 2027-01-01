using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using TilawaWindows.Components;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;
using TilawaWindows.Platform;
using TilawaWindows.Playback;

namespace TilawaWindows.Features.Player;

/// <summary>Recyclable upcoming surah row in the virtualized queue list.</summary>
public sealed partial class QueueRow : Grid, IVirtualRow
{
    private readonly Rectangle _divider = V.RowDivider();
    private readonly FontIcon _playIcon = V.Icon(Glyph.Play, 11, "SecondaryIcon");
    private readonly NumberPlayButton _playButton;
    private readonly TextBlock _title;
    private readonly TextBlock _arabic = V.Arabic("", 13);
    private readonly WholePairPanel _names;
    private readonly LinkButton _link;
    private readonly BylineView _byline = new(11);
    private readonly TextBlock _length = V.Secondary("", 11.5);
    private readonly QueueLengthLoader _lengthLoader;
    private readonly Button _more;
    private QueueEntry? _entry;
    private RecordingActions _actions = null!;
    private bool _showsDivider = true;

    public QueueRow()
    {
        MinHeight = 52;
        _lengthLoader = new QueueLengthLoader(_length);
        var grip = V.Icon(Glyph.Grip, 12, "TertiaryIcon");
        grip.Width = 26;
        grip.VerticalAlignment = VerticalAlignment.Center;

        _playButton = new NumberPlayButton(_playIcon, this) { VerticalAlignment = VerticalAlignment.Center };
        _playButton.Click += (_, _) => { if (_entry is { } e) _actions.NowPlaying.PlayQueued(e.Id); };

        _names = V.SurahTitle("", null, out _title, 13, 13);
        _title.FontWeight = FontWeights.SemiBold;
        _arabic.TextTrimming = TextTrimming.None;
        _names.Children.Add(_arabic);
        _link = V.Link(_names, () =>
        {
            if (_entry is { } e) _actions.Router.OpenRecording(e.Item.Edition, e.Item.Chapter.Id);
        }, "");
        var text = V.VStack(2, _link, _byline);
        text.VerticalAlignment = VerticalAlignment.Center;
        _length.VerticalAlignment = VerticalAlignment.Center;

        var menu = V.Menu(items =>
        {
            if (_entry is not { } entry) return;
            _actions.Menu(items, entry.Item.Recording, () => _actions.NowPlaying.PlayQueued(entry.Id), queueInsertion: false);
            var order = _actions.NowPlaying.Upcoming.Select(e => e.Id).ToList();
            var index = order.IndexOf(entry.Id);
            items.Add(new MenuFlyoutSeparator());
            items.Add(V.Item(L.T("Move Up"), () => _actions.NowPlaying.MoveQueued(entry.Id, order[index - 1]), index > 0));
            items.Add(V.Item(L.T("Move Down"), () => _actions.NowPlaying.MoveQueued(entry.Id, order[index + 1]), index >= 0 && index < order.Count - 1));
            items.Add(V.Item(L.T("Remove from Queue"), () => _actions.NowPlaying.RemoveQueued(entry.Id)));
        });
        ContextFlyout = menu;
        _more = V.MoreButton(menu, L.T("Queue actions"));
        _more.VerticalAlignment = VerticalAlignment.Center;

        var grid = V.Columns(8, 26, NumberPlayButton.Size, "*", "auto", 28);
        grid.MinHeight = 52;
        grid.Padding = new Thickness(4, 0, 4, 0);
        grid.Add(grip.At(0), _playButton.At(1), text.At(2), _length.At(3), _more.At(4));
        Children.Add(grid);
        Children.Add(_divider);
    }

    public bool ShowsDivider
    {
        set
        {
            if (_showsDivider == value) return;
            _showsDivider = value;
            _divider.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    public void SetSelected(bool selected) { }

    public void Bind(ListViewItem container, QueueEntry entry, RecordingActions actions, bool showsDivider, CancellationToken paneToken)
    {
        _actions = actions;
        _entry = entry;
        ShowsDivider = showsDivider;

        var item = entry.Item;
        _playButton.SetNumber(item.Chapter.Id);
        _playButton.Tip(L.F("Play {0}", item.Chapter.DisplayName));

        _title.Text = item.Chapter.DisplayName;
        _arabic.Text = item.Chapter.SecondaryName ?? "";
        _arabic.Visibility = item.Chapter.SecondaryName == null ? Visibility.Collapsed : Visibility.Visible;
        _names.InvalidateMeasure();
        AutomationProperties.SetName(_link, item.Chapter.DisplayName);
        _byline.Bind(item.Recording, _actions);
        AutomationProperties.SetName(_more, L.F("Queue actions for {0}", item.Chapter.DisplayName));
        AutomationProperties.SetName(container, item.Chapter.SecondaryName == null ? item.Chapter.DisplayName : $"{item.Chapter.DisplayName}, {item.Chapter.SecondaryName}");

        _lengthLoader.Bind(_actions.LengthUrl(item.Recording, item.AudioUrl, item.PlaysSavedCopy)!, paneToken);
    }

    public void EnsureLength(CancellationToken paneToken) => _lengthLoader.Ensure(paneToken);

    public void Unbind()
    {
        _lengthLoader.Unbind();
        _byline.Unbind();
        _entry = null;
    }

    public void Activate(ListViewItem container)
    {
        if (_entry is { } e) _actions.NowPlaying.PlayQueued(e.Id);
    }
}
