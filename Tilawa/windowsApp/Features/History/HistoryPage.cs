using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.ApplicationModel.DataTransfer;
using TilawaWindows.Components;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;
using TilawaWindows.Platform;
using TilawaWindows.Playback;
using TilawaWindows.Shell;

namespace TilawaWindows.Features.History;

/// <summary>The surah being listened to, then one flat history, newest first and grouped by day.</summary>
public sealed partial class HistoryPage : PageView
{
    private readonly RecordingActions _actions;
    private readonly ListeningHistory _history;
    private readonly ContinueCard _continue;
    private readonly ContentControl _empty = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, IsTabStop = false, Visibility = Visibility.Collapsed };
    private readonly TextBlock _noMatch = V.Secondary("");
    private readonly Border _header;
    private readonly Border _footer = new() { Height = 32, Visibility = Visibility.Collapsed };
    private readonly Button _clear;
    private readonly TextBlock _count;
    private readonly VirtualListView _list;
    private List<HistoryRowModel> _models = [];
    private string _listSignature = "";
    private bool _tickAttached;
    private bool _dirty = true;
    private bool _libraryDirty;

    public HistoryPage(RecordingActions actions, ListeningHistory history)
    {
        _actions = actions;
        _history = history;
        _continue = new ContinueCard(actions, history);
        _clear = V.Button(L.T("Clear History"), null, ConfirmClear);
        _noMatch.Visibility = Visibility.Collapsed;
        _header = new Border
        {
            Padding = new Thickness(32, 24, 32, 0),
            Child = V.VStack(24, V.Heading(L.T("History"), out _count, _clear), LibraryCatalogNotice(actions.Catalog), _empty, _continue, _noMatch),
        };
        _list = new VirtualListView(
            L.T("History"),
            "VirtualHistoryRowTemplate",
            "HistoryCardItem",
            (container, root, item, _) => ((VirtualHistoryRow)root).Bind(container, (HistoryRowModel)item, actions),
            root => ((VirtualHistoryRow)root).Unbind(),
            actions.NowPlaying.TogglePlay)
        {
            Header = _header,
            Footer = _footer,
        };
        ScrollViewer.SetHorizontalScrollMode(_list, ScrollMode.Disabled);
        ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Disabled);
        Content = _list;

        WatchHistory(history, OnDataChanged);
        WatchPlayback(actions.NowPlaying, OnDataChanged);
        WatchCatalog(actions.Catalog, () => { _listSignature = ""; _continue.Invalidate(); OnDataChanged(); });
        WatchLibrary(actions.Library, () =>
        {
            if (IsPageVisible) RefreshRealized();
            else _libraryDirty = true;
        });
        OnDispose(DetachTick);
    }

    public override string Title => L.T("History");

    public override string? SearchPrompt => L.T("Search history");

    public override void OnShown()
    {
        AttachTick();
        if (_dirty)
        {
            _dirty = false;
            _libraryDirty = false;
            Update();
        }
        else
        {
            if (_libraryDirty)
            {
                _libraryDirty = false;
                RefreshRealized();
            }
            _continue.UpdatePosition();
        }
    }

    public override void OnHidden()
    {
        DetachTick();
    }

    private void AttachTick()
    {
        if (_tickAttached) return;
        _tickAttached = true;
        _actions.NowPlaying.Player.Clock.Tick += _continue.UpdatePosition;
    }

    private void DetachTick()
    {
        if (!_tickAttached) return;
        _tickAttached = false;
        _actions.NowPlaying.Player.Clock.Tick -= _continue.UpdatePosition;
    }

    private void OnDataChanged()
    {
        if (IsPageVisible) Update();
        else _dirty = true;
    }

    protected override void OnQueryChanged()
    {
        _listSignature = "";
        _continue.Invalidate();
        Update();
    }

    private void Update()
    {
        var (resumable, continuing, earlier) = _continue.Resolve();
        _clear.IsEnabled = _history.Sessions.Count > 0;

        if (continuing == null && earlier.Count == 0)
        {
            _count.Text = "";
            _empty.Content ??= V.StateMessage(Glyph.History, L.T("Nothing listened to yet"),
                L.T("Surahs you listen to appear here, newest first, so you can pick up where you stopped."));
            _empty.Visibility = Visibility.Visible;
            _continue.Show(null, null);
            ShowList([], showEmptyMatches: false);
            return;
        }
        _empty.Content = null;
        _empty.Visibility = Visibility.Collapsed;

        var trimmed = Query.Trim();
        var queryKey = trimmed.Length > 0 ? Text.SearchKey(trimmed) : "";
        int? parsedId = queryKey.Length > 0 && int.TryParse(queryKey, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;

        var shownContinuing = continuing != null && _actions.Catalog.MatchesKey(continuing, queryKey, parsedId) ? continuing : null;
        _continue.Show(shownContinuing, resumable);

        var shown = queryKey.Length == 0
            ? earlier
            : earlier.Where(s => _actions.Catalog.MatchesKey(s.Recording, queryKey, parsedId)).ToList();
        _count.Text = L.N(shown.Count, "{0} session", "{0} sessions");
        ShowList(shown, showEmptyMatches: earlier.Count > 0 || shownContinuing == null);
    }

    // History

    private void ShowList(List<Session> sessions, bool showEmptyMatches)
    {
        var groups = sessions.GroupBy(s => Text.DayGroup(s.LastPlayedAtMs)).ToList();
        var signature = $"{showEmptyMatches}|" + string.Join(";", groups.Select(g => g.Key + ":" + string.Join(",", g.Select(s => SurahRowModel.RowKey(s.Recording)))));

        var showNoMatch = sessions.Count == 0 && showEmptyMatches && Query.Trim().Length > 0;
        if (showNoMatch) _noMatch.Text = L.F("No session matches “{0}”", Query);
        _noMatch.Visibility = showNoMatch ? Visibility.Visible : Visibility.Collapsed;
        _header.Padding = new Thickness(32, 24, 32, sessions.Count > 0 ? 24 : 0);
        _footer.Visibility = sessions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        if (signature == _listSignature)
        {
            var index = 0;
            foreach (var group in groups)
                foreach (var session in group)
                    if (index < _models.Count) _models[index++].Session = session;
            RefreshRealized();
            return;
        }
        _listSignature = signature;

        var catalog = _actions.Catalog;
        var nextModels = new List<HistoryRowModel>(sessions.Count);
        for (var gIndex = 0; gIndex < groups.Count; gIndex++)
        {
            var group = groups[gIndex];
            var items = group.ToList();
            for (var i = 0; i < items.Count; i++)
            {
                var session = items[i];
                var recording = session.Recording;
                var chapter = catalog.Chapter(recording.ChapterId);
                var isAvailable = catalog.Item(recording) != null;
                var title = chapter?.DisplayName ?? L.F("Surah {0}", recording.ChapterId);
                var riwayah = isAvailable ? catalog.RiwayahShortName(recording) : "";
                Action? play = isAvailable ? () => _actions.NowPlaying.Resume(_actions.Catalog, session) : null;
                nextModels.Add(new HistoryRowModel(
                    session,
                    groupHeader: i == 0 ? group.Key : null,
                    isFirstInGroup: i == 0,
                    isLastInGroup: i == items.Count - 1,
                    isFirstGroup: gIndex == 0,
                    title: title,
                    arabic: chapter?.SecondaryName,
                    riwayah: riwayah,
                    isAvailable: isAvailable,
                    play: play,
                    remove: _history.Remove));
            }
        }

        var selectedKey = (_list.SelectedItem as HistoryRowModel)?.Key;
        _models = nextModels;
        _list.ItemsSource = _models;
        if (selectedKey != null && _models.FirstOrDefault(m => m.Key == selectedKey) is { } keep)
            _list.SelectedItem = keep;
    }

    private void RefreshRealized()
    {
        foreach (var row in _list.RealizedRows)
        {
            if (row is VirtualHistoryRow historyRow && historyRow.Model is { } model)
            {
                historyRow.UpdateSession(model.Session);
                historyRow.Refresh();
            }
        }
    }

    private async void ConfirmClear()
    {
        try
        {
            if (await Dialogs.Confirm(XamlRoot, L.T("Clear all listening history?"), L.T("Every resume point on this PC is removed."), L.T("Clear History")))
                _history.Clear();
        }
        catch (Exception)
        {
            // Window closed while dialog was open.
        }
    }
}
