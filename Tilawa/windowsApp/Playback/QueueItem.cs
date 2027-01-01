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
    public Recording Recording { get => _recording ??= Edition.Recording(Chapter.Id, Reciter); init => _recording = value; }
    public string AudioUrl { get => _audioUrl ??= Edition.AudioUrl(Chapter.Id); init => _audioUrl = value; }
    /// <summary>Downloads plays the saved copy, whichever version the catalog lists now.</summary>
    public bool PlaysSavedCopy { get; init; }

    /// <summary>A saved surah under the names its record kept, so Downloads lists and plays it without the catalog.</summary>
    public static QueueItem Saved(RecordingNames names, ChapterItem chapter, bool hasTiming) =>
        new(ReciterItem.From(names), new EditionItem(names, hasTiming), chapter) { PlaysSavedCopy = true };

    /// <summary>The imported file this plays. The reciter, edition and chapter then carry only its title and reciter.</summary>
    public ImportEntry? Import { get; init; }

    /// <summary>
    /// An imported recording as the queue, the rows and the bar read one: its title where a surah's name goes.
    /// It has no surah number, timing or text, and its recording is the one the core holds it under.
    /// </summary>
    public static QueueItem Imported(ImportEntry import)
    {
        var reciter = import.Reciter ?? L.T("Imported recording");
        // Its length was measured when it came in; rows read it under the import's own name, with nothing to probe.
        SurahLengths.Remember(import.Provider, import.DurationMs / 1000.0);
        var names = new RecordingNames(import.Provider, 0, 0, 0, reciter, import.Title, "", import.Checksum, reciter, import.Title, "");
        return new(ReciterItem.From(names), new EditionItem(names, false),
            new ChapterItem { Id = 0, Name = import.Title, TranslatedName = "", ArabicName = import.Title, VersesCount = 0 })
        {
            Import = import,
            AudioUrl = import.Provider,
            Recording = new Recording(import.Provider, 0, 0, 0, import.Reciter ?? "", import.Title, "", null),
        };
    }

    /// <summary>The surah as the downloads engine asks for it.</summary>
    public DownloadRequest Request => new(Recording.Names, Chapter.DisplayName);
}

/// <summary>One place in the queue. Its id keeps a repeated recording distinct.</summary>
public sealed class QueueEntry(QueueItem item)
{
    public Guid Id { get; } = Guid.NewGuid();
    public QueueItem Item { get; internal set; } = item;
}
