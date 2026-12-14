using System.Collections;
using System.Numerics;

namespace Tilawa.Linux;

internal readonly record struct CatalogKey(string Provider, int Id);

internal readonly struct SurahBitSet : IReadOnlySet<int>
{
    private readonly ulong low;
    private readonly ulong high;

    public SurahBitSet(ulong low, ulong high)
    {
        this.low = low;
        this.high = high;
        Count = BitOperations.PopCount(low) + BitOperations.PopCount(high);
    }

    public int Count { get; }

    public bool Contains(int item)
    {
        if ((uint)(item - 1) >= 114u) return false;
        var bit = item - 1;
        return bit < 64 ? (low & (1UL << bit)) != 0 : (high & (1UL << (bit - 64))) != 0;
    }

    public IEnumerator<int> GetEnumerator()
    {
        for (var bit = 0; bit < 64; bit++)
            if ((low & (1UL << bit)) != 0) yield return bit + 1;
        for (var bit = 0; bit < 50; bit++)
            if ((high & (1UL << bit)) != 0) yield return bit + 65;
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    public bool IsProperSubsetOf(IEnumerable<int> other) => new HashSet<int>(this).IsProperSubsetOf(other);
    public bool IsProperSupersetOf(IEnumerable<int> other) => new HashSet<int>(this).IsProperSupersetOf(other);
    public bool IsSubsetOf(IEnumerable<int> other) => new HashSet<int>(this).IsSubsetOf(other);
    public bool IsSupersetOf(IEnumerable<int> other) => new HashSet<int>(this).IsSupersetOf(other);
    public bool Overlaps(IEnumerable<int> other) => other.Any(Contains);
    public bool SetEquals(IEnumerable<int> other) => new HashSet<int>(this).SetEquals(other);
}

internal sealed record ReciterInfo(CatalogKey Key, string Name, string Arabic, string ArtworkName)
{
    /// <summary>The name in the interface language.</summary>
    public string DisplayName => L.IsArabic ? Arabic : Name;

    /// <summary>The Arabic name beside the display name; none in the Arabic interface.</summary>
    public string? SecondaryName => null;

    public string NameKey { get; } = Text.SearchKey(Name);
    public string ArabicKey { get; } = Text.SearchKey(Arabic);
}

internal sealed record ChapterInfo(int Id, string Name, string Translation, string Arabic, int Ayahs)
{
    public string DisplayName => L.IsArabic ? Arabic : Name;

    /// <summary>The Arabic name beside the display name; none in the Arabic interface.</summary>
    public string? SecondaryName => L.IsArabic ? null : Arabic;

    public string NameKey { get; } = Text.SearchKey(Name);
    public string TranslationKey { get; } = Text.SearchKey(Translation);
    public string ArabicKey { get; } = Text.SearchKey(Arabic);
}

/// <summary>One recording edition. <c>Riwayah</c> and <c>Style</c> are English, and filter and sort.</summary>
internal sealed record EditionInfo(
    CatalogKey Key, CatalogKey Reciter, string Riwayah, string Style, string Revision,
    IReadOnlySet<int> Available, bool Timed, bool Featured, RecitationEdition Core,
    int? RiwayahId, string ArabicRiwayah, string ArabicStyle, string? Variant, string? ArabicVariant)
{
    public string DisplayRiwayah => L.IsArabic ? ArabicRiwayah : Riwayah;
    public string DisplayStyle => L.IsArabic ? ArabicStyle : Style;
    public string RecordingName
    {
        get
        {
            var note = L.IsArabic ? ArabicVariant : Variant;
            return L.Digits(string.IsNullOrWhiteSpace(note) ? DisplayStyle : $"{DisplayStyle} · {note}");
        }
    }
}
