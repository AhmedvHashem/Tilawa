using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Tilawa.Desktop;

/// <summary>One line of a download menu. A null <c>Run</c> is a line of text, not a command.</summary>
public readonly record struct DownloadAction(string Title, Action? Run);

/// <summary>The words and commands for a download, the same on every list and on both desktops.</summary>
public static class DownloadText
{
    /// <summary>The state's name, the same wherever it shows.</summary>
    public static string Label(this DownloadState state, bool offline = false) => state.Phase switch
    {
        DownloadPhase.Queued => L.T("Queued"),
        DownloadPhase.WaitingForNetwork => offline ? L.T("Waiting for a connection") : L.T("Waiting for an unmetered network"),
        DownloadPhase.Downloading => L.T("Downloading"),
        DownloadPhase.Paused => L.T("Paused"),
        DownloadPhase.Verifying => L.T("Verifying"),
        DownloadPhase.Saved => L.T("Downloaded"),
        DownloadPhase.Failed => L.T("Download failed"),
        _ => L.T("Not enough space"),
    };

    /// <summary>A file size as people read one: "640 KB", "1.1 MB", "51 MB", "1.24 GB".</summary>
    public static string Bytes(long bytes)
    {
        string Number(double value, string format) => L.Digits(value.ToString(format, CultureInfo.CurrentCulture));
        if (bytes < 1_000_000) return L.F("{0} KB", Number(Math.Max(bytes > 0 ? 1 : 0, bytes / 1000.0), "0"));
        if (bytes < 1_000_000_000) return L.F("{0} MB", Number(bytes / 1e6, bytes < 10_000_000 ? "0.#" : "0"));
        return L.F("{0} GB", Number(bytes / 1e9, "0.##"));
    }

    /// <summary>"18 MB of 42 MB" for a running transfer, or what has arrived while the size is unknown.</summary>
    public static string? ProgressText(this Downloads downloads, TrackKey key)
    {
        var (received, expected) = downloads.Progress(key);
        if (received <= 0 && expected <= 0) return null;
        return expected > 0 ? L.F("{0} of {1}", Bytes(received), Bytes(expected)) : Bytes(received);
    }

    /// <summary>
    /// What can be done about one surah's download, for its row's menu. <paramref name="request"/>
    /// is null when the catalog no longer lists the surah.
    /// </summary>
    public static List<DownloadAction> Actions(this Downloads downloads, TrackKey key, DownloadRequest? request, Action openStorage)
    {
        var actions = new List<DownloadAction>();
        TrackKey[] one = [key];
        DownloadAction Cancel() => new(L.T("Cancel Download"), () => downloads.Cancel(one));
        var state = downloads.State(key);
        switch (state?.Phase)
        {
            case DownloadPhase.Saved:
                break;
            case DownloadPhase.Queued or DownloadPhase.Downloading:
                actions.Add(new(L.T("Pause Download"), () => downloads.Pause(one)));
                actions.Add(Cancel());
                break;
            case DownloadPhase.Verifying:
                actions.Add(Cancel());
                break;
            case DownloadPhase.WaitingForNetwork:
                if (!downloads.IsOffline) actions.Add(new(L.T("Allow Once"), () => downloads.AllowOnce(one)));
                actions.Add(Cancel());
                break;
            case DownloadPhase.Paused:
                actions.Add(new(L.T("Resume Download"), () => downloads.Resume(one)));
                actions.Add(Cancel());
                break;
            case DownloadPhase.Failed:
                if (state.Value.Message is { } message) actions.Add(new(message, null));
                actions.Add(new(L.T("Try Again"), () => downloads.Resume(one)));
                actions.Add(Cancel());
                break;
            case DownloadPhase.Blocked:
                actions.Add(new(L.T("Storage Settings…"), openStorage));
                actions.Add(new(L.T("Try Again"), () => downloads.Resume(one)));
                actions.Add(Cancel());
                break;
            default:
                // With an earlier version saved, this fetches the one the catalog lists now.
                actions.Add(new(downloads.Saved.ContainsKey(key) ? L.T("Download New Version") : L.T("Download"),
                    request == null ? null : () => downloads.Download([request])));
                break;
        }
        // The saved copy stays removable while a newer version waits or transfers.
        if (downloads.Saved.ContainsKey(key)) actions.Add(new(L.T("Remove Download"), () => downloads.Remove(one)));
        return actions;
    }

    /// <summary>The question asked before several saved surahs go, with the count and the room it frees.</summary>
    public static (string Title, string Message, string Confirm) RemovalQuestion(this Downloads downloads, IReadOnlyCollection<TrackKey> keys)
    {
        var bytes = Bytes(keys.Sum(k => downloads.Saved.TryGetValue(k, out var copy) ? copy.Bytes : 0));
        return (L.N(keys.Count, "Remove {0} download?", "Remove {0} downloads?"),
            OperatingSystem.IsWindows()
                ? L.F("This frees {0} on this PC. The surahs stay in your collections and history, and play over the network.", bytes)
                : L.F("This frees {0} on this computer. The surahs stay in your collections and history, and play over the network.", bytes),
            L.T("Remove Downloads"));
    }
}

/// <summary>A batch of surahs one button or dialog downloads: what is saved, on its way and left.</summary>
public sealed class DownloadBatch
{
    public IReadOnlyList<DownloadRequest> Items { get; }
    public List<TrackKey> Saved { get; } = [];
    public List<TrackKey> Active { get; } = [];
    /// <summary>Paused, failed or out of room, and not saved in the listed version: fetched with the rest.</summary>
    public List<DownloadRequest> Stopped { get; } = [];
    public List<DownloadRequest> Remaining { get; } = [];

    public DownloadBatch(IReadOnlyList<DownloadRequest> items, Downloads downloads)
    {
        Items = items;
        foreach (var item in items)
        {
            var key = item.Names.Key;
            switch (downloads.State(key))
            {
                case { Phase: DownloadPhase.Saved }: Saved.Add(key); break;
                case { IsActive: true }: Active.Add(key); break;
                case { }: Stopped.Add(item); break;
                default: Remaining.Add(item); break;
            }
        }
    }

    public bool IsComplete => Items.Count > 0 && Saved.Count == Items.Count;

    /// <summary>Only what is missing transfers; a saved surah is never fetched twice.</summary>
    public List<DownloadRequest> Waiting => [.. Remaining, .. Stopped];

    public string DownloadTitle => Saved.Count == 0 && Active.Count == 0
        ? L.F("Download All ({0})", Waiting.Count)
        : L.F("Download Remaining ({0})", Waiting.Count);

    /// <summary>"114 surahs · 3 saved · 2 in progress".</summary>
    public string Counts(int unavailable = 0)
    {
        var counts = new List<string> { L.N(Items.Count, "{0} surah", "{0} surahs") };
        if (Saved.Count > 0) counts.Add(L.F("{0} saved", Saved.Count));
        if (Active.Count > 0) counts.Add(L.F("{0} in progress", Active.Count));
        if (Stopped.Count > 0) counts.Add(L.F("{0} stopped", Stopped.Count));
        if (unavailable > 0) counts.Add(L.F("{0} unavailable", unavailable));
        return string.Join(" · ", counts);
    }

    /// <summary>No size before the files arrive: asking the server for each of 114 would be a request apiece.</summary>
    public static string Footnote(Downloads downloads) => downloads.FreeBytes is { } free
        ? L.T("Sizes appear as files arrive") + " · " + L.F("{0} free", DownloadText.Bytes(free))
        : L.T("Sizes appear as files arrive");
}
