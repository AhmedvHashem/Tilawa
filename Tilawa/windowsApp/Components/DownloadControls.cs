using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;
using TilawaWindows.Playback;

namespace TilawaWindows.Components;

/// <summary>The download controls every list shares: the row badge, the menu lines, and the batch summary.</summary>
public static class DownloadControls
{
    /// <summary>Segoe Fluent Icons for each state, so none is told apart by color alone.</summary>
    public static string Glyph(DownloadPhase phase) => phase switch
    {
        DownloadPhase.Queued => "\uE823",
        DownloadPhase.WaitingForNetwork => "\uE701",
        DownloadPhase.Paused => "\uE769",
        DownloadPhase.Verifying => "\uE73E",
        DownloadPhase.Saved => "\uE930",
        DownloadPhase.Failed => "\uE783",
        DownloadPhase.Blocked => "\uEDA2",
        _ => DesignSystem.Glyph.Download,
    };

    public static Brush? CautionBrush =>
        Application.Current.Resources.TryGetValue("SystemFillColorCautionBrush", out var brush) ? brush as Brush : null;

    /// <summary>What can be done about one surah's download, as menu lines.</summary>
    public static void AddTo(IList<MenuFlyoutItemBase> items, RecordingActions actions, Recording recording)
    {
        foreach (var action in actions.Downloads.Actions(recording.Key, actions.Catalog.Item(recording)?.Request, actions.OpenStorage))
            items.Add(V.Item(action.Title, action.Run));
    }

    /// <summary>Asks before removing several saved surahs, with the count and the room it frees.</summary>
    public static async void ConfirmRemoval(XamlRoot? root, Downloads downloads, IReadOnlyCollection<TrackKey> keys)
    {
        if (keys.Count == 0) return;
        var (title, message, confirm) = downloads.RemovalQuestion(keys);
        if (await Dialogs.Confirm(root, title, message, confirm)) downloads.Remove(keys);
    }

    /// <summary>
    /// What a batch holds and what can be done with it: the body of the recording and collection
    /// flyout, and of the reciter card's. It redraws itself while it is open.
    /// </summary>
    public static FrameworkElement Summary(RecordingActions actions, string title, string? detail,
        Func<IReadOnlyList<QueueItem>> items, int unavailable, Action dismiss, FrameworkElement anchor)
    {
        var downloads = actions.Downloads;
        var panel = new StackPanel { Spacing = 12, MinWidth = 260, MaxWidth = 320 };
        void Build()
        {
            panel.Children.Clear();
            var batch = new DownloadBatch(items().Select(i => i.Request).ToList(), downloads);
            var heading = V.Text(title, 13, semibold: true);
            heading.TextWrapping = TextWrapping.Wrap;
            var counts = V.Secondary(batch.Counts(unavailable));
            counts.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(V.VStack(3, heading, detail == null ? null : V.Secondary(detail), counts));
            var waiting = batch.Waiting;
            if (waiting.Count > 0)
            {
                panel.Children.Add(V.Button(batch.DownloadTitle, DesignSystem.Glyph.Download, () =>
                {
                    downloads.Download(waiting);
                    dismiss();
                }, accent: true));
            }
            if (batch.Active.Count > 0)
            {
                panel.Children.Add(V.HStack(8,
                    V.Button(L.T("Pause"), null, () => downloads.Pause(batch.Active)),
                    V.Button(L.T("Cancel Downloads"), null, () => downloads.Cancel([.. batch.Active, .. batch.Stopped.Select(s => s.Names.Key)]))));
            }
            if (batch.Saved.Count > 0)
            {
                panel.Children.Add(V.Button(L.T("Remove Downloads…"), null, () =>
                {
                    // One dialog at a time: the flyout goes before the question opens.
                    var root = anchor.XamlRoot;
                    dismiss();
                    ConfirmRemoval(root, downloads, batch.Saved);
                }));
            }
            var footnote = V.Secondary(DownloadBatch.Footnote(downloads), 11);
            footnote.TextWrapping = TextWrapping.Wrap;
            panel.Children.Add(footnote);
        }
        panel.Loaded += (_, _) =>
        {
            downloads.Changed += Build;
            Build();
        };
        panel.Unloaded += (_, _) => downloads.Changed -= Build;
        return panel;
    }

    /// <summary>
    /// From a reciter's card: which recording to save, then the same summary their page shows.
    /// A reciter with one recording goes straight to it, and no recording is ever fetched unasked.
    /// </summary>
    public static void ShowReciterFlyout(FrameworkElement anchor, ReciterItem reciter, RecordingActions actions)
    {
        var editions = actions.Catalog.Editions(reciter).Where(e => e.AvailableSurahs.Count > 0).ToList();
        if (editions.Count == 0) return;
        var flyout = new Flyout { Placement = FlyoutPlacementMode.Bottom };
        var host = new ContentControl { IsTabStop = false, HorizontalContentAlignment = HorizontalAlignment.Stretch };
        void Show(EditionItem edition) => host.Content = Summary(actions, L.T("Download this recording"),
            $"{edition.RiwayahDisplayName} · {edition.RecordingName}", () => actions.Catalog.Queue(edition), 0, flyout.Hide, anchor);
        var name = V.Text(reciter.DisplayName, 15, semibold: true);
        var panel = V.VStack(12, name);
        if (editions.Count > 1)
        {
            var picker = new RadioButtons { MaxColumns = 1 };
            foreach (var edition in editions)
                picker.Items.Add($"{edition.RiwayahDisplayName} · {edition.RecordingName} · {L.N(edition.AvailableSurahs.Count, "{0} surah", "{0} surahs")}");
            picker.SelectedIndex = Math.Max(0, editions.IndexOf(actions.Catalog.PreferredEdition(reciter)!));
            picker.SelectionChanged += (_, _) => { if (picker.SelectedIndex >= 0) Show(editions[picker.SelectedIndex]); };
            AutomationProperties.SetName(picker, L.T("Recording"));
            panel.Children.Add(new ScrollViewer { Content = picker, MaxHeight = 220 });
            Show(editions[picker.SelectedIndex]);
        }
        else Show(editions[0]);
        panel.Children.Add(host);
        flyout.Content = panel;
        flyout.ShowAt(anchor);
    }
}

/// <summary>
/// A surah row's download status: an arrow while the pointer is over the row, then the state's
/// glyph, which opens what can be done about it.
/// </summary>
public sealed partial class DownloadBadge : Button
{
    private readonly FontIcon _icon = V.Icon(Glyph.Download, 13, "SecondaryIcon");
    private readonly ProgressRing _ring = new() { IsIndeterminate = false, Width = 16, Height = 16, Minimum = 0, Maximum = 1 };
    private readonly MenuFlyout _menu;
    private RecordingActions? _actions;
    private Recording? _recording;
    private string _name = "";
    private bool _hovered;
    private DownloadState? _shown;
    private bool _drawn;

    public DownloadBadge()
    {
        Style = V.Style("SubtleButton");
        Width = 28;
        Height = 28;
        Padding = new Thickness(0);
        _menu = V.Menu(items =>
        {
            if (_actions != null && _recording != null) DownloadControls.AddTo(items, _actions, _recording);
        });
        Click += (_, _) =>
        {
            if (_actions == null || _recording == null) return;
            // Nothing saved or on its way: the arrow downloads at once.
            if (_actions.Downloads.State(_recording.Key) == null && !_actions.Downloads.Saved.ContainsKey(_recording.Key))
            {
                if (_actions.Catalog.Item(_recording)?.Request is { } request) _actions.Downloads.Download([request]);
            }
            else _menu.ShowAt(this);
        };
    }

    public void Bind(Recording recording, string name, RecordingActions actions)
    {
        _actions = actions;
        _recording = recording;
        _name = name;
        _drawn = false;
        Refresh();
    }

    public void Unbind()
    {
        _actions = null;
        _recording = null;
    }

    /// <summary>The pointer is over the badge's row.</summary>
    public bool RowHovered
    {
        set
        {
            if (_hovered == value) return;
            _hovered = value;
            _drawn = false;
            Refresh();
        }
    }

    public void Refresh()
    {
        if (_actions is not { } actions || _recording is not { } recording) return;
        // An import is a file already; the slot only keeps the columns in line.
        if (recording.Provider.StartsWith(LibraryModels.ImportProvider, StringComparison.Ordinal))
        {
            Visibility = Visibility.Collapsed;
            return;
        }
        Visibility = Visibility.Visible;
        var state = actions.Downloads.State(recording.Key);
        if (state?.Phase == DownloadPhase.Downloading) _ring.Value = actions.Downloads.Fraction(recording.Key);
        if (_drawn && state == _shown) return;
        _drawn = true;
        _shown = state;
        if (state is not { } known)
        {
            // Hidden, not collapsed, so the row's columns never move under the pointer.
            Opacity = _hovered ? 1 : 0;
            IsHitTestVisible = _hovered;
            IsTabStop = false;
            _icon.Glyph = Glyph.Download;
            _icon.ClearValue(IconElement.ForegroundProperty);
            _icon.Style = V.Style("SecondaryIcon");
            Content = _icon;
            this.Tip(L.F("Download {0}", _name));
            return;
        }
        Opacity = 1;
        IsHitTestVisible = true;
        IsTabStop = true;
        var label = known.Label(actions.Downloads.IsOffline);
        if (known.Phase == DownloadPhase.Downloading) Content = _ring;
        else
        {
            _icon.Glyph = DownloadControls.Glyph(known.Phase);
            _icon.ClearValue(IconElement.ForegroundProperty);
            _icon.Style = V.Style(known.Phase == DownloadPhase.Saved ? "AccentIcon" : "SecondaryIcon");
            if (known.Phase is DownloadPhase.Failed or DownloadPhase.Blocked && DownloadControls.CautionBrush is { } caution) _icon.Foreground = caution;
            Content = _icon;
        }
        ToolTipService.SetToolTip(this, label);
        AutomationProperties.SetName(this, $"{_name}, {label}");
    }
}

/// <summary>
/// Downloads a recording's or a collection's surahs: a round button like the favorite star,
/// which says what will be saved before anything transfers.
/// </summary>
public sealed partial class DownloadButton : Button
{
    private readonly FontIcon _icon = V.Icon(Glyph.Download, 13);
    private readonly RecordingActions _actions;
    private readonly Func<IReadOnlyList<QueueItem>> _items;
    private bool? _complete;

    /// <param name="detail">The recording's riwayah and style, or the collection's name.</param>
    /// <param name="unavailable">Surahs of a collection the catalog no longer lists.</param>
    public DownloadButton(RecordingActions actions, string title, Func<string?> detail, Func<IReadOnlyList<QueueItem>> items, Func<int>? unavailable = null)
    {
        _actions = actions;
        _items = items;
        Style = V.Style("StarButton");
        Width = 32;
        Height = 32;
        Content = _icon;
        var flyout = new Flyout { Placement = FlyoutPlacementMode.Bottom };
        flyout.Opening += (_, _) =>
            flyout.Content = DownloadControls.Summary(actions, title, detail(), items, unavailable?.Invoke() ?? 0, flyout.Hide, this);
        Flyout = flyout;
        Refresh();
    }

    /// <summary>The check once every surah is saved. Call when downloads or the list change.</summary>
    public void Refresh()
    {
        var items = _items();
        IsEnabled = items.Count > 0;
        var complete = items.Count > 0 && items.All(i => _actions.Downloads.IsSaved(i.Recording.Key));
        if (complete == _complete) return;
        _complete = complete;
        _icon.Glyph = complete ? "\uE73E" : Glyph.Download;
        _icon.Style = V.Style(complete ? "AccentIcon" : "SecondaryIcon");
        this.Tip(complete ? L.T("Downloaded") : L.T("Download"));
    }
}
