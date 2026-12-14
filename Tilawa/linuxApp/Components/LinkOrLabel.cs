using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

/// <summary>A link to a route, or plain text when the catalog no longer has its target. Rows rebind it.</summary>
internal sealed class LinkOrLabel
{
    private sealed class ClickState
    {
        public Action? OnClick;
    }

    private readonly ClickState state = new();
    private readonly Gtk.Button link;
    private readonly Gtk.Label linkLabel;
    private readonly Gtk.Label fallback;

    public Gtk.Box Root { get; } = Horizontal(0);
    public Gtk.Label LinkLabel => linkLabel;
    public Gtk.Label FallbackLabel => fallback;

    public LinkOrLabel(string fallbackStyle = "dimmed", string? extraClass = null, bool noneEllipsize = false)
    {
        link = Gtk.Button.New();
        link.AddCssClass("flat");
        link.AddCssClass("tilawa-link");
        if (extraClass != null) link.AddCssClass(extraClass);
        linkLabel = Label("", extraClass == "tilawa-row-title" ? null : "dimmed");
        if (noneEllipsize) linkLabel.Ellipsize = Pango.EllipsizeMode.None;
        link.Child = linkLabel;
        var clickState = state;
        link.OnClicked += (_, _) => clickState.OnClick?.Invoke();

        fallback = Label("", fallbackStyle);
        if (extraClass != null) fallback.AddCssClass(extraClass);
        if (noneEllipsize) fallback.Ellipsize = Pango.EllipsizeMode.None;

        Root.Append(link);
        Root.Append(fallback);
    }

    public void Bind(string text, Action? onClick)
    {
        state.OnClick = onClick;
        var isLink = onClick != null;
        if (link.Visible != isLink) link.Visible = isLink;
        if (fallback.Visible == isLink) fallback.Visible = !isLink;
        UpdateLabel(isLink ? linkLabel : fallback, text);
    }
}
