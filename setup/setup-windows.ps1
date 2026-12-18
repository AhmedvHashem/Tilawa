# Native PowerShell entry point for hosts that do not have Git Bash yet.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'bootstrap\setup-windows.ps1') @args
