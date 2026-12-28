using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Tilawa.Core.Api;

namespace Tilawa.Desktop;

/// <summary>What the listener asked to import. Kept on disk while the job runs, so a quit leaves it to retry.</summary>
public sealed class ImportRequest
{
    public string VideoId { get; set; } = "";
    /// <summary>Empty takes the video's own title.</summary>
    public string Title { get; set; } = "";
    public string Reciter { get; set; } = "";
    /// <summary>A collection the finished recording is also added to.</summary>
    public string? CollectionId { get; set; }
    /// <summary>The entry whose missing file this import brings back.</summary>
    public string? Replacing { get; set; }
    /// <summary>The entry this import makes, named before it starts so a relaunch can tell whether it did.</summary>
    public string? Id { get; set; }
}

public enum ImportStage { InstallingTools, Downloading, Checking, Failed, Interrupted }

/// <summary>The one import that is running, or the one that stopped and waits for Retry or Dismiss.</summary>
public sealed record ImportJob(ImportRequest Request, ImportStage Stage, double Fraction = 0, long Received = 0, long Total = 0, string? Message = null)
{
    public bool IsRunning => Stage is not (ImportStage.Failed or ImportStage.Interrupted);
}

/// <summary>An imported recording as the core keeps it, without the core's handle.</summary>
public sealed record ImportEntry(
    string Id, string SourceVideoId, string FileName, string Title, string? Reciter, long DurationMs, long ByteCount, string Checksum, long ImportedAtMs)
{
    /// <summary>The provider Favorites, collections, history and the queue hold it under.</summary>
    public string Provider => "import:" + Id;

    public static ImportEntry From(ImportedRecording native) => new(
        native.Id, native.SourceVideoId, native.FileName, native.Title, native.Reciter, native.DurationMs, native.ByteCount,
        native.ChecksumSha256, native.ImportedAtMs);

    public ImportedRecording ToCore() => new(Id, SourceVideoId, FileName, Title, Reciter, DurationMs, ByteCount, Checksum, ImportedAtMs);
}

public enum ImportLinkKind { Video, Playlist, Invalid }

public readonly record struct ImportLink(ImportLinkKind Kind, string? VideoId = null);

/// <summary>What the importer needs from the app it runs in.</summary>
public sealed class ImportsHost
{
    /// <summary>The folder downloads use too: imports, their tools and the job document live under it.</summary>
    public required string Root { get; init; }
    /// <summary>Runs a core write off the interface thread, one at a time, in the order asked.</summary>
    public required Action<Action<QuranLibrary>> Write { get; init; }
    /// <summary>The file's length in milliseconds once this computer's decoder has opened it as audio it can seek in; null when it can't.</summary>
    public required Func<string, Task<long?>> Probe { get; init; }
    /// <summary>Adds the finished recording to a collection; false when that collection is gone.</summary>
    public Func<ImportEntry, string, bool> AddToCollection { get; init; } = (_, _) => false;
    /// <summary>A reimport brought other bytes, so a saved place in the old ones means nothing now.</summary>
    public Action<ImportEntry> BytesReplaced { get; init; } = _ => { };
    /// <summary>The names changed; what is playing shows the new ones.</summary>
    public Action<ImportEntry> Renamed { get; init; } = _ => { };
    /// <summary>The recording is about to go: it stops playing and leaves the queue.</summary>
    public Action<ImportEntry> Deleting { get; init; } = _ => { };
    /// <summary>The core dropped the recording from history and every collection; their lists read it again.</summary>
    public Action<ImportEntry> Deleted { get; init; } = _ => { };
    public Action<string> Announce { get; init; } = _ => { };
}

/// <summary>
/// Recordings imported from YouTube: one M4A file each, kept until the listener deletes it. The
/// shared core keeps the entries and every reference to them; this class runs the one import job,
/// checks the audio and owns the files. Windows and Linux share it.
///
/// Nothing here reaches diagnostics: no link, title, video id, path or helper output.
/// </summary>
public sealed class Imports
{
    private sealed record Tool(string File, string Url, string Sha256, long Bytes);

    /// <summary>
    /// The exact builds the importer runs. Nothing else is ever executed: a download that doesn't
    /// match is discarded, and the installed files are checked again before every run.
    /// </summary>
    private static readonly Tool[] Tools = OperatingSystem.IsWindows()
        ?
        [
            new("yt-dlp.exe", "https://github.com/yt-dlp/yt-dlp/releases/download/2026.12.12/yt-dlp.exe",
                "4ecf269cf8d492df9a1e5c8b52658a2b531bb18cb7739045229707fa3d8c76b6", 23_676_803),
            new("qjs.exe", "https://github.com/quickjs-ng/quickjs/releases/download/v0.19.0/qjs-windows-x86_64.exe",
                "b1315b129faab4fd7fa466946289f33446917476e86cbb5ad523124318e6628c", 1_979_896),
        ]
        :
        [
            new("yt-dlp", "https://github.com/yt-dlp/yt-dlp/releases/download/2026.12.12/yt-dlp_linux",
                "57fb976d662123be366065e364f0f4a8924007c2988c7b1ca3b309201333cc7a", 41_443_808),
            new("qjs", "https://github.com/quickjs-ng/quickjs/releases/download/v0.19.0/qjs-linux-x86_64",
                "a3ccc5e977de30b9441a9100fa07479f2e307330d9df6cd62dec0ea7e14393cb", 2_813_896),
        ];

    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    private sealed class ImportFailure(string message) : Exception(message);

    private readonly ImportsHost _host;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;
    private List<ImportEntry> _recordings = [];
    private HashSet<string> _missing = [];
    private CancellationTokenSource? _running;
    private Process? _helper;
    /// <summary>The video's own title, as the helper reports it before the transfer starts.</summary>
    private string _videoTitle = "";

    public Imports(ImportsHost host)
    {
        _host = host;
        host.Write(library =>
        {
            var recordings = Read(library);
            // Only what a quit left half done goes. A recording no entry names stays: the document that
            // named it may be the thing that was damaged.
            TryDelete(Staging);
            FinishDeletions(Folder);
            var missing = recordings.Where(r => FilePath(r) is not { } file || Size(file) != r.ByteCount).Select(r => r.Id).ToHashSet();
            ImportRequest? left = null;
            try
            {
                if (File.Exists(JobFile)) left = JsonSerializer.Deserialize(File.ReadAllText(JobFile), ImportJson.Default.ImportRequest);
            }
            catch (Exception) { }
            // A file already moved into place stays: its entry may be what can't be read, and Retry writes over it.
            if (left?.Id is { } id && recordings.Any(r => r.Id == id) && !missing.Contains(id))
            {
                // It finished; only its job document was left.
                TryDelete(JobFile);
                left = null;
            }
            var tools = InstalledToolsBytes();
            Post(() =>
            {
                _recordings = recordings;
                _missing = missing;
                ToolsBytes = tools;
                if (left != null && Job == null) Job = new ImportJob(left, ImportStage.Interrupted);
                IsLoaded = true;
                Changed?.Invoke();
            });
        });
    }

    /// <summary>A recording was added, renamed or deleted, the job changed stage, or the tools came or went.</summary>
    public event Action? Changed;
    /// <summary>The running job moved on within its stage.</summary>
    public event Action? ProgressChanged;

    public bool IsLoaded { get; private set; }
    /// <summary>Newest first.</summary>
    public IReadOnlyList<ImportEntry> Recordings => _recordings;
    public ImportJob? Job { get; private set; }
    /// <summary>Entries whose file is gone or damaged. They stay listed, as Unavailable.</summary>
    public IReadOnlySet<string> Missing => _missing;
    /// <summary>What the import tools take on disk; zero while they aren't installed.</summary>
    public long ToolsBytes { get; private set; }
    public bool ToolsInstalled => ToolsBytes > 0;
    /// <summary>Something the last import could not do, such as joining a collection deleted meanwhile.</summary>
    public string? Notice { get; private set; }
    /// <summary>What the recordings take on disk. A missing file takes nothing.</summary>
    public long TotalBytes => _recordings.Where(r => !_missing.Contains(r.Id)).Sum(r => r.ByteCount);
    /// <summary>What installing the tools downloads, for the dialog that asks first.</summary>
    public static long ToolsDownloadBytes => Tools.Sum(t => t.Bytes);

    public ImportEntry? Recording(string id) => _recordings.FirstOrDefault(r => r.Id == id);
    /// <summary>The import a held recording names, by its provider.</summary>
    public ImportEntry? Named(string provider) =>
        provider.StartsWith("import:", StringComparison.Ordinal) ? Recording(provider["import:".Length..]) : null;
    /// <summary>The recording already imported from this video, whichever link named it.</summary>
    public ImportEntry? Existing(string videoId) => _recordings.FirstOrDefault(r => r.SourceVideoId == videoId);
    /// <summary>The recording's file when it is there to play.</summary>
    public string? PlayableFile(ImportEntry recording) => _missing.Contains(recording.Id) ? null : FilePath(recording);

    /// <summary>The recording the Imports page should bring into view, until it has.</summary>
    public string? Revealing { get; private set; }

    /// <summary>Asks the Imports page to show one recording, whatever it was searching for.</summary>
    public void Reveal(ImportEntry recording)
    {
        Revealing = recording.Id;
        Changed?.Invoke();
    }

    public void Revealed() => Revealing = null;

    public void DismissNotice()
    {
        Notice = null;
        Changed?.Invoke();
    }

    // Links

    /// <summary>
    /// The one video a pasted link names. Only HTTPS on YouTube's own hosts is read, and only the
    /// video's id is kept: the canonical link is rebuilt from it, so no share parameter survives.
    /// </summary>
    public static ImportLink Link(string text)
    {
        var invalid = new ImportLink(ImportLinkKind.Invalid);
        text = text.Trim();
        // The id is checked as it was typed: an escape hides what it would become.
        if (text.Contains('%') || !Uri.TryCreate(text, UriKind.Absolute, out var url) || url.Scheme != "https" || url.UserInfo.Length > 0
            || !url.IsDefaultPort || !text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return invalid;
        // A port named in the text is refused even when it is the default one's number elsewhere.
        var authority = text["https://".Length..].Split('/', '?', '#')[0];
        if (authority.Contains(':') || authority.Contains('@')) return invalid;
        var host = url.Host.ToLowerInvariant();
        foreach (var prefix in new[] { "www.", "m.", "music." })
            if (host.StartsWith(prefix, StringComparison.Ordinal)) { host = host[prefix.Length..]; break; }
        var parts = url.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        string? Query(string name) => url.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('=', 2)).Where(pair => pair[0] == name).Select(pair => pair.Length > 1 ? pair[1] : "").FirstOrDefault();
        string? candidate;
        switch (host)
        {
            case "youtu.be":
                candidate = parts.Length == 1 ? parts[0] : null;
                break;
            case "youtube.com" or "youtube-nocookie.com":
                if (parts is ["watch"]) candidate = Query("v");
                else if (parts.Length == 2 && parts[0] is "shorts" or "live" or "embed") candidate = parts[1];
                else if (parts is ["playlist"] && Query("list") != null) return new(ImportLinkKind.Playlist);
                else candidate = null;
                break;
            default:
                return invalid;
        }
        return candidate is { Length: 11 } id && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? new(ImportLinkKind.Video, id) : invalid;
    }

    // The job

    /// <summary>Starts the import. One runs at a time; the dialog doesn't offer a second.</summary>
    public void Start(ImportRequest request)
    {
        if (Job?.IsRunning == true || !IsLoaded) return;
        Notice = null;
        request.Id ??= request.Replacing ?? Guid.NewGuid().ToString();
        SetJob(new ImportJob(request, ToolsInstalled ? ImportStage.Downloading : ImportStage.InstallingTools));
        try
        {
            Directory.CreateDirectory(_host.Root);
            File.WriteAllText(JobFile, JsonSerializer.Serialize(request, ImportJson.Default.ImportRequest));
        }
        catch (Exception) { }
        var cancel = _running = new CancellationTokenSource();
        _ = RunJob(request, cancel);
    }

    private async Task RunJob(ImportRequest request, CancellationTokenSource cancel)
    {
        try
        {
            await Run(request, cancel.Token);
            DismissJob();
        }
        catch (Exception error) when (error is OperationCanceledException || cancel.IsCancellationRequested)
        {
            // Whatever step it was in, a cancelled import ends as one.
            DismissJob();
        }
        catch (Exception error)
        {
            TryDelete(Staging);
            _running = null;
            SetJob(new ImportJob(request, ImportStage.Failed, Message: (error as ImportFailure)?.Message ?? L.T("The import didn't finish. Try again.")));
        }
        finally
        {
            cancel.Dispose();
        }
    }

    public void Retry()
    {
        if (Job is { IsRunning: false } job) Start(job.Request);
    }

    /// <summary>Stops a running import and clears what it staged; dismisses one that stopped.</summary>
    public void Cancel()
    {
        if (Job?.IsRunning == true) _running?.Cancel();
        else DismissJob();
    }

    private void DismissJob()
    {
        _running = null;
        TryDelete(JobFile);
        TryDelete(Staging);
        SetJob(null);
    }

    private void SetJob(ImportJob? job)
    {
        var isNewStage = job != null && job.Stage != Job?.Stage;
        Job = job;
        // Each stage and the failure are said once; the bytes that count up within a stage are not.
        if (isNewStage) _host.Announce(ImportText.Status(job!));
        Changed?.Invoke();
    }

    private void Progress(ImportJob job)
    {
        if (Job?.IsRunning != true) return;
        if (Job.Stage != job.Stage)
        {
            SetJob(job);
            return;
        }
        Job = job;
        ProgressChanged?.Invoke();
    }

    private async Task Run(ImportRequest request, CancellationToken cancel)
    {
        if (!ToolsInstalled) await InstallTools(request, cancel);
        cancel.ThrowIfCancellationRequested();
        if (!await Task.Run(ToolsVerified, cancel))
        {
            // Changed since they were installed: they are never run, and the next import installs them again.
            DiscardTools();
            throw new ImportFailure(L.T("The import tools couldn't be verified. Try again to install them."));
        }
        Progress(new ImportJob(request, ImportStage.Downloading));
        var staging = Staging;
        Directory.CreateDirectory(Path.Combine(staging, "tmp"));

        _videoTitle = "";
        var (status, errors) = await Helper(request.VideoId, staging, line =>
        {
            if (line.StartsWith("TILAWA_TITLE ", StringComparison.Ordinal)) _videoTitle = line["TILAWA_TITLE ".Length..].Trim();
            else if (line.StartsWith("TILAWA_PROGRESS ", StringComparison.Ordinal))
            {
                var numbers = line["TILAWA_PROGRESS ".Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Select(n => double.TryParse(n, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? (long)v : 0).ToArray();
                if (numbers.Length == 3) Progress(new ImportJob(request, ImportStage.Downloading, Received: numbers[0], Total: numbers[1] > 0 ? numbers[1] : numbers[2]));
            }
        }, cancel);
        cancel.ThrowIfCancellationRequested();
        var audio = Path.Combine(staging, "audio.m4a");
        if (status != 0 || !File.Exists(audio)) throw new ImportFailure(Explain(errors));

        Progress(new ImportJob(request, ImportStage.Checking));
        var unplayable = new ImportFailure(OperatingSystem.IsWindows()
            ? L.T("This PC couldn't play the audio it received, so nothing was kept. Try another video.")
            : L.T("This computer couldn't play the audio it received, so nothing was kept. Try another video."));
        var checkedAudio = await Task.Run(() => CheckAudio(audio, cancel), cancel) ?? throw unplayable;
        var durationMs = await _host.Probe(audio) ?? throw unplayable;
        cancel.ThrowIfCancellationRequested();

        var previous = request.Replacing is { } replacing ? Recording(replacing) : null;
        var id = request.Id!;
        var title = request.Title.Trim();
        var reciter = request.Reciter.Trim();
        var imported = new ImportEntry(
            id, request.VideoId, $"{id}.m4a",
            title.Length > 0 ? title : _videoTitle.Length > 0 ? _videoTitle : L.T("Imported recording"),
            reciter.Length > 0 ? reciter : null, durationMs, checkedAudio.Bytes, checkedAudio.Sha256,
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        // The file is in place before the entry names it; after a quit in between, the job document names the file.
        var file = FilePath(imported) ?? throw new ImportFailure(L.T("The import didn't finish. Try again."));
        Directory.CreateDirectory(Folder);
        File.Move(audio, file, overwrite: true);
        var isRecorded = false;
        _recordings = await OnCore(library =>
        {
            using var native = imported.ToCore();
            isRecorded = library.AddImport(native);
            return Read(library);
        });
        if (!isRecorded)
        {
            TryDelete(file);
            throw new ImportFailure(L.T("The import didn't finish. Try again."));
        }
        // An entry that was already there kept its names.
        imported = Recording(id) ?? imported;
        _missing.Remove(id);
        // Other bytes: the saved place no longer points at the same moment.
        if (previous != null && previous.Checksum != imported.Checksum) _host.BytesReplaced(imported);
        if (request.CollectionId is { } collection && !_host.AddToCollection(imported, collection))
            Notice = L.T("The recording is in Imports. Its collection was deleted, so it wasn't added to one.");
        _host.Announce(L.F("{0} imported", imported.Title));
    }

    // The library

    public async void Update(ImportEntry recording, string title, string reciter)
    {
        _recordings = await OnCore(library =>
        {
            library.UpdateImport(recording.Id, title.Trim(), reciter.Trim() is { Length: > 0 } name ? name : null);
            return Read(library);
        });
        if (Recording(recording.Id) is { } updated) _host.Renamed(updated);
        Changed?.Invoke();
    }

    /// <summary>
    /// Deletes the file and every place that held it. A deleted recording that was playing stops,
    /// and nothing starts in its place.
    /// </summary>
    public async void Delete(ImportEntry recording)
    {
        // An import that would bring this recording back stops with it.
        if (Job?.Request.Replacing == recording.Id) Cancel();
        _host.Deleting(recording);
        var isDeleted = false;
        _recordings = await OnCore(library =>
        {
            // Marked first: Windows refuses to delete a file the player hasn't let go of yet, and the
            // next launch finishes that.
            var file = FilePath(recording);
            try { if (File.Exists(file)) File.WriteAllText(file + DeletedMark, ""); } catch (Exception) { }
            FinishDeletions(Folder);
            // The entry is the only way back to a file that could be neither deleted nor marked.
            isDeleted = !File.Exists(file) || File.Exists(file + DeletedMark);
            if (isDeleted) library.RemoveImport(recording.Id);
            return Read(library);
        });
        if (!isDeleted)
        {
            Notice = L.F("“{0}” couldn't be deleted. Try again.", recording.Title);
            _host.Announce(Notice);
            Changed?.Invoke();
            return;
        }
        _missing.Remove(recording.Id);
        _host.Deleted(recording);
        Changed?.Invoke();
    }

    /// <summary>Whether the one job is free for this recording: another that stopped keeps its details until it is dismissed.</summary>
    public bool CanReimport(ImportEntry recording) => Job == null || (!Job.IsRunning && Job.Request.Replacing == recording.Id);

    /// <summary>Brings a missing file back from the same video, under the entry's own names.</summary>
    public void Reimport(ImportEntry recording) => Start(new ImportRequest
    {
        VideoId = recording.SourceVideoId, Title = recording.Title, Reciter = recording.Reciter ?? "", Replacing = recording.Id,
    });

    /// <summary>Deletes the files marked for it, and nothing else.</summary>
    internal static void FinishDeletions(string folder)
    {
        try
        {
            if (!Directory.Exists(folder)) return;
            foreach (var marker in Directory.EnumerateFiles(folder, "*" + DeletedMark))
            {
                var file = marker[..^DeletedMark.Length];
                TryDelete(file);
                if (!File.Exists(file)) TryDelete(marker);
            }
        }
        catch (Exception) { }
    }

    private static List<ImportEntry> Read(QuranLibrary library)
    {
        var natives = library.Imports();
        try { return natives.Select(ImportEntry.From).ToList(); }
        finally { foreach (var native in natives) native.Dispose(); }
    }

    /// <summary>Runs a core call in the write queue and brings its answer back to the interface thread.</summary>
    private Task<T> OnCore<T>(Func<QuranLibrary, T> call)
    {
        var done = new TaskCompletionSource<T>();
        _host.Write(library =>
        {
            try
            {
                var value = call(library);
                Post(() => done.SetResult(value));
            }
            catch (Exception error) { Post(() => done.SetException(error)); }
        });
        return done.Task;
    }

    // Tools

    private long InstalledToolsBytes()
    {
        var sizes = Tools.Select(t => Size(Path.Combine(ToolsFolder, t.File))).ToArray();
        return sizes.Zip(Tools).All(pair => pair.First == pair.Second.Bytes) ? sizes.Sum() : 0;
    }

    private bool ToolsVerified() => Tools.All(t => Sha256(Path.Combine(ToolsFolder, t.File))?.Sha256 == t.Sha256);

    private async Task InstallTools(ImportRequest request, CancellationToken cancel)
    {
        var failure = new ImportFailure(L.T("The import tools couldn't be installed. Check your connection and try again."));
        try
        {
            var drive = new DriveInfo(OperatingSystem.IsWindows() ? Path.GetPathRoot(Path.GetFullPath(_host.Root))! : _host.Root);
            if (drive.AvailableFreeSpace < ToolsDownloadBytes * 2)
                throw new ImportFailure(OperatingSystem.IsWindows()
                    ? L.T("Not enough space on this PC to install the import tools.")
                    : L.T("Not enough space on this computer to install the import tools."));
        }
        catch (Exception error) when (error is not ImportFailure) { }
        Directory.CreateDirectory(ToolsFolder);
        long done = 0;
        var buffer = new byte[1 << 16];
        foreach (var tool in Tools)
        {
            var file = Path.Combine(ToolsFolder, tool.File);
            var arriving = file + ".download";
            string hash;
            try
            {
                using var response = await Http.GetAsync(tool.Url, HttpCompletionOption.ResponseHeadersRead, cancel);
                response.EnsureSuccessStatusCode();
                using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                await using (var body = await response.Content.ReadAsStreamAsync(cancel))
                await using (var output = File.Create(arriving))
                {
                    long received = 0, reported = 0;
                    int read;
                    while ((read = await body.ReadAsync(buffer, cancel)) > 0)
                    {
                        // A file that outgrows its pin is not the pinned file.
                        if ((received += read) > tool.Bytes) throw new ImportFailure(L.T("The import tools couldn't be verified. Try again to install them."));
                        hasher.AppendData(buffer, 0, read);
                        await output.WriteAsync(buffer.AsMemory(0, read), cancel);
                        if (received - reported < 1 << 20) continue;
                        reported = received;
                        Progress(new ImportJob(request, ImportStage.InstallingTools, Fraction: (double)(done + received) / ToolsDownloadBytes));
                    }
                }
                hash = Convert.ToHexStringLower(hasher.GetHashAndReset());
            }
            catch (Exception error)
            {
                // One tool without the other is of no use, and nothing would show the room it takes.
                DiscardTools();
                if (error is OperationCanceledException or ImportFailure) throw;
                throw failure;
            }
            if (hash != tool.Sha256)
            {
                DiscardTools();
                throw new ImportFailure(L.T("The import tools couldn't be verified. Try again to install them."));
            }
            File.Move(arriving, file, overwrite: true);
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                    | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            done += tool.Bytes;
        }
        ToolsBytes = InstalledToolsBytes();
    }

    /// <summary>Removes the tools. Every imported recording stays and plays: the system decodes them.</summary>
    public void RemoveTools()
    {
        if (Job?.IsRunning == true) return;
        DiscardTools();
        Changed?.Invoke();
    }

    private void DiscardTools()
    {
        TryDelete(ToolsFolder);
        ToolsBytes = 0;
    }

    // The helper

    /// <summary>
    /// Runs the pinned helper for one video. Arguments are passed apart, never through a shell;
    /// its home, temporary files and output all stay inside the staging folder; it reads no
    /// configuration, follows no playlist and takes exactly one format or nothing.
    /// </summary>
    private async Task<(int Status, string Errors)> Helper(string videoId, string staging, Action<string> onLine, CancellationToken cancel)
    {
        var start = new ProcessStartInfo(Path.Combine(ToolsFolder, Tools[0].File))
        {
            WorkingDirectory = staging, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        var temporary = Path.Combine(staging, "tmp");
        start.Environment.Clear();
        if (OperatingSystem.IsWindows())
        {
            var system = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            foreach (var (name, value) in new[]
            {
                ("SystemRoot", system), ("PATH", Path.Combine(system, "System32")), ("USERPROFILE", staging), ("HOME", staging),
                ("APPDATA", staging), ("LOCALAPPDATA", staging), ("TEMP", temporary), ("TMP", temporary),
            }) start.Environment[name] = value;
        }
        else
        {
            foreach (var (name, value) in new[]
            {
                ("HOME", staging), ("TMPDIR", temporary), ("PATH", "/usr/bin:/bin"), ("LANG", "C.UTF-8"), ("LC_ALL", "C.UTF-8"),
            }) start.Environment[name] = value;
        }
        foreach (var argument in new[]
        {
            "--ignore-config", "--no-cache-dir", "--no-playlist", "--no-update", "--color", "never", "--encoding", "utf-8",
            // Nothing but the two pinned files runs: no plugins, no fetched components, and no other
            // JavaScript runtime the computer happens to have, which would otherwise be preferred.
            "--no-plugin-dirs", "--no-remote-components", "--no-js-runtimes",
            "--js-runtimes", "quickjs:" + Path.Combine(ToolsFolder, Tools[1].File),
            // AAC-LC in an M4A container, mono or stereo, or nothing: no fallback, no merging.
            "--format", "bestaudio[ext=m4a][acodec=mp4a.40.2][audio_channels<=2]",
            "--match-filters", "!is_live & live_status!=is_upcoming",
            // The stream is kept as it arrives: no fixing up, re-muxing or re-encoding.
            "--fixup", "never", "--no-part", "--no-mtime",
            "--paths", staging, "--output", "audio.%(ext)s",
            "--print", "before_dl:TILAWA_TITLE %(title)s", "--no-simulate",
            "--progress", "--newline",
            "--progress-template", "download:TILAWA_PROGRESS %(progress.downloaded_bytes|0)s %(progress.total_bytes|0)s %(progress.total_bytes_estimate|0)s",
            "--", "https://www.youtube.com/watch?v=" + videoId,
        }) start.ArgumentList.Add(argument);

        using var process = _helper = new Process { StartInfo = start };
        var errors = new StringBuilder();
        process.OutputDataReceived += (_, e) => { if (e.Data is { } line) Post(() => onLine(line)); };
        process.ErrorDataReceived += (_, e) =>
        {
            // Only the end of what it wrote, which only Explain reads.
            if (e.Data is not { } line) return;
            lock (errors)
            {
                errors.AppendLine(line);
                if (errors.Length > 16_384) errors.Remove(0, errors.Length - 16_384);
            }
        };
        process.Start();
        process.StandardInput.Close();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            await process.WaitForExitAsync(cancel);
        }
        catch (OperationCanceledException)
        {
            // The helper unpacks itself and runs as a child, so the whole tree goes.
            try { process.Kill(entireProcessTree: true); } catch (Exception) { }
            await process.WaitForExitAsync(CancellationToken.None);
            throw;
        }
        finally { _helper = null; }
        lock (errors) return (process.ExitCode, errors.ToString());
    }

    /// <summary>Tilawa is quitting: the helper goes with it. The job document stays, for Retry at the next launch.</summary>
    public void Quit()
    {
        try { _helper?.Kill(entireProcessTree: true); } catch (Exception) { }
    }

    /// <summary>The helper's last words as something a listener can act on. Its own text is never shown or logged.</summary>
    public static string Explain(string errors)
    {
        var text = errors.ToLowerInvariant();
        bool Has(params string[] any) => any.Any(text.Contains);
        if (Has("no space left"))
            return OperatingSystem.IsWindows()
                ? L.T("Not enough space on this PC to finish the import. Nothing saved was removed.")
                : L.T("Not enough space on this computer to finish the import. Nothing saved was removed.");
        if (Has("requested format is not available", "no video formats")) return L.T("This video has no compatible M4A audio. Try another video.");
        if (Has("does not pass filter", "live event", "is live", "premieres in"))
            return L.T("A live or upcoming video can't be imported. Try again once it has ended, or use another link.");
        if (Has("private video", "sign in", "members-only", "confirm your age", "age-restricted"))
            return L.T("This video needs a sign-in, so it can't be imported. Try another link.");
        if (Has("unavailable", "not available", "removed")) return L.T("This video is unavailable. Try another link.");
        if (Has("unable to download", "timed out", "connection", "resolve")) return L.T("Could not connect. Please try again.");
        return L.T("The import didn't finish. Try again.");
    }

    // Checks

    /// <summary>
    /// The file's size and checksum when it is what Tilawa keeps: a whole, unprotected, audio-only
    /// MPEG-4 file with one AAC-LC track, mono or stereo at 44.1 or 48 kHz. The name is no evidence,
    /// so the file is read. Whether this computer plays it is the host's probe to answer.
    /// </summary>
    internal static (string Sha256, long Bytes)? CheckAudio(string file, CancellationToken cancel = default)
    {
        try
        {
            using var stream = File.OpenRead(file);
            var length = stream.Length;
            long offset = 0, moovStart = 0, moovSize = -1;
            var header = new byte[16];
            while (offset < length)
            {
                stream.Position = offset;
                stream.ReadExactly(header, 0, 8);
                long size = ReadUInt32(header, 0);
                var head = 8;
                if (size == 1)
                {
                    stream.ReadExactly(header, 8, 8);
                    size = (long)((ulong)ReadUInt32(header, 8) << 32 | ReadUInt32(header, 12));
                    head = 16;
                }
                else if (size == 0) size = length - offset;
                // Every box ends inside the file, and the last one ends with it: nothing is cut short.
                if (size < head || size > length - offset) return null;
                var type = Encoding.ASCII.GetString(header, 4, 4);
                if (offset == 0 && type != "ftyp") return null;
                if (type == "moov")
                {
                    if (moovSize >= 0) return null;
                    (moovStart, moovSize) = (offset + head, size - head);
                }
                offset += size;
            }
            if (moovSize is < 0 or > 8 << 20) return null;
            var moov = new byte[moovSize];
            stream.Position = moovStart;
            stream.ReadExactly(moov);
            if (!IsPlainAac(moov)) return null;
            stream.Position = 0;
            // A long file takes a while to read, and a cancelled import doesn't wait for it.
            return (Convert.ToHexStringLower(SHA256.HashDataAsync(stream, cancel).AsTask().GetAwaiter().GetResult()), length);
        }
        catch (Exception) when (!cancel.IsCancellationRequested) { return null; }
    }

    private static uint ReadUInt32(ReadOnlySpan<byte> bytes, int at) =>
        (uint)(bytes[at] << 24 | bytes[at + 1] << 16 | bytes[at + 2] << 8 | bytes[at + 3]);

    /// <summary>The payloads of the boxes of one type directly inside a container's payload.</summary>
    private static List<(int Start, int Length)> Boxes(ReadOnlySpan<byte> bytes, int start, int length, string type)
    {
        var found = new List<(int, int)>();
        var end = start + length;
        for (var at = start; at + 8 <= end;)
        {
            var size = (long)ReadUInt32(bytes, at);
            if (size < 8 || size > end - at) throw new InvalidDataException();
            if (Encoding.ASCII.GetString(bytes.Slice(at + 4, 4)) == type) found.Add((at + 8, (int)size - 8));
            at += (int)size;
        }
        return found;
    }

    private static bool IsPlainAac(ReadOnlySpan<byte> moov)
    {
        (int Start, int Length) One(ReadOnlySpan<byte> bytes, (int Start, int Length) inside, string type) =>
            Boxes(bytes, inside.Start, inside.Length, type) is [var only] ? only : throw new InvalidDataException();

        var trak = One(moov, (0, moov.Length), "trak");
        var mdia = One(moov, trak, "mdia");
        var hdlr = One(moov, mdia, "hdlr");
        if (Encoding.ASCII.GetString(moov.Slice(hdlr.Start + 8, 4)) != "soun") return false;
        var stsd = One(moov, One(moov, One(moov, mdia, "minf"), "stbl"), "stsd");
        // One description, and it is plain AAC: an encrypted track is described as "enca".
        if (ReadUInt32(moov, stsd.Start + 4) != 1) return false;
        var mp4a = One(moov, (stsd.Start + 8, stsd.Length - 8), "mp4a");
        // The sound description's first form, 28 bytes before its boxes.
        if (moov[mp4a.Start + 8] != 0 || moov[mp4a.Start + 9] != 0) return false;
        var esds = One(moov, (mp4a.Start + 28, mp4a.Length - 28), "esds");

        var at = esds.Start + 4;
        var end = esds.Start + esds.Length;
        int Descriptor(ReadOnlySpan<byte> bytes, byte tag)
        {
            if (bytes[at++] != tag) throw new InvalidDataException();
            var size = 0;
            for (var i = 0; i < 4; i++)
            {
                var part = bytes[at++];
                size = size << 7 | part & 0x7F;
                if ((part & 0x80) == 0) break;
            }
            if (size > end - at) throw new InvalidDataException();
            return size;
        }
        Descriptor(moov, 0x03);
        var flags = moov[at + 2];
        at += 3;
        if ((flags & 0x80) != 0) at += 2;
        if ((flags & 0x40) != 0) at += 1 + moov[at];
        if ((flags & 0x20) != 0) at += 2;
        Descriptor(moov, 0x04);
        // MPEG-4 audio.
        if (moov[at] != 0x40) return false;
        at += 13;
        if (Descriptor(moov, 0x05) < 2) return false;
        // AAC-LC, at 48 or 44.1 kHz, mono or stereo.
        var objectType = moov[at] >> 3;
        var rate = (moov[at] & 0x07) << 1 | moov[at + 1] >> 7;
        var channels = moov[at + 1] >> 3 & 0x0F;
        return objectType == 2 && rate is 3 or 4 && channels is 1 or 2;
    }

    private static (string Sha256, long Bytes)? Sha256(string file)
    {
        try
        {
            using var stream = File.OpenRead(file);
            return (Convert.ToHexStringLower(SHA256.HashData(stream)), stream.Length);
        }
        catch (Exception) { return null; }
    }

    // Files

    private string Folder => Path.Combine(_host.Root, "imports");
    private string Staging => Path.Combine(Folder, ".staging");
    private string ToolsFolder => Path.Combine(_host.Root, "import-tools");
    private string JobFile => Path.Combine(_host.Root, "import-job.json");
    /// <summary>What a recording's file is marked with while it waits to be deleted.</summary>
    private const string DeletedMark = ".deleted";

    /// <summary>The recording's file, or null when its name would lead anywhere but the imports folder.</summary>
    public string? FilePath(ImportEntry recording) => FileName(recording.FileName) is { } name ? Path.Combine(Folder, name) : null;

    internal static string? FileName(string name) =>
        name.Length > 0 && !name.StartsWith('.') && name.IndexOfAny(['/', '\\', ':']) < 0 && Path.GetFileName(name) == name ? name : null;

    private static long Size(string file)
    {
        try { return new FileInfo(file) is { Exists: true } info ? info.Length : 0; }
        catch (Exception) { return 0; }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
            else File.Delete(path);
        }
        catch (Exception) { }
    }

    private void Post(Action action)
    {
        if (_ui == null) action();
        else _ui.Post(_ => action(), null);
    }
}

/// <summary>The importer's words, the same on both desktops.</summary>
public static class ImportText
{
    public static string Title(ImportJob job) => job.Request.Title.Trim().Length > 0 ? job.Request.Title.Trim() : L.T("YouTube video");

    /// <summary>The job's stage in words.</summary>
    public static string Status(ImportJob job) => job.Stage switch
    {
        ImportStage.InstallingTools => L.F("Installing tools · {0}", L.Digits($"{(int)(job.Fraction * 100)}%")),
        ImportStage.Downloading when job.Total > 0 => L.F("Downloading · {0} of {1}", DownloadText.Bytes(job.Received), DownloadText.Bytes(job.Total)),
        ImportStage.Downloading => L.T("Downloading"),
        ImportStage.Checking => L.T("Checking audio…"),
        ImportStage.Failed => job.Message ?? L.T("The import didn't finish. Try again."),
        _ => L.T("Interrupted. Tilawa quit during this import; its details are kept."),
    };

    /// <summary>How far the job is, when its stage can say.</summary>
    public static double? Fraction(ImportJob job) => job.Stage switch
    {
        ImportStage.InstallingTools => job.Fraction,
        ImportStage.Downloading when job.Total > 0 => Math.Clamp((double)job.Received / job.Total, 0, 1),
        _ => null,
    };

    /// <summary>Said before an import that would take the place of one that stopped.</summary>
    public static string? Replaces(Imports imports) =>
        imports.Job is { IsRunning: false } ? L.T("This replaces the import that didn't finish.") : null;

    public static string Count(Imports imports) => L.N(imports.Recordings.Count, "{0} recording", "{0} recordings");

    /// <summary>The page's line under its title.</summary>
    public static string Summary(Imports imports) => imports.Recordings.Count == 0 ? "" :
        $"{Count(imports)} · {DownloadText.Bytes(imports.TotalBytes)} · {L.T("kept until you delete them")}";

    public static string Empty => OperatingSystem.IsWindows()
        ? L.T("Paste a YouTube link to keep its audio on this PC, with a title and reciter of your own.")
        : L.T("Paste a YouTube link to keep its audio on this computer, with a title and reciter of your own.");

    public static string Intro => OperatingSystem.IsWindows()
        ? L.T("Save the original M4A audio to Imports on this PC, for offline listening.")
        : L.T("Save the original M4A audio to Imports on this computer, for offline listening.");

    public static string FreeLabel => OperatingSystem.IsWindows() ? L.T("Free on this PC") : L.T("Free on this computer");

    /// <summary>Why a pasted link can't be imported; null for a link to one video.</summary>
    public static string? Problem(ImportLink link) => link.Kind switch
    {
        ImportLinkKind.Invalid => L.T("That isn't a link to a YouTube video. Paste one that opens a single video."),
        ImportLinkKind.Playlist => L.T("That link is a playlist. Paste the link to one video in it."),
        _ => null,
    };

    public static string Tools(Imports imports) => imports.ToolsInstalled
        ? L.F("{0}. Removing them keeps every recording playable.", DownloadText.Bytes(imports.ToolsBytes))
        : L.T("Not installed. The first import installs them.");

    public static string DeleteQuestion(ImportEntry recording) => L.F("Delete “{0}” from your library?", recording.Title);

    /// <summary>What deleting frees and where else the recording goes from.</summary>
    public static string DeleteMessage(Imports imports, ImportEntry recording, IReadOnlyList<string> references)
    {
        var freed = DownloadText.Bytes(recording.ByteCount);
        var places = string.Join(L.IsArabic ? "، " : ", ", references);
        if (imports.Missing.Contains(recording.Id))
            return references.Count == 0
                ? L.T("Its audio file is missing, so this frees no space. It can't be undone.")
                : L.F("Its audio file is missing, so this frees no space. It is also removed from {0}. It can't be undone.", places);
        if (references.Count == 0)
            return OperatingSystem.IsWindows()
                ? L.F("This deletes its audio file and frees {0} on this PC. It can't be undone.", freed)
                : L.F("This deletes its audio file and frees {0} on this computer. It can't be undone.", freed);
        return OperatingSystem.IsWindows()
            ? L.F("This deletes its audio file and frees {0} on this PC. It is also removed from {1}. It can't be undone.", freed, places)
            : L.F("This deletes its audio file and frees {0} on this computer. It is also removed from {1}. It can't be undone.", freed, places);
    }
}

[JsonSerializable(typeof(ImportRequest))]
internal sealed partial class ImportJson : JsonSerializerContext;
