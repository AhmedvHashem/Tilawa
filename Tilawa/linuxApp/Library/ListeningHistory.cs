using Tilawa.Core.Api;

namespace Tilawa.Linux;

internal sealed class ListeningHistory
{
    private readonly QuranLibrary core;
    private readonly Lock storeLock;

    public ListeningHistory(QuranLibrary core, Lock storeLock)
    {
        this.core = core;
        this.storeLock = storeLock;
        lock (storeLock) ReadSessionsLocked();
    }

    /// <summary>The saved queue at <paramref name="recording"/>, the surah a relaunch restores; null restores its edition.</summary>
    public SavedQueue? RestoredQueue(Recording recording)
    {
        lock (storeLock)
        {
            using var native = recording.ToCore();
            using var saved = core.RestoredQueue(native);
            return saved == null ? null : new SavedQueue(CoreValues.Copy(saved.Recordings, Recording.Read), saved.Index);
        }
    }

    private readonly Lock saveQueueLock = new();
    private Task sessionSaveChain = Task.CompletedTask;
    private Session[] sessions = [];
    public Session[] Sessions => Volatile.Read(ref sessions);
    public bool HasSessions => Sessions.Length > 0;

    public event Action? SessionsChanged;

    public long ResumePosition(Session session, QueueItem track)
    {
        using var recording = session.Recording.ToCore();
        using var snapshot = new ListeningSession(recording, session.Position, session.Duration, session.Ayah, session.Heard, session.PlayedAt);
        return snapshot.ResumePositionMs(track.Edition.Revision);
    }

    public void SaveSession(Recording recording, long position, long duration, int? ayah)
    {
        if (duration <= 0) return;
        var playedAt = CoreValues.Now;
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

    /// <summary>Saves the queue and the surah it is on; an empty queue clears it.</summary>
    public void SaveQueue(Recording[] recordings, int index)
    {
        lock (saveQueueLock)
        {
            sessionSaveChain = sessionSaveChain.ContinueWith(_ =>
            {
                try
                {
                    lock (storeLock)
                    {
                        var natives = recordings.Select(recording => recording.ToCore()).ToArray();
                        try { core.SaveQueue(natives, index); }
                        finally { foreach (var native in natives) native.Dispose(); }
                    }
                }
                catch (Exception error)
                {
                    Console.Error.WriteLine(error);
                }
            }, TaskScheduler.Default);
        }
    }

    private void ReadSessionsLocked()
    {
        var loaded = CoreValues.Copy(core.Sessions(), session =>
        {
            using var recording = session.Recording;
            return new Session(Recording.Read(recording), session.PositionMs, session.DurationMs, session.Ayah,
                session.HeardFraction, session.LastPlayedAtMs);
        });
        Volatile.Write(ref sessions, loaded);
    }

    public Task PendingWrites()
    {
        lock (saveQueueLock) return sessionSaveChain;
    }
}
