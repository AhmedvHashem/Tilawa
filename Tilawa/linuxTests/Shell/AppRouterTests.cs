using Tilawa.Linux;
using static TilawaLinuxTests.Program;

namespace TilawaLinuxTests;

internal static class AppRouterTests
{
    public static void Run()
    {
        var router = new AppRouter();
        CatalogKey first = new("mp3quran", 1), second = new("mp3quran", 2);
        Assert(router.At(AppRouter.Home) && !router.Searchable, "The window opens on Home, which has no search");

        router.Page.Scroll = 120;
        Assert(router.Push(first) && router.Push(second), "Opening reciters adds them to Home's path");
        router.Page.Query = "fatiha";
        Assert(!router.Push(first) && router.Current?.Key == first, "Opening a reciter already on the path returns to it");
        Assert(router.Push(second) && router.Page.Query == "fatiha", "A reciter opened again keeps what its page last showed");

        router.Select(AppRouter.History);
        Assert(router.At(AppRouter.History) && router.Searchable, "Another destination shows its own root");
        router.Select(AppRouter.Home);
        Assert(router.Current?.Key == second, "Returning to a destination returns to its open reciter");
        router.Back();
        router.Back();
        Assert(router.At(AppRouter.Home) && router.Page.Scroll == 120, "Back returns to the destination and its scroll position");
        router.Back();
        Assert(router.At(AppRouter.Home), "Back at a destination's root stays there");

        router.Push(first);
        router.Select(AppRouter.Home);
        Assert(router.At(AppRouter.Home), "Selecting the current destination returns it to its root");

        router.Select(AppRouter.Collection("favorites"));
        Assert(router.IsCollection && router.CollectionId == "favorites" && router.Searchable, "A collection is a searchable destination");
        Assert(AppRouter.CollectionIdOf(AppRouter.History) == null, "Only collection destinations name a collection");
    }
}
