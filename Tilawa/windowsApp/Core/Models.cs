using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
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
    private string? _nameKey;
    private string? _arabicKey;

    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string ArabicName { get; init; }
    public required string Provider { get; init; }
    public required string ArtworkName { get; init; }

    public string NameKey { get => _nameKey ??= Text.SearchKey(Name); init => _nameKey = value; }
    public string ArabicKey { get => _arabicKey ??= Text.SearchKey(ArabicName); init => _arabicKey = value; }

    /// <summary>The name in the interface language.</summary>
    public string DisplayName => L.IsArabic ? ArabicName : Name;

    /// <summary>The Arabic name beside the display name; none in the Arabic interface.</summary>
    public string? SecondaryName => null;

    internal static ReciterItem From(Reciter reciter)
    {
        var name = reciter.Name;
        var arabicName = reciter.ArabicName;
        return new()
        {
            Id = reciter.Id,
            Name = name,
            ArabicName = arabicName,
            Provider = reciter.Provider,
            ArtworkName = reciter.ArtworkName,
            NameKey = Text.SearchKey(name),
            ArabicKey = Text.SearchKey(arabicName),
        };
    }
}

/// <summary>One recording edition: a reciter's riwayah and style.</summary>
public sealed class EditionItem
{
    private readonly ConcurrentDictionary<int, string> _audioUrls = new();

    internal EditionItem(RecitationEdition native)
    {
        Id = native.Id;
        ReciterId = native.ReciterId;
        using var riwayah = native.Riwayah;
        RiwayahId = riwayah.Id;
        RiwayahIdKey = RiwayahId?.ToString(CultureInfo.InvariantCulture) ?? "";
        RiwayahName = riwayah.Name;
        ArabicRiwayah = riwayah.ArabicName;
        RiwayahDisplayName = L.IsArabic ? ArabicRiwayah : RiwayahName;
        RiwayahShortName = Text.ShortRiwayah(RiwayahDisplayName);
        Style = native.Style;
        ArabicStyle = native.ArabicStyle;
        var note = L.IsArabic ? native.ArabicVariant : native.Variant;
        RecordingName = L.Digits(string.IsNullOrWhiteSpace(note) ? DisplayStyle : $"{DisplayStyle} · {note}");
        ServerBaseUrl = NormalizeServerBaseUrl(native.ServerBaseUrl);
        AvailableSurahs = new SurahBitSet((ulong)native.AvailableSurahsLow, (ulong)native.AvailableSurahsHigh);
        HasTiming = native.HasTiming;
        IsFeatured = native.IsFeatured;
        Provider = native.Provider;
        Revision = native.Revision;

        StyleKey = Text.SearchKey(Style);
        ArabicStyleKey = Text.SearchKey(ArabicStyle);
        RiwayahNameKey = Text.SearchKey(RiwayahName);
        ArabicRiwayahKey = Text.SearchKey(ArabicRiwayah);
        RiwayahDisplayKey = L.IsArabic ? ArabicRiwayahKey : RiwayahNameKey;
    }

    public int Id { get; }
    public int ReciterId { get; }
    public int? RiwayahId { get; }
    internal string RiwayahIdKey { get; }
    public string RiwayahName { get; }
    public string ArabicRiwayah { get; }
    public string RiwayahDisplayName { get; }
    public string RiwayahShortName { get; }
    /// <summary>The English style, which filters and sorts; <see cref="DisplayStyle"/> is what shows.</summary>
    public string Style { get; }
    public string ArabicStyle { get; }
    public string DisplayStyle => L.IsArabic ? ArabicStyle : Style;
    public string RecordingName { get; }
    public string ServerBaseUrl { get; }
    public IReadOnlySet<int> AvailableSurahs { get; }
    public bool HasTiming { get; }
    public bool IsFeatured { get; }
    public string Provider { get; }
    public string Revision { get; }

    internal string StyleKey { get; }
    internal string ArabicStyleKey { get; }
    internal string RiwayahNameKey { get; }
    internal string ArabicRiwayahKey { get; }
    internal string RiwayahDisplayKey { get; }

    internal static string NormalizeServerBaseUrl(string serverBaseUrl) =>
        serverBaseUrl.EndsWith('/') ? serverBaseUrl : $"{serverBaseUrl}/";

    internal static string FormatAudioUrl(string serverBaseUrl, int chapterId) =>
        string.Create(CultureInfo.InvariantCulture, $"{NormalizeServerBaseUrl(serverBaseUrl)}{chapterId:D3}.mp3");

    /// <summary>The surah's continuous audio file, formatted identically to the shared core without FFI.</summary>
    public string AudioUrl(int chapterId) =>
        _audioUrls.GetOrAdd(chapterId, id => string.Create(CultureInfo.InvariantCulture, $"{ServerBaseUrl}{id:D3}.mp3"));

    /// <summary>A provider- and revision-scoped snapshot for history and collections, built without FFI.</summary>
    public Recording Recording(int chapterId, ReciterItem reciter) => new(
        Provider, Id, chapterId, ReciterId,
        reciter.Name, Style, RiwayahName, Revision,
        reciter.ArabicName, ArabicStyle, ArabicRiwayah);
}

public sealed class ChapterItem
{
    private string? _nameKey;
    private string? _translatedKey;
    private string? _arabicKey;

    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string TranslatedName { get; init; }
    public required string ArabicName { get; init; }
    public required int VersesCount { get; init; }

    public string NameKey { get => _nameKey ??= Text.SearchKey(Name); init => _nameKey = value; }
    public string TranslatedKey { get => _translatedKey ??= Text.SearchKey(TranslatedName); init => _translatedKey = value; }
    public string ArabicKey { get => _arabicKey ??= Text.SearchKey(ArabicName); init => _arabicKey = value; }

    public string DisplayName => L.IsArabic ? ArabicName : Name;

    /// <summary>The Arabic name beside the display name; none in the Arabic interface.</summary>
    public string? SecondaryName => L.IsArabic ? null : ArabicName;

    internal static ChapterItem From(Chapter chapter)
    {
        var name = chapter.Name;
        var translatedName = chapter.TranslatedName;
        var arabicName = chapter.ArabicName;
        return new()
        {
            Id = chapter.Id,
            Name = name,
            TranslatedName = translatedName,
            ArabicName = arabicName,
            VersesCount = chapter.VersesCount,
            NameKey = Text.SearchKey(name),
            TranslatedKey = Text.SearchKey(translatedName),
            ArabicKey = Text.SearchKey(arabicName),
        };
    }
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
    private string? _audioUrl;

    public ReciterItem Reciter { get; } = reciter;
    public EditionItem Edition { get; } = edition;
    public ChapterItem Chapter { get; } = chapter;
    public Recording Recording => _recording ??= Edition.Recording(Chapter.Id, Reciter);
    public string AudioUrl => _audioUrl ??= Edition.AudioUrl(Chapter.Id);
}

/// <summary>One place in the queue. Its id keeps a repeated recording distinct.</summary>
public sealed class QueueEntry(QueueItem item)
{
    public Guid Id { get; } = Guid.NewGuid();
    public QueueItem Item { get; } = item;
}
