using System.Globalization;
using Tilawa.Core.Api;

namespace Tilawa.Linux;

/// <summary>
/// The reciter catalog: loads chapters, reciters and editions from the shared core, projects them once
/// off the main thread, filters through Kotlin and builds queues. It owns the native edition handles and
/// the editions snapshot that Kotlin's selection indices refer to.
/// </summary>
internal sealed class Catalog(QuranLibrary core) : IDisposable
{
    private static readonly string[] StyleOrder = ["Murattal", "Mujawwad", "Muʿallim"];
    private EditionsResult? editionSnapshot;
    private EditionInfo[] orderedEditions = [];
    private Dictionary<CatalogKey, ReciterInfo> reciterById = [];
    private Dictionary<CatalogKey, EditionInfo> editionById = [];
    private ILookup<CatalogKey, EditionInfo> editionsByReciter = Array.Empty<EditionInfo>().ToLookup(e => e.Reciter);
    private Dictionary<CatalogKey, EditionInfo> preferredByReciter = [];
    private Dictionary<CatalogKey, string> stylesByReciter = [];
    private Dictionary<string, string> riwayahLabels = [];
    private Dictionary<string, string> styleLabels = [];
    private HashSet<CatalogKey> timedReciters = [];
    private Dictionary<CatalogKey, QueueItem[]> queueByEdition = [];
    private Dictionary<int, ChapterInfo> chapterById = [];

    public ReciterInfo[] Reciters { get; private set; } = [];
    public ChapterInfo[] Chapters { get; private set; } = [];
    /// <summary>The reciter filter's chips, and the rest for its More menus. The shared core picks them, so every app offers the same ones.</summary>
    public string[] FilterRiwayat { get; private set; } = [];
    public string[] MoreRiwayat { get; private set; } = [];
    public string[] FilterStyles { get; private set; } = [];
    public string[] MoreStyles { get; private set; } = [];
    public bool Loading { get; private set; }
    public bool Loaded { get; private set; }
    public string? Failure { get; private set; }

    /// <summary>Loading, loaded or failed. Raised on the main loop unless the load was cancelled.</summary>
    public event Action? Changed;

    public async Task Load(CancellationToken token)
    {
        if (Loading || Loaded) return;
        EditionsResult? pendingSnapshot = null;
        IReadOnlyList<RecitationEdition>? pendingEditions = null;
        var retrying = Failure != null;
        Loading = true;
        Failure = null;
        if (retrying) Changed?.Invoke();
        try
        {
            var needChapters = Chapters.Length == 0;
            var chaptersTask = needChapters ? core.ChaptersAsync(token) : Task.FromResult<IReadOnlyList<Chapter>>([]);
            var recitersTask = core.RecitersAsync(token);
            var editionsTask = core.AllEditionsAsync(token);
            await Task.WhenAll(chaptersTask, recitersTask, editionsTask);

            var rawChapters = await chaptersTask;
            using var recitersResult = await recitersTask;
            var editionsResult = pendingSnapshot = await editionsTask;

            if (needChapters)
            {
                var loadedChapters = await Task.Run(
                    () => CoreValues.Copy(rawChapters, c => new ChapterInfo(c.Id, c.Name, c.TranslatedName, c.ArabicName, c.VersesCount)),
                    token);
                Chapters = loadedChapters;
                chapterById = loadedChapters.ToDictionary(c => c.Id);
            }

            using var reciterFailure = recitersResult.Failure;
            if (reciterFailure != null)
            {
                Failure = Text.Failure(reciterFailure.Code);
                return;
            }
            using var editionFailure = editionsResult.Failure;
            if (editionFailure != null)
            {
                Failure = Text.Failure(editionFailure.Code);
                return;
            }

            var marshalled = await Task.Run(() =>
            {
                var reciters = CoreValues.Copy(recitersResult.Reciters, r => new ReciterInfo(new(r.Provider, r.Id), r.Name, r.ArabicName, r.ArtworkName));
                var editions = pendingEditions = editionsResult.Editions;
                var ordered = new EditionInfo[editions.Count];
                for (var i = 0; i < editions.Count; i++)
                {
                    var e = editions[i];
                    using var riwayah = e.Riwayah;
                    var key = new CatalogKey(e.Provider, e.Id);
                    var info = new EditionInfo(
                        key, new(e.Provider, e.ReciterId), riwayah.Name, e.Style, e.Revision,
                        new SurahBitSet((ulong)e.AvailableSurahsLow, (ulong)e.AvailableSurahsHigh),
                        e.HasTiming, e.IsFeatured, e, riwayah.Id, riwayah.ArabicName, e.ArabicStyle, e.Variant, e.ArabicVariant);
                    ordered[i] = info;
                }

                // Keep the flat order for Kotlin's selection indices and for recording tabs.
                var byReciter = ordered.ToLookup(e => e.Reciter);
                var preferred = new Dictionary<CatalogKey, EditionInfo>(reciters.Length);
                var styles = new Dictionary<CatalogKey, string>(reciters.Length);
                var timed = new HashSet<CatalogKey>();
                var riwayahLabels = new Dictionary<string, string>();
                var styleLabels = new Dictionary<string, string>();

                foreach (var group in byReciter)
                {
                    // Kotlin ranks each reciter's preferred playable edition first. An unplayable
                    // first means none can play: no default, though every edition stays listed.
                    if (group.First() is { Available.Count: > 0 } first) preferred[group.Key] = first;
                    var uniqueStyles = new List<string>();
                    foreach (var ed in group)
                    {
                        styleLabels.TryAdd(ed.Style, ed.DisplayStyle);
                        if (ed.Timed) timed.Add(group.Key);
                        if (!uniqueStyles.Contains(ed.DisplayStyle)) uniqueStyles.Add(ed.DisplayStyle);
                    }
                    styles[group.Key] = string.Join(" · ", uniqueStyles.OrderBy(s => Array.IndexOf(StyleOrder, group.First(e => e.DisplayStyle == s).Style) is var rank && rank >= 0 ? rank : int.MaxValue).ThenBy(s => s).Take(3));
                }

                string FilterKey(Riwayah choice)
                {
                    var id = choice.Id!.Value.ToString(CultureInfo.InvariantCulture);
                    riwayahLabels[id] = L.IsArabic ? choice.ArabicName : choice.Name;
                    return id;
                }

                return (
                    Reciters: reciters,
                    Ordered: ordered,
                    ReciterById: reciters.ToDictionary(r => r.Key),
                    // A moshaf listed under two reciters repeats its key; the first wins, as on Windows.
                    EditionById: ordered.DistinctBy(e => e.Key).ToDictionary(e => e.Key),
                    EditionsByReciter: byReciter,
                    PreferredByReciter: preferred,
                    StylesByReciter: styles,
                    TimedReciters: timed,
                    RiwayahLabels: riwayahLabels,
                    StyleLabels: styleLabels,
                    FilterRiwayat: CoreValues.Copy(editionsResult.FilterRiwayat, FilterKey),
                    MoreRiwayat: CoreValues.Copy(editionsResult.MoreRiwayat, FilterKey),
                    FilterStyles: editionsResult.FilterStyles.ToArray(),
                    MoreStyles: editionsResult.MoreStyles.ToArray());
            }, token);

            token.ThrowIfCancellationRequested();
            editionSnapshot = editionsResult;
            pendingEditions = null;
            pendingSnapshot = null;
            orderedEditions = marshalled.Ordered;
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
            if (pendingEditions != null)
                foreach (var edition in pendingEditions) edition.Dispose();
            pendingSnapshot?.Dispose();
            Loading = false;
            if (!token.IsCancellationRequested) Changed?.Invoke();
        }
    }

    /// <summary>For each reciter, its first edition in Tilawa's order that matches every filter, as Kotlin decides.</summary>
    public Dictionary<CatalogKey, EditionInfo> MatchingEditions(string? riwayah, string? style, bool syncOnly)
    {
        var matches = new Dictionary<CatalogKey, EditionInfo>();
        if (editionSnapshot == null) return matches;
        foreach (var index in editionSnapshot.MatchingEditionIndices(riwayah, style, syncOnly))
        {
            var edition = orderedEditions[index];
            matches.Add(edition.Reciter, edition);
        }
        return matches;
    }

    public ReciterInfo? Reciter(CatalogKey key) => reciterById.GetValueOrDefault(key);
    public EditionInfo? Edition(CatalogKey key) => editionById.GetValueOrDefault(key);
    public ChapterInfo? Chapter(int id) => chapterById.GetValueOrDefault(id);
    /// <summary>Every edition of a reciter in Tilawa's order, including those with no playable surahs.</summary>
    public IEnumerable<EditionInfo> Editions(CatalogKey reciter) => editionsByReciter[reciter];
    public string ReciterStyles(CatalogKey reciter) => stylesByReciter.GetValueOrDefault(reciter, "");
    public bool ReciterHasTiming(CatalogKey reciter) => timedReciters.Contains(reciter);
    /// <summary>The unfiltered default, or none when the reciter has no playable edition.</summary>
    public EditionInfo? PreferredEdition(CatalogKey reciter) => preferredByReciter.GetValueOrDefault(reciter);

    /// <summary>A filter's riwayah or style, named in the interface language.</summary>
    public string RiwayahLabel(string riwayah) => riwayahLabels.GetValueOrDefault(riwayah, riwayah);
    public string StyleLabel(string style) => styleLabels.GetValueOrDefault(style, style);

    /// <summary>The catalog's current riwayah and style for a saved recording, else the saved snapshots.</summary>
    public string RiwayahShortName(Recording recording) =>
        Text.ShortRiwayah(Edition(recording.Edition)?.DisplayRiwayah ?? recording.DisplayRiwayah);
    public string StyleName(Recording recording) => Edition(recording.Edition)?.RecordingName ?? recording.DisplayStyle;

    public QueueItem[] Queue(EditionInfo edition)
    {
        if (queueByEdition.TryGetValue(edition.Key, out var cached)) return cached;
        if (Reciter(edition.Reciter) is not { } reciter) return [];
        var list = new List<QueueItem>(edition.Available.Count);
        foreach (var chapter in Chapters)
            if (edition.Available.Contains(chapter.Id)) list.Add(new QueueItem(edition, chapter, reciter));
        var tracks = list.ToArray();
        queueByEdition[edition.Key] = tracks;
        return tracks;
    }

    /// <summary>The listener's imported recordings, which favorites, collections, history and the queue hold beside surahs.</summary>
    public Imports? Imports { get; set; }

    /// <summary>The import a held recording names, whether or not its file is there.</summary>
    public ImportEntry? Import(Recording recording) => Imports?.Named(recording.Edition.Provider);

    public QueueItem? Resolve(Recording saved) =>
        saved.Edition.Provider.StartsWith("import:", StringComparison.Ordinal)
            ? Import(saved) is { } import && Imports!.PlayableFile(import) != null ? QueueItem.Imported(import) : null
        : Edition(saved.Edition) is { } edition && edition.Available.Contains(saved.ChapterId)
        && Reciter(edition.Reciter) is { } reciter && Chapter(saved.ChapterId) is { } chapter
        ? new(edition, chapter, reciter) : null;

    /// <summary>The surah a download names, when the catalog lists it.</summary>
    public QueueItem? Item(TrackKey key) =>
        Edition(new(key.Provider, key.EditionId)) is { } edition && edition.Available.Contains(key.ChapterId)
        && Reciter(edition.Reciter) is { } reciter && Chapter(key.ChapterId) is { } chapter
        ? new(edition, chapter, reciter) : null;

    /// <summary>Releases the edition handles and snapshot. The shared core belongs to <see cref="Library"/>.</summary>
    public void Dispose()
    {
        foreach (var edition in orderedEditions) edition.Core.Dispose();
        orderedEditions = [];
        editionSnapshot?.Dispose();
        editionSnapshot = null;
    }
}
