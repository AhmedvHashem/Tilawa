# Projects and dependencies analysis

This document provides a comprehensive overview of the projects and their dependencies in the context of upgrading to .NETCoreApp,Version=v10.0.

Detailed findings live alongside this file in `assessment/`. This page is the index: read it first, then open only the documents you need.

## Table of Contents

- [Executive Summary](#executive-summary)
  - [Highlevel Metrics](#highlevel-metrics)
  - [Projects Compatibility](#projects-compatibility)
  - [Package Compatibility](#package-compatibility)
  - [API Compatibility](#api-compatibility)
- [Top API Migration Challenges](#top-api-migration-challenges)
  - [Technologies and Features](#technologies-and-features)
  - [Most Frequent API Issues](#most-frequent-api-issues)
- [Detailed Reports](#detailed-reports)
  - [Projects Relationship Graph](assessment/project-graph.md)
  - [Aggregate NuGet packages details](assessment/nuget/aggregate-packages.md)
  - [Most Frequent API Issues (complete list)](assessment/api-issues/most-frequent-api-issues.md)
  - [Project Details](#project-details)

## Executive Summary

### Highlevel Metrics

| Metric | Count | Status |
| :--- | :---: | :--- |
| Total Projects | 3 | All require upgrade |
| Total NuGet Packages | 30 | 1 need upgrade |
| Total Code Files | 30 |  |
| Total Code Files with Incidents | 13 |  |
| Total Lines of Code | 18916 |  |
| Total Number of Issues | 35 |  |
| Proposed Target Framework | net10.0, net10.0-windows10.0.22000.0 |  |
| Estimated LOC to modify | 30+ | at least 0.2% of codebase |

### Projects Compatibility

| Project | Target Framework | Difficulty | Test Coverage | Package Issues | API Issues | Binding Issues | Est. LOC Impact | Description |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: | :--- |
| [interopSmoke\InteropSmoke.csproj](assessment/projects/InteropSmoke.md) | net8.0 | 🟢 Low | — | 0 | 0 | 0 |  | DotNetCoreApp, Sdk Style = True |
| [linuxApp\TilawaLinux.csproj](assessment/projects/TilawaLinux.md) | net8.0 | 🟢 Low | — | 0 | 0 | 0 |  | DotNetCoreApp, Sdk Style = True |
| [windowsApp\TilawaWindows.csproj](assessment/projects/TilawaWindows.md) | net8.0-windows10.0.19041.0 | 🟢 Low | 🧪 Recommended | 2 | 30 | 0 | 30+ | WinForms, Sdk Style = True |

🧪 **Test Coverage** — projects risky enough to add behavior-locking tests before upgrading, to catch regressions the upgrade may introduce. Requires the **dotnet-test** plugin.

### Package Compatibility

| Status | Count | Percentage |
| :--- | :---: | :---: |
| ✅ Compatible | 29 | 96.7% |
| ⚠️ Incompatible | 0 | 0.0% |
| 🔄 Upgrade Recommended | 1 | 3.3% |
| ***Total NuGet Packages*** | ***30*** | ***100%*** |

### API Compatibility

| Category | Count | Impact |
| :--- | :---: | :--- |
| 🔴 Binary Incompatible | 0 | High - Require code changes |
| 🟡 Source Incompatible | 19 | Medium - Needs re-compilation and potential conflicting API error fixing |
| 🔵 Behavioral change | 11 | Low - Behavioral changes that may require testing at runtime |
| ✅ Compatible | 39241 |  |
| ***Total APIs Analyzed*** | ***39271*** |  |

## Top API Migration Challenges

### Technologies and Features

| Technology | Issues | Percentage | Migration Path |
| :--- | :---: | :---: | :--- |

### Most Frequent API Issues

| API | Count | Percentage | Category |
| :--- | :---: | :---: | :--- |
| T:Windows.UI.Color | 16 | 53.3% | Source Incompatible |
| T:System.Uri | 6 | 20.0% | Behavioral Change |
| M:System.Uri.#ctor(System.String) | 3 | 10.0% | Behavioral Change |
| M:System.Uri.TryCreate(System.String,System.UriKind,System.Uri@) | 2 | 6.7% | Behavioral Change |
| T:Windows.Foundation.Rect | 2 | 6.7% | Source Incompatible |
| M:Windows.Foundation.Rect.#ctor(System.Double,System.Double,System.Double,System.Double) | 1 | 3.3% | Source Incompatible |

The table above is the top 10. See [the complete list](assessment/api-issues/most-frequent-api-issues.md) for every affected API.

## Detailed Reports

- [Projects Relationship Graph](assessment/project-graph.md)
- [Aggregate NuGet packages details](assessment/nuget/aggregate-packages.md)
- [Most Frequent API Issues (complete list)](assessment/api-issues/most-frequent-api-issues.md)

### Project Details

- [interopSmoke\InteropSmoke.csproj](assessment/projects/InteropSmoke.md)
- [linuxApp\TilawaLinux.csproj](assessment/projects/TilawaLinux.md)
- [windowsApp\TilawaWindows.csproj](assessment/projects/TilawaWindows.md)


