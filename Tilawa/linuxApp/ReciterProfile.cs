using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

internal sealed partial class MainWindow
{
    private Gtk.ListBoxRow? RenderReciter(ReciterInfo? reciter)
    {
        if (reciter == null)
        {
            body.Append(library.Loaded ? Unavailable(L.T("This reciter is no longer in the catalog.")) : CatalogStatus());
            return null;
        }

        var chapter = pendingChapter;
        pendingChapter = null;
        reciterProfile = new ReciterProfile(this, reciter);
        body.Append(reciterProfile.Root);
        return reciterProfile.Filter(chapter);
    }

    private sealed class ReciterProfile
    {
        private sealed record Choice(EditionInfo Edition, string Name);

        private readonly MainWindow owner;
        private readonly ReciterInfo reciter;
        private readonly Choice[][] groups;
        private readonly Gtk.Button play;
        private readonly Gtk.Label playTitle = Label("");
        private readonly Gtk.Button shuffle;
        private readonly Gtk.Button favorite;
        private readonly Gtk.Box chips = Vertical();
        private readonly Adw.WrapBox summary = WrapControls();
        private readonly Gtk.Box surahs = Vertical();
        private readonly Gtk.Label recordingSummary = Label("", "dimmed", wrap: true);
        private readonly Gtk.Label defaultTag = Label(L.T("Default"), "tilawa-sync-tag");
        private readonly Gtk.Widget verseSyncTag = Capability(true);
        private readonly Gtk.Widget fullAudioTag = Capability(false);
        private Track[] tracks = [];

        public Gtk.Box Root { get; } = Vertical(14);

        public ReciterProfile(MainWindow owner, ReciterInfo reciter)
        {
            this.owner = owner;
            this.reciter = reciter;
            groups = owner.library.Editions(reciter.Key).GroupBy(edition => edition.Riwayah).Select(RecordingChoices).ToArray();

            play = Gtk.Button.New();
            play.AddCssClass("pill");
            play.AddCssClass("suggested-action");
            play.OnClicked += (_, _) => owner.playback.PlayTracks(tracks);
            SetButtonContent(play, "media-playback-start-symbolic", playTitle);

            shuffle = Gtk.Button.New();
            shuffle.AddCssClass("pill");
            shuffle.OnClicked += (_, _) => owner.playback.Shuffle(tracks);
            SetButtonContent(shuffle, "media-playlist-shuffle-symbolic", Label(L.T("Shuffle")));
            AccessibleName(shuffle, L.T("Shuffle"));
            favorite = Icon("tilawa-heart-symbolic", "", () => owner.ChangeLibrary(() => owner.library.ToggleFavorite(reciter)));
            favorite.RemoveCssClass("flat");
            favorite.AddCssClass("circular");
            RefreshFavorite();

            Root.Append(Hero());
            if (groups.Length == 0)
            {
                play.Sensitive = shuffle.Sensitive = false;
                playTitle.Label_ = L.T("Play");
                AccessibleName(play, L.T("Play"));
                Root.Append(Status("audio-x-generic-symbolic", L.T("No recordings available"), ""));
                return;
            }

            var savedEdition = owner.CurrentPage.Edition;
            var groupIndex = Math.Max(0, Array.FindIndex(groups, group => group.Any(choice => choice.Edition.Key == savedEdition)));
            var recordingIndex = Math.Max(0, Array.FindIndex(groups[groupIndex], choice => choice.Edition.Key == savedEdition));
            Root.Append(Riwayat(groupIndex));
            Root.Append(chips);
            summary.Append(defaultTag);
            summary.Append(recordingSummary);
            summary.Append(verseSyncTag);
            summary.Append(fullAudioTag);
            Root.Append(summary);
            Root.Append(surahs);
            SelectGroup(groupIndex, recordingIndex);
        }

        private Gtk.Widget Hero()
        {
            var hero = Vertical(16);
            hero.MarginBottom = 8;
            hero.Append(Avatar(reciter, 176, cover: true));

            var names = Vertical(4);
            names.Append(CenterLabel(reciter.DisplayName, "title-1"));
            if (reciter.SecondaryName is { Length: > 0 } arabic)
                names.Append(CenterLabel(arabic, "tilawa-arabic"));
            // The byline is available for these two reciters until curated profiles are part of the catalog.
            var byline = reciter.Key.Id switch
            {
                118 => L.F("Egypt · {0}–{1}", 1917, 1980),
                112 => L.F("Egypt · {0}–{1}", 1920, 1969),
                _ => null,
            };
            if (byline != null) names.Append(CenterLabel(byline, "dimmed"));
            hero.Append(names);

            var actions = WrapControls();
            actions.Halign = Gtk.Align.Center;
            actions.Append(play);
            actions.Append(shuffle);
            actions.Append(favorite);
            hero.Append(actions);
            return hero;
        }

        private static Gtk.Label CenterLabel(string text, string style)
        {
            var label = Label(text, style, wrap: true);
            label.Xalign = 0.5f;
            label.Justify = Gtk.Justification.Center;
            return label;
        }

        private static void SetButtonContent(Gtk.Button button, string iconName, Gtk.Label title)
        {
            var content = Horizontal(6);
            var image = Gtk.Image.NewFromIconName(iconName);
            image.SetDirection(Gtk.TextDirection.Ltr);
            content.Append(image);
            content.Append(title);
            button.Child = content;
        }

        public void RefreshFavorite()
        {
            var saved = owner.library.IsFavorite(reciter.Key);
            favorite.IconName = saved ? "tilawa-heart-filled-symbolic" : "tilawa-heart-symbolic";
            favorite.TooltipText = saved
                ? L.F("Remove from Favorites · {0}", reciter.DisplayName)
                : L.F("Add to Favorites · {0}", reciter.DisplayName);
            AccessibleName(favorite, favorite.TooltipText);
            if (saved) favorite.AddCssClass("accent");
            else favorite.RemoveCssClass("accent");
            owner.UpdateRowHearts();
        }

        private Gtk.Widget Riwayat(int selected)
        {
            if (groups.Length == 1)
                return RiwayahLabel(groups[0][0].Edition.DisplayRiwayah);

            var tabs = Adw.ToggleGroup.New();
            tabs.CanShrink = false;
            tabs.Halign = Gtk.Align.Start;
            tabs.AddCssClass("tilawa-riwayah-tabs");
            AccessibleName(tabs, L.T("Riwayah"));
            var labels = new Gtk.Widget[groups.Length];
            for (var i = 0; i < groups.Length; i++)
            {
                var name = groups[i][0].Edition.DisplayRiwayah;
                var tab = Adw.Toggle.New();
                tab.Label = name;
                tab.Child = labels[i] = Pad(RiwayahLabel(name), 3, 6);
                tabs.Add(tab);
            }
            tabs.Active = (uint)selected;
            var viewport = HorizontalScroll(tabs);

            void ShowActiveTab()
            {
                var index = tabs.Active;
                if (tabs.GetMapped() && index < labels.Length && viewport.Child is Gtk.Viewport inner)
                    inner.ScrollTo(labels[index], null);
            }

            tabs.OnMap += (_, _) => GLib.Functions.IdleAdd(200, () => { ShowActiveTab(); return false; });
            tabs.OnNotify += (_, args) =>
            {
                if (args.Pspec.GetName() != "active" || tabs.Active >= groups.Length) return;
                SelectGroup((int)tabs.Active, 0);
                Filter();
                ShowActiveTab();
            };
            var keys = Gtk.EventControllerKey.New();
            keys.PropagationPhase = Gtk.PropagationPhase.Capture;
            keys.OnKeyPressed += (_, args) =>
            {
                if (args.Keyval is not (0xff51 or 0xff53)
                    || (args.State & (Gdk.ModifierType.AltMask | Gdk.ModifierType.ControlMask | Gdk.ModifierType.SuperMask)) != 0)
                    return false;
                var forward = L.IsArabic ? args.Keyval == 0xff51 : args.Keyval == 0xff53;
                var next = (int)tabs.Active + (forward ? 1 : -1);
                if (next < 0 || next >= groups.Length) return false;
                labels[next].GetParent()?.GrabFocus();
                tabs.Active = (uint)next;
                return true;
            };
            tabs.AddController(keys);
            return viewport;
        }

        private static Gtk.Box RiwayahLabel(string name)
        {
            var narrator = Names.ShortRiwayah(name);
            var reader = name[narrator.Length..].TrimStart();
            var label = Vertical(1);
            label.Append(Label(narrator, "heading", wrap: true));
            if (reader.Length > 0) label.Append(Label(reader, "dimmed", wrap: true));
            return label;
        }

        private static Gtk.ScrolledWindow HorizontalScroll(Gtk.Widget child)
        {
            var scroll = Gtk.ScrolledWindow.New();
            scroll.SetPolicy(Gtk.PolicyType.Automatic, Gtk.PolicyType.Never);
            scroll.PropagateNaturalHeight = true;
            scroll.Child = child;
            return scroll;
        }

        private static Choice[] RecordingChoices(IEnumerable<EditionInfo> editions)
        {
            var seen = new Dictionary<string, int>(StringComparer.Ordinal);
            return editions.Select(edition =>
            {
                var name = edition.RecordingName;
                var number = seen[name] = seen.GetValueOrDefault(name) + 1;
                return new Choice(edition, number > 1 ? $"{name} {L.Number(number)}" : name);
            }).ToArray();
        }

        private void SelectGroup(int groupIndex, int recordingIndex)
        {
            if (chips.GetFirstChild() is { } previous) chips.Remove(previous);
            var group = groups[groupIndex];
            if (group.Length > 1)
            {
                var recordings = Adw.ToggleGroup.New();
                recordings.CanShrink = false;
                recordings.Halign = Gtk.Align.Start;
                recordings.AddCssClass("round");
                AccessibleName(recordings, L.T("Recordings"));
                foreach (var choice in group)
                {
                    var toggle = Adw.Toggle.New();
                    toggle.Label = choice.Name;
                    recordings.Add(toggle);
                }
                recordings.Active = (uint)recordingIndex;
                recordings.OnNotify += (_, args) =>
                {
                    if (args.Pspec.GetName() != "active" || recordings.Active >= group.Length) return;
                    SelectRecording(group[recordings.Active]);
                    Filter();
                };
                chips.Append(HorizontalScroll(recordings));
            }
            chips.Visible = group.Length > 1;
            SelectRecording(group[recordingIndex]);
        }

        private void SelectRecording(Choice choice)
        {
            var edition = choice.Edition;
            owner.CurrentPage.Edition = edition.Key;
            tracks = owner.library.Queue(edition);
            playTitle.Label_ = tracks.Length > 0 ? L.F("Play {0}", tracks[0].Chapter.DisplayName) : L.T("Play");
            AccessibleName(play, playTitle.Label_);
            play.Sensitive = shuffle.Sensitive = tracks.Length > 0;

            var count = tracks.Length;
            var coverage = count < 114 ? L.F("{0} of 114 surahs", count) : L.N(count, "{0} surah", "{0} surahs");
            recordingSummary.Label_ = $"{choice.Name} · {coverage}";
            defaultTag.Visible = edition.Key == groups[0][0].Edition.Key;
            verseSyncTag.Visible = edition.Timed;
            fullAudioTag.Visible = !edition.Timed;
        }

        public Gtk.ListBoxRow? Filter(int? chapter = null)
        {
            if (groups.Length == 0) return null;
            owner.StopPageDurationProbes();
            owner.pageDurationLabels.Clear();
            owner.rowPlayers.Clear();
            owner.rowPlayingIndicators.Clear();
            owner.rowHearts.Clear();
            if (surahs.GetFirstChild() is { } previous) surahs.Remove(previous);

            var list = List();
            var queue = tracks;
            var query = owner.Query;
            Gtk.ListBoxRow? target = null;
            for (var i = 0; i < queue.Length; i++)
            {
                var track = queue[i];
                if (!MatchesChapter(track.Chapter, query)) continue;
                var index = i;
                var recording = track.Recording;
                var row = owner.SurahRow(recording, track.Chapter,
                    L.N(track.Chapter.Ayahs, "{0} āyah", "{0} āyāt"),
                    () => owner.PlayOrToggle(recording, () => owner.playback.PlayTracks(queue, index)), editionRow: true, resolvedTrack: track);
                list.Append(row);
                if (track.Chapter.Id == chapter) target = row;
            }

            if (list.GetFirstChild() == null)
                surahs.Append(queue.Length == 0 ? Unavailable(L.T("This recording has no available surahs.")) : NoMatches(L.T("No Matching Surahs")));
            else
            {
                AccessibleName(list, L.T("Surahs"));
                surahs.Append(list);
                if (target != null) list.SelectRow(target);
                owner.ScheduleDurationProbe();
            }
            return target;
        }
    }
}
