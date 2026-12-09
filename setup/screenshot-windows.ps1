<#
.SYNOPSIS
    Opens the Debug build on the Windows desktop and captures it, for review over SSH.

.DESCRIPTION
    OpenSSH runs in Session 0, which has no desktop. This script builds through dev-win.ps1, then
    starts TilawaWindows and itself (-Capture) as Interactive scheduled tasks, which run in the
    signed-in user's session. It writes windows-full.png and windows-app.png to -OutDir.
    setup/screenshots.sh calls it.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File setup\screenshot-windows.ps1 -OutDir C:\shots -Wait 10
#>
[CmdletBinding()]
param(
    [string]$OutDir,
    [int]$Wait = 10,
    [switch]$Capture
)

$ErrorActionPreference = 'Stop'
# Windows PowerShell leaves $PSScriptRoot empty in parameter defaults.
if (-not $OutDir) { $OutDir = Join-Path (Split-Path $PSScriptRoot) 'build\screenshots' }

if ($Capture) {
    try {
        Add-Type -AssemblyName System.Drawing
        Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class Shot {
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Rect rect, int size);
}
'@
        # Per-monitor aware, so coordinates are physical pixels on every display.
        [Shot]::SetProcessDpiAwarenessContext([IntPtr]-4) | Out-Null
        $window = (Get-Process TilawaWindows | Where-Object MainWindowHandle -ne 0 | Select-Object -First 1).MainWindowHandle
        if (-not $window) { throw 'TilawaWindows has no window on this desktop.' }
        # A task's process may not take the foreground, but it may reorder windows: topmost and
        # back leaves Tilawa above the other windows (SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW).
        [Shot]::SetWindowPos($window, [IntPtr]-1, 0, 0, 0, 0, 0x43) | Out-Null
        [Shot]::SetWindowPos($window, [IntPtr]-2, 0, 0, 0, 0, 0x43) | Out-Null
        [Shot]::SetForegroundWindow($window) | Out-Null
        Start-Sleep -Milliseconds 800

        # The virtual screen spans every display (SM_XVIRTUALSCREEN to SM_CYVIRTUALSCREEN).
        $x = [Shot]::GetSystemMetrics(76); $y = [Shot]::GetSystemMetrics(77)
        $screen = New-Object System.Drawing.Bitmap ([Shot]::GetSystemMetrics(78)), ([Shot]::GetSystemMetrics(79))
        $graphics = [System.Drawing.Graphics]::FromImage($screen)
        $graphics.CopyFromScreen($x, $y, 0, 0, $screen.Size)
        $graphics.Dispose()
        $screen.Save((Join-Path $OutDir 'windows-full.png'), [System.Drawing.Imaging.ImageFormat]::Png)

        # DWMWA_EXTENDED_FRAME_BOUNDS: the visible frame, without the invisible resize border.
        $bounds = New-Object Shot+Rect
        [Shot]::DwmGetWindowAttribute($window, 9, [ref]$bounds, 16) | Out-Null
        $rect = [System.Drawing.Rectangle]::FromLTRB($bounds.Left - $x, $bounds.Top - $y, $bounds.Right - $x, $bounds.Bottom - $y)
        $rect.Intersect((New-Object System.Drawing.Rectangle 0, 0, $screen.Width, $screen.Height))
        $screen.Clone($rect, $screen.PixelFormat).Save((Join-Path $OutDir 'windows-app.png'), [System.Drawing.Imaging.ImageFormat]::Png)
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
& (Join-Path $PSScriptRoot 'dev-win.ps1') -BuildOnly
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$tilawaDir = Join-Path (Split-Path $PSScriptRoot) 'Tilawa'
$targetDll = (dotnet msbuild (Join-Path $tilawaDir 'windowsApp\TilawaWindows.csproj') -nologo -getProperty:TargetPath).Trim()
$exe = [System.IO.Path]::ChangeExtension($targetDll, '.exe')

try {
    Start-InSession 'Tilawa Screenshot App' $exe '' (Split-Path $exe)
    Start-Sleep -Seconds $Wait
    # conhost --headless keeps a console window out of the capture.
    Start-InSession 'Tilawa Screenshot Capture' 'conhost.exe' "--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" -Capture -OutDir `"$OutDir`"" $PSScriptRoot
    $deadline = (Get-Date).AddSeconds(30)
    while ((Get-Date) -lt $deadline -and -not (Test-Path (Join-Path $OutDir 'windows-app.png')) -and -not (Test-Path (Join-Path $OutDir 'windows-capture.log'))) {
        Start-Sleep -Milliseconds 500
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
