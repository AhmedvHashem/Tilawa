using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using TilawaWindows.Library;

namespace TilawaWindows.Playback;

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
