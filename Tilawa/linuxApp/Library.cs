using System.Collections;
using System.Globalization;
using System.Numerics;
using System.Text;
using Tilawa.Core.Api;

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

    public string NameKey { get; } = Names.SearchKey(Name);
    public string ArabicKey { get; } = Names.SearchKey(Arabic);
}

internal sealed record ChapterInfo(int Id, string Name, string Translation, string Arabic, int Ayahs)
{
    public string DisplayName => L.IsArabic ? Arabic : Name;

    /// <summary>The Arabic name beside the display name; none in the Arabic interface.</summary>
    public string? SecondaryName => L.IsArabic ? null : Arabic;

    public string NameKey { get; } = Names.SearchKey(Name);
    public string TranslationKey { get; } = Names.SearchKey(Translation);
    public string ArabicKey { get; } = Names.SearchKey(Arabic);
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

internal sealed record Recording(
    CatalogKey Edition, int ChapterId, CatalogKey Reciter, string ReciterName, string Style, string Riwayah, string? Revision,
    string? ReciterArabicName = null, string? ArabicStyle = null, string? ArabicRiwayah = null)
{
    public (CatalogKey Edition, int Chapter) Key => (Edition, ChapterId);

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

internal sealed record Track(EditionInfo Edition, ChapterInfo Chapter, ReciterInfo Reciter)
{
    public Recording Recording { get; } = new(Edition.Key, Chapter.Id, Reciter.Key, Reciter.Name, Edition.Style, Edition.Riwayah, Edition.Revision,
        Reciter.Arabic, Edition.ArabicStyle, Edition.ArabicRiwayah);
}

internal sealed record Session(Recording Recording, long Position, long Duration, int? Ayah, double Heard, long PlayedAt);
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

internal sealed class Library : IAsyncDisposable
{
    // Ḥafṣ first, followed by the classical order of the readers.
    private static readonly int[] RiwayahOrder = [1, 5, 8, 2, 18, 10, 4, 6, 11, 13, 7, 19, 16, 15, 3, 12, 20, 9];
    private static readonly string[] StyleOrder = ["Murattal", "Mujawwad", "Muʿallim"];
    private readonly QuranLibrary core = new();
    private readonly Lock storeLock = new();
    private readonly Lock saveQueueLock = new();
    private Task sessionSaveChain = Task.CompletedTask;
    private Session[] sessions = [];
    private Dictionary<CatalogKey, ReciterInfo> reciterById = [];
    private Dictionary<CatalogKey, EditionInfo> editionById = [];
    private ILookup<CatalogKey, EditionInfo> editionsByReciter = Array.Empty<EditionInfo>().ToLookup(e => e.Reciter);
    private Dictionary<CatalogKey, EditionInfo> preferredByReciter = [];
    private Dictionary<CatalogKey, string> stylesByReciter = [];
    private Dictionary<string, string> riwayahLabels = [];
    private Dictionary<string, string> styleLabels = [];
    private HashSet<CatalogKey> timedReciters = [];
    private Dictionary<CatalogKey, Track[]> queueByEdition = [];
    private Dictionary<int, ChapterInfo> chapterById = [];
    private HashSet<CatalogKey> favoriteReciters = [];
    private HashSet<(CatalogKey Edition, int Chapter)> favoriteTracks = [];

    public ReciterInfo[] Reciters { get; private set; } = [];
    public ChapterInfo[] Chapters { get; private set; } = [];
    /// <summary>The reciter filter's chips, and the rest for its More menus. The shared core picks them, so every app offers the same ones.</summary>
    public string[] FilterRiwayat { get; private set; } = [];
    public string[] MoreRiwayat { get; private set; } = [];
    public string[] FilterStyles { get; private set; } = [];
    public string[] MoreStyles { get; private set; } = [];
    public Collection[] Collections { get; private set; } = [];
    public Session[] Sessions => Volatile.Read(ref sessions);
    public bool HasSessions => Sessions.Length > 0;
    public Collection Favorites => Collections[0];
    public bool Loading { get; private set; }
    public bool Loaded { get; private set; }
    public string? Failure { get; private set; }

    public event Action? CatalogChanged;
    public event Action? CollectionsChanged;
    public event Action? SessionsChanged;

    public Library()
    {
        ReadCollections();
        lock (storeLock) ReadSessionsLocked();
    }

    public async Task Load(CancellationToken token)
    {
        if (Loading || Loaded) return;
        var retrying = Failure != null;
        Loading = true;
        Failure = null;
        if (retrying) CatalogChanged?.Invoke();
        try
        {
            var needChapters = Chapters.Length == 0;
            var chaptersTask = needChapters ? core.ChaptersAsync(token) : Task.FromResult<IReadOnlyList<Chapter>>([]);
            var recitersTask = core.RecitersAsync(token);
            var editionsTask = core.AllEditionsAsync(token);
            await Task.WhenAll(chaptersTask, recitersTask, editionsTask);

            var rawChapters = await chaptersTask;
            using var recitersResult = await recitersTask;
            using var editionsResult = await editionsTask;

            if (needChapters)
            {
                var loadedChapters = await Task.Run(
                    () => Copy(rawChapters, c => new ChapterInfo(c.Id, c.Name, c.TranslatedName, c.ArabicName, c.VersesCount)),
                    token);
                Chapters = loadedChapters;
                chapterById = loadedChapters.ToDictionary(c => c.Id);
            }

            using var reciterFailure = recitersResult.Failure;
            if (reciterFailure != null)
            {
                Failure = Names.Failure(reciterFailure.Code);
                return;
            }
            using var editionFailure = editionsResult.Failure;
            if (editionFailure != null)
            {
                Failure = Names.Failure(editionFailure.Code);
                return;
            }

            var marshalled = await Task.Run(() =>
            {
                var reciters = Copy(recitersResult.Reciters, r => new ReciterInfo(new(r.Provider, r.Id), r.Name, r.ArabicName, r.ArtworkName));
                var editions = editionsResult.Editions;
                var entries = new Dictionary<CatalogKey, EditionInfo>(editions.Count);
                try
                {
                    foreach (var e in editions)
                    {
                        using var riwayah = e.Riwayah;
                        var key = new CatalogKey(e.Provider, e.Id);
                        var info = new EditionInfo(
                            key, new(e.Provider, e.ReciterId), riwayah.Name, e.Style, e.Revision,
                            new SurahBitSet((ulong)e.AvailableSurahsLow, (ulong)e.AvailableSurahsHigh),
                            e.HasTiming, e.IsFeatured, e, riwayah.Id, riwayah.ArabicName, e.ArabicStyle, e.Variant, e.ArabicVariant);
                        entries[key] = info;
                    }
                }
                catch
                {
                    foreach (var edition in editions) edition.Dispose();
                    throw;
                }

                var byReciter = entries.Values.GroupBy(e => e.Reciter)
                    .SelectMany(OrderRecordings).ToLookup(e => e.Reciter);
                var preferred = new Dictionary<CatalogKey, EditionInfo>(reciters.Length);
                var styles = new Dictionary<CatalogKey, string>(reciters.Length);
                var timed = new HashSet<CatalogKey>();
                var riwayahLabels = new Dictionary<string, string>();
                var styleLabels = new Dictionary<string, string>();

                foreach (var group in byReciter)
                {
                    var best = group.FirstOrDefault(ed => ed.Available.Count > 0);
                    if (best != null) preferred[group.Key] = best;
                    var uniqueStyles = new List<string>();
                    foreach (var ed in group)
                    {
                        riwayahLabels.TryAdd(ed.Riwayah, ed.DisplayRiwayah);
                        styleLabels.TryAdd(ed.Style, ed.DisplayStyle);
                        if (ed.Timed) timed.Add(group.Key);
                        if (!uniqueStyles.Contains(ed.DisplayStyle)) uniqueStyles.Add(ed.DisplayStyle);
                    }
                    styles[group.Key] = string.Join(" · ", uniqueStyles.OrderBy(s => Array.IndexOf(StyleOrder, group.First(e => e.DisplayStyle == s).Style) is var rank && rank >= 0 ? rank : int.MaxValue).ThenBy(s => s).Take(3));
                }

                return (
                    Reciters: reciters,
                    ReciterById: reciters.ToDictionary(r => r.Key),
                    EditionById: entries,
                    EditionsByReciter: byReciter,
                    PreferredByReciter: preferred,
                    StylesByReciter: styles,
                    TimedReciters: timed,
                    RiwayahLabels: riwayahLabels,
                    StyleLabels: styleLabels,
                    FilterRiwayat: Copy(editionsResult.FilterRiwayat, r => r.Name),
                    MoreRiwayat: Copy(editionsResult.MoreRiwayat, r => r.Name),
                    FilterStyles: editionsResult.FilterStyles.ToArray(),
                    MoreStyles: editionsResult.MoreStyles.ToArray());
            }, token);

            reciterById = marshalled.ReciterById;
            editionsByReciter = marshalled.EditionsByReciter;
            editionById = marshalled.EditionById;
            preferredByReciter = marshalled.PreferredByReciter;
            stylesByReciter = marshalled.StylesByReciter;
            timedReciters = marshalled.TimedReciters;
            FilterRiwayat = marshalled.FilterRiwayat;
            MoreRiwayat = marshalled.MoreRiwayat;
            FilterStyles = marshalled.FilterStyles;
            MoreStyles = marshalled.MoreStyles;
            riwayahLabels = marshalled.RiwayahLabels;
            styleLabels = marshalled.StyleLabels;
            queueByEdition = [];
            Reciters = marshalled.Reciters;
            Loaded = true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            Failure = L.T("The reciter catalog could not be loaded. Check your connection and try again.");
        }
        finally
        {
            Loading = false;
            if (!token.IsCancellationRequested) CatalogChanged?.Invoke();
        }
    }

    private static List<EditionInfo> OrderRecordings(IEnumerable<EditionInfo> editions)
    {
        var ordered = editions.OrderBy(RecordingOrder).ToList();
        if (!IsHafsMurattal(ordered[0]) && ordered.MaxBy(edition => edition.Available.Count) is { } mostComplete)
        {
            ordered.Remove(mostComplete);
            ordered.Insert(0, mostComplete);
        }
        return ordered;
    }

    private static bool IsHafsMurattal(EditionInfo edition) => edition.RiwayahId == 1 && edition.Style == "Murattal";

    private static (int Default, int Riwayah, int Style, int Timing, int Coverage, int Id) RecordingOrder(EditionInfo edition)
    {
        var riwayah = Array.IndexOf(RiwayahOrder, edition.RiwayahId ?? -1);
        var style = Array.IndexOf(StyleOrder, edition.Style);
        return (IsHafsMurattal(edition) ? 0 : 1, riwayah < 0 ? RiwayahOrder.Length : riwayah,
            style < 0 ? StyleOrder.Length : style, edition.Timed ? 0 : 1, -edition.Available.Count, edition.Key.Id);
    }

    public ReciterInfo? Reciter(CatalogKey key) => reciterById.GetValueOrDefault(key);
    public EditionInfo? Edition(CatalogKey key) => editionById.GetValueOrDefault(key);
    public ChapterInfo? Chapter(int id) => chapterById.GetValueOrDefault(id);
    public IEnumerable<EditionInfo> Editions(CatalogKey reciter) => editionsByReciter[reciter];
    public string ReciterStyles(CatalogKey reciter) => stylesByReciter.GetValueOrDefault(reciter, "");

    /// <summary>A filter's riwayah or style, named in the interface language.</summary>
    public string RiwayahLabel(string riwayah) => riwayahLabels.GetValueOrDefault(riwayah, riwayah);
    public string StyleLabel(string style) => styleLabels.GetValueOrDefault(style, style);

    /// <summary>The catalog's current riwayah and style for a saved recording, else the saved snapshots.</summary>
    public string RiwayahShortName(Recording recording) =>
        Names.ShortRiwayah(Edition(recording.Edition)?.DisplayRiwayah ?? recording.DisplayRiwayah);
    public string StyleName(Recording recording) => Edition(recording.Edition)?.RecordingName ?? recording.DisplayStyle;
    public bool ReciterHasTiming(CatalogKey reciter) => timedReciters.Contains(reciter);

    public EditionInfo? PreferredEdition(CatalogKey reciter) => preferredByReciter.GetValueOrDefault(reciter);

    public Track[] Queue(EditionInfo edition)
    {
        if (queueByEdition.TryGetValue(edition.Key, out var cached)) return cached;
        if (Reciter(edition.Reciter) is not { } reciter) return [];
        var list = new List<Track>(edition.Available.Count);
        foreach (var chapter in Chapters)
            if (edition.Available.Contains(chapter.Id)) list.Add(new Track(edition, chapter, reciter));
        var tracks = list.ToArray();
        queueByEdition[edition.Key] = tracks;
        return tracks;
    }

    public Track? Resolve(Recording saved) =>
        Edition(saved.Edition) is { } edition && edition.Available.Contains(saved.ChapterId)
        && Reciter(edition.Reciter) is { } reciter && Chapter(saved.ChapterId) is { } chapter
        ? new(edition, chapter, reciter) : null;

    public async Task<(string? Url, string? Error, bool Retryable)> Stream(Track track, CancellationToken token)
    {
        using var result = await core.SurahStreamAsync(track.Chapter.Id, track.Edition.Key.Id, token);
        using var stream = result.Track;
        using var failure = result.Failure;
        return (stream?.TrackUrl, failure == null ? null : Names.Failure(failure.Code), failure?.Retryable ?? true);

    }

    public Task<IReadOnlyList<VerseTiming>> Timing(Track track, CancellationToken token) =>
        core.SurahTimingAsync(track.Chapter.Id, track.Edition.Key.Id, token);

    public int? AyahAt(int editionId, int chapterId, long position) => core.AyahAt(editionId, chapterId, position);

    public long ResumePosition(Session session, Track track)
    {
        using var recording = session.Recording.ToCore();
        using var snapshot = new ListeningSession(recording, session.Position, session.Duration, session.Ayah, session.Heard, session.PlayedAt);
        return snapshot.ResumePositionMs(track.Edition.Revision);
    }

    public void SaveSession(Recording recording, long position, long duration, int? ayah)
    {
        if (duration <= 0) return;
        var playedAt = Now;
        var clamped = Math.Clamp(position, 0L, duration);
        lock (saveQueueLock)
        {
            var current = sessions;
            Session? previous = null;
            var remaining = new List<Session>(current.Length);
            foreach (var item in current)
            {
                if (previous == null && item.Recording.Key == recording.Key) previous = item;
                if (item.Recording.Key != recording.Key) remaining.Add(item);
            }
            var sameRevision = previous != null && (
                string.IsNullOrWhiteSpace(previous.Recording.Revision)
                || string.IsNullOrWhiteSpace(recording.Revision)
                || previous.Recording.Revision == recording.Revision);
            var previousHeard = sameRevision ? previous!.Heard : 0.0;
            var heard = Math.Clamp(Math.Max(previousHeard, (double)clamped / duration), 0.0, 1.0);
            var mergedRecording = recording.Revision == null && previous?.Recording.Revision != null
                ? recording with { Revision = previous.Recording.Revision }
                : recording;
            var session = new Session(mergedRecording, clamped, duration, ayah, heard, playedAt);
            if (remaining.Count == 0 || playedAt >= remaining[0].PlayedAt)
            {
                remaining.Insert(0, session);
            }
            else
            {
                remaining.Add(session);
                remaining.Sort((a, b) => b.PlayedAt.CompareTo(a.PlayedAt));
            }
            Volatile.Write(ref sessions, [.. remaining]);
            sessionSaveChain = sessionSaveChain.ContinueWith(_ =>
            {
                try
                {
                    lock (storeLock)
                    {
                        using var native = recording.ToCore();
                        core.RecordSession(native, position, duration, ayah, playedAt);
                    }
                }
                catch (Exception error)
                {
                    Console.Error.WriteLine(error);
                }
            }, TaskScheduler.Default);
        }
        SessionsChanged?.Invoke();
    }

    public void RemoveSession(Recording recording)
    {
        bool changed;
        lock (saveQueueLock)
        {
            var current = sessions;
            var next = current.Where(s => s.Recording.Key != recording.Key).ToArray();
            changed = next.Length != current.Length;
            if (!changed) return;
            Volatile.Write(ref sessions, next);
            sessionSaveChain = sessionSaveChain.ContinueWith(_ =>
            {
                try
                {
                    lock (storeLock)
                    {
                        using var native = recording.ToCore();
                        core.RemoveSession(native);
                    }
                }
                catch (Exception error)
                {
                    Console.Error.WriteLine(error);
                }
            }, TaskScheduler.Default);
        }
        if (changed) SessionsChanged?.Invoke();
    }

    public void ClearHistory()
    {
        lock (saveQueueLock)
        {
            if (sessions.Length == 0) return;
            Volatile.Write(ref sessions, []);
            sessionSaveChain = sessionSaveChain.ContinueWith(_ =>
            {
                try
                {
                    lock (storeLock) core.ClearHistory();
                }
                catch (Exception error)
                {
                    Console.Error.WriteLine(error);
                }
            }, TaskScheduler.Default);
        }
        SessionsChanged?.Invoke();
    }

    public bool IsFavorite(CatalogKey reciter) => favoriteReciters.Contains(reciter);
    public bool IsFavorite(Recording recording) => favoriteTracks.Contains(recording.Key);

    public void ToggleFavorite(ReciterInfo reciter)
    {
        lock (storeLock)
        {
            if (IsFavorite(reciter.Key)) core.RemoveFavoriteReciter(reciter.Key.Provider, reciter.Key.Id, Now);
            else core.AddFavoriteReciter(reciter.Key.Provider, reciter.Key.Id, reciter.Name, reciter.Arabic, Now);
        }
        RefreshCollections();
    }

    public void RemoveFavorite(CatalogKey reciter)
    {
        lock (storeLock) core.RemoveFavoriteReciter(reciter.Provider, reciter.Id, Now);
        RefreshCollections();
    }

    public string? CreateCollection(string name, Recording? recording)
    {
        string id;
        lock (storeLock)
        {
            using var created = core.CreateCollection(name, Now);
            if (created == null) return null;
            id = created.Id;
        }
        if (recording == null) RefreshCollections();
        else AddToCollection(id, recording);
        return id;
    }

    public void RenameCollection(string id, string name) => ChangeCollection(() => core.RenameCollection(id, name, Now));
    public void DeleteCollection(string id) => ChangeCollection(() => core.DeleteCollection(id));
    public void MoveCollection(string id, int index) => ChangeCollection(() => core.MoveCollection(id, index));
    public void MoveItem(string id, int from, int to) => ChangeCollection(() => core.MoveCollectionItem(id, from, to, Now));
    public void MoveRecordingItem(string id, Recording source, Recording target)
    {
        // Resolve against the latest store snapshot; Favorites' displayed order is reversed.
        var collection = Collections.FirstOrDefault(c => c.Id == id);
        if (collection == null) return;
        var from = Array.FindIndex(collection.Items, i => i.Recording.Key == source.Key);
        var to = Array.FindIndex(collection.Items, i => i.Recording.Key == target.Key);
        if (from >= 0 && to >= 0 && from != to) MoveItem(id, from, to);
    }

    public void ToggleFavorite(Recording recording)
    {
        if (IsFavorite(recording)) RemoveFromCollection(Favorites.Id, recording);
        else AddToCollection(Favorites.Id, recording);
    }

    public void AddToCollection(string id, Recording recording)
    {
        using var native = recording.ToCore();
        ChangeCollection(() => core.AddToCollection(id, native, Now));
    }

    public void RemoveFromCollection(string id, Recording recording)
    {
        using var native = recording.ToCore();
        ChangeCollection(() => core.RemoveFromCollection(id, native, Now));
    }

    private void ChangeCollection(Func<bool> change)
    {
        bool changed;
        lock (storeLock) changed = change();
        if (changed) RefreshCollections();
    }

    private void RefreshCollections()
    {
        ReadCollections();
        CollectionsChanged?.Invoke();
    }

    private void ReadCollections()
    {
        lock (storeLock)
        {
            Collections = Copy(core.Collections(), collection => new Collection(
                collection.Id, collection.Name, collection.UpdatedAtMs,
                Copy(collection.Items, item =>
                {
                    using var recording = item.Recording;
                    return new SavedTrack(Recording.Read(recording), item.AddedAtMs);
                }),
                Copy(collection.Reciters, reciter => new SavedReciter(new(reciter.Provider, reciter.ReciterId), reciter.Name, reciter.ArabicName, reciter.ArtworkName)).Reverse().ToArray()));
        }

        var favorites = Collections.Length > 0 ? Collections[0] : null;
        favoriteReciters = favorites == null ? [] : favorites.Reciters.Select(r => r.Key).ToHashSet();
        favoriteTracks = favorites == null ? [] : favorites.Items.Select(i => i.Recording.Key).ToHashSet();
    }

    private void ReadSessionsLocked()
    {
        var loaded = Copy(core.Sessions(), session =>
        {
            using var recording = session.Recording;
            return new Session(Recording.Read(recording), session.PositionMs, session.DurationMs, session.Ayah,
                session.HeardFraction, session.LastPlayedAtMs);
        });
        Volatile.Write(ref sessions, loaded);
    }

    private static TOut[] Copy<TIn, TOut>(IReadOnlyList<TIn> values, Func<TIn, TOut> project) where TIn : IDisposable
    {
        try { return values.Select(project).ToArray(); }
        finally { foreach (var value in values) value.Dispose(); }
    }

    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public async ValueTask DisposeAsync()
    {
        Task pending;
        lock (saveQueueLock) pending = sessionSaveChain;
        try { await pending; } catch { }
        foreach (var edition in editionById.Values) edition.Core.Dispose();
        await core.DisposeAsync();
    }
}

internal static class Names
{
    /// <summary>Written in Arabic script, so drawn in the Arabic face.</summary>
    public static bool IsArabic(string text) => text.Length > 0 && text[0] is >= '\u0600' and <= '\u06FF';

    internal static readonly ListeningRules Rules = new();

    public static string SearchKey(string value) => Rules.SearchKey(value);

    public static bool Matches(string query, params string[] fields) =>
        query.Length == 0 || fields.Any(field => SearchKey(field).Contains(query, StringComparison.Ordinal));

    public static bool MatchesPrecomputed(string query, string key1, string key2) =>
        query.Length == 0
        || key1.Contains(query, StringComparison.Ordinal)
        || key2.Contains(query, StringComparison.Ordinal);

    public static bool MatchesPrecomputed(string query, string key1, string key2, string key3) =>
        query.Length == 0
        || key1.Contains(query, StringComparison.Ordinal)
        || key2.Contains(query, StringComparison.Ordinal)
        || key3.Contains(query, StringComparison.Ordinal);

    /// <summary><c>Ḥafṣ</c> from <c>Ḥafṣ ʿan ʿĀṣim</c>, <c>حفص</c> from <c>حفص عن عاصم</c>.</summary>
    public static string ShortRiwayah(string name)
    {
        foreach (var separator in new[] { " ʿan ", " A'n ", " عن " })
        {
            var cut = name.IndexOf(separator, StringComparison.Ordinal);
            if (cut >= 0) return name[..cut];
        }
        return name;
    }

    /// <summary>What a shared-core failure means, in the interface language.</summary>
    public static string Failure(QuranErrorCode code) => code switch
    {
        QuranErrorCode.Network => L.T("Could not connect. Please try again."),
        QuranErrorCode.EditionNotFound => L.T("This recording is no longer available."),
        _ => L.T("This surah is unavailable in the selected recording."),
    };

    public static string Time(long milliseconds)
    {
        var time = TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
        return L.Digits(time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : time.ToString(@"m\:ss"));
    }
    public static string RelativeDate(long milliseconds)
    {
        var date = LocalDate(milliseconds);
        var days = (DateTime.Today - date.Date).Days;
        if (days == 0) return L.T("Today");
        if (days == 1) return L.T("Yesterday");
        return L.Digits(date.ToString(date.Year == DateTime.Now.Year ? "MMM d" : "MMM d, yyyy", System.Globalization.CultureInfo.CurrentCulture));
    }

    public static string ContextualTime(long milliseconds)
    {
        var date = LocalDate(milliseconds);
        return date.Date == DateTime.Today ? L.Digits(date.ToString("t", System.Globalization.CultureInfo.CurrentCulture))
            : RelativeDate(milliseconds) + " · " + L.Digits(date.ToString("t", System.Globalization.CultureInfo.CurrentCulture));
    }

    public static DateTime LocalDate(long milliseconds) => DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).LocalDateTime;
}
