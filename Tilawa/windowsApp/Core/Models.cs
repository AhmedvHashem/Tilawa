using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace TilawaWindows.Core;

/// <summary>Compact 114-bit surah availability set: O(1) Contains and Count with zero per-surah FFI marshalling.</summary>
public sealed class SurahBitSet(ulong low, ulong high) : IReadOnlySet<int>
{
    private readonly ulong _low = low;
    private readonly ulong _high = high;

    public int Count { get; } = BitOperations.PopCount(low) + BitOperations.PopCount(high);

    public bool Contains(int item) => item switch
    {
        >= 1 and <= 64 => ((_low >> (item - 1)) & 1UL) != 0,
        >= 65 and <= 114 => ((_high >> (item - 65)) & 1UL) != 0,
        _ => false,
    };

    public IEnumerator<int> GetEnumerator()
    {
        var low = _low;
        while (low != 0)
        {
            var bit = BitOperations.TrailingZeroCount(low);
            yield return bit + 1;
            low &= low - 1;
        }
        var high = _high;
        while (high != 0)
        {
            var bit = BitOperations.TrailingZeroCount(high);
            yield return bit + 65;
            high &= high - 1;
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    public bool IsProperSubsetOf(IEnumerable<int> other) => new HashSet<int>(this).IsProperSubsetOf(other);
    public bool IsProperSupersetOf(IEnumerable<int> other) => new HashSet<int>(this).IsProperSupersetOf(other);
    public bool IsSubsetOf(IEnumerable<int> other) => new HashSet<int>(this).IsSubsetOf(other);
    public bool IsSupersetOf(IEnumerable<int> other) => new HashSet<int>(this).IsSupersetOf(other);
    public bool Overlaps(IEnumerable<int> other) => other.Any(Contains);
    public bool SetEquals(IEnumerable<int> other) => new HashSet<int>(this).SetEquals(other);
}

// The generated bindings hand out native handles with no finalizer. The app keeps the
// catalog's handles for the session and copies everything else into these plain values,
// disposing the handles at once.

/// <summary>One reciter in the catalog.</summary>
public sealed class ReciterItem
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string ArabicName { get; init; }
    public required string Provider { get; init; }
    public required string ArtworkName { get; init; }

    /// <summary>The name in the interface language.</summary>
    public string DisplayName => L.IsArabic ? ArabicName : Name;

    /// <summary>The Arabic name beside the display name; none in the Arabic interface.</summary>
    public string? SecondaryName => L.IsArabic ? null : ArabicName;

    internal static ReciterItem From(Reciter reciter) => new()
    {
        Id = reciter.Id,
        Name = reciter.Name,
        ArabicName = reciter.ArabicName,
        Provider = reciter.Provider,
        ArtworkName = reciter.ArtworkName,
    };
}

/// <summary>One recording edition: a reciter's riwayah and style.</summary>
public sealed class EditionItem : IDisposable
{
    private readonly RecitationEdition _native;
    private readonly ConcurrentDictionary<int, string> _audioUrls = new();
    private bool _disposed;

    internal EditionItem(RecitationEdition native)
    {
        _native = native;
        Id = native.Id;
        ReciterId = native.ReciterId;
        using var riwayah = native.Riwayah;
        RiwayahId = riwayah.Id;
        RiwayahName = riwayah.Name;
        RiwayahDisplayName = L.IsArabic ? riwayah.ArabicName : RiwayahName;
        RiwayahShortName = Text.ShortRiwayah(RiwayahDisplayName);
        Style = native.Style;
        ArabicStyle = native.ArabicStyle;
        var note = L.IsArabic ? native.ArabicVariant : native.Variant;
        RecordingName = L.Digits(string.IsNullOrWhiteSpace(note) ? DisplayStyle : $"{DisplayStyle} · {note}");
        AvailableSurahs = new SurahBitSet((ulong)native.AvailableSurahsLow, (ulong)native.AvailableSurahsHigh);
        HasTiming = native.HasTiming;
        IsFeatured = native.IsFeatured;
        Provider = native.Provider;
        Revision = native.Revision;
    }

    public int Id { get; }
    public int ReciterId { get; }
    public int? RiwayahId { get; }
    public string RiwayahName { get; }
    public string RiwayahDisplayName { get; }
    public string RiwayahShortName { get; }
    /// <summary>The English style, which filters and sorts; <see cref="DisplayStyle"/> is what shows.</summary>
    public string Style { get; }
    public string ArabicStyle { get; }
    public string DisplayStyle => L.IsArabic ? ArabicStyle : Style;
    public string RecordingName { get; }
    public IReadOnlySet<int> AvailableSurahs { get; }
    public bool HasTiming { get; }
    public bool IsFeatured { get; }
    public string Provider { get; }
    public string Revision { get; }

    /// <summary>The surah's continuous audio file, built by the shared core.</summary>
    public string AudioUrl(int chapterId)
    {
        if (!_audioUrls.TryGetValue(chapterId, out var url))
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            url = _native.AudioUrl(chapterId);
            _audioUrls[chapterId] = url;
        }
        return url;
    }

    /// <summary>A provider- and revision-scoped snapshot for history and collections.</summary>
    public Recording Recording(int chapterId, ReciterItem reciter)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        using var native = _native.Recording(chapterId, reciter.Name, reciter.ArabicName);
        return Core.Recording.From(native);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _native.Dispose();
    }
}

public sealed class ChapterItem
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string TranslatedName { get; init; }
    public required string ArabicName { get; init; }
    public required int VersesCount { get; init; }

    public string DisplayName => L.IsArabic ? ArabicName : Name;

    /// <summary>The Arabic name beside the display name; none in the Arabic interface.</summary>
    public string? SecondaryName => L.IsArabic ? null : ArabicName;

    internal static ChapterItem From(Chapter chapter) => new()
    {
        Id = chapter.Id,
        Name = chapter.Name,
        TranslatedName = chapter.TranslatedName,
        ArabicName = chapter.ArabicName,
        VersesCount = chapter.VersesCount,
    };
}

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
    public string DisplayStyle => L.IsArabic ? ArabicStyle ?? Style : Style;
    public string RiwayahShortName => Text.ShortRiwayah(L.IsArabic ? ArabicRiwayah ?? Riwayah : Riwayah);

    internal static Recording From(SurahRecording native) => new(
        native.Provider, native.EditionId, native.ChapterId, native.ReciterId,
        native.ReciterName, native.Style, native.Riwayah, native.Revision,
        native.ReciterArabicName, native.ArabicStyle, native.ArabicRiwayah);

    internal SurahRecording ToNative() =>
        new(EditionId, ChapterId, ReciterId, ReciterName, Style, Riwayah, Provider, Revision,
            ReciterArabicName, ArabicStyle, ArabicRiwayah);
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

/// <summary>One surah in one edition, ready to play.</summary>
public sealed class QueueItem(ReciterItem reciter, EditionItem edition, ChapterItem chapter)
{
    private Recording? _recording;

    public ReciterItem Reciter { get; } = reciter;
    public EditionItem Edition { get; } = edition;
    public ChapterItem Chapter { get; } = chapter;
    public Recording Recording => _recording ??= Edition.Recording(Chapter.Id, Reciter);
    public string AudioUrl => Edition.AudioUrl(Chapter.Id);
}

/// <summary>One place in the queue. Its id keeps a repeated recording distinct.</summary>
public sealed class QueueEntry(QueueItem item)
{
    public Guid Id { get; } = Guid.NewGuid();
    public QueueItem Item { get; } = item;
}
