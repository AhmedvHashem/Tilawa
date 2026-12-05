# .NET Version Upgrade Plan

## Overview

**Target**: net10.0 and net10.0-windows10.0.22000.0
**Scope**: 3 SDK-style projects, approximately 18,916 lines of code

### Selected Strategy
**All-at-Once** — All projects upgraded simultaneously in a single operation.
**Rationale**: Three independent .NET 8 projects with a clear dependency structure support one atomic upgrade; the assessment reports API and package work only in the Windows project.

**Projects**: InteropSmoke, TilawaLinux, and TilawaWindows in one group, with no project-reference dependencies.

## Upgrade Options

| Option | Selected | Why |
|--------|----------|-----|
| Upgrade Strategy | All-at-Once | Three independent SDK-style .NET 8 projects support a single atomic upgrade. |
| Package Management | Per-Project (defer CPM to post-migration) | Keep package-management changes separate from the framework migration. |
| Unsupported API Handling | Fix Inline | Resolve the reported source-incompatible APIs within the upgrade task. |
| Test Coverage | Skip | Do not generate a pre-upgrade test baseline; run applicable existing tests during validation. |

## Tasks

### 01-dotnet-sdk: Verify the .NET 10 toolchain

Confirm that the .NET 10 SDK is available for the repository and that any global.json selection is compatible with the target framework. This prerequisite applies to all three projects and should be resolved before changing project files.

**Done when**: The repository can select a compatible .NET 10 SDK, including through any applicable global.json configuration.

### 02-net10-projects: Upgrade all .NET projects

Upgrade InteropSmoke and TilawaLinux to net10.0 and TilawaWindows to net10.0-windows10.0.22000.0 in one atomic pass. Keep each project's package versions in its project file during this migration. The assessment reports no API issues for InteropSmoke or TilawaLinux; TilawaWindows has 19 source-incompatible and 11 behavioral-change API notices.

Update the Windows package Microsoft.NET.ILLink.Tasks from 8.0.34 to the assessment's suggested 10.0.15, along with any package references that prove incompatible during restore. Resolve the Windows source-compatibility work inline, starting with the Windows.UI.Color and Windows.Foundation.Rect findings; review the System.Uri behavioral notices as advisories rather than assuming they require changes. Do not generate a test baseline.

**Done when**: All three projects target their specified .NET 10 frameworks, dependencies restore, the whole solution builds without errors, and applicable existing tests pass. Package references remain per-project, and the task records this deferred CPM recommendation: "Once projects are SDK-style and on a single TFM, CPM can be added without migration-time VersionOverride friction."