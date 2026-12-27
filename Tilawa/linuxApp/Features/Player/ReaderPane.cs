using System.Diagnostics;
using System.Globalization;
using System.Security;
using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

/// <summary>
/// One āyah as the reader draws it. <c>Text</c> is the publisher's display text, ending in the āyah marker, and is
/// drawn only in the reader's font. <c>Plain</c> is the same āyah in plain spelling, for screen readers.
/// </summary>
internal readonly record struct ReaderAyah(int Number, string Text, string Plain);

/// <summary>A surah's text for the reader. The basmalah is its unnumbered opening row.</summary>
internal sealed record ReaderSurah(string? Basmalah, ReaderAyah[] Ayat);

/// <summary>
/// The read-along panel, in the queue's side-panel slot. It keeps the recited āyah in view and in focus until the
/// listener scrolls by hand; Return to Recitation resumes that. Touching the text never seeks.
/// </summary>
internal sealed class ReaderPane : IDisposable
{
    public static readonly int[] Sizes = [22, 26, 30, 36, 44];
    private const string Font = "kfgqpc_hafs_uthmanic _script";
    /// Spoken for the basmalah row, which the core hands over as display text only.
    private const string BasmalahPlain = "بسم الله الرحمن الرحيم";

    private readonly NowPlaying nowPlaying;
    private readonly Action<Action> changeLibrary;
    private readonly Action playbackChanged;
    private readonly Action clockChanged;
    private readonly Gtk.Overlay text = Gtk.Overlay.New();
    private readonly Gtk.Box rows = Vertical();
    private readonly Gtk.ScrolledWindow scroll;
    private readonly Gtk.Adjustment position;
    private readonly Adw.TimedAnimation glide;
    private readonly Gtk.Revealer returnPill = Gtk.Revealer.New();
    private readonly Gtk.Box credits = Vertical(4);
    // A hidden label in the accent colour, which the dot before the recited āyah is drawn in.
    private readonly Gtk.Label accent = Gtk.Label.New(null);
    private readonly Gtk.Widget nothingPlaying = Status("tilawa-reader-symbolic", L.T("Nothing Is Playing"), L.T("Play a surah to read along."));
    private readonly Gtk.Widget noText = Status("tilawa-reader-symbolic", L.T("No Text for This Recording"), L.T("The text follows Hafs recordings only."));
    // A stop for each text size. The letter at either end moves it one stop.
    private readonly Gtk.Scale size = Gtk.Scale.NewWithRange(Gtk.Orientation.Horizontal, 0, Sizes.Length - 1, 1);
    private readonly Gtk.Button larger = StepButton("x-large", L.T("Larger Text"));
    private readonly Gtk.Button smaller = StepButton("small", L.T("Smaller Text"));
    // The basmalah is row 0; a surah without one starts at āyah 1.
    private readonly List<(int Number, Gtk.Label Label, string Text, string Name)> lines = [];
    private ReaderSurah? surah;
    private int? ayah;
    private int marked = -1;
    private int step;
    private bool dimsOthers;
    private bool timed;
    private bool follows = true;
    // The reader moves the text itself, or the text is being laid out: neither is the listener scrolling.
    private bool gliding;
    private bool settling;

    public Adw.ToolbarView Root { get; } = Adw.ToolbarView.New();
    // Text size and the fading switch.
    private readonly Gtk.MenuButton textSize = Gtk.MenuButton.New();

    public ReaderPane(NowPlaying nowPlaying, Action<Action> changeLibrary)
    {
        this.nowPlaying = nowPlaying;
        this.changeLibrary = changeLibrary;
        // Any other font draws this text with wrong marks and no āyah markers, so a missing font must not pass unseen.
        Debug.Assert(Root.GetPangoContext().LoadFont(Pango.FontDescription.FromString(Font))?.Describe().GetFamily() == Font,
            "The Quran font did not load");
        var saved = PreferencesStore.Read();
        step = saved.ReaderTextSize;
        dimsOthers = saved.ReaderDimsOthers;

        var header = Adw.HeaderBar.New();
        header.ShowTitle = false;
        header.ShowBackButton = false;
        header.ShowStartTitleButtons = false;
        // In the pane's own header: a narrow window lays the pane over the window's header.
        header.PackStart(textSize);
        Root.AddTopBar(header);

        Pad(rows, 24, 14);
        scroll = Scroll(rows);
        // A viewport scrolls to its focus, and GTK hands the focus on to the next control when the focused one
        // goes away. When that was the link under the text, the text jumped to its end. Only Tab scrolls there.
        ((Gtk.Viewport)scroll.Child!).ScrollToFocus = false;
        position = scroll.Vadjustment!;
        glide = Adw.TimedAnimation.New(scroll, 0, 0, 400, Adw.CallbackAnimationTarget.New(MoveTo));
        glide.Easing = Adw.Easing.EaseInOutCubic;
        // Scrolling by hand suspends following. A change in the text's size moves it too, and announces itself first.
        position.OnChanged += (_, _) => Settle();
        position.OnValueChanged += (_, _) =>
        {
            if (gliding || settling || !follows || !timed) return;
            glide.Pause();
            follows = false;
            Focus();
        };
        // Hidden, the reader stands still; shown again, it follows again and catches up without a glide.
        Root.OnMap += (_, _) =>
        {
            follows = true;
            Render();
            Settle();
        };

        var back = Gtk.Button.New();
        var backContent = Adw.ButtonContent.New();
        backContent.IconName = "tilawa-location-symbolic";
        backContent.Label = L.T("Return to Recitation");
        back.Child = backContent;
        back.AddCssClass("pill");
        back.AddCssClass("suggested-action");
        back.OnClicked += (_, _) =>
        {
            follows = true;
            Focus();
            Follow(animated: true);
        };
        returnPill.Child = back;
        returnPill.TransitionType = Gtk.RevealerTransitionType.Crossfade;
        returnPill.TransitionDuration = 200;
        returnPill.Halign = Gtk.Align.Center;
        returnPill.Valign = Gtk.Align.End;
        returnPill.MarginBottom = 16;
        accent.AddCssClass("accent");
        accent.Opacity = 0;
        accent.CanTarget = false;
        text.Child = scroll;
        text.AddOverlay(accent);
        text.AddOverlay(returnPill);

        // Who the text and its font belong to, and where to report a mistake, after the last āyah.
        var source = Label(L.T("Text and font by the King Fahd Glorious Quran Printing Complex (Uthmanic Hafs 2.0, 2023)."), "caption", wrap: true);
        source.AddCssClass("dimmed");
        source.Xalign = 0.5f;
        source.Justify = Gtk.Justification.Center;
        var report = Gtk.LinkButton.NewWithLabel("https://github.com/AhmedvHashem/Tilawa/issues/new", L.T("Report a Mistake"));
        report.AddCssClass("caption");
        report.Halign = Gtk.Align.Center;
        // The link can hold the focus out of view: a side panel takes the focus when it opens over a narrow
        // window. Space there opened a browser. It plays and pauses, as elsewhere, and Enter opens the link.
        var linkKeys = Gtk.EventControllerKey.New();
        linkKeys.PropagationPhase = Gtk.PropagationPhase.Capture;
        linkKeys.OnKeyPressed += (_, args) =>
        {
            if (args.Keyval != 0x20) return false;
            nowPlaying.Toggle();
            return true;
        };
        // Tab's release arrives at the control its press moved to. The end of the text is clear of Return to
        // Recitation, which scrolling by hand brings up.
        linkKeys.OnKeyReleased += (_, args) =>
        {
            if (args.Keyval is 0xff09 or 0xfe20) position.Value = position.Upper - position.PageSize;
        };
        report.AddController(linkKeys);
        credits.MarginTop = 12;
        credits.Append(source);
        credits.Append(report);

        var dim = Gtk.Switch.New();
        dim.Active = dimsOthers;
        dim.Valign = Gtk.Align.Center;
        AccessibleName(dim, L.T("Dim Other Ayat"));
        dim.OnNotify += (_, args) =>
        {
            if (args.Pspec.GetName() != "active" || dimsOthers == dim.Active) return;
            dimsOthers = dim.Active;
            Save();
            Focus();
        };
        var dimRow = Pad(Horizontal(12), 6, 10);
        var dimLabel = Label(L.T("Dim Other Ayat"));
        dimLabel.Hexpand = true;
        dimRow.Append(dimLabel);
        dimRow.Append(dim);
        larger.OnClicked += (_, _) => Resize(step + 1);
        smaller.OnClicked += (_, _) => Resize(step - 1);
        size.DrawValue = false;
        size.RoundDigits = 0;
        size.Hexpand = true;
        size.WidthRequest = 150;
        for (var stop = 0; stop < Sizes.Length; stop++) size.AddMark(stop, Gtk.PositionType.Bottom, null);
        size.SetValue(step);
        AccessibleName(size, L.T("Text Size"));
        // Resize moves the slider to the step it lands on, which is not another change.
        size.OnValueChanged += (_, _) =>
        {
            var next = (int)Math.Round(size.GetValue());
            if (next != step) Resize(next);
        };
        var sizeRow = Pad(Horizontal(8), 6, 10);
        sizeRow.Append(smaller);
        sizeRow.Append(size);
        sizeRow.Append(larger);
        var menu = Pad(Vertical(2), 6, 6);
        menu.Append(sizeRow);
        menu.Append(Gtk.Separator.New(Gtk.Orientation.Horizontal));
        menu.Append(dimRow);
        var popover = Gtk.Popover.New();
        popover.Child = menu;
        textSize.Popover = popover;
        textSize.IconName = "tilawa-text-size-symbolic";
        textSize.TooltipText = L.T("Text Size");
        AccessibleName(textSize, L.T("Text Size"));
        textSize.AddCssClass("flat");
        larger.Sensitive = step < Sizes.Length - 1;
        smaller.Sensitive = step > 0;

        var weakSelf = new WeakReference<ReaderPane>(this);
        playbackChanged = () => { if (weakSelf.TryGetTarget(out var self) && self.Root.GetMapped()) self.Render(); };
        clockChanged = () =>
        {
            // Hidden, the reader stands still. The clock ticks five times a second; only a new āyah moves the text.
            if (!weakSelf.TryGetTarget(out var self) || !self.Root.GetMapped() || self.Recited == self.ayah) return;
            self.ayah = self.Recited;
            self.Focus();
            self.Follow(animated: true);
        };
        nowPlaying.Changed += playbackChanged;
        nowPlaying.ClockChanged += clockChanged;
    }

    /// <summary>The letter A on a round button, small or large, named for what it does.</summary>
    private static Gtk.Button StepButton(string glyphSize, string name)
    {
        var glyph = Gtk.Label.New(null);
        glyph.SetMarkup($"<span size='{glyphSize}'>A</span>");
        var button = Gtk.Button.New();
        button.Child = glyph;
        button.AddCssClass("circular");
        button.Valign = Gtk.Align.Center;
        button.TooltipText = name;
        AccessibleName(button, name);
        return button;
    }

    /// <summary>
    /// The āyah whose recitation started last. Unlike the lens's āyah it lasts through the silence that follows
    /// almost every āyah, so the focus does not blink at each boundary. Null before the first āyah.
    /// </summary>
    private int? Recited => timed ? nowPlaying.Recited : null;

    /// <summary>Redraws what is painted in the accent colour.</summary>
    public void Redraw() => Draw(marked);

    /// <summary>The surah, its text or its timing changed.</summary>
    private void Render()
    {
        if (!ReferenceEquals(surah, nowPlaying.Reader))
        {
            surah = nowPlaying.Reader;
            Fill();
        }
        var content = surah != null ? text
            : nowPlaying.Current == null ? nothingPlaying
            // The text arrives with the surah's address, so nothing is said about it until then. A surah that failed
            // to load says so itself.
            : nowPlaying.Player.State is PlaybackState.Preparing or PlaybackState.Failed ? null : noText;
        if (Root.Content != content) Root.Content = content;
        // Timing arrives after the text, and with it the first āyah to follow.
        if (timed != nowPlaying.HasTiming)
        {
            timed = nowPlaying.HasTiming;
            Settle();
        }
        ayah = Recited;
        Focus();
    }

    // ponytail: every āyah is a live label, so Al-Baqarah takes about half a second to wrap again when it opens or
    // when the text size or the panel's width changes. A recycling list is the way out if that ever matters.
    /// <summary>A new surah starts from its top, following again.</summary>
    private void Fill()
    {
        glide.Pause();
        RemoveAll(rows);
        lines.Clear();
        marked = -1;
        follows = true;
        if (surah == null) return;
        if (surah.Basmalah is { } basmalah) Add(0, basmalah, BasmalahPlain, L.T("Basmalah"));
        foreach (var row in surah.Ayat) Add(row.Number, row.Text, row.Plain, L.F("Ayah {0}", row.Number));
        rows.Append(credits);
        MoveTo(0);
        Resize(step);
    }

    private void Add(int number, string display, string plain, string name)
    {
        // One right-to-left paragraph per āyah, in either interface language.
        var label = Gtk.Label.New(null);
        label.Wrap = true;
        label.WrapMode = Pango.WrapMode.WordChar;
        label.Justify = Gtk.Justification.Center;
        // Given no width of its own, a label first measures itself wrapped at every letter: a second for Al-Baqarah.
        label.WidthChars = label.MaxWidthChars = 24;
        label.SetDirection(Gtk.TextDirection.Rtl);
        label.AddCssClass("tilawa-reader-ayah");
        rows.Append(label);
        lines.Add((number, label, display, $"{name}. {plain}"));
    }

    private void Resize(int next)
    {
        next = Math.Clamp(next, 0, Sizes.Length - 1);
        if (next != step)
        {
            step = next;
            Save();
        }
        larger.Sensitive = step < Sizes.Length - 1;
        smaller.Sensitive = step > 0;
        size.SetValue(step);
        // Each line carries its extra leading half above and half below, so the rows sit that much closer.
        rows.Spacing = (int)Math.Round(Sizes[step] * (0.9 - Leading));
        foreach (var (number, _, _, _) in lines) Draw(number);
        Settle();
    }

    private const double Leading = 0.29;
    // The font's own line is 1.76 of its size; the marks above and below a line need the extra to stay clear.
    private const double LineHeight = (1.76 + Leading) / 1.76;

    private Gtk.Label? Line(int number) =>
        lines.Count > 0 && number - lines[0].Number is var index && index >= 0 && index < lines.Count ? lines[index].Label : null;

    /// <summary>Sets a row's text at the reader's size. Its dot is always laid out, so marking a row never moves its words.</summary>
    private void Draw(int number)
    {
        if (Line(number) is not { } label) return;
        var (_, _, display, name) = lines[number - lines[0].Number];
        // The basmalah is a little smaller than the āyāt.
        var size = Sizes[step] * (number == 0 ? 0.9 : 1);
        var dot = "alpha=\"1\"";
        if (number == marked)
        {
            // ponytail: read as the row is drawn. Under Tilawa's own accent, a system switch to dark leaves the dot
            // its old shade until the next āyah; redraw on the style manager's "dark" if that ever shows.
            SurahArtwork.GetWidgetColor(accent.Handle.DangerousGetHandle(), out var ink);
            dot = $"color=\"#{Channel(ink.Red)}{Channel(ink.Green)}{Channel(ink.Blue)}\"";
        }
        label.SetMarkup(string.Create(CultureInfo.InvariantCulture,
            $"<span font_desc=\"sans {size * 0.2}px\" rise=\"{(int)(size * 0.3 * 1024)}\" {dot}>●\u00A0</span>"
            + $"<span font_desc=\"{Font} {size}px\" line_height=\"{LineHeight:0.###}\">{SecurityElement.Escape(display)}</span>"));
        // A label names itself after its text each time that changes; a screen reader hears the plain spelling.
        AccessibleName(label, name);

        static string Channel(float value) => ((int)Math.Round(Math.Clamp(value, 0, 1) * 255)).ToString("x2");
    }

    /// <summary>
    /// Puts the recited āyah in focus: the rows beside it fade and soften, more with distance. Before the first
    /// āyah the basmalah is in focus, where the surah has that row. Browsing and the switch turned off show every
    /// row in full ink, with a dot before the recited āyah.
    /// </summary>
    private void Focus()
    {
        var focus = dimsOthers && follows && timed && (ayah != null || surah?.Basmalah != null);
        foreach (var (number, label, _, _) in lines)
        {
            var distance = focus ? Math.Abs(number - (ayah ?? 0)) : 0;
            Class(label, "tilawa-reader-near", distance == 1);
            Class(label, "tilawa-reader-far", distance > 1);
        }
        var mark = focus ? -1 : ayah ?? -1;
        if (mark != marked)
        {
            var old = marked;
            marked = mark;
            Draw(old);
            Draw(mark);
        }
        returnPill.RevealChild = timed && !follows;

        static void Class(Gtk.Widget widget, string name, bool on)
        {
            if (on) widget.AddCssClass(name);
            else widget.RemoveCssClass(name);
        }
    }

    /// <summary>Once the text is laid out again, gives it its padding and puts the recited āyah back in its place.</summary>
    private void Settle()
    {
        if (settling) return;
        settling = true;
        rows.AddTickCallback((_, _) =>
        {
            if (position.PageSize <= 0) return true;
            // Room for the first and last āyāt to reach the centre. An untimed surah reads from its top.
            var padding = timed ? Math.Max((int)(position.PageSize / 2), 24) : 24;
            if (rows.MarginTop != padding)
            {
                rows.MarginTop = rows.MarginBottom = padding;
                return true;
            }
            settling = false;
            Follow(animated: false);
            return false;
        });
    }

    /// <summary>
    /// Scrolls to the recited āyah: centred when it fits, from its first line when it is taller than the panel.
    /// Before the first āyah that is the surah's opening row, so a surah that starts again shows its top again.
    /// </summary>
    private void Follow(bool animated)
    {
        if (!follows || !timed || lines.Count == 0 || Line(ayah ?? lines[0].Number) is not { } label || position.PageSize <= 0
            || !label.ComputeBounds(scroll, out var bounds))
            return;
        double target;
        using (bounds) target = FollowTarget(position.Value + bounds!.GetY(), bounds.GetHeight(), position.PageSize, position.Upper);
        if (Math.Abs(target - position.Value) < 1) return;
        // libadwaita moves straight to the end when the system's animations are off.
        if (animated)
        {
            glide.ValueFrom = position.Value;
            glide.ValueTo = target;
            glide.Play();
        }
        else
        {
            glide.Pause();
            MoveTo(target);
        }
    }

    /// <summary>Where the text scrolls to for a row at <paramref name="top"/>, within what there is to scroll.</summary>
    internal static double FollowTarget(double top, double height, double page, double upper) =>
        Math.Clamp(height > page - 40 ? top : top + (height - page) / 2, 0, Math.Max(0, upper - page));

    private void MoveTo(double value)
    {
        gliding = true;
        position.Value = value;
        gliding = false;
    }

    private void Save() => changeLibrary(() => PreferencesStore.Update(saved => saved with { ReaderTextSize = step, ReaderDimsOthers = dimsOthers }));

    public void Dispose()
    {
        nowPlaying.Changed -= playbackChanged;
        nowPlaying.ClockChanged -= clockChanged;
    }
}
