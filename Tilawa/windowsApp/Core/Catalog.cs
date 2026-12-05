using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Tilawa.Core.Api;

namespace TilawaWindows.Core;

/// <summary>
/// The reciter catalog, loaded once for the whole app: every screen and the library
/// destinations resolve reciters, editions and surahs through it.
/// </summary>
public sealed class Catalog(QuranLibrary library)
{
    private readonly Dictionary<(string, int), List<EditionItem>> _editionsByReciter = new();
    private readonly Dictionary<(string, int), ReciterItem> _recitersById = new();
    private readonly Dictionary<(string, int), EditionItem> _editionsById = new();

    public IReadOnlyList<ReciterItem> Reciters { get; private set; } = [];
    public IReadOnlyList<ChapterItem> Chapters { get; private set; } = [];
    public IReadOnlyList<EditionItem> AllEditions { get; private set; } = [];
    public bool IsLoading { get; private set; }
    public string? Failure { get; private set; }
    public bool IsLoaded => Reciters.Count > 0;

    /// <summary>Loading, loaded or failed.</summary>
    public event Action? Changed;

    public async Task LoadAsync(CancellationToken cancellation)
    {
        if (IsLoaded || IsLoading) return;
        IsLoading = true;
        Failure = null;
        Changed?.Invoke();
        try
        {
            if (Chapters.Count == 0)
            {
                var chapters = await library.ChaptersAsync(cancellation);
                Chapters = chapters.Select(c => { using (c) return ChapterItem.From(c); }).ToList();
            }

            using var reciters = await library.RecitersAsync(cancellation);
            using var reciterFailure = reciters.Failure;
            var reciterHandles = reciters.Reciters;
            List<ReciterItem> loadedReciters;
            try
            {
                if (reciterFailure != null) { Failure = reciterFailure.Message; return; }
                loadedReciters = reciterHandles.Select(ReciterItem.From).ToList();
            }
            finally
            {
                foreach (var reciter in reciterHandles) reciter.Dispose();
            }

            using var editions = await library.AllEditionsAsync(cancellation);
            using var editionFailure = editions.Failure;
            // Editions are kept for the session: each one builds its surahs' URLs and recordings.
            var editionHandles = editions.Editions;
            if (editionFailure != null)
            {
                foreach (var edition in editionHandles) edition.Dispose();
                Failure = editionFailure.Message;
                return;
            }
            var loadedEditions = editionHandles.Select(e => new EditionItem(e)).ToList();

            foreach (var edition in loadedEditions)
            {
                var key = (edition.Provider, edition.ReciterId);
                if (!_editionsByReciter.TryGetValue(key, out var list)) _editionsByReciter[key] = list = [];
                list.Add(edition);
                _editionsById.TryAdd((edition.Provider, edition.Id), edition);
            }
            foreach (var reciter in loadedReciters) _recitersById.TryAdd((reciter.Provider, reciter.Id), reciter);
            AllEditions = loadedEditions;
            Reciters = loadedReciters;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception error)
        {
            Failure = error.Message;
        }
        finally
        {
            IsLoading = false;
            Changed?.Invoke();
        }
    }

    public IReadOnlyList<EditionItem> Editions(ReciterItem reciter) =>
        _editionsByReciter.TryGetValue((reciter.Provider, reciter.Id), out var list) ? list : [];

    public IEnumerable<IReadOnlyList<EditionItem>> EditionsByReciter => _editionsByReciter.Values;

    /// <summary>The catalog's current name for a saved recording's reciter, else the saved snapshot.</summary>
    public string ReciterName(Recording recording) => Reciter(recording)?.Name ?? recording.ReciterName;

    public ReciterItem? Reciter(Recording recording) =>
        _recitersById.GetValueOrDefault((recording.Provider, recording.ReciterId));

    public ReciterItem? Reciter(EditionItem edition) =>
        _recitersById.GetValueOrDefault((edition.Provider, edition.ReciterId));

    public ReciterItem? Reciter(FavoriteReciterInfo favorite) =>
        _recitersById.GetValueOrDefault((favorite.Provider, favorite.ReciterId));

    public EditionItem? Edition(Recording recording) =>
        _editionsById.GetValueOrDefault((recording.Provider, recording.EditionId));

    public ChapterItem? Chapter(int id) => id >= 1 && id <= Chapters.Count ? Chapters[id - 1] : null;

    /// <summary>The edition a reciter's shortcuts play: the curated one, else the most complete.</summary>
    public EditionItem? PreferredEdition(ReciterItem reciter) =>
        Editions(reciter)
            .OrderByDescending(e => e.IsFeatured)
            .ThenByDescending(e => e.AvailableSurahs.Count)
            .FirstOrDefault();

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
        var edition = Edition(recording);
        if (edition == null || !edition.AvailableSurahs.Contains(recording.ChapterId)) return null;
        var reciter = Reciter(edition);
        var chapter = Chapter(recording.ChapterId);
        return reciter == null || chapter == null ? null : new QueueItem(reciter, edition, chapter);
    }

    /// <summary>"Murattal · Mujawwad · Muʿallim": a reciter's styles in the design's order.</summary>
    public string Styles(ReciterItem reciter, int limit = 3) =>
        string.Join(" · ", Editions(reciter).Select(e => e.Style).Uniqued()
            .OrderBy(s => Array.IndexOf(Text.StyleOrder, s) is var i && i >= 0 ? i : int.MaxValue)
            .Take(limit));
}
