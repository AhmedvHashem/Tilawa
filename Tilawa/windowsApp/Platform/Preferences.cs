using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace TilawaWindows.Platform;

public enum AppearanceChoice { System, Light, Dark }

public enum AccentChoice { System, Green, Gold }

/// <summary>
/// Settings › General, kept across launches beside the shared library documents.
/// shortcut: a small JSON file; move it into the shared preferences document when one exists.
/// </summary>
public sealed class Preferences
{
    private static readonly string FilePath = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Tilawa", "windows-preferences.json");

    internal sealed record Stored(
        AppearanceChoice Appearance,
        AccentChoice Accent,
        bool? ShareDiagnostics = null,
        bool AutoCheckUpdates = true,
        string? Language = null,
        [property: JsonPropertyName("reader.textSize")] int ReaderTextSize = 2,
        [property: JsonPropertyName("reader.dimsOthers")] bool ReaderDimsOthers = true,
        long DownloadLimitBytes = 0,
        bool DownloadsOnMetered = false);

    private readonly object _saveGate = new();
    private Task _pendingSave = Task.CompletedTask;
    private AppearanceChoice _appearance;
    private AccentChoice _accent;
    private bool? _shareDiagnostics;
    private bool _autoCheckUpdates = true;
    private string? _language;
    private int _readerTextSize = 2;
    private bool _readerDimsOthers = true;
    private long _downloadLimitBytes;
    private bool _downloadsOnMetered;

    public Preferences()
    {
        try
        {
            var stored = JsonSerializer.Deserialize(File.ReadAllText(FilePath), PreferencesJson.Default.Stored);
            if (stored != null)
            {
                _appearance = Enum.IsDefined(stored.Appearance) ? stored.Appearance : AppearanceChoice.System;
                _accent = Enum.IsDefined(stored.Accent) ? stored.Accent : AccentChoice.System;
                _shareDiagnostics = stored.ShareDiagnostics;
                _autoCheckUpdates = stored.AutoCheckUpdates;
                _language = stored.Language is "en" or "ar" ? stored.Language : null;
                _readerTextSize = stored.ReaderTextSize;
                _readerDimsOthers = stored.ReaderDimsOthers;
                _downloadLimitBytes = Math.Max(0, stored.DownloadLimitBytes);
                _downloadsOnMetered = stored.DownloadsOnMetered;
            }
        }
        catch (Exception)
        {
            // First launch or an unreadable file: the defaults stand.
        }
        LaunchedLanguage = _language;
    }

    /// <summary>The language this launch opened in; a change applies when Tilawa opens again.</summary>
    public string? LaunchedLanguage { get; }

    public AppearanceChoice Appearance
    {
        get => _appearance;
        set { if (_appearance != value) { _appearance = value; Save(); Changed?.Invoke(); } }
    }

    public AccentChoice Accent
    {
        get => _accent;
        set { if (_accent != value) { _accent = value; Save(); Changed?.Invoke(); } }
    }

    /// <summary>Null until the listener answers the first-launch question. Applies at once.</summary>
    public bool? ShareDiagnostics
    {
        get => _shareDiagnostics;
        set
        {
            if (_shareDiagnostics == value) return;
            _shareDiagnostics = value;
            Save();
            Diagnostics.Apply(value == true);
        }
    }

    /// <summary>Whether packaged Windows builds check for updates automatically on launch.</summary>
    public bool AutoCheckUpdates
    {
        get => _autoCheckUpdates;
        set { if (_autoCheckUpdates != value) { _autoCheckUpdates = value; Save(); } }
    }

    /// <summary>"en" or "ar", or null to follow Windows. Applies when Tilawa next opens.</summary>
    public string? Language
    {
        get => _language;
        set { if (_language != value) { _language = value; Save(); } }
    }

    /// <summary>The reader's text size, as a step into its sizes.</summary>
    public int ReaderTextSize
    {
        get => _readerTextSize;
        set { if (_readerTextSize != value) { _readerTextSize = value; Save(); ReaderChanged?.Invoke(); } }
    }

    /// <summary>Whether the reader fades the āyāt around the recited one.</summary>
    public bool ReaderDimsOthers
    {
        get => _readerDimsOthers;
        set { if (_readerDimsOthers != value) { _readerDimsOthers = value; Save(); ReaderChanged?.Invoke(); } }
    }

    /// <summary>The most room downloads may take, in bytes; 0 for no limit.</summary>
    public long DownloadLimitBytes
    {
        get => _downloadLimitBytes;
        set { if (_downloadLimitBytes != value) { _downloadLimitBytes = value; Save(); DownloadsChanged?.Invoke(); } }
    }

    /// <summary>Whether a metered network may carry downloads.</summary>
    public bool DownloadsOnMetered
    {
        get => _downloadsOnMetered;
        set { if (_downloadsOnMetered != value) { _downloadsOnMetered = value; Save(); DownloadsChanged?.Invoke(); } }
    }

    /// <summary>Appearance or accent changed.</summary>
    public event Action? Changed;
    /// <summary>The reader's text size or fading changed.</summary>
    public event Action? ReaderChanged;
    /// <summary>The storage limit or the metered-network setting changed.</summary>
    public event Action? DownloadsChanged;

    public void Flush(int timeoutMs = 2000)
    {
        Task pending;
        lock (_saveGate) pending = _pendingSave;
        try { pending.Wait(timeoutMs); } catch (Exception) { }
    }

    private void Save()
    {
        var snapshot = new Stored(_appearance, _accent, _shareDiagnostics, _autoCheckUpdates, _language, _readerTextSize, _readerDimsOthers,
            _downloadLimitBytes, _downloadsOnMetered);
        lock (_saveGate)
        {
            _pendingSave = _pendingSave.ContinueWith(_ =>
            {
                lock (_saveGate)
                {
                    try
                    {
                        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath)!);
                        var temporary = FilePath + ".tmp";
                        File.WriteAllText(temporary, JsonSerializer.Serialize(snapshot, PreferencesJson.Default.Stored));
                        File.Move(temporary, FilePath, overwrite: true);
                    }
                    catch (Exception)
                    {
                        // A preference that can't be written applies for this session only.
                    }
                }
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }
}

/// <summary>The trimmed Release build disables reflection JSON, so the file's shape is generated.</summary>
[JsonSerializable(typeof(Preferences.Stored))]
internal sealed partial class PreferencesJson : JsonSerializerContext;
