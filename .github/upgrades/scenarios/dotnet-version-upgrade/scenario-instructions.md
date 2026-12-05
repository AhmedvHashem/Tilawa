# .NET Version Upgrade

## Preferences
- **Flow Mode**: Automatic
- **Target Framework**: net10.0

## Decisions
- **Upgrade Strategy**: All-at-Once
- **Package Management**: Per-Project (defer CPM to post-migration)
- **Unsupported API Handling**: Fix Inline
- **Test Coverage**: Skip generating new tests
- **Task Breakdown**: Split the project-upgrade task as needed.

## Source Control
- **Source Branch**: main
- **Working Branch**: main
- **Commit Strategy**: Manual
- **Branch Sync**: Disabled
- **Existing Changes**: Preserve in working tree

## Upgrade Options

### Strategy
- Upgrade Strategy: All-at-Once

### Project Structure
- Package Management: Per-Project (defer CPM to post-migration)

### Compatibility
- Unsupported API Handling: Fix Inline

### Reliability
- Test Coverage: Skip

## Strategy
**Selected**: All-at-Once
**Rationale**: The three SDK-style projects all target .NET 8 and have no project-reference dependencies; the assessment concentrates API and package work in the Windows project.

### Execution Constraints
- Verify the .NET 10 SDK and any global.json compatibility before project edits.
- Upgrade all project target frameworks and package references together, without dependency-tier staging.
- Keep package versions per project during migration; record the deferred CPM recommendation after the projects are on a single target framework.
- Fix source-incompatible APIs inline. Treat behavioral API notices as review items, not automatic changes.
- After the upgrade builds, run the whole-solution build and applicable existing tests; do not generate a pre-upgrade test baseline.

## Build Tool Decisions
- `Tilawa/windowsApp/TilawaWindows.csproj` and its solution: `dotnet msbuild`, verified with a warning-free Release x64 solution rebuild including XAML compilation. Use `/restore /p:Configuration=Release /p:Platform=x64 /p:SelfContained=true`, matching the documented MSIX's .NET inclusion without changing project deployment defaults or `WindowsAppSDKSelfContained`. Visual Studio `msbuild.exe` emits a C# Dev Kit task-host performance warning in this environment.
- `Tilawa/linuxApp/TilawaLinux.csproj` and `Tilawa/interopSmoke/InteropSmoke.csproj`: `dotnet build` (SDK-style, no XAML-specific build tooling).