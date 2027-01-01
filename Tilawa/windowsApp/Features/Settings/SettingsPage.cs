using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.ApplicationModel.DataTransfer;
using TilawaWindows.DesignSystem;
using TilawaWindows.Platform;
using TilawaWindows.Shell;

namespace TilawaWindows.Features.Settings;

/// <summary>
/// Settings › General: the app theme and accent colour, applied at once and kept across launches,
/// and the interface language, which applies when Tilawa next opens.
/// </summary>
public sealed partial class SettingsPage : PageView
{
    private static readonly string?[] Languages = [null, "en", "ar"];
    private static readonly SolidColorBrush GreenLightBrush = new(ThemeService.Swatch(AccentChoice.Green, ElementTheme.Light));
    private static readonly SolidColorBrush GreenDarkBrush = new(ThemeService.Swatch(AccentChoice.Green, ElementTheme.Dark));
    private static readonly SolidColorBrush GoldLightBrush = new(ThemeService.Swatch(AccentChoice.Gold, ElementTheme.Light));
    private static readonly SolidColorBrush GoldDarkBrush = new(ThemeService.Swatch(AccentChoice.Gold, ElementTheme.Dark));
    private readonly SolidColorBrush _systemSwatchBrush = new();
    private readonly List<(AccentChoice Choice, Ellipse Swatch)> _swatches = [];
    private readonly TextBlock? _updateDescription;
    private readonly Button? _updateAction;

    private readonly AppUpdater _updates;
    private static readonly long[] Limits = [0, 1, 5, 10, 25, 50, 100];

    /// <summary><paramref name="saveBeforeExit"/> runs before Restart Now relaunches Tilawa in its new language.</summary>
    public SettingsPage(Preferences preferences, AppUpdater updates, Action saveBeforeExit, Tilawa.Desktop.Downloads downloads,
        Tilawa.Desktop.Imports imports, AppRouter router)
    {
        _updates = updates;

        // Storage: what Tilawa keeps on this PC. Nothing saved is ever removed to make room.
        var limit = new ComboBox
        {
            MinWidth = 200,
            ItemsSource = Limits.Select(gb => gb == 0 ? L.T("No limit") : DownloadText.Bytes(gb * 1_000_000_000)).ToList(),
        };
        limit.SelectedIndex = Math.Max(0, Array.IndexOf(Limits, preferences.DownloadLimitBytes / 1_000_000_000));
        limit.SelectionChanged += (_, _) =>
        {
            if (limit.SelectedIndex >= 0) preferences.DownloadLimitBytes = Limits[limit.SelectedIndex] * 1_000_000_000;
        };
        AutomationProperties.SetName(limit, L.T("Storage limit"));
        var metered = new ToggleSwitch { IsOn = preferences.DownloadsOnMetered };
        metered.Toggled += (_, _) => preferences.DownloadsOnMetered = metered.IsOn;
        AutomationProperties.SetName(metered, L.T("Download on metered networks"));
        var usage = SettingRow("\uEDA2", "", "", new Border(), out var usageDetail, out var usageTitle);
        var manage = SettingRow("\uE896", L.T("Downloads"), "", V.Button(L.T("Manage…"), null, () => router.OpenRoot(Destination.Downloads)), out var manageDetail);
        var imported = SettingRow(Glyph.Music, L.T("Imports"), "", V.Button(L.T("Show"), null, () => router.OpenRoot(Destination.Imports)), out var importedDetail);
        // Counted apart from the recordings, and removing them keeps every recording playable.
        var removeTools = V.Button(L.T("Remove"), null, imports.RemoveTools);
        var tools = SettingRow("\uE90F", L.T("Import tools"), "", removeTools, out var toolsDetail);
        void ShowStorage()
        {
            var unfinished = downloads.PartialBytes;
            usageTitle.Text = L.F("{0} used by Tilawa", DownloadText.Bytes(downloads.SavedBytes + imports.TotalBytes + imports.ToolsBytes + unfinished));
            var parts = new List<string>
            {
                $"{L.T("Downloads")} {DownloadText.Bytes(downloads.SavedBytes)}",
                $"{L.T("Imports")} {DownloadText.Bytes(imports.TotalBytes)}",
                $"{L.T("Import tools")} {DownloadText.Bytes(imports.ToolsBytes)}",
                $"{L.T("Unfinished downloads")} {DownloadText.Bytes(unfinished)}",
            };
            importedDetail.Text = $"{ImportText.Count(imports)} · {DownloadText.Bytes(imports.TotalBytes)}";
            toolsDetail.Text = ImportText.Tools(imports);
            removeTools.IsEnabled = imports.ToolsInstalled && imports.Job?.IsRunning != true;
            if (downloads.FreeBytes is { } free) parts.Add(L.F("{0} free on this PC", DownloadText.Bytes(free)));
            usageDetail.Text = string.Join(" · ", parts);
            manageDetail.Text = L.N(downloads.SavedCount, "{0} surah", "{0} surahs") + " · " + DownloadText.Bytes(downloads.SavedBytes);
        }
        Watch(h => downloads.Changed += h, h => downloads.Changed -= h, ShowStorage);
        Watch(h => downloads.ProgressChanged += h, h => downloads.ProgressChanged -= h, () => { if (IsPageVisible) ShowStorage(); });
        Watch(h => imports.Changed += h, h => imports.Changed -= h, ShowStorage);
        ShowStorage();

        var theme = new ComboBox { MinWidth = 200, ItemsSource = new[] { L.T("System"), L.T("Light"), L.T("Dark") } };
        theme.SelectedIndex = (int)preferences.Appearance;
        theme.SelectionChanged += (_, _) =>
        {
            if (theme.SelectedIndex >= 0) preferences.Appearance = (AppearanceChoice)theme.SelectedIndex;
        };
        AutomationProperties.SetName(theme, L.T("App theme"));

        var accents = new RadioButtons { MaxColumns = 3 };
        foreach (var choice in Enum.GetValues<AccentChoice>())
        {
            var swatch = new Ellipse { Width = 16, Height = 16 };
            _swatches.Add((choice, swatch));
            var name = choice switch { AccentChoice.Green => L.T("Green"), AccentChoice.Gold => L.T("Gold"), _ => L.T("System") };
            accents.Items.Add(new RadioButton
            {
                Content = V.HStack(8, swatch, new TextBlock { Text = name }),
                MinWidth = 96,
            }.Named(L.F("{0} accent", name)));

        }
        accents.SelectedIndex = (int)preferences.Accent;
        accents.SelectionChanged += (_, _) =>
        {
            if (accents.SelectedIndex >= 0) preferences.Accent = (AccentChoice)accents.SelectedIndex;
        };
        AutomationProperties.SetName(accents, L.T("Accent color"));

        // Each language is named in itself.
        var language = new ComboBox { MinWidth = 200, ItemsSource = new[] { L.T("System"), "English", "العربية" } };
        language.SelectedIndex = Array.IndexOf(Languages, preferences.Language);
        AutomationProperties.SetName(language, L.T("Language"));
        var restart = new InfoBar
        {
            Message = L.T("Tilawa changes language when it opens again."),
            IsClosable = false,
            ActionButton = new Button { Content = L.T("Restart Now") },
        };
        ((Button)restart.ActionButton).Click += (_, _) =>
        {
            saveBeforeExit();
            // Restart returns only when it fails.
            Microsoft.Windows.AppLifecycle.AppInstance.Restart("");
            TrayIcon.Show();
        };
        language.SelectionChanged += (_, _) =>
        {
            if (language.SelectedIndex < 0) return;
            preferences.Language = Languages[language.SelectedIndex];
            restart.IsOpen = preferences.Language != preferences.LaunchedLanguage;
        };

        // Velopack Setup.exe installs and Microsoft Store builds expose update controls.
        UIElement? updatesHeading = null, autoUpdates = null, checkUpdates = null;
        if (updates.IsAvailable)
        {
            var auto = new ToggleSwitch { IsOn = preferences.AutoCheckUpdates };
            auto.Toggled += (_, _) => preferences.AutoCheckUpdates = auto.IsOn;
            AutomationProperties.SetName(auto, L.T("Check for updates automatically"));

            _updateAction = new Button();
            _updateAction.Click += (_, _) =>
            {
                if (updates.State is UpdateState.Available or UpdateState.ReadyToRestart) _ = updates.ApplyUpdateAsync();
                else _ = updates.CheckAsync(userInitiated: true);
            };
            updatesHeading = Spaced(V.Section(L.T("Updates")), 16);
            autoUpdates = SettingRow("\uE895", L.T("Check for updates automatically"),
                L.T("Check on launch and show a banner when a new version is ready."), auto);
            checkUpdates = SettingRow("\uE777", L.T("App updates"), "", _updateAction, out _updateDescription);
        }

        // Only a build that can send reports offers the choice.
        UIElement? privacy = null, sharing = null;
        if (Diagnostics.IsAvailable)
        {
            var share = new ToggleSwitch { IsOn = preferences.ShareDiagnostics == true };
            share.Toggled += (_, _) => preferences.ShareDiagnostics = share.IsOn;
            AutomationProperties.SetName(share, L.T("Share crash reports"));
            privacy = Spaced(V.Section(L.T("Privacy")), 16);
            sharing = SettingRow("\uE9D9", L.T("Share crash reports"),
                L.T("Crash reports and anonymous launch counts, with your Windows version. Never what you listen to or search for."), share);
        }

        var page = V.VStack(8,
            V.Heading(L.T("Settings"), out _),
            Spaced(V.Section(L.T("Appearance")), 16),
            SettingRow("", L.T("App theme"), L.T("System follows your Windows setting. Light and Dark apply at once."), theme),
            SettingRow("", L.T("Accent color"), L.T("Buttons, the selected item and the player. System uses your Windows accent."), accents),
            Spaced(V.Section(L.T("Language")), 16),
            SettingRow("\uF2B7", L.T("Language"), L.T("System follows your Windows display language."), language),
            restart,
            Spaced(V.Section(L.T("Storage")), 16),
            usage,
            SettingRow("\uE74E", L.T("Storage limit"), L.T("Downloads stop at the limit, and saved audio is never removed for you."), limit),
            SettingRow("\uE701", L.T("Download on metered networks"), L.T("On a metered connection, downloads wait unless you allow them."), metered),
            manage,
            imported,
            tools,
            updatesHeading,
            autoUpdates,
            checkUpdates,
            privacy,
            sharing);
        Content = V.Scroller(page, new Thickness(32, 24, 32, 32));

        ActualThemeChanged += (_, _) => UpdateSwatches();
        Watch(h => ThemeService.SystemColorsChanged += h, h => ThemeService.SystemColorsChanged -= h, UpdateSwatches);
        if (updates.IsAvailable)
        {
            Watch(h => updates.Changed += h, h => updates.Changed -= h, UpdateStatusRow);
            UpdateStatusRow();
        }
        UpdateSwatches();
    }

    private void UpdateStatusRow()
    {
        if (_updateDescription == null || _updateAction == null) return;
        var updates = _updates;
        var version = updates.CurrentVersion is { Length: > 0 } v ? L.F("Version {0}", v) : L.T("Installed package");
        _updateDescription.Text = updates.StatusMessage ?? version;
        _updateAction.IsEnabled = updates.State is not (UpdateState.Checking or UpdateState.Downloading);
        _updateAction.Content = updates.State switch
        {
            UpdateState.Checking => L.T("Checking…"),
            UpdateState.Downloading => L.T("Downloading…"),
            UpdateState.ReadyToRestart => L.T("Restart Now"),
            UpdateState.Available => L.T("Install update"),
            _ => L.T("Check for updates"),
        };
        AutomationProperties.SetName(_updateAction, _updateAction.Content?.ToString() ?? L.T("Check for updates"));
    }

    private void UpdateSwatches()
    {
        var dark = ActualTheme == ElementTheme.Dark;
        foreach (var (choice, swatch) in _swatches)
        {
            SolidColorBrush brush;
            if (choice == AccentChoice.Green) brush = dark ? GreenDarkBrush : GreenLightBrush;
            else if (choice == AccentChoice.Gold) brush = dark ? GoldDarkBrush : GoldLightBrush;
            else
            {
                var color = ThemeService.Swatch(choice, ActualTheme);
                if (_systemSwatchBrush.Color != color) _systemSwatchBrush.Color = color;
                brush = _systemSwatchBrush;
            }
            if (!ReferenceEquals(swatch.Fill, brush)) swatch.Fill = brush;
        }
    }

    public override string Title => L.T("Settings");

    private static T Spaced<T>(T element, double top) where T : FrameworkElement
    {
        element.Margin = new Thickness(0, top, 0, 4);
        return element;
    }

    /// <summary>A Windows settings card: icon, title and description, then the control.</summary>
    private static UIElement SettingRow(string glyph, string title, string description, FrameworkElement control) =>
        SettingRow(glyph, title, description, control, out _);

    private static UIElement SettingRow(string glyph, string title, string description, FrameworkElement control, out TextBlock descriptionBlock) =>
        SettingRow(glyph, title, description, control, out descriptionBlock, out _);

    private static UIElement SettingRow(string glyph, string title, string description, FrameworkElement control, out TextBlock descriptionBlock, out TextBlock titleBlock)
    {
        var grid = V.Columns(16, "auto", "*", "auto");
        grid.Padding = new Thickness(16, 12, 16, 12);
        grid.MinHeight = 68;
        var icon = V.Icon(glyph, 18);
        icon.VerticalAlignment = VerticalAlignment.Center;
        descriptionBlock = V.Secondary(description);
        titleBlock = V.Text(title, 14);
        var text = V.VStack(2, titleBlock, descriptionBlock);
        text.VerticalAlignment = VerticalAlignment.Center;
        control.VerticalAlignment = VerticalAlignment.Center;
        grid.Add(icon.At(0), text.At(1), control.At(2));
        return V.Card(grid);
    }
}
