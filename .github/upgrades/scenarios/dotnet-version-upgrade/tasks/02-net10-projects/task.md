# 02-net10-projects: Upgrade all .NET projects

Upgrade InteropSmoke and TilawaLinux to net10.0 and TilawaWindows to net10.0-windows10.0.22000.0 in one atomic pass. Keep each project's package versions in its project file during this migration. The assessment reports no API issues for InteropSmoke or TilawaLinux; TilawaWindows has 19 source-incompatible and 11 behavioral-change API notices.

Update the Windows package Microsoft.NET.ILLink.Tasks from 8.0.34 to the assessment's suggested 10.0.15, along with any package references that prove incompatible during restore. Resolve the Windows source-compatibility work inline, starting with the Windows.UI.Color and Windows.Foundation.Rect findings; review the System.Uri behavioral notices as advisories rather than assuming they require changes. Do not generate a test baseline.

**Done when**: All three projects target their specified .NET 10 frameworks, dependencies restore, the whole solution builds without errors, and applicable existing tests pass. Package references remain per-project, and the task records this deferred CPM recommendation: "Once projects are SDK-style and on a single TFM, CPM can be added without migration-time VersionOverride friction."

## Research Findings (2026-12-05)

### Confirmed scope and current state

- The three SDK-style projects in scope are `Tilawa/interopSmoke/InteropSmoke.csproj` (`net8.0`), `Tilawa/linuxApp/TilawaLinux.csproj` (`net8.0`, `linux-x64`), and `Tilawa/windowsApp/TilawaWindows.csproj` (`net8.0-windows10.0.19041.0`, `win-x64`). The Windows target also sets `TargetPlatformMinVersion` to `10.0.17763.0`; its requested TFM is `net10.0-windows10.0.22000.0`.
- The solution file is `Tilawa/windowsApp/TilawaWindows.slnx`. `get_solution_path` did not resolve it when given the containing directory; the solution file itself was found by workspace search.
- Project dependency queries report no project-to-project references. These projects are independent, so there is no dependency tier order to apply.
- No `Directory.Build.*`, `Directory.Packages.props`, `global.json`, `packages.config`, or .NET test project was found under `Tilawa`. Package references are currently in project files (per-project management); keep that arrangement through this migration.
- Direct package references: InteropSmoke uses `Tilawa.Core` 0.1.0; TilawaLinux uses `GirCore.Adw-1` 0.8.1 and `Tilawa.Core` 0.1.0; TilawaWindows uses `Microsoft.Windows.SDK.BuildTools` 10.0.26100.7175, `Microsoft.WindowsAppSDK` 1.8.251106002, and `Tilawa.Core` 0.1.0. The dependency query also reports `Microsoft.NET.ILLink.Tasks` 8.0.34 for Windows, but gives no defining path; it is not an explicit PackageReference in the project file. Windows enables trimming for non-Debug publishes. Verify the SDK-resolved linker task version after restore before deciding whether a project PackageReference is necessary.
- `Microsoft.NET.ILLink.Tasks` 10.0.15 is the assessment recommendation. Other assessed packages are compatible; no package replacement was identified.
- The .NET SDK prerequisite task records no applicable `global.json`, installed SDKs 8.0.428 and 11.0.100 with 11.0.100 selected, and .NET 10 reference packs at 10.0.15. Its validation tool reported a compatible SDK and Visual Studio MSBuild. This is reused prerequisite evidence, not a build of this task.

### Assessment issues and dispositions

- InteropSmoke and TilawaLinux each have only the mandatory TFM change; the assessment reports zero source or behavioral API issues and compatible packages.
- TilawaWindows has the mandatory TFM change, 19 source-incompatible API findings, 11 behavioral API findings, and the linker-task version recommendation. The source-incompatible findings are concentrated in `Tilawa/windowsApp/Ui/ThemeService.cs`, `Tilawa/windowsApp/Ui/Views.cs` (Windows.Foundation.Rect construction), and `Tilawa/windowsApp/Pages/LibraryPages.cs` (color use). Resolve these inline against the .NET 10/Windows SDK APIs and compile the Windows app.
- The issue-level assessment lists the Uri behavioral findings at generated XAML files under `obj` and production code in `Playback/SurahLengths.cs` and `Playback/NowPlaying.cs`. The production call sites parse provider audio URLs with `Uri.TryCreate(..., UriKind.Absolute, ...)`; preserve the existing failure path and verify URL parsing/playback behavior rather than making an automatic change based only on the advisory.
- Stub-marker search (`// STUB:`) found no stubs in Tilawa source. No .NET test project exists in the discovered project set; do not generate a test baseline. Run any applicable existing project/solution checks after implementation.

## Behavioral API review

- **System.Uri (.NET 10 behavioral notices):** The assessment attributes 11 notices to `System.Uri`, including generated XAML resource locators and the two production absolute-URL parsing sites in `Playback/SurahLengths.cs` and `Playback/NowPlaying.cs`. The relevant reference is [the .NET breaking changes reference](https://learn.microsoft.com/en-us/dotnet/core/compatibility/breaking-changes); the assessment's generic link does not identify a specific Uri change. The production paths require absolute media URLs and return a non-playable/unknown-length fallback when parsing fails. Disposition: advisory pending checking the specific .NET 10 change against these inputs; after the upgrade, verify valid provider URLs remain absolute/accepted and malformed or relative URLs still follow the existing fallback. No Uri code change is authorized by the notice alone.

## Decomposition Assessment

- Loaded scenario `execution.md` Sections 0, 3, and 5 and `breakdown-hints/common.md`. The common multi-project hint's dependency-chain condition does not apply because dependency queries found no inter-project references; the 3+ dependency-chain priority therefore does not fire. Framework/web/test flavor hints do not apply (all are SDK-style .NET apps, with no test project in scope).
- The core execution rule treats a task covering all projects/the whole project scope as requiring TaskBreaker assessment. This task spans all three .NET projects and the Windows API migration, so I am escalating for task decomposition before implementation even though the project references are independent. The TaskBreaker/agent dispatch capability is not exposed in this worker session; no project or source edits may proceed until the orchestrator can perform that handoff.
