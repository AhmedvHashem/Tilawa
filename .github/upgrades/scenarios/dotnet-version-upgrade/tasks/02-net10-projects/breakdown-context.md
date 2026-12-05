# Breakdown Context: 02-net10-projects

## Scope verified

- `Tilawa/interopSmoke/InteropSmoke.csproj`: `net8.0`, direct `Tilawa.Core` 0.1.0.
- `Tilawa/linuxApp/TilawaLinux.csproj`: `net8.0`, `linux-x64`, direct `GirCore.Adw-1` 0.8.1 and `Tilawa.Core` 0.1.0.
- `Tilawa/windowsApp/TilawaWindows.csproj`: `net8.0-windows10.0.19041.0`, `win-x64`, direct `Microsoft.Windows.SDK.BuildTools` 10.0.26100.7175, `Microsoft.WindowsAppSDK` 1.8.251106002, and `Tilawa.Core` 0.1.0. The assessment also reports `Microsoft.NET.ILLink.Tasks` 8.0.34 -> 10.0.15, but no project declaration path was returned.
- Solution file found: `Tilawa/windowsApp/TilawaWindows.slnx`.
- Dependency queries show no project-to-project references. No .NET test project or `// STUB:` marker was found in the scope.
- The Windows app contains the 19 source API findings and 11 behavioral findings. Source changes are concentrated in `ThemeService.cs`, `Views.cs`, and `LibraryPages.cs`; production `System.Uri` notices are in `Playback/SurahLengths.cs` and `Playback/NowPlaying.cs`.

## Hint evaluation and verdict

- Scenario Execution stage: `execution.md`, Sections 0, 3, and 5.
- Breakdown Hints loaded: `breakdown-hints/common.md`.
- The multi-project dependency-ordering condition does not apply: there are no inter-project references, so no dependency tiers exist. Framework migration, framework web migration, and test hint flavors do not apply.
- Core decomposition rule applies because the task scope is all three .NET projects, including a Windows API migration. Verdict: escalate to TaskBreaker before source edits. The agent/TaskBreaker dispatch capability is unavailable in this worker session, so no breakdown was committed and implementation remains blocked.

## Breakdown Decisions

### task: 02-net10-projects
- Broken into 2 subtasks based on the independent project-target/package changes and the Windows-specific API compatibility plus validation gate.
- No scenario hint fired. Preserve All-at-Once by applying all three target-framework/package updates together in the first subtask; perform Windows source fixes and whole-solution validation in the second.