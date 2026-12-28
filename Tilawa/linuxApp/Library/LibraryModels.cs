using Tilawa.Core.Api;

namespace Tilawa.Linux;

internal sealed record Recording(
    CatalogKey Edition, int ChapterId, CatalogKey Reciter, string ReciterName, string Style, string Riwayah, string? Revision,
    string? ReciterArabicName = null, string? ArabicStyle = null, string? ArabicRiwayah = null)
{
    public (CatalogKey Edition, int Chapter) Key => (Edition, ChapterId);

    /// <summary>The surah as the downloads engine names it.</summary>
    public TrackKey DownloadKey => new(Edition.Provider, Edition.Id, ChapterId);
    public RecordingNames Names => new(Edition.Provider, Edition.Id, ChapterId, Reciter.Id, ReciterName, Style, Riwayah, Revision,
        ReciterArabicName, ArabicStyle, ArabicRiwayah);
    public static Recording From(RecordingNames names) => new(
        new(names.Provider, names.EditionId), names.ChapterId, new(names.Provider, names.ReciterId),
        names.ReciterName, names.Style, names.Riwayah, names.Revision, names.ReciterArabicName, names.ArabicStyle, names.ArabicRiwayah);

    // Recordings saved before the Arabic interface have no Arabic snapshots and show in English.
    public string DisplayReciterName => L.IsArabic ? ReciterArabicName ?? ReciterName : ReciterName;
    public string DisplayStyle => L.IsArabic ? ArabicStyle ?? Style : Style;
    public string DisplayRiwayah => L.IsArabic ? ArabicRiwayah ?? Riwayah : Riwayah;

    public SurahRecording ToCore() => new(Edition.Id, ChapterId, Reciter.Id, ReciterName, Style, Riwayah, Edition.Provider, Revision,
        ReciterArabicName, ArabicStyle, ArabicRiwayah);

    public static Recording Read(SurahRecording value) => new(
        new(value.Provider, value.EditionId), value.ChapterId, new(value.Provider, value.ReciterId),
        value.ReciterName, value.Style, value.Riwayah, value.Revision,
        value.ReciterArabicName, value.ArabicStyle, value.ArabicRiwayah);
}

internal sealed record Session(Recording Recording, long Position, long Duration, int? Ayah, double Heard, long PlayedAt);
/// <summary>The queue saved at quit, at the most recently played surah, which a relaunch restores.</summary>
internal sealed record SavedQueue(Recording[] Recordings, int Index);
internal sealed record SavedReciter(CatalogKey Key, string Name, string? Arabic = null, string? Artwork = null)
{
    public string DisplayName => L.IsArabic ? Arabic ?? Name : Name;
    public string ArtworkName => Artwork ?? Arabic ?? Name;
}
internal sealed record SavedTrack(Recording Recording, long AddedAt);
internal sealed record Collection(string Id, string Name, long UpdatedAt, SavedTrack[] Items, SavedReciter[] Reciters)
{
    public bool IsFavorites => Id == RecitationCollection.FavoritesId;
    /// <summary>The name to show: Favorites in the interface language, or the listener's own name.</summary>
    public string Title => IsFavorites ? L.T("Favorites") : Name;
}

/// <summary>Values the shared core hands over.</summary>
internal static class CoreValues
{
    /// <summary>Projects core values, then disposes their native handles.</summary>
    internal static TOut[] Copy<TIn, TOut>(IReadOnlyList<TIn> values, Func<TIn, TOut> project) where TIn : IDisposable
    {
        try { return values.Select(project).ToArray(); }
        finally { foreach (var value in values) value.Dispose(); }
    }

    /// <summary>The time the core stores: Unix milliseconds.</summary>
    internal static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
}
