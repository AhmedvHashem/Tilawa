using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;
using TilawaWindows.Platform;
using TilawaWindows.Shell;

namespace TilawaWindows.Components;

/// <summary>A recyclable reciter card: opens their page. The star shows on hover and stays while they are a favorite.</summary>
public sealed partial class ReciterCard : Grid
{
    private readonly Border _tile;
    private readonly TextBlock _tileLetter;
    private readonly TextBlock _nameText = V.Text("", 13.5, semibold: true);
    private readonly TextBlock _arabicText = V.Arabic("", 14);
    private readonly TextBlock _stylesText = V.Secondary("", 11);
    private readonly Border _syncTag = V.Tag(L.T("Sync"));
    private readonly Button _cardButton;
    private readonly Button _star;
    private readonly FontIcon _starIcon = V.Icon(Glyph.StarOutline, 13);
    private ReciterItem? _reciter;
    private bool _isHovered;
    private bool _hasFocus;
    private bool _wasFavorite;
    private bool _wasVisible;
    private bool _hasRefreshed;

    private readonly Catalog _catalog;
    private readonly UserLibrary _library;

    /// <param name="download">Opens what can be saved of a reciter, anchored to their card.</param>
    public ReciterCard(Catalog catalog, UserLibrary library, AppRouter router, Action<EditionItem> play, Action<FrameworkElement, ReciterItem> download)
    {
        _catalog = catalog;
        _library = library;
        _tileLetter = new TextBlock { Style = V.Style("ReciterTileInk") };
        _tile = new Border
        {
            Style = V.Style("ReciterTileBorder"),
            Height = 150,
            CornerRadius = new CornerRadius(7, 7, 0, 0),
            Padding = new Thickness(14, 10, 14, 10),
            Child = new Viewbox
            {
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                Child = _tileLetter,
            },
        };
        V.ApplyArtworkBackdrop(_tile, withHairlineBorder: false);
        AutomationProperties.SetAccessibilityView(_tile, AccessibilityView.Raw);

        _stylesText.TextTrimming = TextTrimming.CharacterEllipsis;
        _stylesText.VerticalAlignment = VerticalAlignment.Center;
        var meta = V.Columns(6, "auto", "auto");
        meta.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
        meta.HorizontalAlignment = HorizontalAlignment.Left;
        meta.Add(_stylesText.At(0), _syncTag.At(1));
        var info = V.VStack(3, _nameText, _arabicText, meta);
        info.Padding = new Thickness(12, 11, 12, 12);

        _cardButton = new Button
        {
            Style = V.Style("CardButton"),
            Content = V.VStack(0, _tile, new Rectangle { Style = V.Style("Hairline") }, info),
        };
        _cardButton.Click += (_, _) =>
        {
            if (_selected != null) router.OpenRecording(_selected);
            else if (_reciter != null) router.OpenReciter(_reciter);
        };

        _star = new Button
        {
            Style = V.Style("StarButton"),
            Content = _starIcon,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(8),
        };
        _star.Click += (_, _) => { if (_reciter != null) _library.ToggleFavorite(_reciter); };

        Children.Add(_cardButton);
        Children.Add(_star);
        PointerEntered += (_, _) => { _isHovered = true; Refresh(); };
        PointerExited += (_, _) => { _isHovered = false; Refresh(); };
        GotFocus += (_, _) => { _hasFocus = true; Refresh(); };
        LostFocus += (_, _) =>
        {
            var focused = XamlRoot != null ? FocusManager.GetFocusedElement(XamlRoot) as DependencyObject : null;
            _hasFocus = focused != null && (ReferenceEquals(focused, this) || ReferenceEquals(V.Ancestor<ReciterCard>(focused), this));
            Refresh();
        };
        ContextFlyout = V.Menu(items =>
        {
            if (_reciter is not { } reciter) return;
            items.Add(V.Item(library.IsFavorite(reciter) ? L.T("Remove from Favorites") : L.T("Add to Favorites"),
                () => library.ToggleFavorite(reciter)));
            if ((_selected ?? _catalog.PreferredEdition(reciter)) is { } edition && edition.AvailableSurahs.Count > 0)
            {
                items.Add(new MenuFlyoutSeparator());
                items.Add(V.Item(edition.AvailableSurahs.Count == 114 ? L.T("Play Complete Muṣḥaf") : L.T("Start"), () => play(edition)));
                items.Add(V.Item(L.T("Download…"), () => download(this, reciter)));
            }
        });
    }

    private EditionItem? _selected;
    private string? _shownArtwork;
    private string? _shownName;
    private string? _shownArabic;
    private string? _shownStyles;
    private bool? _shownHasSync;
    private string? _shownCardName;
    private string? _shownCardHelp;
    private bool? _shownStarVisible;
    private bool? _shownStarFavorite;
    private string? _shownStarTip;
    private string? _shownStarName;
    private Style? _shownStarIconStyle;

    public void Bind(ReciterItem reciter, EditionItem? selected)
    {
        _selected = selected;
        _reciter = reciter;
        _isHovered = false;
        _hasFocus = false;
        _hasRefreshed = false;

        var catalog = _catalog;
        var styles = catalog.Styles(reciter);
        var hasSync = catalog.HasSync(reciter);

        if (_shownArtwork != reciter.ArtworkName)
        {
            _shownArtwork = reciter.ArtworkName;
            V.BindReciterArtwork(_tileLetter, reciter.ArtworkName, 54);
        }

        var displayName = reciter.DisplayName;
        if (_shownName != displayName)
        {
            _shownName = displayName;
            _nameText.Text = displayName;
        }
        var secondary = reciter.SecondaryName ?? "";
        if (_shownArabic != secondary)
        {
            _shownArabic = secondary;
            _arabicText.Text = secondary;
            _arabicText.Visibility = reciter.SecondaryName == null ? Visibility.Collapsed : Visibility.Visible;
        }
        if (_shownStyles != styles)
        {
            _shownStyles = styles;
            _stylesText.Text = styles;
        }
        // Hidden, not collapsed: the tag is taller than the styles line, and UniformGridLayout
        // centres a taller card in its cell, which knocks the row out of line.
        if (_shownHasSync != hasSync)
        {
            _shownHasSync = hasSync;
            _syncTag.Opacity = hasSync ? 1 : 0;
            AutomationProperties.SetAccessibilityView(_syncTag, hasSync ? AccessibilityView.Content : AccessibilityView.Raw);
        }

        var cardName = reciter.SecondaryName == null ? displayName : $"{displayName}, {reciter.SecondaryName}";
        if (_shownCardName != cardName)
        {
            _shownCardName = cardName;
            _cardButton.Named(cardName);
        }
        var helpText = hasSync
            ? L.F("{0}, Verse Sync. Shows riwayat and recording styles", styles)
            : L.F("{0}. Shows riwayat and recording styles", styles);
        if (_shownCardHelp != helpText)
        {
            _shownCardHelp = helpText;
            AutomationProperties.SetHelpText(_cardButton, helpText);
        }

        Refresh();
    }

    public void Reset()
    {
        _reciter = null;
        _selected = null;
        _isHovered = false;
        _hasFocus = false;
        _hasRefreshed = false;
    }

    public void Refresh()
    {
        if (_reciter is not { } reciter) return;
        var isFavorite = _library.IsFavorite(reciter);
        var visible = _isHovered || _hasFocus || isFavorite;
        if (_hasRefreshed && isFavorite == _wasFavorite && visible == _wasVisible) return;

        _hasRefreshed = true;
        _wasFavorite = isFavorite;
        _wasVisible = visible;

        if (_shownStarVisible != visible)
        {
            _shownStarVisible = visible;
            _star.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }
        if (_shownStarFavorite != isFavorite)
        {
            _shownStarFavorite = isFavorite;
            _starIcon.Glyph = isFavorite ? Glyph.Star : Glyph.StarOutline;
            var style = isFavorite ? V.Style("AccentIcon") : null;
            if (!ReferenceEquals(_shownStarIconStyle, style))
            {
                _shownStarIconStyle = style;
                _starIcon.Style = style;
            }
            var tip = isFavorite ? L.T("Remove from Favorites") : L.T("Add to Favorites");
            if (_shownStarTip != tip)
            {
                _shownStarTip = tip;
                ToolTipService.SetToolTip(_star, tip);
            }
        }
        var starName = isFavorite ? L.F("Remove {0} from Favorites", reciter.DisplayName) : L.F("Add {0} to Favorites", reciter.DisplayName);
        if (_shownStarName != starName)
        {
            _shownStarName = starName;
            AutomationProperties.SetName(_star, starName);
        }
    }
}
