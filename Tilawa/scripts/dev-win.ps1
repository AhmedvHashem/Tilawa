<#
.SYNOPSIS
    Fast Windows x64 dev loop for Tilawa (WinUI 3 + KMP NuGet bridge).

.EXAMPLE
    .\Tilawa\scripts\dev-win.ps1              # UI-only rebuild & run (skips Gradle)
    .\Tilawa\scripts\dev-win.ps1 -Core        # Test + pack Tilawa.Core NuGet, evict cache, run app
    .\Tilawa\scripts\dev-win.ps1 -Core -NoTest
    .\Tilawa\scripts\dev-win.ps1 -Smoke       # Run InteropSmoke against win-x64 DLL
#>
[CmdletBinding()]
param(
    [switch]$Core,
    [switch]$NoTest,
    [switch]$Smoke,
    [switch]$BuildOnly
)

$ErrorActionPreference = 'Stop'

$TilawaDir = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$NugetOut  = Join-Path $TilawaDir 'shared\build\nuget'
$NugetRoot  = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
$NugetCache = Join-Path $NugetRoot 'tilawa.core'

$hasPkg = (Test-Path $NugetOut) -and (@(Get-ChildItem -Path $NugetOut -Filter 'Tilawa.Core.*.nupkg' -ErrorAction SilentlyContinue).Count -gt 0)
if (-not $hasPkg) {
    Write-Host 'Tilawa.Core NuGet package not found; enabling -Core build.' -ForegroundColor Yellow
    $Core = $true
}

Push-Location $TilawaDir
try {
    if ($Core) {
        $tasks = @(':shared:packNuget')
        if (-not $NoTest) {
            $tasks = @(':shared:mingwX64Test') + $tasks
        }
        & .\gradlew.bat @tasks
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

        # Tilawa.Core stays on a fixed version (0.2.0) during dev, so evict the global NuGet cache
        # to ensure dotnet picks up the freshly packed DLL and C# bindings.
        if (Test-Path $NugetCache) {
            Remove-Item -Recurse -Force $NugetCache
        }
    }

    if ($BuildOnly) {
        dotnet build windowsApp\TilawaWindows.csproj
    } elseif ($Smoke) {
        dotnet run --project interopSmoke\InteropSmoke.csproj -r win-x64
    } else {
        dotnet run --project windowsApp\TilawaWindows.csproj
    }
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
} finally {
    Pop-Location
}
