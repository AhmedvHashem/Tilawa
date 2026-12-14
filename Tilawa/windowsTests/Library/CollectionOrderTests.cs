using System.Collections.ObjectModel;
using System.Collections.Specialized;
using TilawaWindows;
using TilawaWindows.DesignSystem;
using TilawaWindows.Library;

namespace TilawaWindowsTests;

public static partial class Program
{
    private static void TestCollectionOrder()
    {
        var stored = new[] { "first", "second", "third" };
        var regular = CollectionOrder.Display(stored, favorites: false);
        Assert(regular.SequenceEqual(stored), "Regular collection preserves storage order");

        string[] thirdFirst = ["third", "second", "first"];
        var fav = CollectionOrder.Display(stored, favorites: true);
        Assert(fav.SequenceEqual(thirdFirst), "Favorites reverses storage order");

        var move = CollectionOrder.Move(stored, "third", "first", string.Equals);
        Assert(move == (2, 0), "Move resolves displayed source/target to stored indices");
        Assert(CollectionOrder.Move(stored, "first", "first", string.Equals) == null, "Same item move returns null");
        Assert(CollectionOrder.Move(stored, "missing", "first", string.Equals) == null, "Missing source returns null");
    }

    private static void TestRowUpdates()
    {
        var rows = new ObservableCollection<string> { "a", "b", "c", "d" };
        var changes = new List<NotifyCollectionChangedAction>();
        rows.CollectionChanged += (_, e) => changes.Add(e.Action);
        rows.Move(1, 2);
        changes.Clear();
        CollectionOrder.UpdateRows(rows, new[] { "a", "c", "b", "d" });
        Assert(changes.Count == 0, "A completed drag does not republish the list");
        CollectionOrder.UpdateRows(rows, new[] { "a", "b", "d" });
        Assert(changes.SequenceEqual(new[] { NotifyCollectionChangedAction.Remove }) && rows[1] == "b",
            "Removing one favorite keeps its neighbors intact");
        CollectionOrder.UpdateRows(rows, new[] { "x", "a", "b", "d" });
        Assert(changes.Count == 2 && changes[1] == NotifyCollectionChangedAction.Add && rows[0] == "x",
            "A new favorite inserts at the front");
        CollectionOrder.UpdateRows(rows, new[] { "d", "a", "x", "b" });
        Assert(rows.SequenceEqual(new[] { "d", "a", "x", "b" }), "Reordered rows follow the new display order");
        CollectionOrder.UpdateRows(rows, new[] { "e", "f" });
        Assert(rows.SequenceEqual(new[] { "e", "f" }) && !changes.Contains(NotifyCollectionChangedAction.Reset),
            "Switching to a shorter edition does not reset the source");
    }
}
