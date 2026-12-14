namespace Tilawa.Linux;

/// <summary>Column widths shared by the surah rows of one collection list, so the rows line up.</summary>
internal sealed class CollectionColumns(bool showsAdded)
{
    public Gtk.SizeGroup Surah { get; } = Gtk.SizeGroup.New(Gtk.SizeGroupMode.Horizontal);
    public Gtk.SizeGroup Reciter { get; } = Gtk.SizeGroup.New(Gtk.SizeGroupMode.Horizontal);
    public Gtk.SizeGroup Riwayah { get; } = Gtk.SizeGroup.New(Gtk.SizeGroupMode.Horizontal);
    public Gtk.SizeGroup Recording { get; } = Gtk.SizeGroup.New(Gtk.SizeGroupMode.Horizontal);
    public Gtk.SizeGroup Ayat { get; } = Gtk.SizeGroup.New(Gtk.SizeGroupMode.Horizontal);
    public Gtk.SizeGroup Time { get; } = Gtk.SizeGroup.New(Gtk.SizeGroupMode.Horizontal);
    public Gtk.SizeGroup? Added { get; } = showsAdded ? Gtk.SizeGroup.New(Gtk.SizeGroupMode.Horizontal) : null;
}
