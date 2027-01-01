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
using TilawaWindows.Library;
using TilawaWindows.Platform;
using TilawaWindows.Playback;

namespace TilawaWindows.Components;

/// <summary>Data model bound into a recycled <see cref="VirtualHistoryRow"/>.</summary>
public sealed class HistoryRowModel(
    Session session,
    string? groupHeader,
    bool isFirstInGroup,
    bool isLastInGroup,
    bool isFirstGroup,
    string title,
    string? arabic,
    string riwayah,
    bool isAvailable,
    Action? play,
    Action<Session> remove)
{
    public Session Session { get; set; } = session;
    public string Key { get; } = SurahRowModel.RowKey(session.Recording);
    public string? GroupHeader { get; } = groupHeader;
    public bool IsFirstInGroup { get; } = isFirstInGroup;
    public bool IsLastInGroup { get; } = isLastInGroup;
    public bool IsFirstGroup { get; } = isFirstGroup;
    public string Title { get; } = title;
    public string? Arabic { get; } = arabic;
    public string Riwayah { get; } = riwayah;
    public bool IsAvailable { get; } = isAvailable;
    public Action? Play { get; } = play;
    public Action<Session> Remove { get; } = remove;
}

/// <summary>
/// Recyclable virtualized history row: optional day-group heading above a card slice with
/// in-slice hover/selection, position/duration progress, and remove action.
/// </summary>
public sealed partial class VirtualHistoryRow : Grid, IVirtualRow
{
    private readonly TextBlock _groupHeader = V.Text("", 12, "SecondaryText", semibold: true);
    private readonly Border _cardSlice = new() { Style = V.Style("CardBorder") };
    private readonly Grid _rowGrid = new() { MinHeight = 52 };
    private readonly Border _fill = new() { IsHitTestVisible = false };
    private readonly Border _wash = new() { Style = V.Style("CurrentRowBorder"), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    private readonly Rectangle _bar = new() { Style = V.Style("AccentBar"), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    private readonly Rectangle _divider = V.RowDivider();
    private readonly Grid _cells;
    private readonly Button _star;
    private readonly FontIcon _starIcon = V.Icon(Glyph.StarOutline, 12);
    private readonly NumberPlayButton _playButton;
    private readonly FontIcon _playIcon = V.Icon(Glyph.Play, 10);
    private readonly TextBlock _title = V.Text("", 13);
    private readonly TextBlock _arabic = V.Arabic("", 14);
    private readonly WholePairPanel _titleStack;
    private readonly TextBlock _titleLinkText = V.Text("", 13);
    private readonly TextBlock _titleLinkArabic = V.Arabic("", 14);
    private readonly WholePairPanel _titleLinkStack;
    private readonly LinkButton _titleLink;
    private readonly ContentControl _titleHost = new() { IsTabStop = false, HorizontalContentAlignment = HorizontalAlignment.Left };
    private readonly BylineView _byline = new(11.5);
    private readonly Border _riwayahTag = V.Tag("", accent: false);
    private readonly TextBlock _riwayahTagText;
    private readonly TextBlock _unavailableText = V.Secondary(L.T("Unavailable"), 11.5);
    private readonly TextBlock _position = V.Secondary("", 11.5);
    private readonly ProgressBar _progress = new()
    {
        Minimum = 0,
        Maximum = 1,
        MinWidth = 116,
        Height = 3,
        FlowDirection = FlowDirection.LeftToRight,
        IsTabStop = false,
    };
    private readonly TextBlock _when = V.Secondary("", 11.5);
    private readonly Button _remove;
    private readonly Button _more;

    private ListViewItem? _container;
    private HistoryRowModel? _model;
    private RecordingActions _actions = null!;
    private EditionItem? _titleEdition;
    private int _titleChapterId;
    private bool _showsDivider = true;
    private bool _isHovered;
    private bool _isPressed;
    private bool _isSelected;
    private bool _wasCurrent;
    private bool _wasCanPause;
    private bool _wasFavorite;
    private bool _wasSelected;
    private bool _hasRefreshed;
    private string _lastPositionText = "";
    private string _lastWhenText = "";
    private string _lastStatusText = "";
    private string _lastContainerName = "";
    private string _lastMoreName = "";

    public VirtualHistoryRow()
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        AutomationProperties.SetHeadingLevel(_groupHeader, AutomationHeadingLevel.Level2);
        _groupHeader.Visibility = Visibility.Collapsed;
        Grid.SetRow(_groupHeader, 0);

        _star = new Button { Style = V.Style("SubtleButton"), Width = 22, Height = 28, Content = _starIcon };
        _star.Click += (_, _) => { if (_model != null) _actions.Library.ToggleFavorite(_model.Session.Recording); };

        _playButton = new NumberPlayButton(_playIcon, _rowGrid);
        _playButton.Click += (_, _) =>
        {
            if (_model == null) return;
            Select();
            if (_actions.NowPlaying.IsCurrent(_model.Session.Recording)) _actions.NowPlaying.TogglePlay();
            else _model.Play?.Invoke();
        };

        _titleStack = V.WholePair(_title, _arabic, 8);
        _titleLinkStack = V.WholePair(_titleLinkText, _titleLinkArabic, 8);
        _titleLink = new LinkButton(_titleLinkStack, () =>
        {
            if (_titleEdition != null) _actions.Router.OpenRecording(_titleEdition, _titleChapterId);
        }, "");
        var titleColumn = V.VStack(1, _titleHost, _byline);

        _riwayahTagText = (TextBlock)_riwayahTag.Child;
        _position.FlowDirection = FlowDirection.LeftToRight;
        _position.TextAlignment = TextAlignment.Center;
        AutomationProperties.SetAccessibilityView(_progress, AccessibilityView.Raw);
        var detail = V.HStack(12, _riwayahTag, _unavailableText, V.VStack(3, _position, _progress));
        detail.HorizontalAlignment = HorizontalAlignment.Right;

        _when.Width = 62;
        _when.TextAlignment = TextAlignment.Right;
        _when.VerticalAlignment = VerticalAlignment.Center;
        _remove = V.IconButton(Glyph.Close, L.T("Remove from History"), () =>
        {
            if (_model is { } m) m.Remove(m.Session);
        }, 28, 10);
        var trailing = V.HStack(6, _when, _remove);

        var flyout = V.Menu(items =>
        {
            if (_model is not { } m) return;
            _actions.Menu(items, m.Session.Recording, m.Play);
            items.Add(new MenuFlyoutSeparator());
            items.Add(V.Item(L.T("Remove from History"), () => m.Remove(m.Session)));
        });
        _cardSlice.ContextFlyout = flyout;
        _more = V.MoreButton(flyout, L.T("More actions"));

        _cells = V.Columns(12, "auto", NumberPlayButton.Size, 250, "*", "auto", 28);
        _cells.ColumnDefinitions[2].Width = new GridLength(2, GridUnitType.Star);
        _cells.Padding = new Thickness(14, 6, 14, 6);

        FrameworkElement[] cells =
        [
            _star.At(0),
            _playButton.At(1),
            titleColumn.At(2),
            detail.At(3),
            trailing.At(4),
            _more.At(5),
        ];
        foreach (var cell in cells)
        {
            cell.VerticalAlignment = VerticalAlignment.Center;
            _cells.Children.Add(cell);
        }

        _divider.IsHitTestVisible = false;
        _rowGrid.Add(_fill, _wash, _bar, _cells, _divider);
        _rowGrid.PointerEntered += (_, _) => { _isHovered = true; UpdateFill(); };
        _rowGrid.PointerExited += (_, _) => { _isHovered = false; _isPressed = false; UpdateFill(); };
        _rowGrid.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(_rowGrid).Properties.IsLeftButtonPressed && !V.IsInsideButton(e.OriginalSource, _rowGrid))
            {
                _isPressed = true;
                UpdateFill();
            }
        };
        _rowGrid.PointerReleased += (_, _) => { if (_isPressed) { _isPressed = false; UpdateFill(); } };
        _rowGrid.PointerCaptureLost += (_, _) => { if (_isPressed) { _isPressed = false; UpdateFill(); } };

        _cardSlice.Child = _rowGrid;
        Grid.SetRow(_cardSlice, 1);

        Children.Add(_groupHeader);
        Children.Add(_cardSlice);
    }

    public HistoryRowModel? Model => _model;

    public bool ShowsDivider
    {
        set
        {
            if (_showsDivider == value) return;
            _showsDivider = value;
            _divider.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    public void SetSelected(bool selected)
    {
        if (_isSelected == selected) return;
        _isSelected = selected;
        Refresh();
    }

    public void Bind(ListViewItem container, HistoryRowModel model, RecordingActions actions)
    {
        _actions = actions;
        _container = container;
        _model = model;
        _isSelected = container.IsSelected;
        _hasRefreshed = false;

        if (model.GroupHeader != null)
        {
            if (_groupHeader.Text != model.GroupHeader) _groupHeader.Text = model.GroupHeader;
            var margin = new Thickness(2, model.IsFirstGroup ? 2 : 20, 0, 6);
            if (_groupHeader.Margin != margin) _groupHeader.Margin = margin;
            _groupHeader.Visibility = Visibility.Visible;
        }
        else
        {
            _groupHeader.Visibility = Visibility.Collapsed;
        }

        var topThickness = model.IsFirstInGroup ? 1 : 0;
        var bottomThickness = model.IsLastInGroup ? 1 : 0;
        var borderThickness = new Thickness(1, topThickness, 1, bottomThickness);
        if (_cardSlice.BorderThickness != borderThickness) _cardSlice.BorderThickness = borderThickness;

        var topRadius = model.IsFirstInGroup ? 8 : 0;
        var bottomRadius = model.IsLastInGroup ? 8 : 0;
        var radius = new CornerRadius(topRadius, topRadius, bottomRadius, bottomRadius);
        if (_cardSlice.CornerRadius != radius)
        {
            _cardSlice.CornerRadius = radius;
            _fill.CornerRadius = radius;
            _wash.CornerRadius = radius;
        }
        ShowsDivider = !model.IsLastInGroup;

        var recording = model.Session.Recording;
        _playButton.SetNumber(recording.ChapterId);
        _playButton.IsEnabled = model.Play != null;
        _cells.Opacity = model.Play == null ? 0.5 : 1.0;

        var edition = _actions.Catalog.Edition(recording);
        _titleEdition = edition;
        _titleChapterId = recording.ChapterId;
        if (edition != null)
        {
            if (_titleLinkText.Text != model.Title) _titleLinkText.Text = model.Title;
            var arText = model.Arabic ?? "";
            if (_titleLinkArabic.Text != arText) _titleLinkArabic.Text = arText;
            var arVis = model.Arabic == null ? Visibility.Collapsed : Visibility.Visible;
            if (_titleLinkArabic.Visibility != arVis) _titleLinkArabic.Visibility = arVis;
            _titleLinkStack.InvalidateMeasure();
            AutomationProperties.SetName(_titleLink, model.Title);
            _titleHost.Content = _titleLink;
        }
        else
        {
            if (_title.Text != model.Title) _title.Text = model.Title;
            var arText = model.Arabic ?? "";
            if (_arabic.Text != arText) _arabic.Text = arText;
            var arVis = model.Arabic == null ? Visibility.Collapsed : Visibility.Visible;
            if (_arabic.Visibility != arVis) _arabic.Visibility = arVis;
            _titleStack.InvalidateMeasure();
            _titleHost.Content = _titleStack;
        }

        _byline.Bind(recording, _actions);

        if (model.IsAvailable)
        {
            if (_riwayahTagText.Text != model.Riwayah) _riwayahTagText.Text = model.Riwayah;
            _riwayahTag.Visibility = model.Riwayah.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            _unavailableText.Visibility = Visibility.Collapsed;
        }
        else
        {
            _riwayahTag.Visibility = Visibility.Collapsed;
            _unavailableText.Visibility = Visibility.Visible;
        }

        var containerName = model.Arabic == null ? model.Title : $"{model.Title}, {model.Arabic}";
        if (containerName != _lastContainerName)
        {
            _lastContainerName = containerName;
            AutomationProperties.SetName(container, containerName);
        }
        var moreName = L.F("More actions for {0}", model.Title);
        if (moreName != _lastMoreName)
        {
            _lastMoreName = moreName;
            AutomationProperties.SetName(_more, moreName);
        }

        UpdateSession(model.Session);
        Refresh();
    }

    public void Unbind()
    {
        _byline.Unbind();
        _titleEdition = null;
        _container = null;
        _model = null;
        _isHovered = false;
        _isPressed = false;
        _isSelected = false;
        _hasRefreshed = false;
        _lastStatusText = "";
        UpdateFill();
    }

    public void UpdateSession(Session session)
    {
        var progress = session.DurationMs > 0 ? Math.Clamp((double)session.PositionMs / session.DurationMs, 0, 1) : 0;
        if (_progress.Value != progress) _progress.Value = progress;
        var position = $"{Text.ClockTime(session.PositionMs / 1000d)} / {Text.ClockTime(session.DurationMs / 1000d)}";
        var when = Text.HistoryTime(session.LastPlayedAtMs);
        if (position != _lastPositionText)
        {
            _lastPositionText = position;
            _position.Text = position;
        }
        if (when != _lastWhenText)
        {
            _lastWhenText = when;
            _when.Text = when;
        }
        var status = $"{position}, {when}";
        if (status != _lastStatusText)
        {
            _lastStatusText = status;
            if (_container != null) AutomationProperties.SetItemStatus(_container, status);
        }
    }

    public void Activate(ListViewItem container)
    {
        if (_model?.Play is not { } play) return;
        Select();
        play();
    }

    private void Select()
    {
        if (V.Ancestor<ListView>(_container ?? (DependencyObject)this) is { } list && _model != null)
            list.SelectedItem = _model;
    }

    public void Refresh()
    {
        if (_model is not { } model) return;
        var recording = model.Session.Recording;
        var isCurrent = _actions.NowPlaying.IsCurrent(recording);
        var canPause = isCurrent && _actions.NowPlaying.Player.IsActive;
        var isFavorite = _actions.Library.IsFavorite(recording);
        var selected = _isSelected;

        if (_hasRefreshed && isCurrent == _wasCurrent && canPause == _wasCanPause &&
            isFavorite == _wasFavorite && selected == _wasSelected)
            return;

        _hasRefreshed = true;
        _wasCurrent = isCurrent;
        _wasCanPause = canPause;
        _wasFavorite = isFavorite;
        _wasSelected = selected;

        _playButton.SetCurrent(isCurrent);
        _playIcon.Glyph = canPause ? Glyph.Pause : Glyph.Play;
        _playIcon.Style = V.Style(isCurrent ? "AccentIcon" : "SecondaryIcon");
        _playButton.Tip(canPause ? L.F("Pause {0}", model.Title) : L.F("Play {0}", model.Title));

        var activeTitle = ReferenceEquals(_titleHost.Content, _titleLink) ? _titleLinkText : _title;
        activeTitle.Style = V.Style(isCurrent ? "AccentText" : "PrimaryText");
        activeTitle.FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal;
        _wash.Visibility = isCurrent && !selected ? Visibility.Visible : Visibility.Collapsed;
        _bar.Visibility = isCurrent ? Visibility.Visible : Visibility.Collapsed;

        _starIcon.Glyph = isFavorite ? Glyph.Star : Glyph.StarOutline;
        _starIcon.Style = V.Style(isFavorite ? "AccentIcon" : "TertiaryIcon");
        _star.Tip(isFavorite ? L.F("Remove {0} from Favorites", model.Title) : L.F("Add {0} to Favorites", model.Title));

        UpdateFill();
    }

    private void UpdateFill()
    {
        var style = _isSelected ? V.Style("RowSelectedFill")
            : _isPressed ? V.Style("RowPressedFill")
            : _isHovered ? V.Style("RowHoverFill")
            : null;
        if (!ReferenceEquals(_fill.Style, style)) _fill.Style = style;
    }
}
