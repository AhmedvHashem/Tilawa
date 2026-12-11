using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tilawa.Linux;

internal sealed record Preferences(uint Appearance = 0, uint Accent = 0, bool? ShareDiagnostics = null, string? Language = null);

[JsonSerializable(typeof(Preferences))]
internal sealed partial class PreferencesJson : JsonSerializerContext;

/// <summary>Reads and atomically writes user preferences using source-generated JSON.</summary>
internal static class PreferencesStore
{
    public static readonly string?[] Languages = [null, "en", "ar"];

    private static string PreferencesPath
    {
        get
        {
            var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            if (string.IsNullOrWhiteSpace(config) || !Path.IsPathFullyQualified(config))
                config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
            return Path.Combine(config, "tilawa", "preferences.json");
        }
    }

    /// <summary>The saved interface language, read before any text or window loads: "en", "ar", or null for the system's.</summary>
    public static string? SavedLanguage => Read().Language;

    public static Preferences Read()
    {
        try
        {
            if (File.Exists(PreferencesPath))
            {
                using var stream = File.OpenRead(PreferencesPath);
                if (JsonSerializer.Deserialize(stream, PreferencesJson.Default.Preferences) is { } saved)
                    return new(Math.Min(saved.Appearance, 2), Math.Min(saved.Accent, 2), saved.ShareDiagnostics,
                        Array.IndexOf(Languages, saved.Language) > 0 ? saved.Language : null);
            }
        }
        catch (Exception error) { Console.Error.WriteLine(error.Message); }
        return new();
    }

    public static void Write(Preferences preferences)
    {
        var path = PreferencesPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(preferences, PreferencesJson.Default.Preferences));
        File.Move(temp, path, overwrite: true);
    }
}
