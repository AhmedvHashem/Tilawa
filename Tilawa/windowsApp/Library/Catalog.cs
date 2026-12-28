using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Tilawa.Core.Api;
using TilawaWindows.DesignSystem;
using TilawaWindows.Platform;
using TilawaWindows.Playback;

namespace TilawaWindows.Library;

/// <summary>
/// The reciter catalog, loaded once for the whole app: every screen and the library
/// destinations resolve reciters, editions and surahs through it.
/// </summary>
public sealed class Catalog(Func<CancellationToken, Task<QuranLibrary>> getLibrary, DispatcherQueue dispatcher, CancellationToken appShutdown) : IDisposable
{
    private EditionsResult? _editionSnapshot;
    private Dictionary<(string, int), List<EditionItem>> _editionsByReciter = new();
    private Dictionary<(string, int), ReciterItem> _recitersById = new();
    private Dictionary<(string, int), EditionItem> _editionsById = new();
    private Dictionary<(string, int), string> _stylesByReciter = new();
    private HashSet<(string, int)> _hasSyncByReciter = [];
    private Dictionary<(string, int), EditionItem> _preferredByReciter = new();
    private readonly ConditionalWeakTable<Recording, string?[]> _recordingSearchKeys = new();
    private readonly CancellationTokenSource _shutdown = new();
    private bool _disposed;

    public IReadOnlyList<ReciterItem> Reciters { get; private set; } = [];
    public IReadOnlyList<ChapterItem> Chapters { get; private set; } = [];
    public IReadOnlyList<EditionItem> AllEditions { get; private set; } = [];
    /// <summary>The filter's chips, by short name, and the rest for its More menu, by full name.</summary>
    public IReadOnlyList<(int? Id, string Label)> TopRiwayat { get; private set; } = [];
    public IReadOnlyList<(int? Id, string Label)> MoreRiwayat { get; private set; } = [];
    public IReadOnlyList<(string? Style, string Label)> TopStyles { get; private set; } = [];
    public IReadOnlyList<(string? Style, string Label)> MoreStyles { get; private set; } = [];
    public bool IsLoading { get; private set; }
    public string? Failure { get; private set; }
    public bool IsLoaded { get; private set; }

    /// <summary>Loading, loaded or failed.</summary>
    public event Action? Changed;

    public async Task LoadAsync()
    {
        if (IsLoaded || IsLoading || _disposed) return;
        IsLoading = true;
        Failure = null;
        Changed?.Invoke();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(appShutdown, _shutdown.Token);
        var token = linked.Token;
        try
        {
            using var result = new LoadResult();
            await Task.Run(() => FetchAndMarshalAsync(result, token), token).ConfigureAwait(false);
            if (_disposed) return;

            var applied = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            if (!dispatcher.Enqueue(() =>
            {
                try
                {
                    if (_disposed) return;
                    if (result.Failure != null)
                    {
                        Failure = result.Failure;
                    }
                    else if (result.Reciters != null && result.Editions != null)
                    {
                        _editionsByReciter = result.EditionsByReciter!;
                        _editionsById = result.EditionsById!;
                        _recitersById = result.RecitersById!;
                        _stylesByReciter = result.StylesByReciter!;
                        _hasSyncByReciter = result.HasSyncByReciter!;
                        _preferredByReciter = result.PreferredByReciter!;
                        TopRiwayat = result.TopRiwayat!;
                        MoreRiwayat = result.MoreRiwayat!;
                        TopStyles = result.TopStyles!;
                        MoreStyles = result.MoreStyles!;
                        // The indices returned by Kotlin refer to this exact managed list.
                        _editionSnapshot = result.Snapshot;
                        result.Snapshot = null;
                        AllEditions = result.Editions;
                        Reciters = result.Reciters;
                        IsLoaded = true;
                    }
                }
                finally
                {
                    IsLoading = false;
                    if (!_disposed) Changed?.Invoke();
                    applied.TrySetResult();
                }
            }))
            {
                applied.TrySetResult();
            }
            await applied.Task.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_shutdown.IsCancellationRequested)
        {
            // Closing the window cancels any in-flight catalog request.
        }
        catch (OperationCanceledException)
        {
            dispatcher.Enqueue(() => { IsLoading = false; if (!_disposed) Changed?.Invoke(); });
            throw;
        }
        catch (Exception error)
        {
            Diagnostics.Log($"Catalog failed to load: {error.GetType().Name}");
            dispatcher.Enqueue(() =>
            {
                if (!_disposed)
                {
                    Failure = error.Message;
                    IsLoading = false;
                    Changed?.Invoke();
                }
            });
        }
    }

    private sealed class LoadResult : IDisposable
    {
        // Release the native result if loading fails or the dispatcher shuts down before adoption.
        public EditionsResult? Snapshot;
        public void Dispose() => Snapshot?.Dispose();

        public List<ReciterItem>? Reciters;
        public List<EditionItem>? Editions;
        public Dictionary<(string, int), List<EditionItem>>? EditionsByReciter;
        public Dictionary<(string, int), EditionItem>? EditionsById;
        public Dictionary<(string, int), ReciterItem>? RecitersById;
        public Dictionary<(string, int), string>? StylesByReciter;
        public HashSet<(string, int)>? HasSyncByReciter;
        public Dictionary<(string, int), EditionItem>? PreferredByReciter;
        public List<(int? Id, string Label)>? TopRiwayat;
        public List<(int? Id, string Label)>? MoreRiwayat;
        public List<(string? Style, string Label)>? TopStyles;
        public List<(string? Style, string Label)>? MoreStyles;
        public string? Failure;
    }

    private async Task FetchAndMarshalAsync(LoadResult result, CancellationToken token)
    {
        var library = await getLibrary(token).ConfigureAwait(false);

        // Fetch chapters, reciters, and all editions in parallel; shared core coalesces the
        // reciters endpoint and fetches eng, ar, riwayat, and timedReads concurrently.
        var chaptersTask = Chapters.Count == 0 ? library.ChaptersAsync(token) : null;
        var recitersTask = library.RecitersAsync(token);
        var editionsTask = library.AllEditionsAsync(token);

        if (chaptersTask != null)
        {
            List<ChapterItem> chapters;
            var chapterHandles = await chaptersTask.ConfigureAwait(false);
            try { chapters = chapterHandles.Select(ChapterItem.From).ToList(); }
            finally { foreach (var chapter in chapterHandles) chapter.Dispose(); }
            // They come with the app, so saved surahs have names and play while a dead network is still being tried.
            dispatcher.Enqueue(() =>
            {
                if (_disposed) return;
                Chapters = chapters;
                Changed?.Invoke();
            });
        }

        using var reciters = await recitersTask.ConfigureAwait(false);
        using var reciterFailure = reciters.Failure;
        var reciterHandles = reciters.Reciters;
        List<ReciterItem> loadedReciters;
        try
        {
            if (reciterFailure != null)
            {
                Diagnostics.Log($"Catalog failed: {reciterFailure.Code}");
                // Ensure the sibling editions handles are cleaned up cleanly if it completes.
                _ = DisposeEditionsTaskAsync(editionsTask);
                result.Failure = reciterFailure.Message;
                return;
            }
            loadedReciters = new List<ReciterItem>(reciterHandles.Count);
            foreach (var handle in reciterHandles) loadedReciters.Add(ReciterItem.From(handle));
        }
        finally
        {
            foreach (var reciter in reciterHandles) reciter.Dispose();
        }

        var editions = result.Snapshot = await editionsTask.ConfigureAwait(false);
        using var editionFailure = editions.Failure;
        var editionHandles = editions.Editions;
        // The shared core picks the filter's choices, so every app offers the same ones.
        var topRiwayat = new List<(int? Id, string Label)>();
        foreach (var riwayah in editions.FilterRiwayat)
            using (riwayah) topRiwayat.Add((riwayah.Id, Text.ShortRiwayah(L.IsArabic ? riwayah.ArabicName : riwayah.Name)));
        var moreRiwayat = new List<(int? Id, string Label)>();
        foreach (var riwayah in editions.MoreRiwayat)
            using (riwayah) moreRiwayat.Add((riwayah.Id, L.IsArabic ? riwayah.ArabicName : riwayah.Name));
        var filterStyles = editions.FilterStyles;
        var moreStyles = editions.MoreStyles;
        if (editionFailure != null || _disposed)
        {
            foreach (var edition in editionHandles) edition.Dispose();
            if (!_disposed && editionFailure != null)
            {
                Diagnostics.Log($"Catalog failed: {editionFailure.Code}");
                result.Failure = editionFailure.Message;
            }
            return;
        }

        var loadedEditions = new List<EditionItem>(editionHandles.Count);
        try
        {
            foreach (var handle in editionHandles) loadedEditions.Add(new EditionItem(handle));
        }
        finally
        {
            foreach (var handle in editionHandles) handle.Dispose();
        }

        var editionsByReciter = new Dictionary<(string, int), List<EditionItem>>(loadedReciters.Count);
        var editionsById = new Dictionary<(string, int), EditionItem>(loadedEditions.Count);
        var recitersById = new Dictionary<(string, int), ReciterItem>(loadedReciters.Count);

        foreach (var edition in loadedEditions)
        {
            var key = (edition.Provider, edition.ReciterId);
            if (!editionsByReciter.TryGetValue(key, out var list)) editionsByReciter[key] = list = [];
            list.Add(edition);
            editionsById.TryAdd((edition.Provider, edition.Id), edition);
        }
        foreach (var reciter in loadedReciters) recitersById.TryAdd((reciter.Provider, reciter.Id), reciter);

        // Precompute per-reciter summaries and top filter chips once off the UI thread.
        var stylesByReciter = new Dictionary<(string, int), string>(editionsByReciter.Count);
        var hasSyncByReciter = new HashSet<(string, int)>();
        var preferredByReciter = new Dictionary<(string, int), EditionItem>(editionsByReciter.Count);
        var styleLabels = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var (key, list) in editionsByReciter)
        {
            if (list[0].AvailableSurahs.Count > 0) preferredByReciter[key] = list[0]; // Canonical order from the shared core.
            var distinctStyles = new List<string>(list.Count);
            var seenStyles = new HashSet<string>(StringComparer.Ordinal);
            foreach (var e in list)
            {
                if (e.HasTiming) hasSyncByReciter.Add(key);
                if (seenStyles.Add(e.Style))
                {
                    distinctStyles.Add(e.Style);
                    styleLabels.TryAdd(e.Style, e.DisplayStyle);
                }
            }
            distinctStyles.Sort((a, b) => StyleRank(a).CompareTo(StyleRank(b)));
            stylesByReciter[key] = string.Join(" · ", distinctStyles.Take(3).Select(style => styleLabels[style]));
        }

        (string?, string) StyleChoice(string style) => (style, styleLabels.GetValueOrDefault(style, style));

        result.Reciters = loadedReciters;
        result.Editions = loadedEditions;
        result.EditionsByReciter = editionsByReciter;
        result.EditionsById = editionsById;
        result.RecitersById = recitersById;
        result.StylesByReciter = stylesByReciter;
        result.HasSyncByReciter = hasSyncByReciter;
        result.PreferredByReciter = preferredByReciter;
        result.TopRiwayat = topRiwayat;
        result.MoreRiwayat = moreRiwayat;
        result.TopStyles = filterStyles.Select(StyleChoice).ToList();
        result.MoreStyles = moreStyles.Select(StyleChoice).ToList();
    }

    private static int StyleRank(string style) =>
        Array.IndexOf(Text.StyleOrder, style) is var i && i >= 0 ? i : int.MaxValue;

    internal Dictionary<(string, int), EditionItem> MatchingEditions(string? riwayah, string? style, bool syncOnly)
    {
        var matches = new Dictionary<(string, int), EditionItem>();
        if (_editionSnapshot == null) return matches;
        foreach (var index in _editionSnapshot.MatchingEditionIndices(riwayah, style, syncOnly))
        {
            var edition = AllEditions[index];
            matches.Add((edition.Provider, edition.ReciterId), edition);
        }
        return matches;
    }

    private static async Task DisposeEditionsTaskAsync(Task<EditionsResult> task)
    {
        try
        {
            using var result = await task.ConfigureAwait(false);
            using var failure = result.Failure;
            foreach (var edition in result.Editions) edition.Dispose();
            foreach (var riwayah in result.FilterRiwayat) riwayah.Dispose();
            foreach (var riwayah in result.MoreRiwayat) riwayah.Dispose();
        }
        catch (Exception) { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _shutdown.Cancel();
        _shutdown.Dispose();
        _editionSnapshot?.Dispose();
        _editionSnapshot = null;
        AllEditions = [];
        _editionsByReciter.Clear();
        _editionsById.Clear();
        _recitersById.Clear();
        _stylesByReciter.Clear();
        _hasSyncByReciter.Clear();
        _preferredByReciter.Clear();
    }

    public IReadOnlyList<EditionItem> Editions(ReciterItem reciter) =>
        _editionsByReciter.TryGetValue((reciter.Provider, reciter.Id), out var list) ? list : [];

    public IEnumerable<IReadOnlyList<EditionItem>> EditionsByReciter => _editionsByReciter.Values;

    public bool HasSync(ReciterItem reciter) => _hasSyncByReciter.Contains((reciter.Provider, reciter.Id));

    /// <summary>The listener's imported recordings, which favorites, collections, history and the queue hold beside surahs.</summary>
    public Imports? Imports { get; set; }

    /// <summary>The import a held recording names, whether or not its file is there.</summary>
    public ImportEntry? Import(Recording recording) => recording.IsImport ? Imports?.Named(recording.Provider) : null;

    /// <summary>What a held recording is called: a surah's name, or an import's own title as it is now.</summary>
    public string Title(Recording recording) => recording.IsImport ? Import(recording)?.Title ?? recording.Style
        : Chapter(recording.ChapterId)?.DisplayName ?? L.F("Surah {0}", recording.ChapterId);

    /// <summary>The catalog's current name for a saved recording's reciter, else the saved snapshot.</summary>
    public string ReciterName(Recording recording) => recording.IsImport ? Import(recording)?.Reciter ?? ""
        : Reciter(recording)?.DisplayName ?? recording.DisplayReciterName;

    /// <summary>The catalog's current riwayah for a saved recording, else the saved snapshot.</summary>
    public string RiwayahShortName(Recording recording) => Edition(recording)?.RiwayahShortName ?? recording.RiwayahShortName;

    public bool Matches(Recording recording, string query)
    {
        if (query.Length == 0) return true;
        var queryKey = Text.SearchKey(query);
        if (queryKey.Length == 0) return true;
        int? parsedId = int.TryParse(queryKey, NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;
        return MatchesKey(recording, queryKey, parsedId);
    }

    public bool MatchesKey(Recording recording, string queryKey, int? chapterId = null)
    {
        if (queryKey.Length == 0) return true;
        if (Import(recording) is { } import)
            return Text.SearchKey(import.Title).MatchesKey(queryKey) || Text.SearchKey(import.Reciter ?? "").MatchesKey(queryKey);
        if (chapterId is int id && id == recording.ChapterId) return true;
        var reciter = Reciter(recording);
        var chapter = Chapter(recording.ChapterId);
        var edition = Edition(recording);
        if (reciter != null && (reciter.NameKey.MatchesKey(queryKey) || reciter.ArabicKey.MatchesKey(queryKey))) return true;
        if (chapter != null && (chapter.NameKey.MatchesKey(queryKey) || chapter.ArabicKey.MatchesKey(queryKey) || chapter.TranslatedKey.MatchesKey(queryKey))) return true;
        if (edition != null && (edition.ArabicStyleKey.MatchesKey(queryKey) || edition.RiwayahDisplayKey.MatchesKey(queryKey))) return true;

        var recKeys = RecordingSearchKeys(recording, reciter, edition);
        for (var i = 0; i < recKeys.Length; i++)
            if (recKeys[i]?.MatchesKey(queryKey) == true) return true;
        return false;
    }

    private string?[] RecordingSearchKeys(Recording recording, ReciterItem? reciter, EditionItem? edition)
    {
        if (_recordingSearchKeys.TryGetValue(recording, out var cached)) return cached;
        var keys = new[]
        {
            recording.ReciterName == reciter?.Name ? reciter.NameKey : Text.SearchKey(recording.ReciterName),
            recording.ReciterArabicName is { } ran ? (ran == reciter?.ArabicName ? reciter.ArabicKey : Text.SearchKey(ran)) : null,
            recording.Style == edition?.Style ? edition.StyleKey : Text.SearchKey(recording.Style),
            recording.ArabicStyle is { } ras ? (ras == edition?.ArabicStyle ? edition.ArabicStyleKey : Text.SearchKey(ras)) : null,
            recording.Riwayah == edition?.RiwayahName ? edition.RiwayahNameKey : Text.SearchKey(recording.Riwayah),
            recording.ArabicRiwayah is { } rar ? (rar == edition?.ArabicRiwayah ? edition.ArabicRiwayahKey : Text.SearchKey(rar)) : null,
        };
        _recordingSearchKeys.AddOrUpdate(recording, keys);
        return keys;
    }

    public ReciterItem? Reciter(Recording recording) =>
        _recitersById.GetValueOrDefault((recording.Provider, recording.ReciterId));

    public ReciterItem? Reciter(EditionItem edition) =>
        _recitersById.GetValueOrDefault((edition.Provider, edition.ReciterId));

    public ReciterItem? Reciter(FavoriteReciterInfo favorite) =>
        _recitersById.GetValueOrDefault((favorite.Provider, favorite.ReciterId));

    public EditionItem? Edition(Recording recording) =>
        _editionsById.GetValueOrDefault((recording.Provider, recording.EditionId));

    public ChapterItem? Chapter(int id) => id >= 1 && id <= Chapters.Count ? Chapters[id - 1] : null;

    /// <summary>The edition a reciter's shortcuts play: Ḥafṣ Murattal, else the most complete.</summary>
    public EditionItem? PreferredEdition(ReciterItem reciter) =>
        _preferredByReciter.GetValueOrDefault((reciter.Provider, reciter.Id));

    /// <summary>The edition's surahs in muṣḥaf order. Unavailable surahs are never listed.</summary>
    public List<ChapterItem> ChaptersIn(EditionItem edition) =>
        Chapters.Where(c => edition.AvailableSurahs.Contains(c.Id)).ToList();

    /// <summary>Every available surah of an edition, as a queue.</summary>
    public List<QueueItem> Queue(EditionItem edition)
    {
        var reciter = Reciter(edition);
        return reciter == null ? [] : ChaptersIn(edition).Select(c => new QueueItem(reciter, edition, c)).ToList();
    }

    /// <summary>A saved recording, or null when it has left the catalog.</summary>
    public QueueItem? Item(Recording recording)
    {
        if (recording.IsImport)
            return Import(recording) is { } import && Imports!.PlayableFile(import) != null ? QueueItem.Imported(import) : null;
        var edition = Edition(recording);
        if (edition == null || !edition.AvailableSurahs.Contains(recording.ChapterId)) return null;
        var reciter = Reciter(edition);
        var chapter = Chapter(recording.ChapterId);
        return reciter == null || chapter == null ? null : new QueueItem(reciter, edition, chapter);
    }

    /// <summary>The surah a download is keyed by, or null when the catalog doesn't list it.</summary>
    public QueueItem? Item(TrackKey key)
    {
        if (!_editionsById.TryGetValue((key.Provider, key.EditionId), out var edition) || !edition.AvailableSurahs.Contains(key.ChapterId)) return null;
        var reciter = Reciter(edition);
        var chapter = Chapter(key.ChapterId);
        return reciter == null || chapter == null ? null : new QueueItem(reciter, edition, chapter);
    }

    /// <summary>"Murattal · Mujawwad · Muʿallim": a reciter's styles in the design's order.</summary>
    public string Styles(ReciterItem reciter, int limit = 3) =>
        limit == 3 && _stylesByReciter.TryGetValue((reciter.Provider, reciter.Id), out var cached)
            ? cached
            : string.Join(" · ", Editions(reciter).DistinctBy(e => e.Style)
                .OrderBy(e => StyleRank(e.Style))
                .Take(limit)
                .Select(e => e.DisplayStyle));
}
