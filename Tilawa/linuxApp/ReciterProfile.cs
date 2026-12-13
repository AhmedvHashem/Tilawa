using System.Globalization;
using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

internal sealed partial class MainWindow
{
    // Surah rows outlive a reciter page, so opening the next reciter binds rows instead of building them.
    private readonly Stack<ReciterSurahRowHolder> reciterRowPool = [];

    private void PoolReciterRow(ReciterSurahRowHolder holder)
    {
        if (reciterRowPool.Count < 32) reciterRowPool.Push(holder);
    }

    private void RenderReciterRoute(double initialScroll = 0)
    {
        if (CurrentRoute is not { } route) return;
        var reciter = library.Reciter(route.Key);
        if (reciter == null)
        {
            var clamp = Adw.Clamp.New();
            clamp.MaximumSize = 1200;
            clamp.Child = Pad(library.Loaded ? Unavailable(L.T("This reciter is no longer in the catalog.")) : CatalogStatus(), 24, 28);
            reciterHost.Append(Scroll(clamp));
            return;
        }

        var chapter = pendingChapter;
        pendingChapter = null;
        reciterProfile = new ReciterProfile(this, reciter);
        reciterHost.Append(reciterProfile.Scroll);
        var targetPos = reciterProfile.Filter(chapter, fillAtOnce: chapter != null || initialScroll > 0);
        var version = ++renderVersion;
        var profile = reciterProfile;
        if (targetPos != null || initialScroll > 0)
        {
            GLib.Functions.IdleAdd(200, () =>
            {
                if (version != renderVersion || !ReferenceEquals(reciterProfile, profile)) return false;
                if (targetPos is { } pos) profile.ScrollToPosition(pos);
                else profile.SetScrollPosition(initialScroll);
                return false;
            });
        }
    }

    private sealed class ReciterProfile : IDisposable
    {
        private sealed record Choice(EditionInfo Edition, string Name);

        private readonly WeakReference<MainWindow> ownerRef;
        private readonly ReciterInfo reciter;
        private readonly Choice[][] groups;
        private readonly Gtk.Box headerRoot = Vertical(14);
        private readonly Gtk.Button play;
        private readonly Gtk.Label playTitle = Label("");
        private readonly Gtk.Button shuffle;
        private readonly Gtk.Button favorite;
        private readonly Gtk.Box chips = Vertical();
        private readonly Adw.WrapBox summary = WrapControls();
        private readonly Gtk.Box emptyStatusSlot = Vertical();
        private readonly Gtk.Label recordingSummary = Label("", "dimmed", wrap: true);
        private readonly Gtk.Label defaultTag = Label(L.T("Default"), "tilawa-sync-tag");
        private readonly Gtk.Widget verseSyncTag = Capability(true);
        private readonly Gtk.Widget fullAudioTag = Capability(false);
        private readonly Gtk.StringList model = Gtk.StringList.New(["__header__"]);
        private readonly Gtk.SingleSelection selection;
        private readonly Gtk.SignalListItemFactory factory = Gtk.SignalListItemFactory.New();
        private readonly Gtk.ListView listView;
        private readonly Dictionary<nint, ReciterSurahRowHolder> realizedRows = [];
        private Gtk.ListItem? boundHeaderItem;
        private Track[] tracks = [];
        private (Track Track, int QueueIndex)[] filteredTracks = [];
        private int currentGroupIndex;
        private int fillVersion;
        private Adw.ToggleGroup? riwayatToggle;
        private Adw.ToggleGroup? recordingsToggle;
        private GObject.SignalHandler<GObject.Object, GObject.Object.NotifySignalArgs>? riwayatNotifyHandler;
        private GObject.SignalHandler<Gtk.Widget>? riwayatMapHandler;
        private GObject.SignalHandler<GObject.Object, GObject.Object.NotifySignalArgs>? recordingsNotifyHandler;
        private GObject.SignalHandler<Gtk.Adjustment>? vadjHandler;
        private Gtk.Adjustment? trackedVadj;
        private bool disposed;

        public Gtk.ScrolledWindow Scroll { get; }

        public ReciterProfile(MainWindow owner, ReciterInfo reciter)
        {
            ownerRef = new WeakReference<MainWindow>(owner);
            var weakSelf = new WeakReference<ReciterProfile>(this);
            this.reciter = reciter;
            groups = owner.library.Editions(reciter.Key).GroupBy(edition => edition.Riwayah).Select(RecordingChoices).ToArray();

            play = Gtk.Button.New();
            play.AddCssClass("pill");
            play.AddCssClass("suggested-action");
            play.OnClicked += (_, _) =>
            {
                if (weakSelf.TryGetTarget(out var self) && self.ownerRef.TryGetTarget(out var main))
                    main.playback.PlayTracks(self.tracks);
            };
            SetButtonContent(play, "media-playback-start-symbolic", playTitle);

            shuffle = Gtk.Button.New();
            shuffle.AddCssClass("pill");
            shuffle.OnClicked += (_, _) =>
            {
                if (weakSelf.TryGetTarget(out var self) && self.ownerRef.TryGetTarget(out var main))
                    main.playback.Shuffle(self.tracks);
            };
            SetButtonContent(shuffle, "media-playlist-shuffle-symbolic", Label(L.T("Shuffle")));
            AccessibleName(shuffle, L.T("Shuffle"));
            favorite = Icon("tilawa-heart-symbolic", "", () =>
            {
                if (weakSelf.TryGetTarget(out var self) && self.ownerRef.TryGetTarget(out var main))
                    main.ChangeLibrary(() => main.library.ToggleFavorite(self.reciter));
            });
            favorite.RemoveCssClass("flat");
            favorite.AddCssClass("circular");

            headerRoot.Append(Hero());
            if (groups.Length == 0)
            {
                play.Sensitive = shuffle.Sensitive = false;
                playTitle.Label_ = L.T("Play");
                AccessibleName(play, L.T("Play"));
                headerRoot.Append(Status("audio-x-generic-symbolic", L.T("No recordings available"), ""));
            }
            else
            {
                var savedEdition = owner.CurrentPage.Edition;
                var groupIndex = Math.Max(0, Array.FindIndex(groups, group => group.Any(choice => choice.Edition.Key == savedEdition)));
                var recordingIndex = Math.Max(0, Array.FindIndex(groups[groupIndex], choice => choice.Edition.Key == savedEdition));
                headerRoot.Append(Riwayat(groupIndex));
                headerRoot.Append(chips);
                summary.Append(defaultTag);
                summary.Append(recordingSummary);
                summary.Append(verseSyncTag);
                summary.Append(fullAudioTag);
                headerRoot.Append(summary);
                headerRoot.Append(emptyStatusSlot);
                SelectGroup(groupIndex, recordingIndex);
            }

            selection = Gtk.SingleSelection.New(model);
            selection.Autoselect = false;
            selection.CanUnselect = true;

            factory.OnSetup += (_, args) =>
            {
                if (args.Object is not Gtk.ListItem item) return;
                item.Activatable = false;
                item.Selectable = false;
                item.Focusable = false;
            };
            factory.OnBind += (_, args) =>
            {
                if (args.Object is not Gtk.ListItem item || !weakSelf.TryGetTarget(out var self) || self.disposed) return;
                if (item.GetItem() is not Gtk.StringObject keyObj) return;
                var key = keyObj.GetString();
                var handle = item.Handle.DangerousGetHandle();
                if (key == "__header__")
                {
                    item.Activatable = false;
                    item.Selectable = false;
                    item.Focusable = false;
                    if (self.realizedRows.Remove(handle, out var oldHolder))
                    {
                        oldHolder.Unbind();
                        if (self.ownerRef.TryGetTarget(out var owner)) owner.PoolReciterRow(oldHolder);
                    }
                    if (self.boundHeaderItem != null && !ReferenceEquals(self.boundHeaderItem, item))
                        self.boundHeaderItem.Child = null;
                    self.boundHeaderItem = item;
                    item.Child = self.headerRoot;
                    return;
                }

                if (!int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var rowIndex)
                    || (uint)rowIndex >= (uint)self.filteredTracks.Length)
                    return;

                item.Activatable = true;
                item.Selectable = true;
                item.Focusable = true;
                if (ReferenceEquals(self.boundHeaderItem, item))
                {
                    self.boundHeaderItem = null;
                    item.Child = null;
                }
                if (!self.realizedRows.TryGetValue(handle, out var holder))
                {
                    if (!self.ownerRef.TryGetTarget(out var main)) return;
                    holder = main.reciterRowPool.Count > 0 ? main.reciterRowPool.Pop() : new ReciterSurahRowHolder(main);
                    self.realizedRows[handle] = holder;
                }
                if (!ReferenceEquals(item.Child, holder.Root)) item.Child = holder.Root;
                var (track, queueIndex) = self.filteredTracks[rowIndex];
                holder.Bind(track, self.tracks, queueIndex, isFirst: rowIndex == 0, isLast: rowIndex == self.filteredTracks.Length - 1);
            };
            factory.OnUnbind += (_, args) =>
            {
                if (args.Object is not Gtk.ListItem item || !weakSelf.TryGetTarget(out var self)) return;
                if (ReferenceEquals(self.boundHeaderItem, item))
                {
                    self.boundHeaderItem = null;
                    item.Child = null;
                    return;
                }
                if (self.realizedRows.TryGetValue(item.Handle.DangerousGetHandle(), out var holder))
                    holder.Unbind();
            };
            factory.OnTeardown += (_, args) =>
            {
                if (args.Object is not Gtk.ListItem item || !weakSelf.TryGetTarget(out var self)) return;
                if (ReferenceEquals(self.boundHeaderItem, item)) self.boundHeaderItem = null;
                if (self.realizedRows.Remove(item.Handle.DangerousGetHandle(), out var holder))
                {
                    holder.Unbind();
                    item.Child = null;
                    if (self.ownerRef.TryGetTarget(out var owner)) owner.PoolReciterRow(holder);
                }
                else
                {
                    item.Child = null;
                }
            };

            listView = Gtk.ListView.New(selection, factory);
            listView.AddCssClass("tilawa-virtual-page");
            listView.SingleClickActivate = false;
            AccessibleName(listView, L.T("Surahs"));
            listView.OnActivate += (_, args) =>
            {
                if (!weakSelf.TryGetTarget(out var self) || self.disposed) return;
                if (args.Position == 0 || args.Position - 1 >= (uint)self.filteredTracks.Length) return;
                if (self.ownerRef.TryGetTarget(out var main))
                    main.playback.PlayTracks(self.tracks, self.filteredTracks[args.Position - 1].QueueIndex);
            };

            var clampScrollable = Adw.ClampScrollable.New();
            clampScrollable.MaximumSize = 1200;
            clampScrollable.Child = listView;
            Scroll = Widgets.Scroll(clampScrollable);
            if (Scroll.Vadjustment is { } vadj)
            {
                trackedVadj = vadj;
                vadjHandler = (_, _) =>
                {
                    if (weakSelf.TryGetTarget(out var self) && !self.disposed && self.ownerRef.TryGetTarget(out var main))
                        main.ScheduleDurationProbe();
                };
                vadj.OnValueChanged += vadjHandler;
            }
            RefreshFavorite();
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
            if (disposed || !ownerRef.TryGetTarget(out var main)) return;
            var saved = main.library.IsFavorite(reciter.Key);
            favorite.IconName = saved ? "tilawa-heart-filled-symbolic" : "tilawa-heart-symbolic";
            favorite.TooltipText = saved
                ? L.F("Remove from Favorites · {0}", reciter.DisplayName)
                : L.F("Add to Favorites · {0}", reciter.DisplayName);
            AccessibleName(favorite, favorite.TooltipText);
            if (saved) favorite.AddCssClass("accent");
            else favorite.RemoveCssClass("accent");
            foreach (var holder in realizedRows.Values)
                holder.RefreshFavorite();
        }

        public void RefreshPlayback()
        {
            if (disposed) return;
            foreach (var holder in realizedRows.Values)
                holder.RefreshPlayback();
        }

        public void ApplyDuration((CatalogKey, int, string) key, string formatted)
        {
            if (disposed) return;
            foreach (var holder in realizedRows.Values)
                if (holder.Track is { } track && DurationKey(track) == key)
                    UpdateLabel(holder.DurationLabel, formatted);
        }

        public IEnumerable<(Gtk.Widget Row, Gtk.Label Label, Track Track)> RealizedProbeTargets()
        {
            foreach (var holder in realizedRows.Values)
                if (holder.Track is { } track)
                    yield return (holder.Root, holder.DurationLabel, track);
        }

        public void ScrollToPosition(uint position)
        {
            if (!disposed && position < model.GetNItems())
                listView.ScrollTo(position, Gtk.ListScrollFlags.Focus | Gtk.ListScrollFlags.Select, null);
        }

        public void SetScrollPosition(double value)
        {
            if (!disposed && Scroll.Vadjustment is { } adj)
                adj.Value = Math.Clamp(value, 0, Math.Max(0, adj.Upper - adj.PageSize));
        }

        private static void ShowActiveTab(Adw.ToggleGroup tabs)
        {
            var index = tabs.Active;
            if (tabs.GetMapped() && index < tabs.GetNToggles()
                && tabs.GetToggle(index)?.Child is { } child
                && tabs.GetAncestor(Gtk.Viewport.GetGType()) is Gtk.Viewport inner)
                inner.ScrollTo(child, null);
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
            for (var i = 0; i < groups.Length; i++)
            {
                var name = groups[i][0].Edition.DisplayRiwayah;
                var tab = Adw.Toggle.New();
                tab.Label = name;
                tab.Child = Pad(RiwayahLabel(name), 3, 6);
                tabs.Add(tab);
            }
            tabs.Active = (uint)selected;
            var viewport = HorizontalScroll(tabs);
            var weakTabs = new WeakReference<Adw.ToggleGroup>(tabs);
            var weakSelf = new WeakReference<ReciterProfile>(this);

            riwayatToggle = tabs;
            riwayatMapHandler = (_, _) => GLib.Functions.IdleAdd(200, () =>
            {
                if (weakTabs.TryGetTarget(out var targetTabs)) ShowActiveTab(targetTabs);
                return false;
            });
            tabs.OnMap += riwayatMapHandler;

            riwayatNotifyHandler = (sender, args) =>
            {
                if (args.Pspec.GetName() != "active" || sender is not Adw.ToggleGroup targetTabs) return;
                if (!weakSelf.TryGetTarget(out var self) || self.disposed || targetTabs.Active >= self.groups.Length) return;
                self.SelectGroup((int)targetTabs.Active, 0);
                self.Filter();
                ShowActiveTab(targetTabs);
            };
            tabs.OnNotify += riwayatNotifyHandler;

            var keys = Gtk.EventControllerKey.New();
            keys.PropagationPhase = Gtk.PropagationPhase.Capture;
            keys.OnKeyPressed += (controller, args) =>
            {
                if (args.Keyval is not (0xff51 or 0xff53)
                    || (args.State & (Gdk.ModifierType.AltMask | Gdk.ModifierType.ControlMask | Gdk.ModifierType.SuperMask)) != 0
                    || controller.GetWidget() is not Adw.ToggleGroup targetTabs)
                    return false;
                var forward = L.IsArabic ? args.Keyval == 0xff51 : args.Keyval == 0xff53;
                var next = (int)targetTabs.Active + (forward ? 1 : -1);
                if (next < 0 || next >= (int)targetTabs.GetNToggles()) return false;
                targetTabs.GetToggle((uint)next)?.Child?.GetParent()?.GrabFocus();
                targetTabs.Active = (uint)next;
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
            currentGroupIndex = groupIndex;
            if (recordingsToggle != null && recordingsNotifyHandler != null)
            {
                recordingsToggle.OnNotify -= recordingsNotifyHandler;
                recordingsToggle = null;
                recordingsNotifyHandler = null;
            }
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
                var weakSelf = new WeakReference<ReciterProfile>(this);
                recordingsToggle = recordings;
                recordingsNotifyHandler = (sender, args) =>
                {
                    if (args.Pspec.GetName() != "active" || sender is not Adw.ToggleGroup target) return;
                    if (!weakSelf.TryGetTarget(out var self) || self.disposed) return;
                    var activeGroup = self.groups[self.currentGroupIndex];
                    if (target.Active >= activeGroup.Length) return;
                    self.SelectRecording(activeGroup[target.Active]);
                    self.Filter();
                };
                recordings.OnNotify += recordingsNotifyHandler;
                chips.Append(HorizontalScroll(recordings));
            }
            chips.Visible = group.Length > 1;
            SelectRecording(group[recordingIndex]);
        }

        private void SelectRecording(Choice choice)
        {
            if (!ownerRef.TryGetTarget(out var main)) return;
            var edition = choice.Edition;
            main.CurrentPage.Edition = edition.Key;
            tracks = main.library.Queue(edition);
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

        private const int FirstScreenRows = 24;
        public uint? Filter(int? chapter = null, bool fillAtOnce = false)
        {
            if (disposed || groups.Length == 0 || !ownerRef.TryGetTarget(out var main)) return null;
            main.StopPageDurationProbes();

            var queue = tracks;
            var query = main.Query;
            var matching = new List<(Track Track, int QueueIndex)>(queue.Length);
            uint? targetPos = null;
            for (var i = 0; i < queue.Length; i++)
            {
                var track = queue[i];
                if (!MatchesChapter(track.Chapter, query)) continue;
                if (chapter is { } ch && track.Chapter.Id == ch) targetPos = (uint)(matching.Count + 1);
                matching.Add((track, i));
            }

            filteredTracks = [.. matching];
            for (var child = emptyStatusSlot.GetFirstChild(); child != null; child = emptyStatusSlot.GetFirstChild())
                emptyStatusSlot.Remove(child);
            if (filteredTracks.Length == 0)
            {
                emptyStatusSlot.Visible = true;
                headerRoot.MarginBottom = 0;
                emptyStatusSlot.Append(queue.Length == 0 ? Unavailable(L.T("This recording has no available surahs.")) : NoMatches(L.T("No Matching Surahs")));
            }
            else
            {
                emptyStatusSlot.Visible = false;
                headerRoot.MarginBottom = 14;
            }

            var keys = new string[filteredTracks.Length];
            for (var i = 0; i < keys.Length; i++) keys[i] = i.ToString(CultureInfo.InvariantCulture);
            var version = ++fillVersion;
            var weakSelf = new WeakReference<ReciterProfile>(this);
            if (fillAtOnce) model.Splice(1, model.GetNItems() - 1, keys);
            else SpliceScreenfulFirst(listView, model, 1, keys,
                () => weakSelf.TryGetTarget(out var self) && !self.disposed && self.fillVersion == version);

            if (targetPos is { } pos) selection.SetSelected(pos);
            else selection.UnselectAll();

            main.ScheduleDurationProbe();
            return targetPos;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (riwayatToggle != null)
            {
                if (riwayatMapHandler != null) riwayatToggle.OnMap -= riwayatMapHandler;
                if (riwayatNotifyHandler != null) riwayatToggle.OnNotify -= riwayatNotifyHandler;
                riwayatToggle = null;
            }
            if (recordingsToggle != null && recordingsNotifyHandler != null)
            {
                recordingsToggle.OnNotify -= recordingsNotifyHandler;
                recordingsToggle = null;
            }
            if (trackedVadj != null && vadjHandler != null)
            {
                trackedVadj.OnValueChanged -= vadjHandler;
                trackedVadj = null;
            }
            var released = realizedRows.Values.ToArray();
            foreach (var holder in released) holder.Unbind();
            realizedRows.Clear();
            boundHeaderItem = null;
            listView.SetFactory(null);
            listView.SetModel(null);
            Scroll.Child = null;
            // Tearing the items down lets go of their rows, which the next reciter page reuses.
            if (ownerRef.TryGetTarget(out var main))
                foreach (var holder in released)
                    if (holder.Root.GetParent() == null) main.PoolReciterRow(holder);
        }
    }

    private sealed class ReciterSurahRowHolder
    {
        private sealed class RowState
        {
            public required WeakReference<MainWindow> Owner;
            public Track? Track;
            public Track[] Queue = [];
            public int QueueIndex;
        }

        private readonly RowState state;
        private readonly Gtk.Button favorite;
        private readonly Gtk.Label numberTile;
        private readonly Gtk.Button playButton;
        private readonly Gtk.Label titleLabel;
        private readonly Gtk.Box playingBars;
        private readonly SecondaryNameView secondaryName;
        private readonly Gtk.Label ayatLabel;
        private readonly Gtk.MenuButton menu;

        public Gtk.Box Root { get; }
        public Gtk.Label DurationLabel { get; }
        public Track? Track => state.Track;

        public ReciterSurahRowHolder(MainWindow owner)
        {
            state = new RowState { Owner = new WeakReference<MainWindow>(owner) };
            var rowState = state;
            Root = Vertical(0);
            Root.AddCssClass("tilawa-boxed-row");
            Root.AddCssClass("tilawa-profile-surah");

            var line = Pad(Horizontal(8), 4, 7);
            favorite = Icon("tilawa-heart-symbolic", "", () =>
            {
                if (rowState.Track is { } track && rowState.Owner.TryGetTarget(out var main))
                    main.ChangeLibrary(() => main.library.ToggleFavorite(track.Recording));
            });
            line.Append(favorite);

            numberTile = NumberTile(1);
            playButton = Icon("media-playback-start-symbolic", "", () =>
            {
                if (rowState.Track is not { } track || !rowState.Owner.TryGetTarget(out var main)) return;
                if (main.playback.IsCurrent(track.Recording)) main.playback.Toggle();
                else main.playback.PlayTracks(rowState.Queue, rowState.QueueIndex);
            });
            playButton.Valign = Gtk.Align.Fill;
            var transport = Gtk.Overlay.New();
            transport.AddCssClass("tilawa-profile-transport");
            transport.Valign = Gtk.Align.Center;
            transport.Child = numberTile;
            transport.AddOverlay(playButton);
            line.Append(transport);

            var names = Vertical(1);
            names.Hexpand = true;
            names.Valign = Gtk.Align.Center;
            var titleRow = Horizontal(6);
            titleLabel = Label("", "heading");
            titleLabel.AddCssClass("tilawa-row-title");
            titleRow.Append(titleLabel);
            playingBars = PlayingBars();
            titleRow.Append(playingBars);
            secondaryName = new SecondaryNameView();
            titleRow.Append(secondaryName.Widget);
            names.Append(titleRow);
            line.Append(names);

            ayatLabel = Label("", "dimmed");
            ayatLabel.Xalign = 1;
            ayatLabel.Valign = Gtk.Align.Center;
            line.Append(ayatLabel);

            DurationLabel = Label("", "tilawa-duration");
            DurationLabel.Xalign = 1;
            DurationLabel.Ellipsize = Pango.EllipsizeMode.None;
            line.Append(DurationLabel);

            menu = MenuButton(Root, "view-more-symbolic", "", (model, item) =>
            {
                if (rowState.Track is not { } track || !rowState.Owner.TryGetTarget(out var main)) return;
                var recording = track.Recording;
                var queue = rowState.Queue;
                var queueIndex = rowState.QueueIndex;
                var transportMenu = Gio.Menu.New();
                item(transportMenu, L.T("Play"), () => main.playback.PlayTracks(queue, queueIndex));
                item(transportMenu, L.T("Play Next"), () => main.playback.Enqueue(track, next: true));
                item(transportMenu, L.T("Add to Queue"), () => main.playback.Enqueue(track, next: false));
                model.AppendSection(null, transportMenu);

                var links = Gio.Menu.New();
                if (main.library.Reciter(recording.Reciter) != null) item(links, L.T("Go to Reciter"), () => main.OpenReciter(recording.Reciter));
                if (main.library.Edition(recording.Edition) != null) item(links, L.T("Go to Recording"), () => main.OpenEdition(recording.Edition, recording.ChapterId));
                model.AppendSection(null, links);

                var libraryMenu = Gio.Menu.New();
                item(libraryMenu, main.library.IsFavorite(recording) ? L.T("Remove from Favorites") : L.T("Add to Favorites"),
                    () => main.ChangeLibrary(() => main.library.ToggleFavorite(recording)));
                var addMenu = Gio.Menu.New();
                foreach (var collection in main.library.Collections.Where(c => !c.IsFavorites))
                    if (collection.Items.Any(i => i.Recording.Key == recording.Key)) addMenu.Append(collection.Name, null);
                    else item(addMenu, collection.Name, () => main.ChangeLibrary(() => main.library.AddToCollection(collection.Id, recording)));
                item(addMenu, L.T("New Collection…"), () => main.NameCollection(adding: recording));
                libraryMenu.AppendSubmenu(L.T("Add to Collection"), addMenu);
                model.AppendSection(null, libraryMenu);
            });
            line.Append(menu);
            Context(Root, menu);
            Root.Append(line);
        }

        public void Bind(Track track, Track[] queue, int queueIndex, bool isFirst, bool isLast)
        {
            state.Track = track;
            state.Queue = queue;
            state.QueueIndex = queueIndex;
            if (!state.Owner.TryGetTarget(out var main)) return;

            if (isFirst) Root.AddCssClass("first");
            else Root.RemoveCssClass("first");
            if (isLast) Root.AddCssClass("last");
            else Root.RemoveCssClass("last");

            var name = track.Chapter.DisplayName;
            var ayahs = L.N(track.Chapter.Ayahs, "{0} āyah", "{0} āyāt");
            AccessibleName(Root, $"{name}, {ayahs}");
            SetTileText(numberTile, L.Number(track.Chapter.Id));
            UpdateLabel(titleLabel, name);
            secondaryName.Bind(track.Chapter.SecondaryName);
            UpdateLabel(ayatLabel, ayahs);
            menu.TooltipText = L.F("Actions for {0}", name);
            AccessibleName(menu, menu.TooltipText);

            var durationText = main.durations.TryGetValue(DurationKey(track), out var known) && known > 0
                ? Names.Time(known) : "";
            UpdateLabel(DurationLabel, durationText);

            RefreshFavorite();
            RefreshPlayback();
        }

        public void Unbind()
        {
            state.Track = null;
            state.Queue = [];
            state.QueueIndex = 0;
        }

        public void RefreshFavorite()
        {
            if (state.Track is not { } track || !state.Owner.TryGetTarget(out var main)) return;
            UpdateHeartButton(favorite, main.library.IsFavorite(track.Recording));
        }

        public void RefreshPlayback()
        {
            if (state.Track is not { } track || !state.Owner.TryGetTarget(out var main)) return;
            var current = main.playback.IsCurrent(track.Recording);
            var marked = Root.HasCssClass("tilawa-now-playing");
            if (current && !marked) Root.AddCssClass("tilawa-now-playing");
            else if (!current && marked) Root.RemoveCssClass("tilawa-now-playing");
            if (playingBars.Visible != current) playingBars.Visible = current;
            SetTransport(playButton, current && main.playback.WantsPlayback, track.Chapter.DisplayName);
        }
    }
}
