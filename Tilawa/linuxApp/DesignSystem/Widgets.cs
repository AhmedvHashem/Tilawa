using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Tilawa.Linux;

internal static class Widgets
{
    public static Gtk.Box Vertical(int spacing = 0) => Gtk.Box.New(Gtk.Orientation.Vertical, spacing);
    public static Gtk.Box Horizontal(int spacing = 0) => Gtk.Box.New(Gtk.Orientation.Horizontal, spacing);

    public static T Pad<T>(T widget, int vertical, int horizontal) where T : Gtk.Widget
    {
        widget.MarginTop = widget.MarginBottom = vertical;
        widget.MarginStart = widget.MarginEnd = horizontal;
        return widget;
    }

    public static Gtk.Label Label(string text, string? style = null, bool wrap = false)
    {
        var label = Gtk.Label.New(text);
        label.Xalign = 0;
        if (wrap)
        {
            label.Wrap = true;
            label.WrapMode = Pango.WrapMode.WordChar;
        }
        else label.Ellipsize = Pango.EllipsizeMode.End;
        if (style != null) label.AddCssClass(style);
        return label;
    }

    [DllImport("libgtk-4.so.1", EntryPoint = "gtk_accessible_update_property_value")]
    private static extern void UpdateAccessibleProperty(IntPtr widget, int length, ref Gtk.AccessibleProperty property,
        GObject.Internal.ValueHandle value);

    [DllImport("libgtk-4.so.1", EntryPoint = "gtk_accessible_reset_property")]
    private static extern void ResetAccessibleProperty(IntPtr widget, Gtk.AccessibleProperty property);

    [DllImport("libgtk-4.so.1", EntryPoint = "gtk_widget_get_parent")]
    private static extern IntPtr GetWidgetParent(IntPtr widget);

    public static void AccessibleName(Gtk.Widget widget, string name) => AccessibleText(widget, Gtk.AccessibleProperty.Label, name);

    public static void AccessibleListItemName(Gtk.Widget child, string? name)
    {
        var parent = GetWidgetParent(child.Handle.DangerousGetHandle());
        if (parent == IntPtr.Zero) return;
        if (name == null) ResetAccessibleProperty(parent, Gtk.AccessibleProperty.Label);
        else
        {
            using var value = new GObject.Value(name);
            var property = Gtk.AccessibleProperty.Label;
            UpdateAccessibleProperty(parent, 1, ref property, value.Handle);
        }
    }

    public static void AccessibleText(Gtk.Widget widget, Gtk.AccessibleProperty property, string text)
    {
        using var value = new GObject.Value(text);
        UpdateAccessibleProperty(widget.Handle.DangerousGetHandle(), 1, ref property, value.Handle);
    }

    public static Gtk.Label ArabicLabel(string text, string? style = null)
    {
        var label = Label(text, style);
        label.AddCssClass("tilawa-arabic");
        return label;
    }

    public static Gtk.Button Button(string text, Action action, bool suggested = false)
    {
        var button = Gtk.Button.NewWithLabel(text);
        button.AddCssClass("pill");
        if (suggested) button.AddCssClass("suggested-action");
        button.OnClicked += (_, _) => action();
        return button;
    }

    public static Gtk.Button Icon(string icon, string title, Action action)
    {
        var button = Gtk.Button.NewFromIconName(icon);
        // Playback icons keep their direction in right-to-left languages; GTK would pick their -rtl variants.
        if (icon.StartsWith("media-", StringComparison.Ordinal)) button.Child?.SetDirection(Gtk.TextDirection.Ltr);
        button.TooltipText = title;
        button.AddCssClass("flat");
        button.OnClicked += (_, _) => action();
        return button;
    }

    /// <summary>A link; with <paramref name="arabic"/>, the Arabic name follows inside it.</summary>
    public static Gtk.Button Link(string text, Action action, string? arabic = null)
    {
        var button = Gtk.Button.New();
        if (string.IsNullOrEmpty(arabic)) button.Child = Label(text);
        else
        {
            var names = Horizontal(8);
            names.Append(Label(text));
            names.Append(ArabicLabel(arabic, "dimmed"));
            button.Child = names;
        }
        button.AddCssClass("flat");
        button.AddCssClass("tilawa-link");
        button.OnClicked += (_, _) => action();
        return button;
    }

    private const int ScreenfulOfRows = 24;

    /// <summary>
    /// Replaces the model's items from <paramref name="position"/> on. A list view without a size binds every item
    /// it is given, up to 200, so one that has not been laid out yet gets a screenful now and the rest once it has
    /// its height, when only the visible rows bind. <paramref name="current"/> drops the rest once a newer fill starts.
    /// </summary>
    public static void SpliceScreenfulFirst(Gtk.ListView list, Gtk.StringList model, uint position, string[] keys, Func<bool> current)
    {
        if (keys.Length <= ScreenfulOfRows || list.GetHeight() > 0)
        {
            model.Splice(position, model.GetNItems() - position, keys);
            return;
        }
        model.Splice(position, model.GetNItems() - position, keys[..ScreenfulOfRows]);
        list.AddTickCallback((widget, _) =>
        {
            if (!current()) return false;
            if (widget.GetHeight() == 0) return true;
            model.Splice(position + ScreenfulOfRows, 0, keys[ScreenfulOfRows..]);
            return false;
        });
    }

    public static void RemoveAll(Gtk.Box box)
    {
        for (var child = box.GetFirstChild(); child != null; child = box.GetFirstChild())
            box.Remove(child);
    }

    public static Gtk.ScrolledWindow Scroll(Gtk.Widget child)
    {
        var scroll = Gtk.ScrolledWindow.New();
        scroll.SetPolicy(Gtk.PolicyType.Never, Gtk.PolicyType.Automatic);
        scroll.Child = child;
        scroll.Vexpand = true;
        return scroll;
    }

    public static Gtk.ListBox List(bool selectable = true)
    {
        var list = Gtk.ListBox.New();
        list.AddCssClass("boxed-list");
        list.SelectionMode = selectable ? Gtk.SelectionMode.Single : Gtk.SelectionMode.None;
        list.ActivateOnSingleClick = false;
        return list;
    }

    public static Adw.ActionRow Row(string title, string? subtitle = null)
    {
        var row = Adw.ActionRow.New();
        row.UseMarkup = false;
        row.Title = title;
        if (subtitle != null) row.Subtitle = subtitle;
        return row;
    }

    public static void SetRowAction(Gtk.ListBoxRow row, Action? run)
    {
        row.Activatable = run != null;
        if (run == null) return;
        var actions = Gio.SimpleActionGroup.New();
        var activate = Gio.SimpleAction.New("activate", null);
        activate.OnActivate += (_, _) => run();
        actions.AddAction(activate);
        row.InsertActionGroup("row", actions);
        row.ActionName = "row.activate";
    }

    public static Gtk.Widget Status(string icon, string title, string description, Gtk.Widget? action = null)
    {
        // These messages can live in a virtual list header. Give the list the full
        // natural height of the content instead of nesting another scroller.
        var status = Pad(Vertical(10), 32, 16);
        status.Vexpand = true;
        status.Valign = Gtk.Align.Center;
        var image = Gtk.Image.NewFromIconName(icon);
        image.PixelSize = 48;
        image.AddCssClass("dimmed");
        status.Append(image);
        void AddText(string text, string style)
        {
            var label = Label(text, style, wrap: true);
            label.Xalign = 0.5f;
            label.Justify = Gtk.Justification.Center;
            status.Append(label);
        }
        AddText(title, "title-2");
        if (description.Length > 0) AddText(description, "dimmed");
        if (action != null)
        {
            action.Halign = Gtk.Align.Center;
            status.Append(action);
        }
        return status;
    }

    private const int PangoScale = 1024;
    private static readonly Dictionary<(string Text, int BoxW, int BoxH, int BasePx, bool Wraps), int> FittedPxCache = [];
    private static readonly Dictionary<int, Pango.FontDescription> AvatarFontCache = [];
    private static Pango.AttrList? avatarWrapAttrs;

    private static Pango.FontDescription GetAvatarFont(int px)
    {
        if (!AvatarFontCache.TryGetValue(px, out var desc))
            AvatarFontCache[px] = desc = Pango.FontDescription.FromString($"Tilawa Ruqaa Ink {px}px");
        return desc;
    }

    private static Pango.AttrList GetAvatarWrapAttrs()
    {
        if (avatarWrapAttrs == null)
        {
            avatarWrapAttrs = Pango.AttrList.New();
            avatarWrapAttrs.Insert(Pango.Functions.AttrLineHeightNew(0.76));
        }
        return avatarWrapAttrs;
    }

    public static Gtk.Widget Avatar(ReciterInfo reciter, int size, bool wide = false, bool cover = false) =>
        Avatar(reciter.ArtworkName, size, wide, cover);

    /// <summary>
    /// The reciter's name in calligraphy, in the tile's gold ink. Drawn through Cairo rather than a label: GTK
    /// draws the colour font's glyphs untinted, which left the ink white where macOS and Windows show gold.
    /// </summary>
    public static Gtk.Widget Avatar(string artworkName, int size, bool wide = false, bool cover = false)
    {
        var tile = new AvatarTile(size, wide, cover);
        tile.Bind(artworkName);
        return tile.Widget;
    }

    internal sealed class AvatarTile
    {
        private sealed class RenderState
        {
            public string ArtworkName = "";
            public bool Wraps;
            public int FittedPx;
        }

        private readonly bool compact;
        private readonly int boxW;
        private readonly int boxH;
        private readonly int basePx;
        private readonly int minPx;
        private readonly RenderState state = new();

        public Gtk.DrawingArea Widget { get; }

        public AvatarTile(int size, bool wide = false, bool cover = false)
        {
            compact = size < 60;
            var width = cover ? 260 : wide ? 200 : size;
            boxW = width - (compact ? 8 : 20);
            boxH = size - (compact ? 6 : 16);
            basePx = compact ? 18 : cover ? 94 : wide ? 46 : 36;
            minPx = compact ? 9 : 14;
            state.FittedPx = basePx;

            Widget = Gtk.DrawingArea.New();
            // A card's tile is at least as wide as a macOS card, which also keeps the reciter's name under it readable.
            Widget.SetSizeRequest(width, size);
            Widget.AddCssClass("tilawa-avatar");
            Widget.AddCssClass("tilawa-reciter-tile");
            if (compact) Widget.AddCssClass("compact");
            Widget.Valign = Gtk.Align.Center;
            var drawState = state;
            Widget.SetDrawFunc((widget, cr, w, h) =>
            {
                if (drawState.ArtworkName.Length == 0) return;
                using var layout = widget.CreatePangoLayout(drawState.ArtworkName);
                layout.SetFontDescription(GetAvatarFont(drawState.FittedPx));
                layout.SetAlignment(Pango.Alignment.Center);
                if (drawState.Wraps)
                {
                    layout.SetWidth(w * PangoScale);
                    layout.SetWrap(Pango.WrapMode.Word);
                    layout.SetAttributes(GetAvatarWrapAttrs());
                }
                layout.GetPixelExtents(out _, out var logical);
                SurahArtwork.GetWidgetColor(widget.Handle.DangerousGetHandle(), out var ink);
                SurahArtwork.ShowLayout(cr.Handle.DangerousGetHandle(), layout.Handle.DangerousGetHandle(),
                    (w - logical.Width) / 2.0 - logical.X, (h - logical.Height) / 2.0 - logical.Y, in ink);
            });
        }

        public void Bind(string name)
        {
            var nextWraps = !compact && name.Length > 12 && name.Contains(' ');
            var nextPx = FitReciterArtworkPx(Widget, name, basePx, minPx, boxW, boxH, nextWraps);
            if (state.ArtworkName == name && state.Wraps == nextWraps && state.FittedPx == nextPx) return;
            state.ArtworkName = name;
            state.Wraps = nextWraps;
            state.FittedPx = nextPx;
            AccessibleName(Widget, name);
            Widget.QueueDraw();
        }
    }

    private static int FitReciterArtworkPx(Gtk.Widget widget, string text, int basePx, int minPx, int boxW, int boxH, bool wraps)
    {
        var key = (text, boxW, boxH, basePx, wraps);
        if (FittedPxCache.TryGetValue(key, out var cached)) return cached;

        using var layout = widget.CreatePangoLayout(text);
        layout.SetFontDescription(GetAvatarFont(basePx));
        if (wraps)
        {
            layout.SetWidth(boxW * PangoScale);
            layout.SetAttributes(GetAvatarWrapAttrs());
        }
        layout.GetPixelExtents(out var ink, out var logical);
        var measuredW = Math.Max(ink.Width, logical.Width);
        var measuredH = Math.Max(ink.Height, logical.Height);
        var fitted = measuredW <= 0 || measuredH <= 0
            ? basePx
            : Math.Clamp((int)Math.Floor(basePx * Math.Min(1.0, Math.Min((double)boxW / measuredW, (double)boxH / measuredH))), minPx, basePx);
        FittedPxCache[key] = fitted;
        return fitted;
    }

    public static Gtk.Label Tile(string text, int width, int height, params string[] classes)
    {
        var label = Gtk.Label.New(text);
        label.SetSizeRequest(width, height);
        foreach (var css in classes) label.AddCssClass(css);
        label.Valign = Gtk.Align.Center;
        SetTileText(label, text);
        return label;
    }

    /// <summary>A tile's letter or number, in the interface language: Arabic in the Arabic face, anything else in serif.</summary>
    public static void SetTileText(Gtk.Label tile, string text)
    {
        tile.Label_ = text;
        if (Text.IsArabic(text)) tile.AddCssClass("tilawa-arabic");
        else tile.RemoveCssClass("tilawa-arabic");
    }

    public static Gtk.Label NumberTile(int number) => Tile(L.Number(number), 34, 34, "tilawa-mushaf-tile");

    /// <summary>Calligraphic surah name from bundled <c>surah-name-v4.ttf</c> drawn cleanly inside a muṣḥaf tile.</summary>
    public static Gtk.DrawingArea SurahTile(int chapterId, int size) => SurahTile(() => chapterId, size);

    public static Gtk.DrawingArea SurahTile(Func<int?> chapterId, int size)
    {
        var area = Gtk.DrawingArea.New();
        area.ContentWidth = size;
        area.ContentHeight = size;
        area.Valign = Gtk.Align.Center;
        area.Halign = Gtk.Align.Center;
        area.Overflow = Gtk.Overflow.Hidden;
        area.AddCssClass("tilawa-mushaf-tile");
        area.AddCssClass("tilawa-surah-tile");
        if (size >= 72) area.AddCssClass("large");
        area.SetDrawFunc((widget, cr, width, height) =>
        {
            SurahArtwork.GetWidgetColor(widget.Handle.DangerousGetHandle(), out var color);
            SurahArtwork.DrawTile(cr.Handle.DangerousGetHandle(), width, height, chapterId(), in color);
        });
        return area;
    }


    private static readonly ConditionalWeakTable<Gtk.Popover, object> HookedPopovers = [];
    private static readonly object HookedPopoverMarker = new();

    private static void OnPopoverMap(Gtk.Widget sender, EventArgs _) => NameMenuItems(sender);

    public static Gtk.MenuButton MenuButton(Gtk.Widget owner, string? icon, string label, Action<Gio.Menu, Action<Gio.Menu, string, Action>> populate)
    {
        var button = Gtk.MenuButton.New();
        if (icon != null) button.IconName = icon;
        button.TooltipText = label;
        button.AddCssClass("flat");
        button.Valign = Gtk.Align.Center;
        var weakOwner = new WeakReference<Gtk.Widget>(owner);
        button.SetCreatePopupFunc(menuButton =>
        {
            if (!weakOwner.TryGetTarget(out var targetOwner)) return;
            var actions = Gio.SimpleActionGroup.New();
            var model = Gio.Menu.New();
            var index = 0;
            populate(model, (menu, name, run) =>
            {
                var id = $"item{++index}";
                var action = Gio.SimpleAction.New(id, null);
                action.OnActivate += (_, _) => run();
                actions.AddAction(action);
                menu.Append(name, "local." + id);
            });
            targetOwner.InsertActionGroup("local", actions);
            menuButton.MenuModel = model;
            if (menuButton.Popover is { } popover && HookedPopovers.TryAdd(popover, HookedPopoverMarker))
                popover.OnMap += OnPopoverMap;
        });
        return button;
    }

    private static void NameMenuItems(Gtk.Widget widget)
    {
        // GTK 4.20 gives the relation to a presentation label priority over the name.
        if (widget.GetAccessibleRole() == Gtk.AccessibleRole.MenuItem && MenuCaption(widget) is { } name)
        {
            widget.ResetRelation(Gtk.AccessibleRelation.LabelledBy);
            AccessibleName(widget, name);
        }
        for (var child = widget.GetFirstChild(); child != null; child = child.GetNextSibling())
            NameMenuItems(child);
    }

    private static string? MenuCaption(Gtk.Widget widget)
    {
        if (widget is Gtk.Label label && !string.IsNullOrWhiteSpace(label.GetText())) return label.GetText();
        for (var child = widget.GetFirstChild(); child != null; child = child.GetNextSibling())
            if (MenuCaption(child) is { } caption) return caption;
        return null;
    }

    public static void Context(Gtk.Widget owner, Gtk.MenuButton button)
    {
        var weakButton = new WeakReference<Gtk.MenuButton>(button);
        var click = Gtk.GestureClick.New();
        click.Button = 3;
        click.OnPressed += (_, _) => { if (weakButton.TryGetTarget(out var target)) target.Popup(); };
        owner.AddController(click);
        var keys = Gtk.EventControllerKey.New();
        keys.OnKeyPressed += (_, args) =>
        {
            if (args.Keyval != 0xff67 && !(args.Keyval == 0xffc7 && args.State.HasFlag(Gdk.ModifierType.ShiftMask))) return false;
            if (weakButton.TryGetTarget(out var target)) target.Popup();
            return true;
        };
        owner.AddController(keys);
    }

    /// <summary>A context menu with no button: a secondary click, a long press, Menu or Shift+F10 opens it.</summary>
    public static void ContextMenu(Gtk.Widget owner, Action<Gio.Menu, Action<Gio.Menu, string, Action>> populate)
    {
        var popover = Gtk.PopoverMenu.NewFromModel(null);
        popover.HasArrow = false;
        popover.Halign = Gtk.Align.Start;
        popover.SetParent(owner);
        popover.OnMap += OnPopoverMap;
        var weakPopover = new WeakReference<Gtk.PopoverMenu>(popover);
        void Open(Gtk.Widget? targetOwner, double x, double y)
        {
            if (targetOwner == null || !weakPopover.TryGetTarget(out var targetPopover)) return;
            var actions = Gio.SimpleActionGroup.New();
            var model = Gio.Menu.New();
            var index = 0;
            populate(model, (menu, name, run) =>
            {
                var id = $"item{++index}";
                var action = Gio.SimpleAction.New(id, null);
                action.OnActivate += (_, _) => run();
                actions.AddAction(action);
                menu.Append(name, "context." + id);
            });
            if (model.GetNItems() == 0) return;
            targetOwner.InsertActionGroup("context", actions);
            targetPopover.MenuModel = model;
            var point = new Gdk.Rectangle { X = (int)x, Y = (int)y, Width = 1, Height = 1 };
            targetPopover.SetPointingTo(point);
            targetPopover.Popup();
        }
        var click = Gtk.GestureClick.New();
        click.Button = 3;
        click.OnPressed += (gesture, args) => Open(gesture.GetWidget(), args.X, args.Y);
        owner.AddController(click);
        var press = Gtk.GestureLongPress.New();
        press.TouchOnly = true;
        press.OnPressed += (gesture, args) => Open(gesture.GetWidget(), args.X, args.Y);
        owner.AddController(press);
        var keys = Gtk.EventControllerKey.New();
        keys.OnKeyPressed += (controller, args) =>
        {
            if (args.Keyval != 0xff67 && !(args.Keyval == 0xffc7 && args.State.HasFlag(Gdk.ModifierType.ShiftMask))) return false;
            if (controller.GetWidget() is not { } targetOwner) return false;
            Open(targetOwner, targetOwner.GetWidth() / 2.0, targetOwner.GetHeight() / 2.0);
            return true;
        };
        owner.AddController(keys);
    }

    public static void DragRow(Gtk.ListBox list, Gtk.ListBoxRow row, string scope, string id, Action<string> drop)
    {
        var weakList = new WeakReference<Gtk.ListBox>(list);
        var weakRow = new WeakReference<Gtk.ListBoxRow>(row);
        DragItem(row, scope, () => id, (from, _) => drop(from), () =>
        {
            if (weakList.TryGetTarget(out var l) && weakRow.TryGetTarget(out var r)) l.SelectRow(r);
        });
    }

    public static void DragItem(Gtk.Widget row, string scope, Func<string?> getId, Action<string, string> drop, Action? onDragBegin = null)
    {
        var drag = Gtk.DragSource.New();
        drag.Actions = Gdk.DragAction.Move;
        drag.PropagationPhase = Gtk.PropagationPhase.Capture;
        drag.OnPrepare += (_, _) =>
        {
            if (getId() is not { Length: > 0 } id) return null!;
            using var contents = new GObject.Value(scope + ":" + id);
            return Gdk.ContentProvider.NewForValue(contents);
        };
        drag.OnDragBegin += (source, _) =>
        {
            onDragBegin?.Invoke();
            if (source.GetWidget() is not { } widget) return;
            widget.AddCssClass("tilawa-dragging");
            source.SetIcon(Gtk.WidgetPaintable.New(widget), 20, widget.GetHeight() / 2);
        };
        drag.OnDragEnd += (source, _) => source.GetWidget()?.RemoveCssClass("tilawa-dragging");
        row.AddController(drag);

        var target = Gtk.DropTarget.New(GObject.Type.String, Gdk.DragAction.Move);
        target.Preload = true;
        static bool Accept(string? value, string scope, string? id) =>
            id is { Length: > 0 } && value?.StartsWith(scope + ":", StringComparison.Ordinal) == true && value != scope + ":" + id;
        target.OnMotion += (dropTarget, _) =>
        {
            if (dropTarget.GetWidget() is not { } widget) return 0;
            var value = dropTarget.Value?.GetString();
            var valid = getId() is { Length: > 0 } id && (value == null || Accept(value, scope, id));
            if (valid) widget.AddCssClass("tilawa-drop");
            return valid ? Gdk.DragAction.Move : 0;
        };
        target.OnLeave += (dropTarget, _) => dropTarget.GetWidget()?.RemoveCssClass("tilawa-drop");
        target.OnDrop += (dropTarget, args) =>
        {
            dropTarget.GetWidget()?.RemoveCssClass("tilawa-drop");
            var targetId = getId();
            var value = args.Value.GetString();
            if (value == null || !Accept(value, scope, targetId)) return false;
            var sourceId = value[(scope.Length + 1)..];
            // Rebuilding or mutating a list during the drop callback can dispose its controller.
            GLib.Functions.IdleAdd(200, () => { drop(sourceId, targetId!); return false; });
            return true;
        };
        row.AddController(target);
    }

    private const string RowName = "row:";

    /// <summary>Names a row for <see cref="KeepingFocus"/>, so its controls are found again after a rebuild.</summary>
    public static void Identify(Gtk.Widget row, string id) => row.Name = RowName + id;

    /// <summary>
    /// Rebuilds what is inside <paramref name="root"/> without losing the keyboard's place: focus goes back to the
    /// same control of the same row, else to that row, else to what now stands where the control was.
    /// </summary>
    public static void KeepingFocus(Gtk.Window window, Gtk.Widget root, Action rebuild)
    {
        if (window.FocusWidget is not { } focus || !focus.IsAncestor(root))
        {
            rebuild();
            return;
        }
        var index = Math.Max(0, Stops(root).FindIndex(w => w == focus));
        var key = Identity(focus, root);
        // Let go first: GTK moves the focus of a removed widget itself, to the first control of the page.
        window.SetFocus(null);
        rebuild();
        // After the new rows have their places, so the page scrolls only when the control is out of view.
        GLib.Functions.IdleAdd(200, () =>
        {
            if (window.FocusWidget?.IsAncestor(root) == true || !root.GetMapped()) return false;
            var stops = Stops(root);
            if (stops.Count == 0) return false;
            (stops.Find(w => Identity(w, root) == key)
                ?? (key.Row.Length > 0 ? stops.Find(w => Identity(w, root).Row == key.Row) : null)
                ?? stops[Math.Min(index, stops.Count - 1)]).GrabFocus();
            return false;
        });
    }

    /// <summary>What stays the same about a control across a rebuild: the row it is in, and its own words.</summary>
    private static (string Row, string Words) Identity(Gtk.Widget widget, Gtk.Widget root)
    {
        string? words = null;
        for (Gtk.Widget? w = widget; w != null && w != root; w = w.GetParent())
        {
            if (w.Name is { } name && name.StartsWith(RowName, StringComparison.Ordinal)) return (name, words ?? "");
            words ??= (w as Gtk.Button)?.Label ?? w.TooltipText;
        }
        return ("", words ?? "");
    }

    private static List<Gtk.Widget> Stops(Gtk.Widget root)
    {
        var stops = new List<Gtk.Widget>();
        void Collect(Gtk.Widget widget)
        {
            for (var child = widget.GetFirstChild(); child != null; child = child.GetNextSibling())
            {
                if (!child.Visible || !child.Sensitive) continue;
                if (child.Focusable) stops.Add(child);
                Collect(child);
            }
        }
        Collect(root);
        return stops;
    }

    public static Gtk.Widget CatalogStatus(string? failure, Action retry)
    {
        if (failure != null)
            return Status("network-offline-symbolic", L.T("Catalog Unavailable"), failure, Button(L.T("Retry"), retry, suggested: true));
        var spinner = Gtk.Spinner.New();
        spinner.Start();
        spinner.Halign = Gtk.Align.Center;
        return Status("system-users-symbolic", L.T("Loading Catalog"), L.T("Connecting to MP3Quran…"), spinner);
    }

    /// <summary>A section heading with a count or link at its end.</summary>
    public static Gtk.Widget Section(string title, string detail, string style = "title-3") =>
        Section(title, Label(detail, "dimmed"), style);

    public static Gtk.Widget Section(string title, Gtk.Widget trailing, string style = "title-3")
    {
        var row = Horizontal(9);
        var heading = Label(title, style);
        heading.Hexpand = true;
        row.Append(heading);
        row.Append(trailing);
        return row;
    }

    /// <summary>Shown over saved items while the catalog is unreachable.</summary>
    public static Adw.Banner OfflineBanner(Action retry)
    {
        var banner = Adw.Banner.New(L.T("Offline · The catalog could not be reached"));
        banner.ButtonLabel = L.T("Retry");
        banner.Revealed = true;
        banner.OnButtonClicked += (_, _) => retry();
        return banner;
    }

    public static Gtk.Widget Unavailable(string description) => Status("dialog-warning-symbolic", L.T("Recording Unavailable"), description);
    public static Gtk.Widget NoMatches(string title) => Status("system-search-symbolic", title, L.T("Try another search."));
    public static bool MatchesChapter(ChapterInfo chapter, string query)
    {
        if (query.Length == 0) return true;
        if (int.TryParse(query, out var number)) return chapter.Id == number;
        return Text.MatchesPrecomputed(query, chapter.NameKey, chapter.ArabicKey, chapter.TranslationKey);
    }

    public static Adw.WrapBox WrapControls()
    {
        var controls = Adw.WrapBox.New();
        controls.ChildSpacing = 12;
        controls.LineSpacing = 10;
        controls.Halign = Gtk.Align.Start;
        return controls;
    }

    public static Gtk.Box PlayingBars()
    {
        var bars = Horizontal(2);
        bars.Valign = Gtk.Align.Center;
        bars.Halign = Gtk.Align.Center;
        bars.CanTarget = false;
        bars.AddCssClass("tilawa-playing-bars");
        foreach (var height in new[] { 7, 11, 6 })
        {
            var bar = Vertical(0);
            bar.SetSizeRequest(2, height);
            bar.Valign = Gtk.Align.Center;
            bar.AddCssClass("tilawa-playing-bar");
            bars.Append(bar);
        }
        return bars;
    }

    public static void SetTransport(Gtk.Button button, bool pause, string? surah = null)
    {
        var icon = pause ? "media-playback-pause-symbolic" : "media-playback-start-symbolic";
        if (button.IconName != icon)
        {
            button.IconName = icon;
            button.Child?.SetDirection(Gtk.TextDirection.Ltr);
        }
        // Recycled rows can switch surahs without changing the play icon.
        var label = surah == null ? pause ? L.T("Pause") : L.T("Play")
            : pause ? L.F("Pause {0}", surah) : L.F("Play {0}", surah);
        if (button.TooltipText == label) return;
        button.TooltipText = label;
        AccessibleName(button, label);
    }

    public static void UpdateFavoriteButton(Gtk.Button button, bool isFav, string name)
    {
        var icon = isFav ? "starred-symbolic" : "non-starred-symbolic";
        if (button.IconName != icon) button.IconName = icon;
        if (isFav) button.AddCssClass("accent");
        else button.RemoveCssClass("accent");
        var tip = isFav ? L.F("Remove from Favorites · {0}", name) : L.F("Add to Favorites · {0}", name);
        if (button.TooltipText != tip)
        {
            button.TooltipText = tip;
            AccessibleName(button, tip);
        }
    }

    public static void UpdateLabel(Gtk.Label label, string value)
    {
        if (label.Label_ != value) label.Label_ = value;
    }

    internal sealed class SecondaryNameView
    {
        private sealed class RenderState
        {
            public string Text = "";
        }

        private readonly RenderState state = new();
        public Gtk.DrawingArea Widget { get; }

        public SecondaryNameView()
        {
            Widget = Gtk.DrawingArea.New();
            Widget.Hexpand = true;
            Widget.AddCssClass("tilawa-arabic");
            Widget.AddCssClass("dimmed");
            var drawState = state;
            Widget.SetDrawFunc((widget, cr, width, height) =>
            {
                var arabic = drawState.Text;
                if (arabic.Length == 0) return;
                using var layout = widget.CreatePangoLayout(arabic);
                layout.GetPixelExtents(out var inkBounds, out var logical);
                if (Math.Max(logical.Width, inkBounds.Width) > width || inkBounds.Height > height) return;
                SurahArtwork.GetWidgetColor(widget.Handle.DangerousGetHandle(), out var ink);
                SurahArtwork.ShowLayout(cr.Handle.DangerousGetHandle(), layout.Handle.DangerousGetHandle(),
                    -inkBounds.X, (height - inkBounds.Height) / 2.0 - inkBounds.Y, in ink);
            });
        }

        public void Bind(string? arabic)
        {
            var next = arabic ?? "";
            var visible = next.Length > 0;
            if (Widget.Visible != visible) Widget.Visible = visible;
            if (state.Text == next) return;
            state.Text = next;
            if (visible) AccessibleName(Widget, next);
            Widget.QueueDraw();
        }
    }
}

internal static class DialogExtensions
{
    public static Adw.AlertDialog WithClose(this Adw.AlertDialog dialog)
    {
        dialog.AddResponse("close", L.T("Close"));
        dialog.CloseResponse = dialog.DefaultResponse = "close";
        return dialog;
    }
}
