<#
.SYNOPSIS
    Fast Windows x64 dev loop for Tilawa (WinUI 3 + KMP NuGet bridge).

.EXAMPLE
    .\setup\dev-win.ps1              # UI-only rebuild & launch detached (reuses the core)
    .\setup\dev-win.ps1 -Core        # Test + pack Tilawa.Core NuGet, evict cache, launch app
    .\setup\dev-win.ps1 -Core -NoTest
    .\setup\dev-win.ps1 -Attach      # Keep app attached to this terminal for stdout/stderr
    .\setup\dev-win.ps1 -Smoke       # Run InteropSmoke against win-x64 DLL
#>
[CmdletBinding()]
param(
    [switch]$Core,
    [switch]$NoTest,
    [switch]$Smoke,
    [switch]$BuildOnly,
    [switch]$Attach
)

$ErrorActionPreference = 'Stop'

$RepoDir    = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$TilawaDir  = Join-Path $RepoDir 'Tilawa'
$NugetOut   = Join-Path $TilawaDir 'shared\build\nuget'
$LinkMode   = Join-Path $NugetOut '.link-mode'
$NugetRoot  = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $TilawaDir 'build\nuget-packages' }
$NugetCache = Join-Path $NugetRoot 'tilawa.core'

$hasPkg = (Test-Path $NugetOut) -and (@(Get-ChildItem -Path $NugetOut -Filter 'Tilawa.Core.*.nupkg' -ErrorAction SilentlyContinue).Count -gt 0)
if (-not $hasPkg) {
    Write-Host 'Tilawa.Core NuGet package not found; enabling -Core build.' -ForegroundColor Yellow
    $Core = $true
} elseif (-not $Core) {
    $coreBuilt = (Get-Item $NugetOut).LastWriteTime
    $coreInputs = 'shared\src', 'libs.versions.toml', 'toolchain', 'project.yaml', 'kotlin.bat' | ForEach-Object { Join-Path $TilawaDir $_ }
    # Docs and Android-only toolchain files do not affect the native core.
    $changed = Get-ChildItem -Path $coreInputs -Recurse | Where-Object {
        $_.LastWriteTime -gt $coreBuilt -and $_.Extension -ne '.md' -and $_.Name -ne 'android.yaml' -and
            $_.FullName -notlike '*android-test-support*'
    } | Select-Object -First 1
    if ($changed) {
        Write-Host 'Shared core sources changed since the last core build; enabling -Core build.' -ForegroundColor Yellow
        $Core = $true
    } elseif ($env:TILAWA_RELEASE -eq 'true' -and (Get-Content $LinkMode -ErrorAction SilentlyContinue) -ne 'release') {
        Write-Host 'TILAWA_RELEASE requests an optimized core; enabling -Core build.' -ForegroundColor Yellow
        $Core = $true
    }
}

Push-Location $TilawaDir
try {
    if ($Core) {
        $previous = $env:TILAWA_RUN_TESTS
        try {
            $env:TILAWA_RUN_TESTS = (-not $NoTest).ToString()
            & .\kotlin.bat do packNuget
            if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        } finally {
            $env:TILAWA_RUN_TESTS = $previous
        }
        (Get-Item $NugetOut).LastWriteTime = Get-Date
    }

    # Match NuGet.config and refresh the fixed-version core on every build.
    if (Test-Path $NugetCache) {
        Remove-Item -Recurse -Force $NugetCache
    }

    if ($Smoke) {
        dotnet run --project interopSmoke\InteropSmoke.csproj -r win-x64
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    } else {
        dotnet build windowsApp\TilawaWindows.csproj
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

        if (-not $NoTest) {
            dotnet run --project windowsTests\TilawaWindowsTests.csproj
            if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        }

        if (-not $BuildOnly) {
            if ($Attach) {
                dotnet run --no-build --project windowsApp\TilawaWindows.csproj
                if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
            } else {
                $targetDll = (dotnet msbuild windowsApp\TilawaWindows.csproj -nologo -getProperty:TargetPath).Trim()
                $exePath = [System.IO.Path]::ChangeExtension($targetDll, '.exe')
                $proc = Start-Process -FilePath $exePath -WorkingDirectory (Split-Path $exePath) -PassThru
                Write-Host "Launched TilawaWindows (PID $($proc.Id))."
            }
        }
    }
} finally {
    Pop-Location
}
