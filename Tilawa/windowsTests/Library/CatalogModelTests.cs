using CoreRecitationEdition = Tilawa.Core.Domain.Model.RecitationEdition;
using CoreRiwayah = Tilawa.Core.Domain.Model.Riwayah;
using TilawaWindows;
using TilawaWindows.Features.Reciters;
using TilawaWindows.Library;

namespace TilawaWindowsTests;

public static partial class Program
{
    private static void TestManagedEditionModel()
    {
        L.Start("en");
        using var riwayah = new CoreRiwayah(1, "Ḥafṣ ʿan ʿĀṣim", "حفص عن عاصم");
        using var nativeEdition = new CoreRecitationEdition(
            id: 123,
            reciterId: 123,
            riwayah: riwayah,
            style: "Murattal",
            serverBaseUrl: "https://server8.mp3quran.net/afs/",
            availableSurahs: new HashSet<int> { 1, 2, 114 },
            hasTiming: true,
            isFeatured: true,
            provider: "mp3quran.net",
            revision: "mp3quran.net:123:https://server8.mp3quran.net/afs",
            arabicStyle: "مرتل");
        var edition = new EditionItem(nativeEdition);
        foreach (var ch in new[] { 1, 12, 114 })
        {
            Assert(edition.AudioUrl(ch) == nativeEdition.AudioUrl(ch), $"Pure C# AudioUrl matches core for surah {ch}");
            Assert(EditionItem.FormatAudioUrl("https://server8.mp3quran.net/afs", ch) == nativeEdition.AudioUrl(ch),
                $"Normalized base URL formats surah {ch} identically");
        }
        var reciter = new ReciterItem
        {
            Id = 123,
            Name = "Mishary Rashid Alafasy",
            ArabicName = "مشاري راشد العفاسي",
            Provider = "mp3quran.net",
            ArtworkName = "العفاسي",
        };
        var other = new ReciterItem
        {
            Id = reciter.Id, Provider = "other", Name = reciter.Name,
            ArabicName = reciter.ArabicName, ArtworkName = reciter.ArtworkName,
        };
        var calls = 0;
        var model = new TilawaWindows.Features.Reciters.RecitersViewModel((riwayahId, style, sync) =>
        {
            calls++;
            return (riwayahId, style, sync) == ("1", "Murattal", true)
                ? new() { [(reciter.Provider, reciter.Id)] = edition } : new();
        });
        ReciterItem[] reciters = [reciter, other];
        Assert(model.Filter(reciters, "Alafasy", 1, "Murattal", true).Single() == reciter &&
            model.SelectedEdition(reciter) == edition && model.SelectedEdition(other) == null,
            "Filter selects one recording by provider and reciter");
        Assert(model.Filter(reciters, "العفاسي", 1, "Murattal", true).Single() == reciter && calls == 1,
            "Arabic search reuses the selected recordings");
        Assert(model.Filter(reciters, "", 1, "Mujawwad", true).Count == 0 && calls == 2,
            "Chip change replaces the old selection");
        Assert(model.Filter(reciters, "", null, null, false).Count == 2 && model.SelectedEdition(reciter) == null,
            "Clearing filters restores the catalog");

        using var nativeRec = nativeEdition.Recording(1, reciter.Name, reciter.ArabicName);
        var expected = Recording.From(nativeRec);
        var actual = edition.Recording(1, reciter);
        Assert(actual == expected, "Pure C# EditionItem.Recording matches core snapshot");

        L.Start("ar");
        Assert(edition.AudioUrl(1) == nativeEdition.AudioUrl(1), "AudioUrl keeps ASCII digits under Arabic locale");
        L.Start("en");
    }
}
