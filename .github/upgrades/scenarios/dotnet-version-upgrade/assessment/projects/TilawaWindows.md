# windowsApp\TilawaWindows.csproj

[← Back to the assessment index](../../assessment.md)

## Project Info

- **Current Target Framework:** net8.0-windows10.0.19041.0
- **Proposed Target Framework:** net10.0-windows10.0.22000.0
- **SDK-style**: True
- **Project Kind:** WinForms
- **Dependencies**: 0
- **Dependants**: 0
- **Number of Files**: 77
- **Number of Files with Incidents**: 11
- **Lines of Code**: 9312
- **Estimated LOC to modify**: 30+ (at least 0.3% of the project)

## Dependency Graph

Legend:
📦 SDK-style project
⚙️ Classic project

```mermaid
flowchart TB
    subgraph current["TilawaWindows.csproj"]
        MAIN["<b>📦&nbsp;TilawaWindows.csproj</b><br/><small>net8.0-windows10.0.19041.0</small>"]
        click MAIN "../projects/TilawaWindows.md"
    end

```

## API Compatibility

| Category | Count | Impact |
| :--- | :---: | :--- |
| 🔴 Binary Incompatible | 0 | High - Require code changes |
| 🟡 Source Incompatible | 19 | Medium - Needs re-compilation and potential conflicting API error fixing |
| 🔵 Behavioral change | 11 | Low - Behavioral changes that may require testing at runtime |
| ✅ Compatible | 25158 |  |
| ***Total APIs Analyzed*** | ***25188*** |  |

## NuGet Package Issues

| Package | Current Version | Suggested Version | Severity | Issue |
| :--- | :---: | :---: | :---: | :--- |
|  |  | — | ⚪ Information | NuGet package source mappings are recommended |
| Microsoft.NET.ILLink.Tasks | 8.0.34 | 10.0.15 | 🟡 Potential | NuGet package upgrade is recommended |

Every project affected by these packages, and the versions the repository settles on: [aggregate NuGet packages](../nuget/aggregate-packages.md).

