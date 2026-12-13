<#
.SYNOPSIS
    Fast Windows x64 dev loop for Tilawa (WinUI 3 + KMP NuGet bridge).

.EXAMPLE
    .\setup\dev-win.ps1              # UI-only rebuild & launch detached (skips Gradle)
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
$NugetRoot  = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
$NugetCache = Join-Path $NugetRoot 'tilawa.core'

$hasPkg = (Test-Path $NugetOut) -and (@(Get-ChildItem -Path $NugetOut -Filter 'Tilawa.Core.*.nupkg' -ErrorAction SilentlyContinue).Count -gt 0)
if (-not $hasPkg) {
    Write-Host 'Tilawa.Core NuGet package not found; enabling -Core build.' -ForegroundColor Yellow
    $Core = $true
} elseif (-not $Core) {
    $coreBuilt = (Get-Item $NugetOut).LastWriteTime
    $coreInputs = 'shared\src', 'shared\build.gradle.kts', 'gradle\libs.versions.toml' | ForEach-Object { Join-Path $TilawaDir $_ }
    if (Get-ChildItem -Path $coreInputs -Recurse | Where-Object { $_.LastWriteTime -gt $coreBuilt } | Select-Object -First 1) {
        Write-Host 'Shared core sources changed since the last core build; enabling -Core build.' -ForegroundColor Yellow
        $Core = $true
    }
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
        # Gradle leaves an up-to-date package untouched; mark it current for the check above.
        (Get-Item $NugetOut).LastWriteTime = Get-Date
    }

    # Tilawa.Core keeps a fixed dev version (0.2.0) in the machine-wide NuGet cache, which every checkout
    # on this machine shares. Evict it before each build so dotnet restores this checkout's package.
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
