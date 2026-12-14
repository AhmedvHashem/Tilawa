using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Dispatching;
using Tilawa.Core.Api;
using TilawaWindows.DesignSystem;
using TilawaWindows.Platform;

namespace TilawaWindows.Library;

/// <summary>
/// Listening history. The shared core owns the document and its rules; this mirrors changes
/// immediately in memory and persists them off the UI thread on a serialized queue so the
/// 10-second periodic saves never stall rendering.
/// </summary>
public sealed class ListeningHistory
{
    private readonly DispatcherQueue _dispatcher;
    private readonly LibraryWriteQueue _writes;
    private List<Session> _sessions = [];

    internal ListeningHistory(DispatcherQueue dispatcher, LibraryWriteQueue writes)
    {
        _dispatcher = dispatcher;
        _writes = writes;
    }

    public IReadOnlyList<Session> Sessions => _sessions;

    private QuranLibrary? _library;

    /// <summary>The saved queue at <paramref name="recording"/>, the surah a relaunch restores; null restores its edition.</summary>
    internal SavedQueue? RestoredQueue(Recording recording) =>
        _library is not { } core ? null : _writes.RunSync(core, library =>
        {
            using var native = recording.ToNative();
            return SavedQueue.From(library.RestoredQueue(native));
        });

    public event Action? Changed;

    /// <summary>Hydrates sessions from the shared store (called on background startup).</summary>
    internal void Attach(QuranLibrary library)
    {
        _library = library;
        var loaded = _writes.AttachAndRead(library, ReadLocked);
        _dispatcher.Enqueue(() =>
        {
            // Preserve any session recorded before hydration finished.
            if (_sessions.Count == 0)
            {
                _sessions = loaded;
            }
            else
            {
                var merged = new List<Session>(_sessions);
                foreach (var item in loaded)
                    if (!merged.Any(existing => existing.Recording.SameTrack(item.Recording))) merged.Add(item);
                merged.Sort((a, b) => b.LastPlayedAtMs.CompareTo(a.LastPlayedAtMs));
                _sessions = merged;
            }
            Changed?.Invoke();
        });
    }

    public void Record(Recording recording, long positionMs, long durationMs, int? ayah)
    {
        if (durationMs <= 0) return;
        var nowMs = Text.NowMs;
        var position = Math.Clamp(positionMs, 0, durationMs);
        var previous = _sessions.FirstOrDefault(s => s.Recording.SameTrack(recording));
        var sameRevision = previous != null && (
            string.IsNullOrWhiteSpace(previous.Recording.Revision) ||
            string.IsNullOrWhiteSpace(recording.Revision) ||
            previous.Recording.Revision == recording.Revision);
        var previousHeard = sameRevision ? previous!.HeardFraction : 0.0;
        var heard = Math.Clamp(Math.Max(previousHeard, (double)position / durationMs), 0.0, 1.0);
        var mergedRecording = recording.Revision == null && previous?.Recording.Revision != null
            ? recording with { Revision = previous.Recording.Revision }
            : recording;
        var session = new Session(mergedRecording, position, durationMs, ayah, heard, nowMs);

        var next = new List<Session>(_sessions.Count + 1) { session };
        foreach (var item in _sessions)
            if (!item.Recording.SameTrack(recording)) next.Add(item);
        _sessions = next;
        Changed?.Invoke();

        _writes.Enqueue(library =>
        {
            using var native = recording.ToNative();
            library.RecordSession(native, positionMs, durationMs, ayah, nowMs);
        }, "History");
    }

    public void Remove(Session session)
    {
        var recording = session.Recording;
        var next = _sessions.Where(s => !s.Recording.SameTrack(recording)).ToList();
        if (next.Count == _sessions.Count) return;
        _sessions = next;
        Changed?.Invoke();

        _writes.Enqueue(library =>
        {
            using var native = recording.ToNative();
            library.RemoveSession(native);
        }, "History");
    }

    public void Clear()
    {
        if (_sessions.Count == 0) return;
        _sessions = [];
        Changed?.Invoke();

        _writes.Enqueue(library => library.ClearHistory(), "History");
    }

    /// <summary>Saves the queue and the surah it is on; an empty queue clears it.</summary>
    public void SaveQueue(IReadOnlyList<Recording> recordings, int index) =>
        _writes.Enqueue(library =>
        {
            var natives = recordings.Select(r => r.ToNative()).ToList();
            try { library.SaveQueue(natives, index); }
            finally { foreach (var native in natives) native.Dispose(); }
        }, "Queue");

    /// <summary>Drains pending background writes before the shared library disposes on shutdown.</summary>
    public void Flush(int timeoutMs = 2000) => _writes.Flush(timeoutMs);

    private static List<Session> ReadLocked(QuranLibrary library)
    {
        var sessions = library.Sessions();
        try { return sessions.Select(Session.From).ToList(); }
        finally { foreach (var session in sessions) session.Dispose(); }
    }
}
