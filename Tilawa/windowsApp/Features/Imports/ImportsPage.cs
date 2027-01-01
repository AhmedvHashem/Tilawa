using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using TilawaWindows.Components;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;
using TilawaWindows.Playback;
using TilawaWindows.Platform;
using TilawaWindows.Shell;
using Text = TilawaWindows.Platform.Text;

namespace TilawaWindows.Features.Imports;

/// <summary>
/// Library → Imports: the one running import above the recordings kept on this PC. An import
/// has a title and an optional reciter, and nothing else: no surah number, calligraphy, timing
/// or āyah lens. It needs no catalog and no connection to list or play.
/// </summary>
public sealed partial class ImportsPage : PageView
{
    private readonly RecordingActions _actions;
    private readonly Tilawa.Desktop.Imports _imports;
    private readonly StackPanel _body = new() { Spacing = 24 };
    private readonly ScrollViewer _scroller;
    private readonly Dictionary<string, Button> _transports = [];
    private readonly Dictionary<string, Grid> _rows = [];
    private TextBlock? _jobStatus;
    private ProgressBar? _jobBar;
    private bool _dirty = true;

    public ImportsPage(RecordingActions actions)
    {
        _actions = actions;
        _imports = actions.Imports;
        _scroller = V.Scroller(_body, new Thickness(32, 24, 32, 32));
        Watch(h => _imports.Changed += h, h => _imports.Changed -= h, OnChanged);
        Watch(h => _imports.ProgressChanged += h, h => _imports.ProgressChanged -= h, UpdateProgress);
        WatchPlayback(actions.NowPlaying, RefreshPlayback);
        WatchLibrary(actions.Library, OnChanged);
        Rebuild();
    }

    public override string Title => L.T("Imports");

    public override string? SearchPrompt => L.T("Search imports");

    protected override void OnQueryChanged() => OnChanged();

    public override void OnShown()
    {
        if (_dirty) Rebuild();
        else RefreshPlayback();
    }

    private void OnChanged()
    {
        if (IsPageVisible) Rebuild();
        else _dirty = true;
    }

    private void Rebuild()
    {
        // Asked to show one recording: a search that may hide it goes, which rebuilds the page.
        if (_imports.Revealing != null && Query.Length > 0)
        {
            ResetQuery();
            return;
        }
        KeepingFocus(Build);
        if (_imports.Revealing is not { } id || !_imports.IsLoaded || !IsPageVisible) return;
        _imports.Revealed();
        if (!_rows.TryGetValue(id, out var row)) return;
        UpdateLayout();
        row.StartBringIntoView();
        if (FocusManager.FindFirstFocusableElement(row) is Control first) first.Focus(FocusState.Keyboard);
    }

    private void Build()
    {
        _dirty = false;
        _jobStatus = null;
        _jobBar = null;
        _transports.Clear();
        _rows.Clear();
        if (!_imports.IsLoaded)
        {
            Content = null;
            return;
        }
        if (_imports.Recordings.Count == 0 && _imports.Job == null)
        {
            Content = V.StateMessage(Glyph.Music, L.T("No imports yet"), ImportText.Empty,
                L.T("Import from YouTube…"), () => ImportDialogs.Ask(_actions));
            return;
        }

        _body.Children.Clear();
        var ask = V.Button(L.T("Import from YouTube…"), null, () => ImportDialogs.Ask(_actions));
        ask.IsEnabled = _imports.Job?.IsRunning != true;
        var heading = V.Heading(L.T("Imports"), out var detail, ask);
        detail.Text = ImportText.Summary(_imports);
        _body.Children.Add(heading);

        if (_imports.Notice is { } notice)
            _body.Children.Add(new InfoBar
            {
                Severity = InfoBarSeverity.Informational,
                IsOpen = true,
                IsClosable = false,
                Message = notice,
                ActionButton = V.Button(L.T("Dismiss"), null, _imports.DismissNotice),
            });
        if (_imports.Job is { } job) _body.Children.Add(JobCard(job));

        var key = Text.SearchKey(Query.Trim());
        var shown = _imports.Recordings
            .Where(r => key.Length == 0 || Text.SearchKey(r.Title).MatchesKey(key) || Text.SearchKey(r.Reciter ?? "").MatchesKey(key)).ToList();
        if (shown.Count > 0)
        {
            var rows = new StackPanel();
            for (var i = 0; i < shown.Count; i++)
            {
                var row = SavedRow(shown[i], shown);
                if (i < shown.Count - 1) row.Children.Add(V.RowDivider());
                rows.Children.Add(row);
            }
            _body.Children.Add(V.VStack(10, V.Section(L.T("Saved")), V.Card(rows)));
        }
        else if (key.Length > 0) _body.Children.Add(V.StateMessage(Glyph.Search, L.T("No imports match")));
        if (Content != _scroller) Content = _scroller;
        RefreshPlayback();
    }

    /// <summary>The running import, or the one that stopped: its stage in words, with Cancel, or Retry and Dismiss.</summary>
    private StackPanel JobCard(ImportJob job)
    {
        var cells = V.Columns(12, "*", 150, "auto", "auto");
        cells.Padding = new Thickness(14, 8, 14, 8);
        cells.MinHeight = 48;
        var status = V.Secondary(ImportText.Status(job), 11.5);
        status.TextWrapping = TextWrapping.Wrap;
        var title = V.VStack(2, V.Text(ImportText.Title(job), 13), status);
        title.VerticalAlignment = VerticalAlignment.Center;
        cells.Add(title.At(0));
        if (job.IsRunning)
        {
            var fraction = ImportText.Fraction(job);
            var bar = new ProgressBar
            {
                Minimum = 0, Maximum = 1, Value = fraction ?? 0, IsIndeterminate = fraction == null,
                VerticalAlignment = VerticalAlignment.Center,
            };
            AutomationProperties.SetName(bar, ImportText.Title(job));
            _jobBar = bar;
            cells.Add(bar.At(1), V.Button(L.T("Cancel"), null, _imports.Cancel).At(3));
        }
        else
        {
            cells.Add(V.Button(L.T("Retry"), null, _imports.Retry).At(2), V.Button(L.T("Dismiss"), null, _imports.Cancel).At(3));
        }
        _jobStatus = status;
        return V.VStack(10, V.Section(job.IsRunning ? L.T("Importing") : L.T("Not Imported")), V.Card(cells));
    }

    /// <summary>"3.1 MB of 12 MB" under the running import. A new stage rebuilds the card instead.</summary>
    private void UpdateProgress()
    {
        if (!IsPageVisible || _imports.Job is not { IsRunning: true } job || _jobStatus == null || _jobBar == null) return;
        var text = ImportText.Status(job);
        if (_jobStatus.Text != text) _jobStatus.Text = text;
        var fraction = ImportText.Fraction(job);
        _jobBar.IsIndeterminate = fraction == null;
        if (fraction is { } value) _jobBar.Value = value;
    }

    /// <summary>Pause on the row that sounds, Play on the rest.</summary>
    private void RefreshPlayback()
    {
        if (!IsPageVisible) return;
        var current = _actions.NowPlaying.Player.IsPlaying ? _actions.NowPlaying.Current?.Import?.Id : null;
        foreach (var (id, button) in _transports)
        {
            if (_imports.Recording(id) is not { } import) continue;
            var glyph = id == current ? Glyph.Pause : Glyph.Play;
            if (button.Content is FontIcon icon && icon.Glyph != glyph) icon.Glyph = glyph;
            button.Tip(id == current ? L.F("Pause {0}", import.Title) : L.F("Play {0}", import.Title));
        }
    }

    private Grid SavedRow(ImportEntry import, List<ImportEntry> shown)
    {
        var item = QueueItem.Imported(import);
        var recording = item.Recording;
        var missing = _imports.PlayableFile(import) == null;

        // Plays the list from here, from where this recording was left.
        void Play()
        {
            var nowPlaying = _actions.NowPlaying;
            if (nowPlaying.IsCurrent(recording)) { nowPlaying.TogglePlay(); return; }
            var items = shown.Where(r => _imports.PlayableFile(r) != null).Select(QueueItem.Imported).ToList();
            var start = items.FindIndex(i => i.Import!.Id == import.Id);
            if (start < 0) return;
            var session = _actions.History.Sessions.FirstOrDefault(s => s.Recording.SameTrack(recording));
            nowPlaying.Play(items, start, session?.ResumePositionMs(item.Edition.Revision) ?? 0);
        }

        var cells = V.Columns(12, 22, 32, "*", "auto", 64, 28);
        cells.Padding = new Thickness(14, 8, 14, 8);
        cells.MinHeight = 48;
        var play = V.IconButton(Glyph.Play, L.F("Play {0}", import.Title), Play);
        play.IsEnabled = !missing;
        _transports[import.Id] = play;
        var isFavorite = _actions.Library.IsFavorite(recording);
        var star = V.IconButton(isFavorite ? Glyph.Star : Glyph.StarOutline,
            isFavorite ? L.F("Remove {0} from Favorites", import.Title) : L.F("Add {0} to Favorites", import.Title),
            () => _actions.Library.ToggleFavorite(recording));
        star.Width = 22;
        ((FontIcon)star.Content).Style = V.Style(isFavorite ? "AccentIcon" : "TertiaryIcon");
        var name = V.Text(import.Title, 13);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        var title = V.VStack(2, name, V.Secondary(missing ? L.T("Unavailable · file missing") : item.Reciter.DisplayName, 11));
        title.VerticalAlignment = VerticalAlignment.Center;
        var length = V.Secondary(Text.ClockTime(import.DurationMs / 1000.0), 11.5);
        length.VerticalAlignment = VerticalAlignment.Center;
        var size = V.Secondary(missing ? "" : DownloadText.Bytes(import.ByteCount), 11.5);
        size.VerticalAlignment = VerticalAlignment.Center;
        size.HorizontalAlignment = HorizontalAlignment.Right;
        MenuFlyout Menu() => V.Menu(items => _actions.Menu(items, recording, missing ? null : Play));
        var more = V.MoreButton(Menu(), L.F("More actions for {0}", import.Title));
        cells.Add(star.At(0), play.At(1), title.At(2), length.At(3), size.At(4), more.At(5));

        var row = new Grid { Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent), ContextFlyout = Menu() };
        row.Children.Add(cells);
        _rows[import.Id] = row;
        if (!missing)
            row.DoubleTapped += (_, args) =>
            {
                if (!V.IsInsideButton(args.OriginalSource, row)) Play();
            };
        AutomationProperties.SetName(row, missing ? $"{import.Title}, {L.T("Unavailable · file missing")}" : $"{import.Title}, {item.Reciter.DisplayName}");
        return row;
    }
}

/// <summary>The importer's dialogs: paste a link and name the recording, agree to the tools, edit the names, delete.</summary>
public static class ImportDialogs
{
    /// <summary>What the listener typed, which Back from the tools step brings back.</summary>
    private sealed record Draft(string Link = "", string Title = "", string Reciter = "", string? CollectionId = null);

    private static StackPanel Form(params UIElement?[] children)
    {
        var form = V.VStack(12, children);
        form.MinWidth = 360;
        return form;
    }

    private static TextBlock Note(string text) => new()
    {
        Text = text, Style = V.Style("SecondaryText"), FontSize = 12, TextWrapping = TextWrapping.Wrap,
    };

    public static async void Ask(RecordingActions actions)
    {
        var imports = actions.Imports;
        var draft = new Draft();
        while (actions.Root() is { } root)
        {
            if (await Details(root, actions, draft) is not { } typed) return;
            if (Tilawa.Desktop.Imports.Link(typed.Link) is not { Kind: ImportLinkKind.Video, VideoId: { } id }) return;
            if (imports.ToolsInstalled || await ConfirmTools(root, actions, L.T("Back")))
            {
                imports.Start(new ImportRequest { VideoId = id, Title = typed.Title, Reciter = typed.Reciter, CollectionId = typed.CollectionId });
                actions.Router.OpenRoot(Destination.Imports);
                return;
            }
            // Back keeps what was typed.
            draft = typed;
        }
    }

    /// <summary>Reads the link here, before any tool is installed or anything is sent.</summary>
    private static async Task<Draft?> Details(XamlRoot root, RecordingActions actions, Draft draft)
    {
        var imports = actions.Imports;
        // A link reads left to right in every language.
        var link = new TextBox { PlaceholderText = "https://youtu.be/…", Text = draft.Link, FlowDirection = FlowDirection.LeftToRight };
        AutomationProperties.SetName(link, L.T("Link"));
        var title = new TextBox { Header = L.T("Title"), PlaceholderText = L.T("Video title"), Text = draft.Title };
        var reciter = new TextBox { Header = L.T("Reciter"), PlaceholderText = L.T("Optional"), Text = draft.Reciter };
        var collections = actions.Library.Collections;
        var also = new ComboBox
        {
            Header = L.T("Also add to"), HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[] { L.T("None") }.Concat(collections.Select(c => c.Title)).ToList(),
        };
        also.SelectedIndex = collections.ToList().FindIndex(c => c.Id == draft.CollectionId) + 1;
        var note = Note("");
        var show = new HyperlinkButton { Content = L.T("Show Recording"), Padding = new Thickness(0) };

        var dialog = Dialogs.Dialog(root, L.T("Import from YouTube"), imports.ToolsInstalled ? L.T("Import M4A") : L.T("Continue"));
        dialog.DefaultButton = ContentDialogButton.Primary;
        dialog.Content = Form(Note(ImportText.Intro), V.VStack(8, new TextBlock { Text = L.T("Link") }, link), title, reciter, also, note, show,
            ImportText.Replaces(imports) is { } replaces ? Note(replaces) : null,
            Note(L.T("Only import recordings you have permission to download.")));
        void Validate()
        {
            var text = link.Text.Trim();
            var parsed = Tilawa.Desktop.Imports.Link(text);
            var duplicate = parsed.VideoId is { } id && imports.Existing(id) != null;
            var problem = text.Length == 0 ? null
                : duplicate ? L.T("Already in Imports. Same video, so nothing is copied.")
                : ImportText.Problem(parsed);
            note.Text = problem ?? "";
            note.Visibility = problem == null ? Visibility.Collapsed : Visibility.Visible;
            show.Visibility = duplicate ? Visibility.Visible : Visibility.Collapsed;
            dialog.IsPrimaryButtonEnabled = parsed.Kind == ImportLinkKind.Video && !duplicate && imports.Job?.IsRunning != true;
        }
        link.TextChanged += (_, _) => Validate();
        show.Click += (_, _) =>
        {
            dialog.Hide();
            if (Tilawa.Desktop.Imports.Link(link.Text.Trim()).VideoId is { } id && imports.Existing(id) is { } existing) actions.ShowImport(existing);
        };
        link.Loaded += (_, _) => link.Focus(FocusState.Programmatic);
        Validate();
        if (await Dialogs.Show(dialog) != ContentDialogResult.Primary) return null;
        return new Draft(link.Text, title.Text, reciter.Text,
            also.SelectedIndex > 0 && also.SelectedIndex <= collections.Count ? collections[also.SelectedIndex - 1].Id : null);
    }

    private static Grid Value(string title, string value)
    {
        var row = V.Columns(12, "*", "auto");
        row.Add(V.Text(title, 13).At(0), V.Secondary(value, 13).At(1));
        return row;
    }

    /// <summary>Brings a missing file back, asking about the tools first when they are gone.</summary>
    public static async void Reimport(RecordingActions actions, ImportEntry import)
    {
        if (actions.Imports.ToolsInstalled || (actions.Root() is { } root && await ConfirmTools(root, actions, L.T("Cancel"))))
            actions.Imports.Reimport(import);
    }

    /// <summary>The first import only: what the tools download, asked before the link goes anywhere.</summary>
    private static async Task<bool> ConfirmTools(XamlRoot root, RecordingActions actions, string close)
    {
        var dialog = Dialogs.Dialog(root, L.T("Install import tools?"), L.T("Install & Import"));
        dialog.CloseButtonText = close;
        dialog.DefaultButton = ContentDialogButton.Primary;
        dialog.Content = Form(
            Note(L.T("First import only. They are kept apart from your recordings and can be removed in Settings.")),
            Value(L.T("Import tools"), DownloadText.Bytes(Tilawa.Desktop.Imports.ToolsDownloadBytes)),
            Value(L.T("This recording"), L.T("Known after download")),
            actions.Downloads.FreeBytes is { } free ? Value(ImportText.FreeLabel, DownloadText.Bytes(free)) : null,
            Note(L.T("Your link is not sent until you choose Install & Import.")));
        return await Dialogs.Show(dialog) == ContentDialogResult.Primary;
    }

    /// <summary>An import's own names. Its file, length and source never change here.</summary>
    public static async void Edit(RecordingActions actions, ImportEntry import)
    {
        if (actions.Root() is not { } root) return;
        var title = new TextBox { Header = L.T("Title"), Text = import.Title };
        var reciter = new TextBox { Header = L.T("Reciter"), PlaceholderText = L.T("Optional"), Text = import.Reciter ?? "" };
        var dialog = Dialogs.Dialog(root, L.T("Edit Details"), L.T("Save"));
        dialog.DefaultButton = ContentDialogButton.Primary;
        dialog.Content = Form(title, reciter);
        title.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = title.Text.Trim().Length > 0;
        title.Loaded += (_, _) => { title.Focus(FocusState.Programmatic); title.SelectAll(); };
        if (await Dialogs.Show(dialog) == ContentDialogResult.Primary) actions.Imports.Update(import, title.Text, reciter.Text);
    }

    /// <summary>Says what goes with the file: every collection, History and the queue that hold it.</summary>
    public static async void ConfirmDelete(RecordingActions actions, ImportEntry import)
    {
        var recording = QueueItem.Imported(import).Recording;
        var references = actions.Library.Collections.Where(c => actions.Library.Contains(recording, c.Id))
            .Select(c => c.Title).ToList();
        if (actions.History.Sessions.Any(s => s.Recording.SameTrack(recording))) references.Add(L.T("History"));
        if (actions.NowPlaying.Holds(import)) references.Add(L.T("Queue"));
        if (await Dialogs.Confirm(actions.Root(), ImportText.DeleteQuestion(import), ImportText.DeleteMessage(actions.Imports, import, references), L.T("Delete Recording")))
            actions.Imports.Delete(import);
    }
}
