namespace Tilawa.Linux;

/// <summary>A playable surah: one recording edition's chapter, with the names the player shows.</summary>
internal sealed record QueueItem(EditionInfo Edition, ChapterInfo Chapter, ReciterInfo Reciter)
{
    public Recording Recording { get; } = new(Edition.Key, Chapter.Id, Reciter.Key, Reciter.Name, Edition.Style, Edition.Riwayah, Edition.Revision,
        Reciter.Arabic, Edition.ArabicStyle, Edition.ArabicRiwayah);
}

/// <summary>One occurrence in the queue. The same surah can be queued twice, so each entry has its own id.</summary>
internal sealed record QueueEntry(Guid Id, QueueItem Item)
{
    public QueueEntry(QueueItem item) : this(Guid.NewGuid(), item) { }
}
