# 02.02-windows-api-validation: Resolve Windows .NET 10 API findings and validate the full solution

## Objective
After child `02.01-net10-tfms-packages` completes, resolve Windows .NET 10 source incompatibilities inline, review the recorded `System.Uri` behavior notices, and validate the upgraded solution.

## Scope
- Windows project: `Tilawa/windowsApp/TilawaWindows.csproj`.
- Source findings concentrated in `Tilawa/windowsApp/Ui/ThemeService.cs`, `Tilawa/windowsApp/Ui/Views.cs`, and `Tilawa/windowsApp/Pages/LibraryPages.cs` (19 source-incompatible API findings, primarily `Windows.UI.Color` and `Windows.Foundation.Rect`).
- Behavioral notices in `Tilawa/windowsApp/Playback/SurahLengths.cs` and `Tilawa/windowsApp/Playback/NowPlaying.cs`; generated `obj` notices are not source edits.
- Solution: `Tilawa/windowsApp/TilawaWindows.slnx`.

## Steps
1. Work only after the coordinated TFM/package updates and successful restore from child `02.01-net10-tfms-packages`.
2. Resolve the Windows source-incompatible findings against the .NET 10/Windows SDK APIs, beginning with `Windows.UI.Color` and `Windows.Foundation.Rect`; compile errors may expose additional required edits. Keep the fixes local and preserve existing behavior.
3. Review the .NET 10 `System.Uri` behavioral notices against the documented change and the two production absolute-URL parsing/fallback paths. Do not change code merely because the assessment emitted a notice. Record applicability, behavior evidence, any check performed, and any remaining user check. Do not claim runtime behavior verified unless it was actually checked.
4. Build the whole solution and run applicable existing checks/tests. Research found no .NET test project; do not generate tests or a test baseline.
5. Update the parent task's progress record with the Windows API dispositions and validation results. Record the deferred recommendation exactly: `Once projects are SDK-style and on a single TFM, CPM can be added without migration-time VersionOverride friction.`

## Done When
Windows source incompatibilities are resolved, the whole solution builds without errors, applicable existing checks/tests pass, the `System.Uri` review and any unverified behavior are clearly recorded, and the parent progress record includes the deferred CPM recommendation. Any blocker or failing validation is reported with its concrete output and remains unresolved rather than being described as complete.

## Research Findings (2026-12-05)

- The Windows SDK-style project currently targets `net10.0-windows10.0.22000.0`, uses WinUI with `win-x64`, and references Microsoft.Windows.SDK.BuildTools 10.0.26100.7175, Microsoft.WindowsAppSDK 1.8.251106002, and Tilawa.Core 0.1.0. The solution contains the Windows project only. The project does not directly reference Microsoft.NET.ILLink.Tasks; child 02.01 recorded SDK-resolved version 10.0.15 after restore.
- The assessment reports 19 source-incompatible and 11 behavioral findings. The source findings include `Windows.UI.Color` in `Ui/ThemeService.cs` and `Windows.Foundation.Rect` in `Ui/Views.cs`. Child 02.01 recorded a warning-free .NET-hosted Release x64 solution rebuild with XAML compilation after retargeting; this is historical evidence that the usages compiled at that point, not a new check or proof of runtime behavior. `Pages/LibraryPages.cs` is also in the assessed scope.
- No `// STUB:` markers were found in Windows C# files. Prior child records report no affected .NET test project. The orchestrator supplied the structured project summary: 33 findings, including the already-resolved TFM and ILLink changes, a NuGet source-mapping advisory, and the API findings below. The per-project report and aggregate API list identify 16 `Windows.UI.Color` findings and three `Windows.Foundation.Rect` findings; these are source-compatibility notices to validate by rebuilding, not evidence that the APIs were removed. The assessment identifies no other source-incompatible API types.
- The project is a WinUI application, despite the assessment's WinForms classification. `ThemeService.cs` uses `Windows.UI.Color` for color ramps and `ColorHelper.FromArgb`; `Views.cs` creates `Windows.Foundation.Rect` for rectangle geometries. Preserve these Windows SDK APIs if the actual .NET 10 Windows build succeeds.
- A fresh Release x64 Windows solution rebuild on 2026-12-05 succeeded against `net10.0-windows10.0.22000.0`; its compiler and XAML build accepted these usages, including the `ThemeService.Swatch` consumer in `Pages/LibraryPages.cs`. No application fix is indicated by the source-compatibility notices. The orchestrator supplied the structured summary, but the required structured per-project `list_issues` query is still unavailable in this worker; the linked report provides aggregated API kinds, not every issue's file, line, and snippet.

## Behavioral API review

- [Microsoft's .NET 10 URI guidance](https://learn.microsoft.com/en-us/dotnet/core/compatibility/networking/10.0/uri-length-limits-removed) says the previous roughly 65,000-character URI limit was removed, mainly for paths, queries, and fragments; callers relying on that limit for validation must add their own. `Playback/SurahLengths.cs` and `Playback/NowPlaying.cs` parse provider-supplied absolute URLs without an explicit length limit. A very long provider URL could therefore pass parsing where it previously failed; downstream media behavior is not established by this review.
- Disposition: applicability to actual provider inputs and impact remain uncertain. No URI code or runtime behavior was changed or tested. Follow up by checking representative provider URLs and exercising metadata lookup, playback, and invalid/relative URL fallback on Windows; assess whether exceptionally long inputs pose a significant risk before closing the notice.
- Local evidence: shared repository fixtures include `https://server6.mp3quran.net/akdr/001.mp3`, but do not establish live provider behavior. The two Windows production call sites reject invalid or relative URLs in their source paths; downstream media execution and the .NET 10 behavior for exceptionally long inputs were not run.

## Structured Inventory Reconciliation (2026-12-05)

- The orchestrator supplied the complete Windows `list_files` inventory and the detailed playback and LibraryPages findings; no structured query was run by this worker. It accounts for 33 findings across 11 files: 19 `Api.0002`, 11 `Api.0003`, and three project/NuGet findings. The earlier request for a separate structured query is superseded by this supplied inventory.
- `TilawaWindows.csproj`: `Project.0002` is addressed by the target `net10.0-windows10.0.22000.0`; `NuGet.0002` for ILLink was addressed by SDK-resolved 10.0.15 after restore, without a direct package reference. `Tilawa/NuGet.config`: `NuGet.0006` recommends package source mapping; this remains a deferred advisory, not a change in this task.
- `Ui/Views.cs`: three `Api.0002` findings concern `Windows.Foundation.Rect`. `Ui/ThemeService.cs`: 14 concern `Windows.UI.Color`. `Pages/LibraryPages.cs`: two concern `Windows.UI.Color` at the `SolidColorBrush(ThemeService.Swatch(choice))` consumer. All 19 compiled unchanged in the recorded Release solution rebuild; no source replacement is indicated by the compatibility notices. This does not verify UI behavior.
- Generated `obj` files `Shell/QueueToggle.g.i.cs`, `MainWindow.g.i.cs`, and `App.g.i.cs`: two `Api.0003` findings each. Current generated files construct fixed, short `ms-appx` resource URIs; the length-limit trigger is absent for these literals. No generated source edit is appropriate; XAML runtime loading was not exercised.
- `Playback/SurahLengths.cs` line 22: two `Api.0003` findings, `System.Uri` and absolute `Uri.TryCreate`; invalid or relative URLs return null, while accepted URLs reach `MediaSource.CreateFromUri` and metadata opening. `Playback/NowPlaying.cs` line 164: two findings for the same APIs; invalid or relative stream URLs take the error path, while accepted URLs reach `Player.Load`. Line numbers here are the assessment locations; current source may have shifted.
- `Playback/PlaybackController.cs` line 110: one `Api.0003` finding on the nullable `Uri` parameter of `Load`. It does not parse the URL itself: null clears the player; a non-null URL reaches `MediaSource.CreateFromUri` and the player. The documented length change can therefore affect this downstream path when an unusually long URI passes parsing; native media acceptance, playback and exception behavior remain unverified. These five production findings share the uncertain URI disposition above; no application code was changed.

## Decomposition Assessment

- Evaluated scenario `execution.md` and `breakdown-hints/common.md`: no stub or package-replacement trigger was found, and the multi-project dependency hint does not apply to the Windows-only solution. Framework, web, and test flavor hints do not apply.
- On reassessment this deliberately bounded Windows compatibility review is atomic: its final validation checks the same reviewed changes and does not constitute a separate implementation unit. No independent source migration, package replacement, stub resolution, or project dependency chain was identified. The earlier escalation is superseded; no TaskBreaker dispatch is needed.
