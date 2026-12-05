# 01-dotnet-sdk: Verify the .NET 10 toolchain

Confirm that the .NET 10 SDK is available for the repository and that any global.json selection is compatible with the target framework. This prerequisite applies to all three projects and should be resolved before changing project files.

**Done when**: The repository can select a compatible .NET 10 SDK, including through any applicable global.json configuration.

## Research Findings

- Confirmed the task's three affected SDK-style projects: `Tilawa/interopSmoke/InteropSmoke.csproj` targets `net8.0`; `Tilawa/linuxApp/TilawaLinux.csproj` targets `net8.0`; `Tilawa/windowsApp/TilawaWindows.csproj` targets `net8.0-windows10.0.19041.0`.
- The Linux and interop projects reference `Tilawa.Core` 0.1.0; Linux also references `GirCore.Adw-1` 0.8.1. The Windows project references `Microsoft.Windows.SDK.BuildTools` 10.0.26100.7175, `Microsoft.WindowsAppSDK` 1.8.251106002, and `Tilawa.Core` 0.1.0. This prerequisite does not change package references.
- Workspace search found no `global.json` or `Directory.Build.*` file, so no repository-level SDK pin or shared SDK properties were present to reconcile. Check for an applicable parent-level `global.json` during toolchain verification.
- The task is limited to verifying SDK selection for the three projects; it does not modify project files, dependencies, tests, or inter-project references.

## Decomposition Assessment

- Verdict: atomic. This is one prerequisite verification, not project retargeting. The common multi-project dependency-ordering hint only applies to TFM/package changes involving project dependencies; no such changes are in scope. No test projects or .NET Framework/web projects are in scope.
- Evaluated scenario `execution.md` Section 5 with `breakdown-hints/common.md`; also checked framework migration, web migration, and test hints, whose project/task flavor conditions do not apply.
