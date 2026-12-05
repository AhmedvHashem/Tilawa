using System.Globalization;
using System.Text;
using Tilawa.Core.Api;

namespace Tilawa.Linux;

internal readonly record struct CatalogKey(string Provider, int Id);

internal sealed record ReciterInfo(CatalogKey Key, string Name, string Arabic)
{
    public string Initial => StringInfo.GetNextTextElement(Arabic.Length > 0 ? Arabic : Name);
}

internal sealed record ChapterInfo(int Id, string Name, string Translation, string Arabic, int Ayahs);

internal sealed record EditionInfo(
    CatalogKey Key, CatalogKey Reciter, string Riwayah, string Style, string Revision,
    IReadOnlySet<int> Available, bool Timed, bool Featured, RecitationEdition Core);

internal sealed record Recording(
    CatalogKey Edition, int ChapterId, CatalogKey Reciter, string ReciterName, string Style, string Riwayah, string? Revision)
{
    public (CatalogKey Edition, int Chapter) Key => (Edition, ChapterId);
    public SurahRecording ToCore() => new(Edition.Id, ChapterId, Reciter.Id, ReciterName, Style, Riwayah, Edition.Provider, Revision);

    public static Recording Read(SurahRecording value) => new(
        new(value.Provider, value.EditionId), value.ChapterId, new(value.Provider, value.ReciterId),
        value.ReciterName, value.Style, value.Riwayah, value.Revision);
}

internal sealed record Track(EditionInfo Edition, ChapterInfo Chapter, ReciterInfo Reciter)
{
    public Recording Recording => new(Edition.Key, Chapter.Id, Reciter.Key, Reciter.Name, Edition.Style, Edition.Riwayah, Edition.Revision);
}

internal sealed record Session(Recording Recording, long Position, long Duration, int? Ayah, double Heard, long PlayedAt);
internal sealed record SavedReciter(CatalogKey Key, string Name);
internal sealed record SavedTrack(Recording Recording, long AddedAt);
internal sealed record Collection(string Id, string Name, long UpdatedAt, SavedTrack[] Items, SavedReciter[] Reciters)
{
    public bool IsFavorites => Id == RecitationCollection.FavoritesId;
}

internal sealed class Library : IAsyncDisposable
{
    private readonly QuranLibrary core = new();
    private Dictionary<CatalogKey, ReciterInfo> reciterById = [];
    private Dictionary<CatalogKey, EditionInfo> editionById = [];
    private ILookup<CatalogKey, EditionInfo> editionsByReciter = Array.Empty<EditionInfo>().ToLookup(e => e.Reciter);
    private Dictionary<int, ChapterInfo> chapterById = [];

    public ReciterInfo[] Reciters { get; private set; } = [];
    public ChapterInfo[] Chapters { get; private set; } = [];
    public Collection[] Collections { get; private set; } = [];
    public Session[] Sessions { get; private set; } = [];
    public Collection Favorites => Collections[0];
    public bool Loading { get; private set; }
    public bool Loaded { get; private set; }
    public string? Failure { get; private set; }

    public event Action? CatalogChanged;
    public event Action? CollectionsChanged;

    public Library()
    {
        ReadCollections();
        ReadSessions();
    }

    public async Task Load(CancellationToken token)
    {
        if (Loading || Loaded) return;
        Loading = true;
        Failure = null;
        CatalogChanged?.Invoke();
        try
        {
            if (Chapters.Length == 0)
            {
                Chapters = Copy(await core.ChaptersAsync(token), c => new ChapterInfo(c.Id, c.Name, c.TranslatedName, c.ArabicName, c.VersesCount));
                chapterById = Chapters.ToDictionary(c => c.Id);
            }

            using var recitersResult = await core.RecitersAsync(token);
            using var reciterFailure = recitersResult.Failure;
            if (reciterFailure != null)
            {
                Failure = reciterFailure.Message;
                return;
            }
            var reciters = Copy(recitersResult.Reciters, r => new ReciterInfo(new(r.Provider, r.Id), r.Name, r.ArabicName));

            using var editionsResult = await core.AllEditionsAsync(token);
            using var editionFailure = editionsResult.Failure;
            if (editionFailure != null)
            {
                Failure = editionFailure.Message;
                return;
            }
            var editions = editionsResult.Editions;
            try
            {
                var entries = editions.Select(e =>
                {
                    using var riwayah = e.Riwayah;
                    return new EditionInfo(new(e.Provider, e.Id), new(e.Provider, e.ReciterId), riwayah.Name,
                        e.Style, e.Revision, e.AvailableSurahs, e.HasTiming, e.IsFeatured, e);
                }).ToDictionary(edition => edition.Key);
                reciterById = reciters.ToDictionary(r => r.Key);
                editionsByReciter = entries.Values.ToLookup(e => e.Reciter);
                editionById = entries;
                Reciters = reciters;
                Loaded = true;
            }
            finally
            {
                if (!Loaded)
                    foreach (var edition in editions) edition.Dispose();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            Failure = "The reciter catalog could not be loaded. Check your connection and try again.";
        }
        finally
        {
            Loading = false;
            if (!token.IsCancellationRequested) CatalogChanged?.Invoke();
        }
    }

    public ReciterInfo? Reciter(CatalogKey key) => reciterById.GetValueOrDefault(key);
    public EditionInfo? Edition(CatalogKey key) => editionById.GetValueOrDefault(key);
    public ChapterInfo? Chapter(int id) => chapterById.GetValueOrDefault(id);
    public IEnumerable<EditionInfo> Editions(CatalogKey reciter) => editionsByReciter[reciter];

    public EditionInfo? PreferredEdition(CatalogKey reciter) => Editions(reciter)
        .Where(edition => edition.Available.Count > 0)
        .OrderByDescending(edition => edition.Featured)
        .ThenByDescending(edition => edition.Available.Count)
        .FirstOrDefault();

    public Track[] Queue(EditionInfo edition) => Reciter(edition.Reciter) is { } reciter
        ? Chapters.Where(c => edition.Available.Contains(c.Id)).Select(c => new Track(edition, c, reciter)).ToArray()
        : [];

    public Track? Resolve(Recording saved) =>
        Edition(saved.Edition) is { } edition && edition.Available.Contains(saved.ChapterId)
        && Reciter(edition.Reciter) is { } reciter && Chapter(saved.ChapterId) is { } chapter
        ? new(edition, chapter, reciter) : null;

    public async Task<(string? Url, string? Error, bool Retryable)> Stream(Track track, CancellationToken token)
    {
        using var result = await core.SurahStreamAsync(track.Chapter.Id, track.Edition.Key.Id, token);
        using var stream = result.Track;
        using var failure = result.Failure;
        return (stream?.TrackUrl, failure?.Message, failure?.Retryable ?? true);
    }

    public Task<IReadOnlyList<VerseTiming>> Timing(Track track, CancellationToken token) =>
        core.SurahTimingAsync(track.Chapter.Id, track.Edition.Key.Id, token);

    public int? AyahAt(long position, IReadOnlyList<VerseTiming> timing) => core.VerseAt(position, timing);

    public long ResumePosition(Session session, Track track)
    {
        using var recording = session.Recording.ToCore();
        using var snapshot = new ListeningSession(recording, session.Position, session.Duration, session.Ayah, session.Heard, session.PlayedAt);
        return snapshot.ResumePositionMs(track.Edition.Revision);
    }

    public void SaveSession(Recording recording, long position, long duration, int? ayah)
    {
        using var native = recording.ToCore();
        core.RecordSession(native, position, duration, ayah, Now);
        ReadSessions();
    }

    public void RemoveSession(Recording recording)
    {
        using var native = recording.ToCore();
        core.RemoveSession(native);
        ReadSessions();
    }

    public void ClearHistory()
    {
        core.ClearHistory();
        ReadSessions();
    }

    public bool IsFavorite(CatalogKey reciter) => Favorites.Reciters.Any(r => r.Key == reciter);
    public bool IsFavorite(Recording recording) => Favorites.Items.Any(i => i.Recording.Key == recording.Key);

    public void ToggleFavorite(ReciterInfo reciter)
    {
        if (IsFavorite(reciter.Key)) core.RemoveFavoriteReciter(reciter.Key.Provider, reciter.Key.Id, Now);
        else core.AddFavoriteReciter(reciter.Key.Provider, reciter.Key.Id, reciter.Name, Now);
        RefreshCollections();
    }

    public void RemoveFavorite(CatalogKey reciter)
    {
        core.RemoveFavoriteReciter(reciter.Provider, reciter.Id, Now);
        RefreshCollections();
    }

    public string? CreateCollection(string name, Recording? recording)
    {
        using var created = core.CreateCollection(name, Now);
        if (created == null) return null;
        var id = created.Id;
        if (recording == null) RefreshCollections();
        else AddToCollection(id, recording);
        return id;
    }

    public void RenameCollection(string id, string name) => ChangeCollection(() => core.RenameCollection(id, name, Now));
    public void DeleteCollection(string id) => ChangeCollection(() => core.DeleteCollection(id));
    public void MoveCollection(string id, int index) => ChangeCollection(() => core.MoveCollection(id, index));
    public void MoveItem(string id, int from, int to) => ChangeCollection(() => core.MoveCollectionItem(id, from, to, Now));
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
        if (change()) RefreshCollections();
    }

    private void RefreshCollections()
    {
        ReadCollections();
        CollectionsChanged?.Invoke();
    }

    private void ReadCollections() => Collections = Copy(core.Collections(), collection => new Collection(
        collection.Id, collection.Name, collection.UpdatedAtMs,
        Copy(collection.Items, item =>
        {
            using var recording = item.Recording;
            return new SavedTrack(Recording.Read(recording), item.AddedAtMs);
        }),
        Copy(collection.Reciters, reciter => new SavedReciter(new(reciter.Provider, reciter.ReciterId), reciter.Name)).Reverse().ToArray()));

    private void ReadSessions() => Sessions = Copy(core.Sessions(), session =>
    {
        using var recording = session.Recording;
        return new Session(Recording.Read(recording), session.PositionMs, session.DurationMs, session.Ayah,
            session.HeardFraction, session.LastPlayedAtMs);
    });

    private static TOut[] Copy<TIn, TOut>(IReadOnlyList<TIn> values, Func<TIn, TOut> project) where TIn : IDisposable
    {
        try { return values.Select(project).ToArray(); }
        finally { foreach (var value in values) value.Dispose(); }
    }

    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public ValueTask DisposeAsync()
    {
        foreach (var edition in editionById.Values) edition.Core.Dispose();
        return core.DisposeAsync();
    }
}

internal static class Names
{
    public static string SearchKey(string value)
    {
        var result = new StringBuilder(value.Length);
        foreach (var rune in value.Normalize(NormalizationForm.FormKD).EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (category is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark)
                && rune.Value is not ('ـ' or 'ʿ' or 'ʾ'))
                result.Append(Rune.ToLowerInvariant(rune));
        }
        return result.ToString();
    }

    public static bool Matches(string query, params string[] fields) =>
        query.Length == 0 || fields.Any(field => SearchKey(field).Contains(query, StringComparison.Ordinal));

    public static string ShortRiwayah(string name) => name.Split([" ʿan ", " A'n "], 2, StringSplitOptions.None)[0];

    public static string ArabicStyle(string style) => style switch
    {
        "Murattal" => "مرتل",
        "Mujawwad" => "مجود",
        "Muʿallim" => "معلم",
        _ => ""
    };

    public static string Number(int value) => new(value.ToString(CultureInfo.InvariantCulture).Select(c => (char)('٠' + c - '0')).ToArray());
    public static string Time(long milliseconds)
    {
        var time = TimeSpan.FromMilliseconds(Math.Max(0, milliseconds));
        return time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}" : time.ToString(@"m\:ss");
    }
    public static DateTime LocalDate(long milliseconds) => DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).LocalDateTime;
}
