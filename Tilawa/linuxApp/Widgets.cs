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

    public static void AccessibleName(Gtk.Widget widget, string name) => AccessibleText(widget, Gtk.AccessibleProperty.Label, name);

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
        if (string.IsNullOrEmpty(arabic)) button.Child = Label(text, "accent");
        else
        {
            var names = Horizontal(8);
            names.Append(Label(text, "accent"));
            names.Append(ArabicLabel(arabic, "dimmed"));
            button.Child = names;
        }
        button.AddCssClass("flat");
        button.AddCssClass("tilawa-link");
        button.OnClicked += (_, _) => action();
        return button;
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
        var status = Adw.StatusPage.New();
        status.IconName = icon;
        status.Title = title;
        status.Description = description;
        status.Child = action;
        status.Vexpand = true;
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
        private readonly bool compact;
        private readonly int boxW;
        private readonly int boxH;
        private readonly int basePx;
        private readonly int minPx;
        private string artworkName = "";
        private bool wraps;
        private int fittedPx;

        public Gtk.DrawingArea Widget { get; }

        public AvatarTile(int size, bool wide = false, bool cover = false)
        {
            compact = size < 60;
            var width = cover ? 260 : wide ? 200 : size;
            boxW = width - (compact ? 8 : 20);
            boxH = size - (compact ? 6 : 16);
            basePx = compact ? 18 : cover ? 94 : wide ? 46 : 36;
            minPx = compact ? 9 : 14;
            fittedPx = basePx;

            Widget = Gtk.DrawingArea.New();
            // A card's tile is at least as wide as a macOS card, which also keeps the reciter's name under it readable.
            Widget.SetSizeRequest(width, size);
            Widget.AddCssClass("tilawa-avatar");
            Widget.AddCssClass("tilawa-reciter-tile");
            if (compact) Widget.AddCssClass("compact");
            Widget.Valign = Gtk.Align.Center;
            Widget.SetDrawFunc((widget, cr, width, height) =>
            {
                if (artworkName.Length == 0) return;
                using var layout = widget.CreatePangoLayout(artworkName);
                layout.SetFontDescription(GetAvatarFont(fittedPx));
                layout.SetAlignment(Pango.Alignment.Center);
                if (wraps)
                {
                    layout.SetWidth(width * PangoScale);
                    layout.SetWrap(Pango.WrapMode.Word);
                    layout.SetAttributes(GetAvatarWrapAttrs());
                }
                layout.GetPixelExtents(out _, out var logical);
                SurahArtwork.GetWidgetColor(widget.Handle.DangerousGetHandle(), out var ink);
                SurahArtwork.ShowLayout(cr.Handle.DangerousGetHandle(), layout.Handle.DangerousGetHandle(),
                    (width - logical.Width) / 2.0 - logical.X, (height - logical.Height) / 2.0 - logical.Y, in ink);
            });
        }

        public void Bind(string name)
        {
            var nextWraps = !compact && name.Length > 12 && name.Contains(' ');
            var nextPx = FitReciterArtworkPx(Widget, name, basePx, minPx, boxW, boxH, nextWraps);
            if (artworkName == name && wraps == nextWraps && fittedPx == nextPx) return;
            artworkName = name;
            wraps = nextWraps;
            fittedPx = nextPx;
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
        if (Names.IsArabic(text)) tile.AddCssClass("tilawa-arabic");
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


    public static Gtk.MenuButton MenuButton(Gtk.Widget owner, string? icon, string label, Action<Gio.Menu, Action<Gio.Menu, string, Action>> populate)
    {
        var button = Gtk.MenuButton.New();
        if (icon != null) button.IconName = icon;
        button.TooltipText = label;
        button.AddCssClass("flat");
        button.Valign = Gtk.Align.Center;
        button.SetCreatePopupFunc(_ =>
        {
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
            owner.InsertActionGroup("local", actions);
            button.MenuModel = model;
            if (button.Popover is { } popover) popover.OnMap += (_, _) => NameMenuItems(popover);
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
        var click = Gtk.GestureClick.New();
        click.Button = 3;
        click.OnPressed += (_, _) => button.Popup();
        owner.AddController(click);
        var keys = Gtk.EventControllerKey.New();
        keys.OnKeyPressed += (_, args) =>
        {
            if (args.Keyval != 0xff67 && !(args.Keyval == 0xffc7 && args.State.HasFlag(Gdk.ModifierType.ShiftMask))) return false;
            button.Popup();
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
        popover.OnMap += (_, _) => NameMenuItems(popover);
        void Open(double x, double y)
        {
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
            owner.InsertActionGroup("context", actions);
            popover.MenuModel = model;
            var point = new Gdk.Rectangle { X = (int)x, Y = (int)y, Width = 1, Height = 1 };
            popover.SetPointingTo(point);
            popover.Popup();
        }
        var click = Gtk.GestureClick.New();
        click.Button = 3;
        click.OnPressed += (_, args) => Open(args.X, args.Y);
        owner.AddController(click);
        var press = Gtk.GestureLongPress.New();
        press.TouchOnly = true;
        press.OnPressed += (_, args) => Open(args.X, args.Y);
        owner.AddController(press);
        var keys = Gtk.EventControllerKey.New();
        keys.OnKeyPressed += (_, args) =>
        {
            if (args.Keyval != 0xff67 && !(args.Keyval == 0xffc7 && args.State.HasFlag(Gdk.ModifierType.ShiftMask))) return false;
            Open(owner.GetWidth() / 2.0, owner.GetHeight() / 2.0);
            return true;
        };
        owner.AddController(keys);
    }

    public static void DragRow(Gtk.ListBox list, Gtk.ListBoxRow row, string scope, string id, Action<string> drop) =>
        DragItem(row, scope, () => id, (from, _) => drop(from), () => list.SelectRow(row));

    public static void DragItem(Gtk.Widget row, string scope, Func<string> getId, Action<string, string> drop, Action? onDragBegin = null)
    {
        var drag = Gtk.DragSource.New();
        drag.Actions = Gdk.DragAction.Move;
        drag.PropagationPhase = Gtk.PropagationPhase.Capture;
        drag.OnPrepare += (_, _) =>
        {
            using var contents = new GObject.Value(scope + ":" + getId());
            return Gdk.ContentProvider.NewForValue(contents);
        };
        drag.OnDragBegin += (_, _) =>
        {
            onDragBegin?.Invoke();
            row.AddCssClass("tilawa-dragging");
            drag.SetIcon(Gtk.WidgetPaintable.New(row), 20, row.GetHeight() / 2);
        };
        drag.OnDragEnd += (_, _) => row.RemoveCssClass("tilawa-dragging");
        row.AddController(drag);

        var target = Gtk.DropTarget.New(GObject.Type.String, Gdk.DragAction.Move);
        target.Preload = true;
        static bool Accept(string? value, string scope, string id) =>
            value?.StartsWith(scope + ":", StringComparison.Ordinal) == true && value != scope + ":" + id;
        target.OnMotion += (_, _) =>
        {
            var value = target.Value?.GetString();
            var valid = value == null || Accept(value, scope, getId());
            if (valid) row.AddCssClass("tilawa-drop");
            return valid ? Gdk.DragAction.Move : 0;
        };
        target.OnLeave += (_, _) => row.RemoveCssClass("tilawa-drop");
        target.OnDrop += (_, args) =>
        {
            row.RemoveCssClass("tilawa-drop");
            var targetId = getId();
            var value = args.Value.GetString();
            if (value == null || !Accept(value, scope, targetId)) return false;
            var sourceId = value[(scope.Length + 1)..];
            // Rebuilding or mutating a list during the drop callback can dispose its controller.
            GLib.Functions.IdleAdd(200, () => { drop(sourceId, targetId); return false; });
            return true;
        };
        row.AddController(target);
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
