namespace Tilawa.Linux;

/// <summary>A playable surah: one recording edition's chapter, with the names the player shows.</summary>
internal sealed record QueueItem(EditionInfo Edition, ChapterInfo Chapter, ReciterInfo Reciter)
{
    public Recording Recording { get; init; } = new(Edition.Key, Chapter.Id, Reciter.Key, Reciter.Name, Edition.Style, Edition.Riwayah, Edition.Revision,
        Reciter.Arabic, Edition.ArabicStyle, Edition.ArabicRiwayah);

    /// <summary>Downloads plays the saved copy, whichever version the catalog lists now.</summary>
    public bool PlaysSavedCopy { get; init; }

    /// <summary>The imported file this plays. The edition, chapter and reciter then carry only its title and reciter.</summary>
    public ImportEntry? Import { get; init; }

    /// <summary>The surah as the downloads engine asks for it.</summary>
    public DownloadRequest Request => new(Recording.Names, Chapter.DisplayName);

    /// <summary>
    /// A saved surah under the names its record kept, so Downloads lists and plays it without the catalog.
    /// Its edition has no core handle: nothing streams it.
    /// </summary>
    public static QueueItem Saved(RecordingNames names, ChapterInfo chapter, bool timed)
    {
        var reciter = new CatalogKey(names.Provider, names.ReciterId);
        var arabic = names.ReciterArabicName ?? names.ReciterName;
        return new(
            new EditionInfo(new(names.Provider, names.EditionId), reciter, names.Riwayah, names.Style, names.Revision ?? "",
                new SurahBitSet(0, 0), timed, false, null!, null, names.ArabicRiwayah ?? names.Riwayah, names.ArabicStyle ?? names.Style, null, null),
            chapter, new ReciterInfo(reciter, names.ReciterName, arabic, arabic)) { PlaysSavedCopy = true };
    }

    /// <summary>
    /// An imported recording as the queue, the rows and the bar read one: its title where a surah's name goes.
    /// It has no surah number, timing or text, and its recording is the one the core holds it under.
    /// </summary>
    public static QueueItem Imported(ImportEntry import)
    {
        var key = new CatalogKey(import.Provider, 0);
        var reciter = import.Reciter ?? L.T("Imported recording");
        return new(
            new EditionInfo(key, key, "", import.Title, import.Checksum, new SurahBitSet(0, 0), false, false, null!, null, "", import.Title, null, null),
            new ChapterInfo(0, import.Title, "", import.Title, 0), new ReciterInfo(key, reciter, reciter, reciter))
        {
            Import = import,
            Recording = new(key, 0, key, import.Reciter ?? "", import.Title, "", null),
        };
    }
}

/// <summary>One occurrence in the queue. The same surah can be queued twice, so each entry has its own id.</summary>
internal sealed record QueueEntry(Guid Id, QueueItem Item)
{
    public QueueEntry(QueueItem item) : this(Guid.NewGuid(), item) { }
}
