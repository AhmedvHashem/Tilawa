using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using TilawaWindows.Platform;

namespace TilawaWindows.Library;

/// <summary>A saved surah in one edition: what history and collections keep.</summary>
public sealed record Recording(
    string Provider, int EditionId, int ChapterId, int ReciterId,
    string ReciterName, string Style, string Riwayah, string? Revision,
    string? ReciterArabicName = null, string? ArabicStyle = null, string? ArabicRiwayah = null)
{
    /// <summary>Mirrors the shared core's SurahRecording.sameTrack: one surah in one provider edition.</summary>
    public bool SameTrack(Recording? other) =>
        other is not null && Provider == other.Provider && EditionId == other.EditionId && ChapterId == other.ChapterId;

    // Recordings saved before the Arabic interface have no Arabic snapshots and show in English.
    public string DisplayReciterName => L.IsArabic ? ReciterArabicName ?? ReciterName : ReciterName;
    // An import keeps its title where a surah keeps its style, so it is named for what it is.
    public string DisplayStyle => IsImport ? L.T("Imported recording") : L.IsArabic ? ArabicStyle ?? Style : Style;
    public string RiwayahShortName => Text.ShortRiwayah(L.IsArabic ? ArabicRiwayah ?? Riwayah : Riwayah);

    public TrackKey Key => new(Provider, EditionId, ChapterId);

    /// <summary>A recording imported from a link: one file under a local id, not a catalog surah.</summary>
    public bool IsImport => Provider.StartsWith(LibraryModels.ImportProvider, StringComparison.Ordinal);

    /// <summary>The names as the downloads engine keeps them.</summary>
    public RecordingNames Names => new(Provider, EditionId, ChapterId, ReciterId, ReciterName, Style, Riwayah, Revision,
        ReciterArabicName, ArabicStyle, ArabicRiwayah);

    public static Recording From(RecordingNames names) => new(
        names.Provider, names.EditionId, names.ChapterId, names.ReciterId, names.ReciterName, names.Style, names.Riwayah,
        names.Revision, names.ReciterArabicName, names.ArabicStyle, names.ArabicRiwayah);

    internal static Recording From(SurahRecording native) => new(
        native.Provider, native.EditionId, native.ChapterId, native.ReciterId,
        native.ReciterName, native.Style, native.Riwayah, native.Revision,
        native.ReciterArabicName, native.ArabicStyle, native.ArabicRiwayah);

    internal SurahRecording ToNative() =>
        new(EditionId, ChapterId, ReciterId, ReciterName, Style, Riwayah, Provider, Revision,
            ReciterArabicName, ArabicStyle, ArabicRiwayah);
}

/// <summary>The queue saved at quit, at the most recently played surah, which a relaunch restores.</summary>
public sealed record SavedQueue(IReadOnlyList<Recording> Recordings, int Index)
{
    internal static SavedQueue? From(Tilawa.Core.Domain.Model.SavedQueue? native)
    {
        if (native == null) return null;
        using (native)
        {
            var recordings = native.Recordings;
            try { return new SavedQueue(recordings.Select(Recording.From).ToList(), native.Index); }
            finally { foreach (var recording in recordings) recording.Dispose(); }
        }
    }
}

public sealed record Session(Recording Recording, long PositionMs, long DurationMs, int? Ayah, double HeardFraction, long LastPlayedAtMs)
{
    internal static Session From(ListeningSession native)
    {
        using var recording = native.Recording;
        return new Session(Recording.From(recording), native.PositionMs, native.DurationMs, native.Ayah,
            native.HeardFraction, native.LastPlayedAtMs);
    }

    /// <summary>The shared core's rule: from the top once heard, or when the edition's audio master changed.</summary>
    public long ResumePositionMs(string currentRevision)
    {
        using var recording = Recording.ToNative();
        using var native = new ListeningSession(recording, PositionMs, DurationMs, Ayah, HeardFraction, LastPlayedAtMs);
        return native.ResumePositionMs(currentRevision);
    }
}

public sealed record CollectionEntry(Recording Recording, long AddedAtMs);

public sealed record FavoriteReciterInfo(string Provider, int ReciterId, string Name, long AddedAtMs, string? ArabicName = null, string? ArtworkName = null)
{
    public string DisplayName => L.IsArabic ? ArabicName ?? Name : Name;
    public string TileArtwork => ArtworkName ?? ArabicName ?? Name;
}

public sealed record CollectionInfo(
    string Id, string Name, IReadOnlyList<CollectionEntry> Items, long UpdatedAtMs,
    IReadOnlyList<FavoriteReciterInfo> Reciters, bool IsFavorites)
{
    /// <summary>The name to show: Favorites in the interface language, otherwise the listener's own name.</summary>
    public string Title => IsFavorites ? L.T("Favorites") : Name;


    internal static CollectionInfo From(RecitationCollection native)
    {
        IReadOnlyList<CollectionItem>? items = null;
        IReadOnlyList<FavoriteReciter>? reciters = null;
        try
        {
            items = native.Items;
            reciters = native.Reciters;
            return new CollectionInfo(
                native.Id,
                native.Name,
                items.Select(item =>
                {
                    using var recording = item.Recording;
                    return new CollectionEntry(Recording.From(recording), item.AddedAtMs);
                }).ToList(),
                native.UpdatedAtMs,
                reciters.Select(r => new FavoriteReciterInfo(r.Provider, r.ReciterId, r.Name, r.AddedAtMs, r.ArabicName, r.ArtworkName)).ToList(),
                native.IsFavorites);
        }
        finally
        {
            if (items != null) foreach (var item in items) item.Dispose();
            if (reciters != null) foreach (var reciter in reciters) reciter.Dispose();
        }
    }
}
