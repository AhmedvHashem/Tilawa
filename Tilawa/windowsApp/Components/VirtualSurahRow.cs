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

/// <summary>Data model bound into a recycled <see cref="VirtualSurahRow"/>.</summary>
public sealed class SurahRowModel(
    Recording recording,
    string title,
    string? arabic,
    string? audioUrl,
    Action? play,
    string? detailText,
    Func<UIElement>? createDetail,
    Action<IList<MenuFlyoutItemBase>> menu,
    bool linksToRecording = false,
    string? trailingText = null,
    double trailingWidth = 90,
    bool collectionColumns = false,
    bool showReciter = false)
{
    public Recording Recording { get; } = recording;
    public string Key { get; } = RowKey(recording);

    public static string RowKey(Recording recording) => $"{recording.Provider}/{recording.EditionId}/{recording.ChapterId}";
    public string Title { get; } = title;
    public string? Arabic { get; } = arabic;
    public string? AudioUrl { get; } = audioUrl;
    public Action? Play { get; } = play;
    public string? DetailText { get; } = detailText;
    public Func<UIElement>? CreateDetail { get; } = createDetail;
    public Action<IList<MenuFlyoutItemBase>> Menu { get; } = menu;
    public bool LinksToRecording { get; } = linksToRecording;
    public string? TrailingText { get; } = trailingText;
    public double TrailingWidth { get; } = trailingWidth;
    public bool CollectionColumns { get; } = collectionColumns;
    public bool ShowReciter { get; } = showReciter;
}

/// <summary>
/// Recyclable virtualized surah row for Edition and Collection lists. Only ~20–28 containers
/// exist in memory regardless of how many surahs are in the list.
/// </summary>
public sealed partial class VirtualSurahRow : Grid, IVirtualRow
{
    private readonly Border _wash = new() { Style = V.Style("CurrentRowBorder"), Visibility = Visibility.Collapsed };
    private readonly Rectangle _bar = new() { Style = V.Style("AccentBar"), Visibility = Visibility.Collapsed };
    private readonly Rectangle _divider = V.RowDivider();
    private readonly Grid _cells;
    private readonly FontIcon _grip = V.Icon(Glyph.Grip, 12, "TertiaryIcon");
    private readonly NumberPlayButton _playButton;
    private readonly FontIcon _playIcon = V.Icon(Glyph.Play, 10);
    private readonly Button _star;
    private readonly FontIcon _starIcon = V.Icon(Glyph.StarOutline, 12);
    private readonly TextBlock _title = V.Text("", 13);
    private readonly TextBlock _arabic = V.Arabic("", 14);
    private readonly LinkButton _titleLink;
    private readonly WholePairPanel _titleStack;
    private readonly ContentControl _titleHost = new() { IsTabStop = false, HorizontalContentAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _detailText = V.Secondary("", 11.5);
    private readonly TextBlock _detailReciterLinkText = V.Secondary("", 12);
    private readonly LinkButton _detailReciterLink;
    private readonly TextBlock _detailReciterArabic = V.Arabic("", 13);
    private readonly WholePairPanel _detailReciterPair;
    private readonly TextBlock _detailReciterPlain = V.Secondary("", 12);
    private readonly ContentControl _detailHost = new() { IsTabStop = false, HorizontalContentAlignment = HorizontalAlignment.Left };
    private readonly Grid _collectionMeta;
    private readonly TextBlock _riwayah = V.Secondary("", 11.5);
    private readonly TextBlock _recordingText = V.Secondary("", 11.5);
    private readonly TextBlock _recordingLinkText = V.Secondary("", 11.5);
    private readonly LinkButton _recordingLink;
    private readonly ContentControl _recordingHost = new() { IsTabStop = false, HorizontalContentAlignment = HorizontalAlignment.Left };
    private readonly TextBlock _verses = V.Secondary("", 11.5);
    private readonly TextBlock _trailingText = V.Secondary("", 11.5);
    private readonly TextBlock _length = V.Secondary("");
    private readonly Button _more;
    private readonly DownloadBadge _download = new();

    private ListViewItem? _container;
    private SurahRowModel? _model;
    private RecordingActions _actions = null!;
    private ReciterItem? _detailReciter;
    private EditionItem? _recordingEdition;
    private string? _audioUrl;
    private CancellationTokenSource? _lengthCts;
    private int _lengthGeneration;
    private bool _showsDivider = true;
    private bool _isSelected;
    private bool _wasCurrent;
    private bool _wasCanPause;
    private bool _wasFavorite;
    private bool _wasSelected;
    private bool _hasRefreshed;

    public VirtualSurahRow()
    {
        MinHeight = 44;

        _grip.Tip(L.T("Drag to reorder"));
        _grip.Width = 14;
        _grip.Visibility = Visibility.Collapsed;

        _star = new Button { Style = V.Style("SubtleButton"), Width = 22, Height = 28, Content = _starIcon };
        _star.Click += (_, _) => { if (_model != null) _actions.Library.ToggleFavorite(_model.Recording); };
        var leading = V.HStack(12, _grip, _star);

        _playButton = new NumberPlayButton(_playIcon, this);
        _playButton.Click += (_, _) =>
        {
            if (_model == null) return;
            Select();
            if (_actions.NowPlaying.IsCurrent(_model.Recording)) _actions.NowPlaying.TogglePlay();
            else _model.Play?.Invoke();
        };

        _titleStack = V.WholePair(_title, _arabic, 8);
        _titleLink = V.Link(V.WholePair(V.Text("", 13), V.Arabic("", 14), 8), () =>
        {
            if (_model != null && _actions.Catalog.Edition(_model.Recording) is { } edition)
                _actions.Router.OpenRecording(edition, _model.Recording.ChapterId);
        }, "");

        _detailReciterLink = new LinkButton(_detailReciterLinkText, () =>
        {
            if (_detailReciter != null) _actions.Router.OpenReciter(_detailReciter);
        }, "");
        _detailReciterPair = V.WholePair(_detailReciterLink, _detailReciterArabic, 6);

        _recordingLink = new LinkButton(_recordingLinkText, () =>
        {
            if (_recordingEdition != null) _actions.Router.OpenRecording(_recordingEdition);
        }, "");

        _verses.HorizontalAlignment = HorizontalAlignment.Right;
        _collectionMeta = V.Columns(10, 72, 110, 60);
        _collectionMeta.HorizontalAlignment = HorizontalAlignment.Left;
        _collectionMeta.Add(_riwayah.At(0), _recordingHost.At(1), _verses.At(2));
        foreach (var child in _collectionMeta.Children.OfType<FrameworkElement>()) child.VerticalAlignment = VerticalAlignment.Center;
        _collectionMeta.Visibility = Visibility.Collapsed;

        _trailingText.HorizontalAlignment = HorizontalAlignment.Right;
        _trailingText.TextAlignment = TextAlignment.Right;
        _trailingText.Visibility = Visibility.Collapsed;
        _length.HorizontalAlignment = HorizontalAlignment.Right;

        var flyout = V.Menu(items => _model?.Menu(items));
        ContextFlyout = flyout;
        _more = V.MoreButton(flyout, L.T("More actions"));

        _cells = V.Columns(10, "auto", NumberPlayButton.Size, "*", "*", "auto", 52, "auto", 28, 28);
        PointerEntered += (_, _) => _download.RowHovered = true;
        PointerExited += (_, _) => _download.RowHovered = false;
        PointerCanceled += (_, _) => _download.RowHovered = false;
        _cells.SizeChanged += (_, _) => LayoutCollectionColumns();
        _cells.Padding = new Thickness(14, 6, 14, 6);
        _cells.ColumnDefinitions[2].Width = new GridLength(2, GridUnitType.Star);

        FrameworkElement[] cells =
        [
            leading.At(0),
            _playButton.At(1),
            _titleHost.At(2),
            _detailHost.At(3),
            _collectionMeta.At(4),
            _length.At(5),
            _trailingText.At(6),
            _download.At(7),
            _more.At(8),
        ];
        foreach (var cell in cells)
        {
            cell.VerticalAlignment = VerticalAlignment.Center;
            _cells.Children.Add(cell);
        }

        this.Add(_wash, _bar, _cells, _divider);
    }

    // When the queue narrows the page, the fixed metadata columns would
    // otherwise consume the space for both the surah and reciter names.
    private void LayoutCollectionColumns()
    {
        if (_model is not { CollectionColumns: true } model) return;
        if (_cells.ActualWidth == 0) return;
        var compact = _cells.ActualWidth < 730 + (model.TrailingText == null ? 0 : model.TrailingWidth);
        if (compact == (_cells.RowDefinitions.Count == 2)) return;
        if (compact)
        {
            _cells.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _cells.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
        else _cells.RowDefinitions.Clear();
        foreach (var cell in _cells.Children.OfType<FrameworkElement>())
            if (Grid.GetColumn(cell) is 0 or 1 or 7 or 8) Grid.SetRowSpan(cell, compact ? 2 : 1);
        Grid.SetRow(_collectionMeta, compact ? 1 : 0);
        Grid.SetColumn(_collectionMeta, compact ? 2 : 4);
        Grid.SetColumnSpan(_collectionMeta, compact ? 5 : 1);
        _cells.ColumnDefinitions[2].Width = new GridLength(compact ? 1 : 2, GridUnitType.Star);
    }

    public SurahRowModel? Model => _model;

    public void SetReorderable(bool canReorder) =>
        _grip.Visibility = canReorder ? Visibility.Visible : Visibility.Collapsed;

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

    public void Bind(ListViewItem container, SurahRowModel model, RecordingActions actions, bool showsDivider, CancellationToken pageToken, bool canReorder = false)
    {
        _actions = actions;
        CancelLength();
        _container = container;
        _model = model;
        _isSelected = container.IsSelected;
        _hasRefreshed = false;
        ShowsDivider = showsDivider;

        SetReorderable(canReorder);
        _playButton.SetNumber(model.Recording.ChapterId);
        _playButton.IsEnabled = model.Play != null;
        _cells.Opacity = model.Play == null ? 0.5 : 1.0;

        var useLink = model.LinksToRecording && _actions.Catalog.Edition(model.Recording) != null;
        if (useLink)
        {
            var stack = (Panel)_titleLink.Content;
            ((TextBlock)stack.Children[0]).Text = model.Title;
            var ar = (TextBlock)stack.Children[1];
            ar.Text = model.Arabic ?? "";
            ar.Visibility = model.Arabic == null ? Visibility.Collapsed : Visibility.Visible;
            AutomationProperties.SetName(_titleLink, model.Title);
            _titleHost.Content = _titleLink;
        }
        else
        {
            _title.Text = model.Title;
            _arabic.Text = model.Arabic ?? "";
            _arabic.Visibility = model.Arabic == null ? Visibility.Collapsed : Visibility.Visible;
            _titleHost.Content = _titleStack;
        }

        var chapter = _actions.Catalog.Chapter(model.Recording.ChapterId);
        _cells.ColumnDefinitions[4].Width = model.CollectionColumns ? GridLength.Auto : new GridLength(0);
        _collectionMeta.Visibility = model.CollectionColumns ? Visibility.Visible : Visibility.Collapsed;
        LayoutCollectionColumns();
        if (model.CollectionColumns)
        {
            _riwayah.Text = _actions.Catalog.RiwayahShortName(model.Recording);
            _verses.Text = chapter != null ? L.N(chapter.VersesCount, "{0} āyah", "{0} āyāt") : "";
            if (model.Play == null)
            {
                _recordingEdition = null;
                _recordingText.Text = RecordingActions.Unavailable(model.Recording);
                _recordingHost.Content = _recordingText;
            }
            else if (_actions.Catalog.Edition(model.Recording) is { } edition)
            {
                _recordingEdition = edition;
                _recordingLinkText.Text = edition.RecordingName;
                AutomationProperties.SetName(_recordingLink, edition.RecordingName);
                _recordingHost.Content = _recordingLink;
            }
            else
            {
                _recordingEdition = null;
                _recordingText.Text = model.Recording.DisplayStyle;
                _recordingHost.Content = _recordingText;
            }
        }
        else
        {
            _recordingEdition = null;
            _riwayah.Text = "";
            _verses.Text = "";
            _recordingHost.Content = null;
        }

        if (model.ShowReciter)
        {
            if (_actions.Catalog.Reciter(model.Recording) is { } reciter)
            {
                _detailReciter = reciter;
                _detailReciterLinkText.Text = reciter.DisplayName;
                AutomationProperties.SetName(_detailReciterLink, reciter.DisplayName);
                _detailReciterArabic.Text = reciter.SecondaryName ?? "";
                _detailReciterArabic.Visibility = reciter.SecondaryName == null ? Visibility.Collapsed : Visibility.Visible;
                _detailReciterPair.InvalidateMeasure();
                _detailHost.Content = _detailReciterPair;
            }
            else
            {
                _detailReciter = null;
                _detailReciterPlain.Text = _actions.Catalog.ReciterName(model.Recording);
                _detailHost.Content = _detailReciterPlain;
            }
        }
        else if (model.CreateDetail != null)
        {
            _detailReciter = null;
            _detailHost.Content = model.CreateDetail();
        }
        else
        {
            _detailReciter = null;
            _detailText.Text = model.DetailText ?? "";
            _detailHost.Content = _detailText;
        }

        if (model.TrailingText != null)
        {
            _cells.ColumnDefinitions[6].Width = new GridLength(model.TrailingWidth);
            _trailingText.Width = model.TrailingWidth;
            _trailingText.Text = model.TrailingText;
            _trailingText.Visibility = Visibility.Visible;
        }
        else
        {
            _cells.ColumnDefinitions[6].Width = new GridLength(0);
            _trailingText.Text = "";
            _trailingText.Visibility = Visibility.Collapsed;
        }

        AutomationProperties.SetName(container, model.Arabic == null ? model.Title : $"{model.Title}, {model.Arabic}");
        // A list of several recordings can hold one surah twice.
        var subject = model.ShowReciter && !model.Recording.IsImport ? $"{model.Title}, {actions.Subject(model.Recording)}" : model.Title;
        AutomationProperties.SetName(_more, L.F("More actions for {0}", subject));
        _download.Bind(model.Recording, subject, actions);

        Refresh();

        _audioUrl = actions.LengthUrl(model.Recording, model.AudioUrl);
        if (_audioUrl == null)
        {
            _length.Visibility = Visibility.Collapsed;
            _length.Text = "";
        }
        else
        {
            _length.Visibility = Visibility.Visible;
            if (SurahLengths.TryGetSeconds(_audioUrl, out var cached))
            {
                _length.Text = Text.ClockTime(cached);
            }
            else
            {
                _length.Text = "";
                LoadLength(_audioUrl, ++_lengthGeneration, pageToken);
            }
        }
    }

    public void Unbind()
    {
        CancelLength();
        _download.Unbind();
        _container = null;
        _model = null;
        _detailReciter = null;
        _recordingEdition = null;
        _hasRefreshed = false;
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
        _download.Refresh();
        var isCurrent = _actions.NowPlaying.IsCurrent(model.Recording);
        var canPause = isCurrent && _actions.NowPlaying.Player.IsActive;
        var isFavorite = _actions.Library.IsFavorite(model.Recording);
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

        var activeTitle = ReferenceEquals(_titleHost.Content, _titleLink)
            ? (TextBlock)((Panel)_titleLink.Content).Children[0]
            : _title;
        activeTitle.Style = V.Style(isCurrent ? "AccentText" : "PrimaryText");
        activeTitle.FontWeight = isCurrent ? FontWeights.SemiBold : FontWeights.Normal;
        _wash.Visibility = isCurrent && !selected ? Visibility.Visible : Visibility.Collapsed;
        _bar.Visibility = isCurrent ? Visibility.Visible : Visibility.Collapsed;

        _starIcon.Glyph = isFavorite ? Glyph.Star : Glyph.StarOutline;
        _starIcon.Style = V.Style(isFavorite ? "AccentIcon" : "TertiaryIcon");
        _star.Tip(isFavorite ? L.F("Remove {0} from Favorites", model.Title) : L.F("Add {0} to Favorites", model.Title));
    }

    private void CancelLength()
    {
        _lengthGeneration++;
        if (_lengthCts is not { } cts) return;
        _lengthCts = null;
        try { cts.Cancel(); }
        finally { cts.Dispose(); }
    }

    private async void LoadLength(string url, int generation, CancellationToken pageToken)
    {
        var cts = _lengthCts = CancellationTokenSource.CreateLinkedTokenSource(pageToken);
        try
        {
            var seconds = await SurahLengths.SecondsAsync(url, cts.Token);
            if (generation != _lengthGeneration || _audioUrl != url) return;
            _length.Text = seconds is double value ? Text.ClockTime(value) : "";
        }
        catch (Exception)
        {
            // Cancelled, shutdown or detached.
        }
        finally
        {
            if (ReferenceEquals(_lengthCts, cts))
            {
                _lengthCts = null;
                cts.Dispose();
            }
        }
    }
}
