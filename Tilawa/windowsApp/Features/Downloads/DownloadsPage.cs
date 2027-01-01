using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using TilawaWindows.Components;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;
using TilawaWindows.Playback;
using TilawaWindows.Shell;

namespace TilawaWindows.Features.Downloads;

/// <summary>
/// Library → Downloads: transfers first, then what is saved on this PC by recording. It lists
/// and plays the saved copies under the names they were saved with, so it works with no
/// catalog and no connection.
/// </summary>
public sealed partial class DownloadsPage : PageView
{
    /// <summary>One recording's saved surahs, in muṣḥaf order.</summary>
    private sealed record Group(string Id, List<QueueItem> Items, long Bytes, bool IsEarlier)
    {
        public List<TrackKey> Keys => Items.Select(i => i.Recording.Key).ToList();
    }

    private readonly RecordingActions _actions;
    private readonly Tilawa.Desktop.Downloads _downloads;
    private readonly StackPanel _body = new() { Spacing = 24 };
    private readonly ScrollViewer _scroller;
    private readonly Dictionary<TrackKey, (ProgressBar Bar, TextBlock Status)> _progress = [];
    private readonly List<VirtualListView> _lists = [];
    private readonly HashSet<string> _expanded = [];
    private readonly CancellationTokenSource _lengths = new();
    private bool _expandedFirst;
    private string _signature = "";
    private bool _dirty = true;
    private readonly InfoBar _notice;

    public DownloadsPage(RecordingActions actions)
    {
        _actions = actions;
        _downloads = actions.Downloads;
        _notice = LibraryCatalogNotice(actions.Catalog);
        _scroller = V.Scroller(_body, new Thickness(32, 24, 32, 32));
        Watch(h => _downloads.Changed += h, h => _downloads.Changed -= h, OnChanged);
        Watch(h => _downloads.ProgressChanged += h, h => _downloads.ProgressChanged -= h, UpdateProgress);
        WatchCatalog(actions.Catalog, () => { _signature = ""; OnChanged(); });
        WatchPlayback(actions.NowPlaying, RefreshRows);
        WatchLibrary(actions.Library, RefreshRows);
        OnDispose(() => { _lengths.Cancel(); _lengths.Dispose(); });
        Rebuild();
    }

    public override string Title => L.T("Downloads");

    public override void OnShown()
    {
        if (_dirty) Rebuild();
        UpdateProgress();
        RefreshRows();
    }

    private void OnChanged()
    {
        if (IsPageVisible) Rebuild();
        else _dirty = true;
    }

    private void RefreshRows()
    {
        if (!IsPageVisible) return;
        foreach (var list in _lists)
            foreach (var row in list.RealizedRows.OfType<VirtualSurahRow>()) row.Refresh();
    }

    /// <summary>
    /// Saved surahs grouped by recording, each under the names its record kept. A record from
    /// before names were kept borrows the catalog's.
    /// </summary>
    private List<Group> Groups()
    {
        var groups = new Dictionary<string, (List<QueueItem> Items, long Bytes, bool IsEarlier)>();
        foreach (var (key, copy) in _downloads.Saved)
        {
            QueueItem? item = null;
            if (copy.Names != null && _actions.Catalog.Chapter(key.ChapterId) is { } chapter)
                item = QueueItem.Saved(copy.Names, chapter, copy.HasTiming);
            else if (_actions.Catalog.Item(key) is { } listed)
                item = QueueItem.Saved(listed.Recording.Names, listed.Chapter, copy.HasTiming);
            if (item == null) continue;
            var earlier = _downloads.Earlier.Contains(key);
            var id = $"{key.Provider}/{key.EditionId}/{earlier}";
            if (!groups.TryGetValue(id, out var group)) group = (new List<QueueItem>(), 0, earlier);
            group.Items.Add(item);
            groups[id] = (group.Items, group.Bytes + copy.Bytes, earlier);
        }
        return groups
            .Select(g => new Group(g.Key, g.Value.Items.OrderBy(i => i.Chapter.Id).ToList(), g.Value.Bytes, g.Value.IsEarlier))
            .OrderBy(g => g.Items[0].Reciter.DisplayName, StringComparer.CurrentCulture).ThenBy(g => g.Id, StringComparer.Ordinal)
            .ToList();
    }

    private void Rebuild() => KeepingFocus(Build);

    private void Build()
    {
        _dirty = false;
        var transfers = _downloads.Transfers.ToList();
        var groups = Groups();
        var signature = new StringBuilder().Append(_downloads.IsOffline);
        foreach (var (key, state) in transfers) signature.Append('|').Append(key).Append(state.Phase).Append(state.Message);
        foreach (var group in groups) signature.Append('|').Append(group.Id).Append(group.Items.Count).Append(group.Bytes);
        if (signature.ToString() == _signature) return;
        _signature = signature.ToString();

        _progress.Clear();
        _lists.Clear();
        if (transfers.Count == 0 && groups.Count == 0)
        {
            Content = V.StateMessage(Glyph.Download, L.T("No downloads yet"),
                _downloads.IsOffline
                    ? L.T("You're offline. Connect to download surahs, then they play without a connection.")
                    : L.T("Surahs you download are kept on this PC and play without a connection."),
                L.T("Browse Reciters"), () => _actions.Router.OpenRoot(Destination.Reciters));
            return;
        }

        _body.Children.Clear();
        _body.Children.Add(_notice);
        _body.Children.Add(Heading());
        foreach (var (key, state) in transfers.Where(t => t.State.Phase == DownloadPhase.Failed).Take(3)) _body.Children.Add(Failure(key, state));
        if (transfers.Count > 0) _body.Children.Add(TransferList(transfers));
        if (groups.Count > 0)
        {
            if (!_expandedFirst)
            {
                _expandedFirst = true;
                _expanded.Add(groups[0].Id);
            }
            var saved = V.VStack(10, V.Section(L.T("Saved")));
            foreach (var group in groups) saved.Children.Add(SavedList(group));
            _body.Children.Add(saved);
        }
        if (Content != _scroller) Content = _scroller;
        UpdateProgress();
    }

    private Grid Heading()
    {
        var manage = new DropDownButton { Content = L.T("Manage") };
        manage.Flyout = V.Menu(items =>
        {
            var failed = _downloads.Transfers.Where(t => !t.State.IsActive && t.State.Phase != DownloadPhase.Paused).Select(t => t.Key).ToList();
            var all = _downloads.Transfers.Select(t => t.Key).ToList();
            items.Add(V.Item(L.T("Retry Failed"), () => _downloads.Resume(failed), failed.Count > 0));
            items.Add(V.Item(L.T("Cancel All Transfers"), () => _downloads.Cancel(all), all.Count > 0));
            items.Add(new MenuFlyoutSeparator());
            items.Add(V.Item(L.T("Remove All Downloads…"),
                () => DownloadControls.ConfirmRemoval(XamlRoot, _downloads, _downloads.Saved.Keys.ToList()), _downloads.SavedCount > 0));
        });
        AutomationProperties.SetName(manage, L.T("Manage"));
        var heading = V.Heading(L.T("Downloads"), out var detail,
            V.HStack(8, V.Button(L.T("Storage Settings…"), null, _actions.OpenStorage), manage));
        detail.Text = L.N(_downloads.SavedCount, "{0} surah", "{0} surahs") + " · " + L.F("{0} on this PC", DownloadText.Bytes(_downloads.SavedBytes));
        return heading;
    }

    private string SurahName(TrackKey key) =>
        _actions.Catalog.Chapter(key.ChapterId)?.DisplayName ?? L.F("Surah {0}", key.ChapterId);

    /// <summary>The surah and its recording. Every row has the same buttons, so each says aloud what it acts on.</summary>
    private string Subject(TrackKey key) =>
        _downloads.Request(key)?.Names is { } names ? $"{SurahName(key)}, {_actions.Subject(Recording.From(names))}" : SurahName(key);

    /// <summary>A failure raises an InfoBar with Retry.</summary>
    private InfoBar Failure(TrackKey key, DownloadState state) => new()
    {
        Severity = InfoBarSeverity.Error,
        IsOpen = true,
        IsClosable = false,
        Title = L.F("{0} couldn't be downloaded", SurahName(key)),
        Message = state.Message ?? "",
        ActionButton = V.Button(L.T("Retry"), null, () => _downloads.Resume([key])).Named($"{L.T("Retry")}, {Subject(key)}"),
    };

    private StackPanel TransferList(List<(TrackKey Key, DownloadState State)> transfers)
    {
        var active = transfers.Where(t => t.State.IsActive).Select(t => t.Key).ToList();
        var paused = transfers.Where(t => t.State.Phase == DownloadPhase.Paused).Select(t => t.Key).ToList();
        var header = V.Columns(8, "*", "auto");
        header.Add(V.Section(L.T("In Progress")).At(0));
        if (active.Count > 0) header.Add(V.Button(L.T("Pause All"), null, () => _downloads.Pause(active)).At(1));
        else if (paused.Count > 0) header.Add(V.Button(L.T("Resume All"), null, () => _downloads.Resume(paused)).At(1));

        var rows = new StackPanel();
        for (var i = 0; i < transfers.Count; i++)
        {
            var row = TransferRow(transfers[i].Key, transfers[i].State);
            if (i < transfers.Count - 1) row.Children.Add(V.RowDivider());
            rows.Children.Add(row);
        }
        return V.VStack(10, header, V.Card(rows));
    }

    private Grid TransferRow(TrackKey key, DownloadState state)
    {
        var name = SurahName(key);
        var names = _downloads.Request(key)?.Names;
        var subject = Subject(key);
        var cells = V.Columns(12, "*", 150, "auto", "auto", 28);
        cells.Padding = new Thickness(14, 8, 14, 8);
        cells.MinHeight = 48;

        var title = V.VStack(2, V.Text(name, 13));
        if (names != null)
        {
            var recording = Recording.From(names);
            title.Children.Add(V.Secondary($"{_actions.Catalog.ReciterName(recording)} · {_actions.Catalog.RiwayahShortName(recording)} · {_actions.Catalog.Edition(recording)?.RecordingName ?? recording.DisplayStyle}", 11));
        }
        title.VerticalAlignment = VerticalAlignment.Center;

        var bar = new ProgressBar { Minimum = 0, Maximum = 1, VerticalAlignment = VerticalAlignment.Center };
        bar.Visibility = state.Phase is DownloadPhase.Downloading or DownloadPhase.Paused or DownloadPhase.Verifying ? Visibility.Visible : Visibility.Collapsed;
        bar.ShowPaused = state.Phase == DownloadPhase.Paused;
        bar.IsIndeterminate = state.Phase == DownloadPhase.Verifying;
        AutomationProperties.SetName(bar, name);
        var status = V.Secondary(state.Phase == DownloadPhase.Failed && state.Message != null
            ? $"{state.Label()} · {state.Message}"
            : state.Label(_downloads.IsOffline), 11.5);
        status.VerticalAlignment = VerticalAlignment.Center;
        status.TextTrimming = TextTrimming.CharacterEllipsis;
        // One width while the bytes count up, so the bars of a list line up and stay put.
        if (state.Phase == DownloadPhase.Downloading) status.MinWidth = 100;
        status.TextAlignment = TextAlignment.End;
        _progress[key] = (bar, status);

        Button? action = state.Phase switch
        {
            DownloadPhase.Failed => V.Button(L.T("Retry"), null, () => _downloads.Resume([key])).Named($"{L.T("Retry")}, {subject}"),
            // Trying again changes nothing until there is room.
            DownloadPhase.Blocked => V.Button(L.T("Storage Settings…"), null, _actions.OpenStorage).Named($"{L.T("Storage Settings…")}, {subject}"),
            DownloadPhase.Paused => V.Button(L.T("Resume"), null, () => _downloads.Resume([key])).Named($"{L.T("Resume")}, {subject}"),
            DownloadPhase.WaitingForNetwork when !_downloads.IsOffline =>
                V.Button(L.T("Allow Once"), null, () => _downloads.AllowOnce([key])).Named($"{L.T("Allow Once")}, {subject}"),
            _ => null,
        };
        var more = V.MoreButton(V.Menu(items =>
        {
            foreach (var line in _downloads.Actions(key, _downloads.Request(key), _actions.OpenStorage)) items.Add(V.Item(line.Title, line.Run));
        }), L.F("More actions for {0}", subject));

        var row = new Grid();
        cells.Add(title.At(0), bar.At(1), status.At(2), more.At(4));
        if (action != null) cells.Add(action.At(3));
        row.Children.Add(cells);
        AutomationProperties.SetName(row, $"{name}, {state.Label(_downloads.IsOffline)}");
        return row;
    }

    /// <summary>"18 MB of 42 MB" beside each running transfer, four times a second at most.</summary>
    private void UpdateProgress()
    {
        if (!IsPageVisible) return;
        foreach (var (key, (bar, status)) in _progress)
        {
            if (_downloads.State(key) is not { Phase: DownloadPhase.Downloading or DownloadPhase.Paused } state) continue;
            bar.Value = _downloads.Fraction(key);
            if (state.Phase == DownloadPhase.Downloading && _downloads.ProgressText(key) is { } text && status.Text != text) status.Text = text;
        }
    }

    /// <summary>Saved recordings are Expanders, whose rows are made the first time one opens.</summary>
    private Expander SavedList(Group group)
    {
        var items = group.Items;
        var first = items[0];
        var name = V.Text(first.Reciter.DisplayName, 14, semibold: true);
        var detail = V.Secondary($"{first.Edition.RiwayahShortName} · {first.Edition.RecordingName} · {L.N(items.Count, "{0} surah", "{0} surahs")} · {DownloadText.Bytes(group.Bytes)}");
        var text = V.VStack(2, V.HStack(6, name, group.IsEarlier ? V.Tag(L.T("Earlier version"), accent: false) : null), detail);
        text.VerticalAlignment = VerticalAlignment.Center;

        var buttons = V.HStack(8);
        var subject = $"{first.Reciter.DisplayName}, {first.Edition.RiwayahShortName} · {first.Edition.RecordingName}";
        if (group.IsEarlier) subject += $", {L.T("Earlier version")}";
        if (group.IsEarlier)
        {
            // Asked for, never automatic: the saved copy goes only once the new one is in.
            buttons.Children.Add(V.Button(L.T("Download New Version"), null, () =>
                _downloads.Download(group.Keys.Select(k => _actions.Catalog.Item(k)?.Request).OfType<DownloadRequest>()))
                .Named($"{L.T("Download New Version")}, {subject}"));
        }
        buttons.Children.Add(V.Button(L.T("Play"), Glyph.Play, () => _actions.NowPlaying.Play(items)).Named($"{L.T("Play")}, {subject}"));
        buttons.Children.Add(V.Button(L.T("Remove…"), null, () => DownloadControls.ConfirmRemoval(XamlRoot, _downloads, group.Keys)).Named($"{L.T("Remove…")}, {subject}"));

        var header = V.Columns(12, "*", "auto");
        header.Padding = new Thickness(0, 10, 0, 10);
        header.Add(text.At(0), buttons.At(1));

        var expander = new Expander
        {
            Header = header,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(0),
        };
        AutomationProperties.SetName(expander, $"{first.Reciter.DisplayName}, {detail.Text}" + (group.IsEarlier ? $", {L.T("Earlier version")}" : ""));
        void Fill()
        {
            if (expander.Content != null) return;
            var models = items.Select((item, index) =>
            {
                Action play = () => _actions.NowPlaying.Play(items, index);
                var key = item.Recording.Key;
                var file = _downloads.SavedFile(key);
                return new SurahRowModel(item.Recording, item.Chapter.DisplayName, item.Chapter.SecondaryName,
                    file == null ? null : new Uri(file).AbsoluteUri, play,
                    detailText: L.N(item.Chapter.VersesCount, "{0} āyah", "{0} āyāt"), createDetail: null,
                    menu: menu => _actions.Menu(menu, item.Recording, play, item: item),
                    trailingText: _downloads.Saved.TryGetValue(key, out var copy) ? DownloadText.Bytes(copy.Bytes) : null, trailingWidth: 64);
            }).ToList();
            var list = new VirtualListView(first.Reciter.DisplayName, "VirtualSurahRowTemplate", "RowItem",
                (container, root, item, showsDivider) => ((VirtualSurahRow)root).Bind(container, (SurahRowModel)item, _actions, showsDivider, _lengths.Token),
                root => ((VirtualSurahRow)root).Unbind(),
                _actions.NowPlaying.TogglePlay)
            {
                ItemsSource = models,
            };
            // The page scrolls, not each recording's list.
            ScrollViewer.SetVerticalScrollMode(list, ScrollMode.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            ScrollViewer.SetHorizontalScrollMode(list, ScrollMode.Disabled);
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            _lists.Add(list);
            expander.Content = list;
        }
        expander.Expanding += (_, _) => { _expanded.Add(group.Id); Fill(); };
        expander.Collapsed += (_, _) => _expanded.Remove(group.Id);
        if (_expanded.Contains(group.Id))
        {
            Fill();
            expander.IsExpanded = true;
        }
        return expander;
    }
}
