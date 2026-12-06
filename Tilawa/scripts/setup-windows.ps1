<#
.SYNOPSIS
    One-time dev environment bootstrap for Windows x64 (WinUI 3 + KMP NuGet).
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

if ($env:PROCESSOR_ARCHITECTURE -ne 'AMD64') {
    Write-Error "Unsupported architecture: $env:PROCESSOR_ARCHITECTURE (Tilawa Windows targets x64 only)."
    exit 1
}

Write-Host '==> Installing Git, Temurin JDK 21, .NET 10 SDK, and Python via winget...' -ForegroundColor Cyan
$packages = @(
    'Git.Git',
    'EclipseAdoptium.Temurin.21.JDK',
    'Microsoft.DotNet.SDK.10',
    'Python.Python.3.12'
)

foreach ($pkg in $packages) {
    winget install --id $pkg --exact --accept-package-agreements --accept-source-agreements
}

Write-Host ''
Write-Host 'Windows x64 base toolchain installed.' -ForegroundColor Green
Write-Host 'Remaining one-time manual steps (run in an elevated PowerShell if desired):'
Write-Host '  1. Enable Developer Mode: Settings -> System -> For developers'
Write-Host '  2. Enable Remote Desktop: Settings -> System -> Remote Desktop'
Write-Host '  3. Enable OpenSSH Server (Admin PowerShell):'
Write-Host '       Add-WindowsCapability -Online -Name OpenSSH.Server~~~~0.0.1.0'
Write-Host '       Start-Service sshd; Set-Service -Name sshd -StartupType Automatic'
Write-Host '  4. Restart your shell so JAVA_HOME and dotnet are on PATH, then run:'
Write-Host '       .\Tilawa\scripts\dev-win.ps1 -Core'
