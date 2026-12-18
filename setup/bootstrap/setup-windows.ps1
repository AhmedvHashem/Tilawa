<#
.SYNOPSIS
    One-time dev environment bootstrap for Windows x64 (WinUI 3 + KMP NuGet).
    Checks each component before installing so it is safe to re-run.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

function Write-Ok([string]$Message)   { Write-Host "[ok]   $Message" -ForegroundColor Green }
function Write-Info([string]$Message) { Write-Host "==>    $Message" -ForegroundColor Cyan }
function Write-Warn([string]$Message) { Write-Host "[warn] $Message" -ForegroundColor Yellow }

if ($env:PROCESSOR_ARCHITECTURE -ne 'AMD64') {
    Write-Error "Unsupported architecture: $env:PROCESSOR_ARCHITECTURE (Tilawa Windows targets x64 only)."
    exit 1
}

function Test-WingetPackage([string]$Id) {
    if (-not (Get-Command winget -ErrorAction SilentlyContinue)) { return $false }
    $null = winget list --id $Id --exact --accept-source-agreements 2>$null
    return ($LASTEXITCODE -eq 0)
}

function Ensure-Component {
    param(
        [string]$Name,
        [string]$WingetId,
        [scriptblock]$Check
    )

    if (& $Check) {
        Write-Ok $Name
        return
    }
    if (Test-WingetPackage $WingetId) {
        Write-Ok "$Name (installed via winget; restart shell if not yet on PATH)"
        return
    }

    Write-Info "Installing $Name ($WingetId) via winget..."
    winget install --id $WingetId --exact --accept-package-agreements --accept-source-agreements
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

# 1. Git
Ensure-Component -Name 'Git' -WingetId 'Git.Git' -Check {
    [bool](Get-Command git -ErrorAction SilentlyContinue)
}

# 2. Bootstrap the Gradle wrapper. Gradle provisions JDK 26 for the build.
Ensure-Component -Name 'Gradle launcher JDK' -WingetId 'EclipseAdoptium.Temurin.21.JDK' -Check {
    $cmd = Get-Command java -ErrorAction SilentlyContinue
    if (-not $cmd) { return $false }
    $out = (& java -version 2>&1) -join "`n"
    return ($out -match 'version "2[1-6](\.|")')
}

# 3. .NET 10 SDK
Ensure-Component -Name '.NET 10 SDK' -WingetId 'Microsoft.DotNet.SDK.10' -Check {
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $cmd) { return $false }
    $sdks = (& dotnet --list-sdks 2>$null) -join "`n"
    return ($sdks -match '(?m)^10\.')
}

# 4. Python 3
Ensure-Component -Name 'Python 3' -WingetId 'Python.Python.3.12' -Check {
    foreach ($bin in @('python3', 'python', 'py')) {
        $cmd = Get-Command $bin -ErrorAction SilentlyContinue
        if (-not $cmd) { continue }
        $pyArgs = if ($bin -eq 'py') { @('-3', '--version') } else { @('--version') }
        $ver = (& $bin @pyArgs 2>&1) -join ''
        if ($ver -match '^Python 3\.') { return $true }
    }
    return $false
}

# 5. Check Windows host settings (Developer Mode, Remote Desktop, OpenSSH Server)
$pending = @()

if (Get-Command python -ErrorAction SilentlyContinue) {
    & python (Join-Path $PSScriptRoot 'install_mutagen.py')
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
} else {
    $pending += 'Run python setup/bootstrap/install_mutagen.py from a fresh shell once Python is on PATH.'
}

$devMode = (Get-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock' -Name 'AllowDevelopmentWithoutDevLicense' -ErrorAction SilentlyContinue).AllowDevelopmentWithoutDevLicense
if ($devMode -eq 1) {
    Write-Ok 'Developer Mode (enabled)'
} else {
    Write-Warn 'Developer Mode is off.'
    $pending += 'Enable Developer Mode: Settings -> System -> For developers'
}

$rdpDenied = (Get-ItemProperty -Path 'HKLM:\System\CurrentControlSet\Control\Terminal Server' -Name 'fDenyTSConnections' -ErrorAction SilentlyContinue).fDenyTSConnections
if ($rdpDenied -eq 0) {
    Write-Ok 'Remote Desktop (enabled)'
} else {
    Write-Warn 'Remote Desktop is off.'
    $pending += 'Enable Remote Desktop: Settings -> System -> Remote Desktop'
}

$sshd = Get-Service -Name sshd -ErrorAction SilentlyContinue
if ($sshd -and $sshd.Status -eq 'Running') {
    Write-Ok 'OpenSSH Server (running)'
} else {
    Write-Warn 'OpenSSH Server is not running.'
    $pending += 'Enable OpenSSH Server (Admin PowerShell): Add-WindowsCapability -Online -Name OpenSSH.Server~~~~0.0.1.0; Start-Service sshd; Set-Service -Name sshd -StartupType Automatic'
}

Write-Host ''
Write-Host 'Windows x64 setup check complete.' -ForegroundColor Green
if ($pending.Count -gt 0) {
    Write-Host 'Remaining manual steps:'
    foreach ($item in $pending) {
        Write-Host "  - $item"
    }
}
Write-Host '  Next (in a fresh shell if tools were just installed): .\setup\dev-win.ps1 -Core'
