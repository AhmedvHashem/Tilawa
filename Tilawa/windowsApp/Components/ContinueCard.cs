using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;
using TilawaWindows.Platform;
using TilawaWindows.Playback;

namespace TilawaWindows.Components;

/// <summary>
/// The Continue listening card, shared by Home and History: the surah in the player, live, or a
/// stored session to resume.
/// </summary>
public sealed partial class ContinueCard : ContentControl
{
    private TextBlock? _position;
    private Button? _button;
    private FontIcon? _buttonIcon;
    private TextBlock? _buttonText;
    private Session? _session;
    private bool _isCurrent;
    private bool? _canPause;
    private string _lastPositionText = "";
    private string _signature = "";
    private readonly RecordingActions _actions;
    private readonly ListeningHistory _history;

    public ContinueCard(RecordingActions actions, ListeningHistory history)
    {
        _actions = actions;
        _history = history;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        IsTabStop = false;
        Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// The surah to continue: the one in the player, or with the player empty, as after a relaunch,
    /// the newest unfinished session. It is not history yet, so <c>Earlier</c> leaves it out until
    /// another surah takes its place.
    /// </summary>
    public (Session? Resumable, Recording? Continuing, List<Session> Earlier) Resolve()
    {
        var nowPlaying = _actions.NowPlaying;
        var sessions = _history.Sessions;
        var current = nowPlaying.Current?.Recording;
        var resumable = current == null ? Unfinished(sessions, _actions.Catalog) : null;
        var earlier = sessions.Where(s => s != resumable && !nowPlaying.IsCurrent(s.Recording)).ToList();
        return (resumable, current ?? resumable?.Recording, earlier);
    }

    /// <summary>The newest unfinished session the catalog still has: what the card offers with the player empty, and what a relaunch restores.</summary>
    internal static Session? Unfinished(IEnumerable<Session> sessions, Catalog catalog) =>
        sessions.FirstOrDefault(s => catalog.Item(s.Recording) is { } item && s.ResumePositionMs(item.Edition.Revision) > 0);

    /// <summary>Rebuilds the card on its next <see cref="Show"/>.</summary>
    public void Invalidate() => _signature = "";

    /// <summary>Shows <paramref name="recording"/>, or hides the card when it is null.</summary>
    public void Show(Recording? recording, Session? resumable)
    {
        var signature = recording == null ? "" :
            $"{SurahRowModel.RowKey(recording)}|{_actions.NowPlaying.Current != null}|{_actions.Catalog.Item(recording) != null}";
        if (signature != _signature)
        {
            _signature = signature;
            _lastPositionText = "";
            if (recording == null)
            {
                Content = null;
                Visibility = Visibility.Collapsed;
                _button = null;
                _buttonIcon = null;
                _buttonText = null;
                _session = null;
                _canPause = null;
                return;
            }
            Content = Build(recording, resumable);
            Visibility = Visibility.Visible;
        }
        if (recording == null) return;
        UpdateButton(recording, resumable);
        UpdatePosition(resumable);
    }

    private UIElement Build(Recording recording, Session? session)
    {
        var catalog = _actions.Catalog;
        var chapter = catalog.Chapter(recording.ChapterId);
        var item = catalog.Item(recording);
        _session = session;
        _isCurrent = _actions.NowPlaying.IsCurrent(recording);
        _canPause = null;

        var names = V.SurahTitle(chapter?.DisplayName ?? L.F("Surah {0}", recording.ChapterId), chapter?.SecondaryName, out var title, 17, 17);
        title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
        UIElement titleCell = catalog.Edition(recording) is { } edition
            ? V.Link(names, () => _actions.Router.OpenRecording(edition, recording.ChapterId), title.Text)
            : names;
        _position = V.Text("", 12, "AccentText", semibold: true);
        var text = V.VStack(4,
            V.Text(L.T("CONTINUE LISTENING"), 11, "KickerText"),
            V.HStack(10, titleCell, item?.Edition.HasTiming == true ? V.Tag(L.T("Sync"), icon: V.Waveform(10, "AccentPathIcon")) : null),
            _actions.Byline(recording, showsRiwayah: true, size: 12.5),
            _position);
        text.VerticalAlignment = VerticalAlignment.Center;

        _buttonIcon = V.Icon(Glyph.Play, 12);
        _buttonText = new TextBlock { Text = L.T("Resume") };
        _button = new Button
        {
            Style = V.Style("AccentButtonStyle"),
            Content = V.HStack(8, _buttonIcon, _buttonText),
            VerticalAlignment = VerticalAlignment.Center,
        };
        _button.Click += (_, _) =>
        {
            if (_canPause == true) _actions.NowPlaying.Player.Pause();
            else if (_isCurrent) _actions.NowPlaying.Player.Play();
            else if (_session != null) _actions.NowPlaying.Resume(_actions.Catalog, _session);
        };
        Action? resume = item == null ? null : () =>
        {
            if (_isCurrent) _actions.NowPlaying.Player.Play();
            else if (_session != null) _actions.NowPlaying.Resume(_actions.Catalog, _session);
        };
        var more = V.MoreButton(V.Menu(items => _actions.Menu(items, recording, resume)), L.T("More actions"));
        more.VerticalAlignment = VerticalAlignment.Center;

        var grid = V.Columns(18, 88, "*", "auto", "auto");
        grid.Padding = new Thickness(18, 16, 14, 16);
        grid.Add(V.SurahTile(recording.ChapterId, 88, 12).At(0), text.At(1), _button.At(2), more.At(3));
        return V.Card(grid);
    }

    private void UpdateButton(Recording continuing, Session? resumable)
    {
        if (_button == null || _buttonIcon == null || _buttonText == null) return;
        _session = resumable;
        _isCurrent = _actions.NowPlaying.IsCurrent(continuing);
        var canPause = _isCurrent && _actions.NowPlaying.Player.IsActive;
        var canResume = _actions.Catalog.Item(continuing) != null;
        if (_button.IsEnabled != canResume) _button.IsEnabled = canResume;
        if (_canPause == canPause) return;
        _canPause = canPause;
        _buttonIcon.Glyph = canPause ? Glyph.Pause : Glyph.Play;
        var label = canPause ? L.T("Pause") : L.T("Resume");
        _buttonText.Text = label;
        AutomationProperties.SetName(_button, label);
    }

    /// <summary>"Āyah 12 of 286 · 1:58:20 left", or the time when the recording is untimed.</summary>
    public void UpdatePosition() => UpdatePosition(null);

    private void UpdatePosition(Session? stored)
    {
        if (_position == null || Content == null) return;
        var player = _actions.NowPlaying.Player;
        var current = _actions.NowPlaying.Current;
        int? ayah;
        double elapsed, duration;
        int? verses;
        bool isStopped;
        if (current != null)
        {
            ayah = player.Clock.Ayah;
            elapsed = player.Elapsed;
            duration = player.Duration;
            verses = current.Chapter.VersesCount;
            isStopped = false;
        }
        else
        {
            stored ??= Unfinished(_history.Sessions, _actions.Catalog);
            if (stored == null) return;
            ayah = stored.Ayah;
            elapsed = stored.PositionMs / 1000.0;
            duration = stored.DurationMs / 1000.0;
            verses = _actions.Catalog.Chapter(stored.Recording.ChapterId)?.VersesCount;
            isStopped = true;
        }
        var lead = ayah is int a && verses is int v
            ? L.F("Āyah {0} of {1}", a, v)
            : isStopped ? L.F("Stopped at {0}", Text.ClockTime(elapsed)) : Text.ClockTime(elapsed);
        var formatted = duration > elapsed ? lead + " · " + L.F("{0} left", Text.ClockTime(duration - elapsed)) : lead;
        if (formatted != _lastPositionText)
        {
            _lastPositionText = formatted;
            _position.Text = formatted;
        }
    }
}
