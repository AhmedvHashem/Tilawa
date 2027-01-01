using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using VirtualKey = Windows.System.VirtualKey;
using TilawaWindows.Components;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;
using TilawaWindows.Platform;
using TilawaWindows.Playback;
using TilawaWindows.Shell;

namespace TilawaWindows.Features.ReciterDetail;

/// <summary>A reciter's riwayat, recordings, and virtualized surah list in a single scroll.</summary>
public sealed partial class ReciterDetailPage : PageView
{
    private readonly ReciterItem _reciter;
    private readonly RecordingActions _actions;
    private readonly EditionItem[][] _groups;
    private readonly WrapPanel _riwayat = new();
    private readonly StackPanel _chips = V.HStack(6);
    private readonly ScrollViewer _chipScroll;
    private readonly Grid _summary = V.Columns(8, "auto", "*", "auto");
    private readonly Button _star = new() { Style = V.Style("StarButton"), Width = 32, Height = 32 };
    private readonly FontIcon _starIcon = V.Icon(Glyph.StarOutline, 13);
    private readonly Button _play;
    private readonly VirtualListView _list;
    private readonly TextBlock _noMatch = V.Secondary("");
    private EditionItem? _edition;
    private int _groupIndex = -1;
    private List<QueueItem> _queue = [];
    private readonly ObservableCollection<SurahRowModel> _shown = [];
    private List<SurahRowModel> _models = [];
    private CancellationTokenSource _visibleCts = new();
    private bool _refreshDirty;
    private readonly DownloadButton _download;
    private TextBlock? _summaryLabel;
    private string _summaryText = "";

    public ReciterDetailPage(ReciterItem reciter, RecordingActions actions)
    {
        _actions = actions;
        var (library, nowPlaying) = (actions.Library, actions.NowPlaying);
        _reciter = reciter;
        _groups = _actions.Catalog.Editions(reciter).GroupBy(e => e.RiwayahName)
            .Select(group => group.ToArray()).ToArray();

        _star.Content = _starIcon;
        _star.Click += (_, _) => _actions.Library.ToggleFavorite(reciter);
        Watch(h => library.Changed += h, h => library.Changed -= h, RefreshStar);
        RefreshStar();

        _play = V.Button(L.T("Start"), Glyph.Play, () => _actions.NowPlaying.Play(_queue), accent: true);
        _download = new DownloadButton(actions, L.T("Download this recording"),
            () => _edition == null ? null : $"{_edition.RiwayahDisplayName} · {_edition.RecordingName}", () => _queue);
        _chipScroll = new ScrollViewer
        {
            Content = _chips,
            HorizontalScrollMode = ScrollMode.Enabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            IsTabStop = false,
        };
        AutomationProperties.SetName(_chipScroll, L.T("Recordings"));

        _noMatch.HorizontalAlignment = HorizontalAlignment.Center;
        _noMatch.Margin = new Thickness(0, 34, 0, 34);
        var header = new Border
        {
            Padding = new Thickness(32, 24, 32, 14),
            Child = V.VStack(14, Hero(), RiwayahHeader(), _chipScroll, _summary, _noMatch),
        };

        _list = new VirtualListView(
            _reciter.DisplayName,
            "VirtualSurahRowTemplate",
            "CardRowItem",
            (container, root, item, showsDivider) => ((VirtualSurahRow)root).Bind(container, (SurahRowModel)item, actions, showsDivider, _visibleCts.Token),
            root => ((VirtualSurahRow)root).Unbind(),
            nowPlaying.TogglePlay)
        {
            Header = header,
            ItemsSource = _shown,
            Footer = new Border { Height = 32 },
        };
        ScrollViewer.SetHorizontalScrollMode(_list, ScrollMode.Disabled);
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        OnDispose(() => { _visibleCts.Cancel(); _visibleCts.Dispose(); });

        if (_groups.Length == 0)
        {
            Content = V.StateMessage(Glyph.Music, L.T("No recordings available"));
            return;
        }

        var linked = _actions.Router.PeekRecordingLink(reciter);
        if (linked == null)
        {
            SelectEdition(_groups[0][0], 0);
            Content = _list;
        }
        else OpenLinkedEdition(linked.Edition);
        Watch(h => nowPlaying.Changed += h, h => nowPlaying.Changed -= h, OnStateChanged);
        Watch(h => nowPlaying.Player.Changed += h, h => nowPlaying.Player.Changed -= h, OnStateChanged);
        Watch(h => library.Changed += h, h => library.Changed -= h, OnStateChanged);
        WatchDownloads(actions.Downloads, () =>
        {
            _download.Refresh();
            RefreshSaved();
            OnStateChanged();
        });
    }

    /// <summary>"Murattal · 114 surahs · 3 saved".</summary>
    private void RefreshSaved()
    {
        if (_summaryLabel == null) return;
        var saved = _queue.Count(i => _actions.Downloads.IsSaved(i.Recording.Key));
        var text = saved > 0 ? $"{_summaryText} · {L.F("{0} saved", saved)}" : _summaryText;
        if (_summaryLabel.Text != text) _summaryLabel.Text = text;
    }

    public override string Title => _reciter.DisplayName;
    public override string? SearchPrompt => _edition == null ? null : L.T("Find surah");

    private UIElement Hero()
    {
        var cover = V.ReciterTile(_reciter.ArtworkName, 94, radius: 12);
        cover.Height = 184;
        cover.HorizontalAlignment = HorizontalAlignment.Stretch;
        var name = V.Text(_reciter.DisplayName, 30, semibold: true);
        name.TextAlignment = TextAlignment.Center;
        name.TextWrapping = TextWrapping.Wrap;
        AutomationProperties.SetHeadingLevel(name, AutomationHeadingLevel.Level1);
        var arabic = _reciter.SecondaryName is { } secondary ? V.Arabic(secondary, 22) : null;
        if (arabic != null) arabic.TextAlignment = TextAlignment.Center;
        var profile = V.VStack(5, name, arabic);
        profile.HorizontalAlignment = HorizontalAlignment.Center;
        var actions = V.HStack(8, _star, _play, _download);
        actions.HorizontalAlignment = HorizontalAlignment.Center;
        var hero = V.VStack(16, cover, profile, actions);
        hero.Margin = new Thickness(0, 0, 0, 8);
        return hero;
    }

    private UIElement? RiwayahHeader()
    {
        if (_groups.Length == 0) return null;
        var divider = V.RowDivider();
        if (_groups.Length == 1)
        {
            var heading = V.Text(_groups[0][0].RiwayahShortName, semibold: true);
            AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
            return V.VStack(6, heading, V.Secondary(RiwayahSubtitle(_groups[0]), 11), divider);
        }

        AutomationProperties.SetName(_riwayat, L.T("Riwayah"));
        foreach (var group in _groups)
        {
            var title = group[0].RiwayahShortName;
            var subtitle = RiwayahSubtitle(group);
            var index = _riwayat.Children.Count;
            var label = subtitle.Length == 0 ? title : $"{title}\n{subtitle}";
            var item = new ToggleButton
            {
                Style = V.Style("FilterChip"),
                Content = new TextBlock { Text = label, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap },
                MinHeight = 46,
            };
            AutomationProperties.SetName(item, label);
            item.Click += (_, _) =>
            {
                if (index == _groupIndex) item.IsChecked = true;
                else SelectEdition(group[0], index);
            };
            _riwayat.Children.Add(item);
        }
        foreach (var key in new[] { VirtualKey.Left, VirtualKey.Right })
        {
            var arrow = new KeyboardAccelerator { Key = key, ScopeOwner = _riwayat };
            arrow.Invoked += (_, args) =>
            {
                args.Handled = true;
                var forward = L.IsArabic ? key == VirtualKey.Left : key == VirtualKey.Right;
                var next = _groupIndex + (forward ? 1 : -1);
                if (next < 0 || next >= _groups.Length) return;
                SelectEdition(_groups[next][0], next);
                ((ToggleButton)_riwayat.Children[next]).Focus(FocusState.Keyboard);
            };
            _riwayat.KeyboardAccelerators.Add(arrow);
        }
        return V.VStack(3, _riwayat, divider);
    }

    private static string RiwayahSubtitle(EditionItem[] group)
    {
        var first = group[0];
        var reader = first.RiwayahDisplayName[first.RiwayahShortName.Length..].TrimStart();
        return reader;
    }

    private void SelectEdition(EditionItem edition, int groupIndex)
    {
        if (edition == _edition) return;
        _list.KeepScrollPosition(() => ShowEdition(edition, groupIndex));
    }

    private void ShowEdition(EditionItem edition, int groupIndex)
    {
        var groupChanged = groupIndex != _groupIndex;
        _edition = edition;
        _groupIndex = groupIndex;
        if (groupChanged)
            for (var i = 0; i < _riwayat.Children.Count; i++)
            {
                var tab = (ToggleButton)_riwayat.Children[i];
                tab.IsChecked = tab.IsTabStop = i == groupIndex;
            }
        RefreshChips(groupChanged);

        _visibleCts.Cancel();
        _visibleCts.Dispose();
        _visibleCts = new CancellationTokenSource();
        var queue = _actions.Catalog.Queue(edition);
        _queue = queue;
        _models = queue.Select((item, index) =>
        {
            Action play = () => _actions.NowPlaying.Play(queue, index);
            return new SurahRowModel(item.Recording, item.Chapter.DisplayName, item.Chapter.SecondaryName,
                item.AudioUrl, play,
                detailText: L.N(item.Chapter.VersesCount, "{0} āyah", "{0} āyāt"),
                createDetail: null, menu: items => _actions.Menu(items, item.Recording, play));
        }).ToList();

        _play.IsEnabled = queue.Count > 0;
        var count = edition.AvailableSurahs.Count;
        var surahs = count < 114 ? L.F("{0} of 114 surahs", count) : L.N(count, "{0} surah", "{0} surahs");
        _summaryText = $"{edition.RecordingName} · {surahs}";
        var label = _summaryLabel = V.Secondary(_summaryText);
        RefreshSaved();
        _download.Refresh();
        label.TextWrapping = TextWrapping.Wrap;
        label.VerticalAlignment = VerticalAlignment.Center;
        var capability = edition.HasTiming
            ? V.Tag(L.T("Verse Sync"), icon: V.Waveform(10, "AccentPathIcon"))
            : V.Tag(L.T("Full Audio"), accent: false);
        _summary.Children.Clear();
        var isDefault = edition == _actions.Catalog.PreferredEdition(_reciter);
        if (isDefault) _summary.Children.Add(V.Tag(L.T("Default")).At(0));
        else Grid.SetColumnSpan(label, 2);
        _summary.Children.Add(label.At(isDefault ? 1 : 0));
        if (count > 0) _summary.Children.Add(capability.At(2));
        AutomationProperties.SetName(_list, L.F("Surahs in {0}", edition.RecordingName));
        _list.SelectedItem = null;
        Filter();
    }

    private void RefreshChips(bool rebuild)
    {
        var group = _groups[_groupIndex];
        _chipScroll.Visibility = group.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (rebuild)
        {
            _chips.Children.Clear();
            if (group.Length <= 1) return;
            _chipScroll.ChangeView(0, null, null, disableAnimation: true);
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var edition in group)
            {
                var name = edition.RecordingName;
                var number = seen.GetValueOrDefault(name) + 1;
                seen[name] = number;
                var chip = new ToggleButton
                {
                    Style = V.Style("FilterChip"),
                    Content = number == 1 ? name : $"{name} {L.Number(number)}",
                    Tag = edition,
                };
                chip.Checked += (_, _) =>
                {
                    if (edition != _edition) SelectEdition(edition, _groupIndex);
                };
                chip.Unchecked += (_, _) => { if (edition == _edition) chip.IsChecked = true; };
                _chips.Children.Add(chip);
            }
        }
        foreach (var chip in _chips.Children.OfType<ToggleButton>()) chip.IsChecked = chip.Tag == _edition;
    }

    private void RefreshStar()
    {
        var isFavorite = _actions.Library.IsFavorite(_reciter);
        _starIcon.Glyph = isFavorite ? Glyph.Star : Glyph.StarOutline;
        _starIcon.Style = isFavorite ? V.Style("AccentIcon") : null;
        _star.Tip(isFavorite ? L.T("Remove from Favorites") : L.T("Add to Favorites"));
    }

    protected override void OnQueryChanged() => Filter();

    public override void OnHidden()
    {
        // The navigation stack can dispose a popped page before marking it hidden.
        if (!_visibleCts.IsCancellationRequested) _visibleCts.Cancel();
    }

    private bool OpenLinkedEdition(EditionItem requested)
    {
        for (var i = 0; i < _groups.Length; i++)
        {
            var match = Array.Find(_groups[i], e => e.Provider == requested.Provider && e.Id == requested.Id);
            if (match == null) continue;
            SelectEdition(match, i);
            if (Content != _list) Content = _list;
            return true;
        }
        Content = V.StateMessage(Glyph.Music, L.T("This recording is no longer available."));
        return false;
    }

    public override void OnShown()
    {
        if (_groups.Length == 0) return;
        if (_visibleCts.IsCancellationRequested)
        {
            _visibleCts.Dispose();
            _visibleCts = new CancellationTokenSource();
        }
        if (_refreshDirty)
        {
            _refreshDirty = false;
            RefreshRealized();
        }

        if (_actions.Router.TakeRecordingLink(_reciter) is not { } link) return;
        if (!OpenLinkedEdition(link.Edition)) return;
        if (link.ChapterId is not { } chapterId) return;
        var model = _models.FirstOrDefault(m => m.Recording.ChapterId == chapterId);
        if (model == null) return;
        if (!_shown.Contains(model)) ResetQuery();
        _list.SelectedItem = model;
        DispatcherQueue.Enqueue(DispatcherQueuePriority.Low, () =>
        {
            if (IsPageVisible && _list.SelectedItem == model)
                _list.ScrollIntoView(model, ScrollIntoViewAlignment.Default);
        });
    }

    private void Filter()
    {
        var trimmed = Query.Trim();
        List<SurahRowModel> shown;
        if (trimmed.Length == 0)
        {
            shown = _models;
        }
        else
        {
            shown = new List<SurahRowModel>(_models.Count);
            var queryKey = Text.SearchKey(trimmed);
            var hasNumber = int.TryParse(queryKey, NumberStyles.None, CultureInfo.InvariantCulture, out var number);
            for (var i = 0; i < _models.Count; i++)
            {
                var chapter = _queue[i].Chapter;
                if ((hasNumber && chapter.Id == number) ||
                    chapter.NameKey.MatchesKey(queryKey) ||
                    chapter.TranslatedKey.MatchesKey(queryKey) ||
                    chapter.ArabicKey.MatchesKey(queryKey))
                {
                    shown.Add(_models[i]);
                }
            }
        }
        _list.UpdateRows(_shown, shown);
        _noMatch.Text = _queue.Count == 0 ? L.T("No surahs available in this edition") : L.F("No surah matches “{0}”", Query);
        _noMatch.Visibility = shown.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnStateChanged()
    {
        if (IsPageVisible) RefreshRealized();
        else _refreshDirty = true;
    }

    private void RefreshRealized()
    {
        foreach (var row in _list.RealizedRows)
            if (row is VirtualSurahRow surahRow) surahRow.Refresh();
    }
}
