using static Tilawa.Linux.Widgets;

namespace Tilawa.Linux;

/// <summary>
/// Preferences: the Adw.PreferencesDialog for language, style, accent and crash reports, and applying the style and
/// accent to the window and the artwork. The window creates one after the player bar, whose lens reads the accent.
/// </summary>
internal sealed class SettingsDialog : IDisposable
{
    private readonly Adw.ApplicationWindow window;
    private readonly Gtk.Widget accentProbe;
    private readonly Action accentChanged;
    private readonly Action<Action> changeLibrary;
    private readonly AppDependencies library;
    private readonly Action<string> openDestination;
    private readonly string? launchedLanguage;
    /// <summary>The storage limits offered, in decimal gigabytes; 0 is none.</summary>
    private static readonly long[] Limits = [0, 1, 5, 10, 25, 50, 100];
    private Preferences preferences;
    private bool askedToShare;
    private GObject.SignalHandler<GObject.Object, GObject.Object.NotifySignalArgs>? styleManagerNotifyHandler;
    private GObject.SignalHandler<Gtk.Widget>? accentProbeMapHandler;

    /// <param name="accentProbe">A widget in the accent colour, to read the system accent from once it is mapped.</param>
    /// <param name="accentChanged">Redraws what is painted in the accent colour.</param>
    public SettingsDialog(Adw.ApplicationWindow window, Gtk.Widget accentProbe, Action accentChanged, Action<Action> changeLibrary,
        AppDependencies library, Action<string> openDestination)
    {
        this.library = library;
        this.openDestination = openDestination;
        this.window = window;
        this.accentProbe = accentProbe;
        this.accentChanged = accentChanged;
        this.changeLibrary = changeLibrary;
        preferences = PreferencesStore.Read();
        launchedLanguage = preferences.Language;
        Apply();
        Diagnostics.Apply(preferences.ShareDiagnostics == true);

        var weakSelf = new WeakReference<SettingsDialog>(this);
        accentProbeMapHandler = (_, _) =>
        {
            if (weakSelf.TryGetTarget(out var self)) self.RefreshAccentFromTheme();
        };
        window.OnMap += (_, _) =>
        {
            if (weakSelf.TryGetTarget(out var self)) self.RefreshAccentFromTheme();
        };
        accentProbe.OnMap += accentProbeMapHandler;
        styleManagerNotifyHandler = (_, args) =>
        {
            var prop = args.Pspec.GetName();
            if (prop is "accent-color" or "dark" or "color-scheme" && weakSelf.TryGetTarget(out var self))
                self.RefreshAccentFromTheme();
        };
        Adw.StyleManager.GetDefault().OnNotify += styleManagerNotifyHandler;
    }

    public void Present()
    {
        var dialog = Adw.PreferencesDialog.New();
        dialog.Title = L.T("Preferences");
        var page = Adw.PreferencesPage.New();
        page.Title = L.T("General");
        page.IconName = "preferences-system-symbolic";
        page.Add(LanguagePreference());
        var group = Adw.PreferencesGroup.New();
        group.Title = L.T("Appearance");
        AddPreference(L.T("Style"), [L.T("System"), L.T("Light"), L.T("Dark")], preferences.Appearance, choice => preferences with { Appearance = choice });
        AddPreference(L.T("Accent Color"), [L.T("System"), L.T("Green"), L.T("Gold")], preferences.Accent, choice => preferences with { Accent = choice });
        page.Add(group);
        page.Add(StoragePreferences(dialog));
        // Only a build that can send reports offers the choice.
        if (Diagnostics.IsAvailable)
        {
            var privacy = Adw.PreferencesGroup.New();
            privacy.Title = L.T("Privacy");
            var share = Adw.SwitchRow.New();
            share.Title = L.T("Share Crash Reports");
            share.Subtitle = L.T("Crash reports and anonymous launch counts, with your distribution and version. Never what you listen to or search for.");
            share.Active = preferences.ShareDiagnostics == true;
            share.OnNotify += (sender, args) =>
            {
                if (args.Pspec.GetName() == "active" && sender is Adw.SwitchRow switchRow) SetSharing(switchRow.Active);
            };
            privacy.Add(share);
            page.Add(privacy);
        }
        dialog.Add(page);
        dialog.Present(window);

        void AddPreference(string name, string[] options, uint initial, Func<uint, Preferences> update)
        {
            var row = Adw.ComboRow.New();
            row.Title = name;
            row.Model = Gtk.StringList.New(options);
            row.Selected = initial;
            row.OnNotify += (sender, args) =>
            {
                if (args.Pspec.GetName() != "selected" || sender is not Adw.ComboRow combo) return;
                preferences = update(combo.Selected);
                Apply();
                Save();
            };
            group.Add(row);
        }
    }

    /// <summary>The interface language, which applies when Tilawa next opens.</summary>
    private Adw.PreferencesGroup LanguagePreference()
    {
        var group = Adw.PreferencesGroup.New();
        var row = Adw.ComboRow.New();
        row.Title = L.T("Language");
        // Each language is named in itself.
        row.Model = Gtk.StringList.New([L.T("System"), "English", "العربية"]);
        row.Selected = (uint)Array.IndexOf(PreferencesStore.Languages, preferences.Language);
        row.OnNotify += (sender, args) =>
        {
            if (args.Pspec.GetName() != "selected" || sender is not Adw.ComboRow combo) return;
            preferences = preferences with { Language = PreferencesStore.Languages[combo.Selected] };
            combo.Subtitle = preferences.Language == launchedLanguage ? "" : L.T("Tilawa changes language when it opens again.");
            Save();
        };
        group.Add(row);
        return group;
    }

    /// <summary>Storage: what Tilawa keeps on this computer. Nothing saved is ever removed to make room.</summary>
    private Adw.PreferencesGroup StoragePreferences(Adw.PreferencesDialog dialog)
    {
        var downloads = library.Downloads;
        var group = Adw.PreferencesGroup.New();
        group.Title = L.T("Storage");
        var usage = Row("");
        usage.SubtitleLines = 0;
        group.Add(usage);

        var limit = Adw.ComboRow.New();
        limit.Title = L.T("Storage limit");
        limit.Subtitle = L.T("Downloads stop at the limit, and saved audio is never removed for you.");
        limit.Model = Gtk.StringList.New(Limits.Select(gb => gb == 0 ? L.T("No limit") : DownloadText.Bytes(gb * 1_000_000_000)).ToArray());
        limit.Selected = (uint)Math.Max(0, Array.IndexOf(Limits, preferences.DownloadLimitBytes / 1_000_000_000));
        limit.OnNotify += (sender, args) =>
        {
            if (args.Pspec.GetName() != "selected" || sender is not Adw.ComboRow combo) return;
            preferences = preferences with { DownloadLimitBytes = Limits[combo.Selected] * 1_000_000_000 };
            SaveDownloads();
        };
        group.Add(limit);

        var metered = Adw.SwitchRow.New();
        metered.Title = L.T("Download on metered networks");
        metered.Subtitle = L.T("On a metered connection, downloads wait unless you allow them.");
        metered.Active = preferences.DownloadsOnMetered;
        metered.OnNotify += (sender, args) =>
        {
            if (args.Pspec.GetName() != "active" || sender is not Adw.SwitchRow row) return;
            preferences = preferences with { DownloadsOnMetered = row.Active };
            SaveDownloads();
        };
        group.Add(metered);

        var manage = Row(L.T("Downloads"), "");
        var open = Gtk.Button.NewWithLabel(L.T("Manage…"));
        open.Valign = Gtk.Align.Center;
        open.OnClicked += (_, _) =>
        {
            dialog.Close();
            openDestination(AppRouter.Downloads);
        };
        manage.AddSuffix(open);
        group.Add(manage);

        var imports = library.Imports;
        var imported = Row(L.T("Imports"), "");
        var show = Gtk.Button.NewWithLabel(L.T("Show"));
        show.Valign = Gtk.Align.Center;
        show.OnClicked += (_, _) =>
        {
            dialog.Close();
            openDestination(AppRouter.Imports);
        };
        imported.AddSuffix(show);
        group.Add(imported);

        // Counted apart from the recordings, and removing them keeps every recording playable.
        var tools = Row(L.T("Import tools"), "");
        tools.SubtitleLines = 0;
        var removeTools = Gtk.Button.NewWithLabel(L.T("Remove"));
        removeTools.Valign = Gtk.Align.Center;
        removeTools.OnClicked += (_, _) => imports.RemoveTools();
        tools.AddSuffix(removeTools);
        group.Add(tools);

        void ShowStorage()
        {
            var unfinished = downloads.PartialBytes;
            usage.Title = L.F("{0} used by Tilawa", DownloadText.Bytes(downloads.SavedBytes + imports.TotalBytes + imports.ToolsBytes + unfinished));
            var parts = new List<string>
            {
                $"{L.T("Downloads")} {DownloadText.Bytes(downloads.SavedBytes)}",
                $"{L.T("Imports")} {DownloadText.Bytes(imports.TotalBytes)}",
                $"{L.T("Import tools")} {DownloadText.Bytes(imports.ToolsBytes)}",
                $"{L.T("Unfinished downloads")} {DownloadText.Bytes(unfinished)}",
            };
            imported.Subtitle = $"{ImportText.Count(imports)} · {DownloadText.Bytes(imports.TotalBytes)}";
            tools.Subtitle = ImportText.Tools(imports);
            removeTools.Sensitive = imports.ToolsInstalled && imports.Job?.IsRunning != true;
            if (downloads.FreeBytes is { } free) parts.Add(L.F("{0} free on this computer", DownloadText.Bytes(free)));
            usage.Subtitle = string.Join(" · ", parts);
            manage.Subtitle = L.N(downloads.SavedCount, "{0} surah", "{0} surahs") + " · " + DownloadText.Bytes(downloads.SavedBytes);
        }
        downloads.Changed += ShowStorage;
        downloads.ProgressChanged += ShowStorage;
        imports.Changed += ShowStorage;
        dialog.OnClosed += (_, _) =>
        {
            downloads.Changed -= ShowStorage;
            downloads.ProgressChanged -= ShowStorage;
            imports.Changed -= ShowStorage;
        };
        ShowStorage();
        return group;
    }

    private void SaveDownloads()
    {
        Save();
        library.SetDownloadPreferences(preferences.DownloadLimitBytes, preferences.DownloadsOnMetered);
    }

    /// <summary>Asked once, on the first launch of a build that can send reports.</summary>
    public void AskToShare()
    {
        if (askedToShare || !Diagnostics.IsAvailable || preferences.ShareDiagnostics != null) return;
        askedToShare = true;
        var dialog = Adw.AlertDialog.New(L.T("Share Crash Reports?"), Diagnostics.ConsentMessage);
        dialog.AddResponse("decline", L.T("Don’t Share"));
        dialog.AddResponse("share", L.T("Share"));
        dialog.CloseResponse = "decline";
        dialog.OnResponse += (_, args) => SetSharing(args.Response == "share");
        dialog.Present(window);
    }

    private void SetSharing(bool sharing)
    {
        if (preferences.ShareDiagnostics == sharing) return;
        preferences = preferences with { ShareDiagnostics = sharing };
        Diagnostics.Apply(sharing);
        Save();
    }

    // The reader keeps its text size in the same file, so only this dialog's values are replaced.
    private void Save() => changeLibrary(() => PreferencesStore.Update(saved => preferences with
    {
        ReaderTextSize = saved.ReaderTextSize, ReaderDimsOthers = saved.ReaderDimsOthers,
    }));

    private void Apply()
    {
        Adw.StyleManager.GetDefault().ColorScheme = preferences.Appearance switch
        {
            1 => Adw.ColorScheme.ForceLight,
            2 => Adw.ColorScheme.ForceDark,
            _ => Adw.ColorScheme.Default
        };
        window.RemoveCssClass("tilawa-accent-green");
        window.RemoveCssClass("tilawa-accent-gold");
        if (preferences.Accent > 0) window.AddCssClass(preferences.Accent == 1 ? "tilawa-accent-green" : "tilawa-accent-gold");
        SurahArtwork.ActiveAccentRgb = preferences.Accent switch
        {
            1 => 0x3FBF8Fu,
            2 => 0xD8B463u,
            _ => ResolveSystemAccentRgb(),
        };
        accentChanged();
    }

    private void RefreshAccentFromTheme()
    {
        if (preferences.Accent != 0) return;
        var next = ResolveSystemAccentRgb();
        if (next == SurahArtwork.ActiveAccentRgb) return;
        SurahArtwork.ActiveAccentRgb = next;
        accentChanged();
    }

    private uint ResolveSystemAccentRgb()
    {
        if (accentProbe.GetMapped())
        {
            SurahArtwork.GetWidgetColor(accentProbe.Handle.DangerousGetHandle(), out var c);
            return PackRgb(c.Red, c.Green, c.Blue) ?? 0x3584E4u;
        }
        try
        {
            using var accent = Adw.StyleManager.GetDefault().GetAccentColorRgba();
            return PackRgb(accent.Red, accent.Green, accent.Blue) ?? 0x3584E4u;
        }
        catch
        {
            return 0x3584E4u;
        }
    }

    private static uint? PackRgb(float red, float green, float blue)
    {
        var r = (uint)Math.Clamp((int)MathF.Round(red * 255f), 0, 255);
        var g = (uint)Math.Clamp((int)MathF.Round(green * 255f), 0, 255);
        var b = (uint)Math.Clamp((int)MathF.Round(blue * 255f), 0, 255);
        return r != 0 || g != 0 || b != 0 ? (r << 16) | (g << 8) | b : null;
    }

    public void Dispose()
    {
        if (styleManagerNotifyHandler != null)
        {
            Adw.StyleManager.GetDefault().OnNotify -= styleManagerNotifyHandler;
            styleManagerNotifyHandler = null;
        }
        if (accentProbeMapHandler != null)
        {
            accentProbe.OnMap -= accentProbeMapHandler;
            accentProbeMapHandler = null;
        }
    }
}
