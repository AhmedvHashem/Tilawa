<#
.SYNOPSIS
    Opens the Debug build on the Windows desktop and captures it, for review over SSH.

.DESCRIPTION
    OpenSSH runs in Session 0, which has no desktop. This script builds through dev-win.ps1, then
    starts TilawaWindows and itself (-Capture) as Interactive scheduled tasks, which run in the
    signed-in user's session. It writes windows-full.png and windows-app.png to -OutDir.
    The workspace runner calls this script.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File setup\capture\screenshot-windows.ps1 -OutDir C:\shots -Wait 10
#>
[CmdletBinding()]
param(
    [string]$OutDir,
    [int]$Wait = 10,
    [switch]$Capture,
    [string]$CaptureExe
)

$ErrorActionPreference = 'Stop'
$SetupDir = Split-Path $PSScriptRoot
$RepoDir = Split-Path $SetupDir
# Windows PowerShell leaves $PSScriptRoot empty in parameter defaults.
if (-not $OutDir) { $OutDir = Join-Path $RepoDir 'build\screenshots' }

if ($Capture) {
    try {
        Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class ShotWake {
    [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint Type; public MOUSEINPUT Mouse; }
    [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public int X, Y; public uint MouseData, Flags, Time; public IntPtr ExtraInfo; }
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window, int cmd);
    [DllImport("user32.dll")] public static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint flags);
}
'@
        $window = (Get-Process TilawaWindows | Where-Object MainWindowHandle -ne 0 | Select-Object -First 1).MainWindowHandle
        if (-not $window) { throw 'TilawaWindows has no window on this desktop.' }
        if (-not $CaptureExe -or -not (Test-Path $CaptureExe)) { throw "Missing WinCapture executable: $CaptureExe" }

        $appPng = Join-Path $OutDir 'windows-app.png'
        $fullPng = Join-Path $OutDir 'windows-full.png'
        $captured = $false
        $lastError = ''

        for ($attempt = 1; $attempt -le 3; $attempt++) {
            [ShotWake]::SetThreadExecutionState([uint32]'0x80000003') | Out-Null
            $inp = New-Object ShotWake+INPUT
            $inp.Type = 0
            $inp.Mouse.Flags = 1
            [ShotWake]::SendInput(1, @($inp), [System.Runtime.InteropServices.Marshal]::SizeOf($inp)) | Out-Null

            if ([ShotWake]::IsIconic($window)) { [ShotWake]::ShowWindow($window, 9) | Out-Null }
            [ShotWake]::SetWindowPos($window, [IntPtr]-1, 0, 0, 0, 0, 0x43) | Out-Null
            [ShotWake]::SetWindowPos($window, [IntPtr]-2, 0, 0, 0, 0, 0x43) | Out-Null
            [ShotWake]::SetForegroundWindow($window) | Out-Null
            Start-Sleep -Milliseconds 700

            $output = & $CaptureExe --hwnd $window.ToInt64() --out-app $appPng --out-full $fullPng 2>&1
            if ($LASTEXITCODE -eq 0 -and (Test-Path $appPng)) {
                $captured = $true
                break
            }
            $lastError = ($output -join "`n").Trim()
            Start-Sleep -Milliseconds 1200
        }

        if (-not $captured) {
            Remove-Item $appPng, $fullPng -ErrorAction SilentlyContinue
            throw "Windows capture failed or produced a blank client area after 3 attempts: $lastError"
        }
    } catch {
        Set-Content -Path (Join-Path $OutDir 'windows-capture.log') -Value $_.ToString()
    }
    exit
}

function Start-InSession([string]$Name, [string]$Execute, [string]$Arguments, [string]$Directory) {
    $action = if ($Arguments) {
        New-ScheduledTaskAction -Execute $Execute -Argument $Arguments -WorkingDirectory $Directory
    } else {
        New-ScheduledTaskAction -Execute $Execute -WorkingDirectory $Directory
    }
    $user = [System.Security.Principal.WindowsIdentity]::GetCurrent().Name
    $principal = New-ScheduledTaskPrincipal -UserId $user -LogonType Interactive
    # No time limit, or Task Scheduler would end the app after three days.
    $settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
    Register-ScheduledTask -TaskName $Name -Action $action -Principal $principal -Settings $settings -Force | Out-Null
    Start-ScheduledTask -TaskName $Name
}

New-Item -ItemType Directory -Force $OutDir | Out-Null
Remove-Item (Join-Path $OutDir 'windows-*') -ErrorAction SilentlyContinue

# First, since the running exe blocks the build's copy. Tilawa runs as one instance, too, so a
# running build would only show its own window.
Get-Process TilawaWindows -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 1
& (Join-Path $SetupDir 'dev-win.ps1') -BuildOnly
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$tilawaDir = Join-Path $RepoDir 'Tilawa'
$targetDll = (dotnet msbuild (Join-Path $tilawaDir 'windowsApp\TilawaWindows.csproj') -nologo -getProperty:TargetPath).Trim()
$exe = [System.IO.Path]::ChangeExtension($targetDll, '.exe')

$captureProj = Join-Path $PSScriptRoot 'win-capture\WinCapture.csproj'
dotnet build $captureProj -c Release -nologo | Out-Host
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$captureDll = (dotnet msbuild $captureProj -p:Configuration=Release -nologo -getProperty:TargetPath).Trim()
$captureExe = [System.IO.Path]::ChangeExtension($captureDll, '.exe')

try {
    Start-InSession 'Tilawa Screenshot App' $exe '' (Split-Path $exe)
    Start-Sleep -Seconds $Wait
    # conhost --headless keeps a console window out of the capture.
    Start-InSession 'Tilawa Screenshot Capture' 'conhost.exe' "--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Capture -OutDir `"$OutDir`" -CaptureExe `"$captureExe`"" $PSScriptRoot
    $deadline = (Get-Date).AddSeconds(45)
    $seenRunning = $false
    while ((Get-Date) -lt $deadline) {
        $taskState = (Get-ScheduledTask -TaskName 'Tilawa Screenshot Capture' -ErrorAction SilentlyContinue).State
        if ($taskState -eq 'Running') { $seenRunning = $true }
        if ((Test-Path (Join-Path $OutDir 'windows-app.png')) -or (Test-Path (Join-Path $OutDir 'windows-capture.log')) -or ($seenRunning -and $taskState -eq 'Ready')) {
            Start-Sleep -Milliseconds 200
            break
        }
        Start-Sleep -Milliseconds 300
    }
} finally {
    # Removing a task leaves the process it started running.
    Unregister-ScheduledTask -TaskName 'Tilawa Screenshot App' -Confirm:$false -ErrorAction SilentlyContinue
    Unregister-ScheduledTask -TaskName 'Tilawa Screenshot Capture' -Confirm:$false -ErrorAction SilentlyContinue
}
$log = Join-Path $OutDir 'windows-capture.log'
if (Test-Path $log) { throw "Capture failed: $(Get-Content $log -Raw)" }
if (-not (Test-Path (Join-Path $OutDir 'windows-app.png'))) { throw 'Capture timed out. Is a user signed in at the console or over RDP, with the screen unlocked?' }
Write-Host "Wrote $OutDir\windows-full.png and $OutDir\windows-app.png"
