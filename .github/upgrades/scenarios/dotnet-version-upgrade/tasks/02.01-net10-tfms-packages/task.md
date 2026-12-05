# 02.01-net10-tfms-packages: Update all three project TFMs and package references together

## Objective
Apply the selected All-at-Once .NET 10 target-framework and package updates to all three SDK-style projects in one coordinated change. Keep package references per-project; do not introduce Central Package Management.

## Scope
- `Tilawa/interopSmoke/InteropSmoke.csproj`: change `net8.0` to `net10.0`.
- `Tilawa/linuxApp/TilawaLinux.csproj`: change `net8.0` to `net10.0`; retain `linux-x64` and existing package versions unless restore proves a package incompatible.
- `Tilawa/windowsApp/TilawaWindows.csproj`: change `net8.0-windows10.0.19041.0` to `net10.0-windows10.0.22000.0`; preserve the existing Windows platform configuration unless the target requires a corresponding adjustment.
- Solution: `Tilawa/windowsApp/TilawaWindows.slnx`.

## Research Findings

- Confirmed all three files are SDK-style projects and define their own singular `TargetFramework`; no `Directory.Build.*`, `Directory.Packages.props`, or project-to-project references were found. Keep the one-TFM property form and current per-project package declarations.
- Current direct packages: InteropSmoke has `Tilawa.Core` 0.1.0; Linux has `GirCore.Adw-1` 0.8.1 and `Tilawa.Core` 0.1.0, with `linux-x64`; Windows has `Microsoft.Windows.SDK.BuildTools` 10.0.26100.7175, `Microsoft.WindowsAppSDK` 1.8.251106002, and `Tilawa.Core` 0.1.0, with `win-x64`, x64 platform settings, and minimum Windows version 10.0.17763.0. Dependency queries found all references declared in their project files and no CPM.
- Per-project assessment: InteropSmoke and Linux have only the mandatory TFM finding and no API/package incompatibilities. Windows has 19 source-incompatible API findings (`Windows.UI.Color` and `Windows.Foundation.Rect`) for the next source-compatibility task, plus 11 `System.Uri` behavioral findings. Assessment marks all declared application packages compatible.
- Linker task package: the assessment recommends `Microsoft.NET.ILLink.Tasks` 10.0.15 from 8.0.34, but no explicit project reference or import defining it was found before restore. Release x64 restore installed 10.0.15 from `https://api.nuget.org/v3/index.json`; `project.assets.json` lists it for the `net10.0-windows10.0.22000.0` and `win-x64` targets, and the post-restore dependency query reports 10.0.15 with no project definition path. This is SDK-resolved for the Release trim configuration; no explicit project-level reference is required or added.
- SDK prerequisite: task `01-dotnet-sdk` records selected SDK 11.0.100, .NET 10 reference packs 10.0.15, a compatible SDK validation result, and no applicable `global.json`; this task repeated SDK validation successfully. No project source or package incompatibility is established before restore.
- Restore/build tool: Windows is an SDK-style Windows app with XAML, so use Visual Studio MSBuild for its restore/build per `building-projects`; use `dotnet restore` for the standalone SDK-style Linux and interop projects. No .NET test project or `// STUB:` marker was found in the scoped projects.

## Behavioral API review

- Assessment `Api.0003` identifies .NET 10's removal of `Uri` length limits ([breaking changes in .NET 10](https://learn.microsoft.com/en-us/dotnet/core/compatibility/10.0), networking entry `Uri` length limits removed). The linked detail page could not be retrieved during research (HTTP 404), so the exact boundary details remain unverified here.
- Local production uses parse absolute provider URLs in `Tilawa/windowsApp/Playback/SurahLengths.cs` and `Tilawa/windowsApp/Playback/NowPlaying.cs`; generated XAML resource locator occurrences are assessment artifacts, not source to change. These URLs feed audio metadata lookup and playback. No explicit URL-length guard is visible at these call sites.
- Disposition: uncertain, likely limited to exceptionally long provider URLs, but provider URL lengths and playback impact have not been verified. This child deliberately makes no source/API change. In the next Windows compatibility task, verify the documented limit change against actual provider URLs and exercise length lookup and playback; record results there. No behavioral runtime check was performed for this task.

## Decomposition Assessment

- Loaded scenario `execution.md` and the always-applicable `breakdown-hints/common.md`; other framework/web/test flavor hints do not apply. The common multi-project dependency-ordering condition requires inter-project dependencies; none exist. The assigned scope is the explicitly coordinated TFM/package edit across three independent project files, with Windows source/API work reserved for the next task. Verdict: **atomic**; no TaskBreaker escalation.

## Steps
### Release Build Resume Research (2026-12-05)

- Re-read all four matched skills, scenario `execution.md`, `breakdown-hints/common.md`, the assessment index and Windows report. The orchestrator supplied the Execution extension result (none apply) and refreshed Windows assessment findings; no new package or API action is established.
- Verified `.ai/TECH.md` documents `winapp package windowsApp/TilawaWindows.csproj --arch x64 --cert <pfx>`: the trimmed MSIX carries .NET and depends on Windows App Runtime 1.8. Installed `winapp package --help` confirms Release is the default; its `--self-contained` switch concerns Windows App SDK runtime bundling and is not needed for this validation.
- Visual Studio MSBuild 18.12.3 / SDK 11.0.100 Release x64 evaluation reports `SelfContained=false`, `PublishSelfContained=true`, `PublishTrimmed=True`, `PublishReadyToRun=True`, `WindowsPackageType=MSIX`, `RuntimeIdentifier=win-x64`, and unset `WindowsAppSDKSelfContained`. The restored ILLink 10.0.15 `PrepareForILLink` target rejects `SelfContained != true`.
- Hypothesis: this is a build-versus-publish property mismatch, not an application compilation failure. Cheap discriminating check: restore/build the Release x64 project with command-line `/p:SelfContained=true`, retaining trimming and ReadyToRun, without persisting deployment-property changes. This matches the documented package's .NET inclusion while leaving the Windows App Runtime framework dependency unchanged. Then run the Release x64 solution gate with the same properties.
- Preserve all existing project/source changes; do not disable trimming or change packaging defaults. Prior Linux and interop Release checks may be reused if their build inputs remain unchanged. No .NET tests are in the assigned scope; no test baseline is authorized.
- Decomposition remains **atomic**: one bounded Windows build configuration diagnosis; common dependency/replacement triggers remain absent. Independent IntegrityReviewer dispatch is unavailable and must be arranged by the orchestrator.

### Project Data Warning Resume Research (2026-12-05)

- The inherited environment sets `EnableProjectDataOnBuild=true`, `EnableProjectDataInProjectFolder=false`, and `CustomAfterMicrosoftCommonTargets` to the C# Dev Kit `dist/msbuild/Microsoft.NET.ProjectData.targets`. Its `UsingTask` registration omits Runtime/Architecture metadata. Diagnostics for the Visual Studio host identify this extension target and its task assembly as the actual warning source; the earlier SDK-only attribution was incomplete.
- Hypothesis: the .NET-hosted MSBuild can execute the same tooling task without the full-framework host fallback while preserving the Release build properties. A full solution rebuild and diagnostic log can disconfirm this. Turning off project-data generation would change tooling behavior and is not the proposed fix.
- The only installed SDKs are 8.0.428 and 11.0.100. Microsoft documents `dotnet msbuild` for SDK-style projects and the Windows App SDK supports command-line WinUI workflows. The task retains its atomic verdict after evaluating `execution.md` and `breakdown-hints/common.md`; no source or package change is proposed. The existing scenario decision names Visual Studio MSBuild, so adopting a different validation host requires orchestrator disposition.

1. Confirm the already-recorded .NET 10 SDK prerequisite evidence; check `global.json` compatibility only if one is present (research found none under `Tilawa`).
2. Edit all three project target frameworks together, not as a dependency-tier migration. Preserve each project's current package versions and package declarations in its project file.
3. Restore the solution/projects. Resolve only package incompatibilities demonstrated by restore. Verify the Release trim configuration's SDK-resolved `Microsoft.NET.ILLink.Tasks` version; do not add a direct reference if the SDK supplies the compatible version.
4. Record the resulting TFMs, restore outcome, and actual linker-task version/decision in the task progress record. Do not start Windows source/API fixes; those belong to the next child.

## Done When
All three projects target the requested .NET 10 TFMs in the same migration change, package references remain per-project, and restore succeeds (or any blocking restore failure is precisely recorded). The linker-task resolution decision and evidence are recorded. No source compatibility fixes or generated test baseline are included in this child.
