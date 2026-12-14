using CoreCollection = Tilawa.Core.Domain.Model.RecitationCollection;
using CoreQuranLibrary = Tilawa.Core.Api.QuranLibrary;
using TilawaWindows;
using TilawaWindows.Library;

namespace TilawaWindowsTests;

public static partial class Program
{
    private static CollectionInfo Favorites(CoreQuranLibrary library) => library.Collections().Select(c =>
    {
        using (c) return CollectionInfo.From(c);
    }).Single(c => c.IsFavorites);

    private static IEnumerable<int> DisplayedFavorites(CoreQuranLibrary library) =>
        CollectionOrder.Display(Favorites(library).Items, favorites: true).Select(item => item.Recording.ChapterId);

    private static void TestLocalCollectionsStore(string tempDir)
    {
        using var library = new CoreQuranLibrary();
        using var created = library.CreateCollection("Parity Test", 1_000_000);
        Assert(created != null, "Local collection creation succeeds");
        Assert(Directory.Exists(Path.Combine(tempDir, "Tilawa")), "Isolated test storage used");
        var colId = created!.Id;

        var recA = new Recording("mp3quran", 1, 1, 1, "Reciter A", "Murattal", "Hafs", "r1");
        var recB = new Recording("mp3quran", 2, 2, 1, "Reciter A", "Murattal", "Hafs", "r1");
        using var nC = (recA with { ChapterId = 3 }).ToNative();
        using (var nA = recA.ToNative())
        using (var nB = recB.ToNative())
        {
            Assert(library.AddToCollection(colId, nA, 1_000_010), "Add first recording");
            Assert(library.AddToCollection(colId, nB, 1_000_020), "Add second recording");
            Assert(library.AddToCollection(CoreCollection.FavoritesId, nA, 1_000_030), "Add first favorite");
            Assert(library.AddToCollection(CoreCollection.FavoritesId, nB, 1_000_040), "Add second favorite");
            Assert(library.AddToCollection(CoreCollection.FavoritesId, nC, 1_000_045), "Add third favorite");
        }

        var fav = Favorites(library);
        Assert(DisplayedFavorites(library).SequenceEqual(new[] { 3, 2, 1 }), "Favorites displays newest first");
        var storedOrder = fav.Items.Select(i => i.Recording).ToList();
        var move = CollectionOrder.Move(storedOrder, recA, recA with { ChapterId = 3 }, (x, y) => x.SameTrack(y));
        Assert(move != null && library.MoveCollectionItem(fav.Id, move.Value.From, move.Value.To, 1_000_050), "MoveCollectionItem reorders Favorites safely");
        Assert(library.DeleteCollection(colId), "Cleanup test collection");
    }
}
