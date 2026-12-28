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

/// <summary>Recyclable played surah row in the queue header's virtualized repeater.</summary>
public sealed partial class PlayedQueueRow : UserControl
{
    private static readonly SolidColorBrush TransparentBrush = new(Microsoft.UI.Colors.Transparent);
    private readonly Grid _frame;
    private readonly Border _fill = new() { CornerRadius = new CornerRadius(8), IsHitTestVisible = false };
    private readonly Rectangle _divider = V.RowDivider();
    private readonly FontIcon _playIcon = V.Icon(Glyph.Play, 11, "SecondaryIcon");
    private readonly NumberPlayButton _playButton;
    private readonly TextBlock _title;
    private readonly TextBlock _arabic = V.Text("", 13, "PlayedArabicText");
    private readonly WholePairPanel _names;
    private readonly LinkButton _link;
    private readonly BylineView _byline = new(11, "PlayedMutedText");
    private readonly TextBlock _length = V.Text("", 11.5, "PlayedMutedText");
    private readonly QueueLengthLoader _lengthLoader;
    private readonly Button _more;
    private QueueEntry? _entry;
    private RecordingActions _actions = null!;
    private bool _showsDivider = true;
    private bool _isHovered;
    private bool _isPressed;

    public PlayedQueueRow()
    {
        IsTabStop = true;
        UseSystemFocusVisuals = true;
        HorizontalAlignment = HorizontalAlignment.Stretch;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        MinHeight = 52;

        _lengthLoader = new QueueLengthLoader(_length);
        _frame = new Grid { MinHeight = 52, Background = TransparentBrush };
        _playButton = new NumberPlayButton(_playIcon, _frame) { VerticalAlignment = VerticalAlignment.Center };
        _playButton.Click += (_, _) => { if (_entry is { } e) _actions.NowPlaying.PlayPlayed(e.Id); };

        _title = V.Text("", 13, "SecondaryText");
        _title.FontWeight = FontWeights.Medium;
        _arabic.TextTrimming = TextTrimming.None;
        _names = V.WholePair(_title, _arabic, 8);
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
            _actions.Menu(items, entry.Item.Recording, () => _actions.NowPlaying.PlayPlayed(entry.Id), queueInsertion: true);
        });
        ContextFlyout = menu;
        _more = V.MoreButton(menu, L.T("Queue actions"));
        _more.VerticalAlignment = VerticalAlignment.Center;

        var grid = V.Columns(8, 26, NumberPlayButton.Size, "*", "auto", 28);
        grid.MinHeight = 52;
        grid.Padding = new Thickness(4, 0, 4, 0);
        grid.Add(_playButton.At(1), text.At(2), _length.At(3), _more.At(4));

        _divider.IsHitTestVisible = false;
        var contentGrid = new Grid();
        contentGrid.Add(grid, _divider);

        _frame.Add(_fill, contentGrid);
        _frame.PointerEntered += (_, _) => { _isHovered = true; UpdateFill(); };
        _frame.PointerExited += (_, _) => { _isHovered = false; _isPressed = false; UpdateFill(); };
        _frame.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(_frame).Properties.IsLeftButtonPressed && !V.IsInsideButton(e.OriginalSource, _frame))
            {
                _isPressed = true;
                UpdateFill();
            }
        };
        _frame.PointerReleased += (_, _) => { if (_isPressed) { _isPressed = false; UpdateFill(); } };
        _frame.PointerCaptureLost += (_, _) => { if (_isPressed) { _isPressed = false; UpdateFill(); } };

        DoubleTapped += (_, e) =>
        {
            if (V.IsInsideButton(e.OriginalSource, this)) return;
            e.Handled = true;
            Activate();
        };

        Content = _frame;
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

    public void Bind(QueueEntry entry, RecordingActions actions, bool showsDivider, CancellationToken paneToken)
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

        var baseName = item.Chapter.SecondaryName == null
            ? item.Chapter.DisplayName
            : $"{item.Chapter.DisplayName}, {item.Chapter.SecondaryName}";
        AutomationProperties.SetName(this, L.F("{0}, listened", baseName));

        _lengthLoader.Bind(_actions.LengthUrl(item.Recording, item.AudioUrl, item.PlaysSavedCopy)!, paneToken);
    }

    public void EnsureLength(CancellationToken paneToken) => _lengthLoader.Ensure(paneToken);

    public void Unbind()
    {
        _lengthLoader.Unbind();
        _byline.Unbind();
        _playButton.ResetHover();
        _isHovered = false;
        _isPressed = false;
        UpdateFill();
        _entry = null;
    }

    public void Activate()
    {
        if (_entry is { } e) _actions.NowPlaying.PlayPlayed(e.Id);
    }

    protected override void OnKeyDown(KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && !V.IsInsideButton(e.OriginalSource, this))
        {
            e.Handled = true;
            Activate();
            return;
        }
        if (e.Key == VirtualKey.Space && !V.IsInsideButton(e.OriginalSource, this))
        {
            e.Handled = true;
            _actions.NowPlaying.TogglePlay();
            return;
        }
        base.OnKeyDown(e);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new PlayedRowPeer(this);

    private sealed partial class PlayedRowPeer(PlayedQueueRow owner) : FrameworkElementAutomationPeer(owner), IInvokeProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ListItem;

        protected override object GetPatternCore(PatternInterface patternInterface) =>
            patternInterface == PatternInterface.Invoke ? this : base.GetPatternCore(patternInterface);

        public void Invoke() => owner.Activate();
    }

    private void UpdateFill()
    {
        var style = _isPressed ? V.Style("RowPressedFill")
            : _isHovered ? V.Style("RowHoverFill")
            : null;
        if (!ReferenceEquals(_fill.Style, style)) _fill.Style = style;
    }
}
