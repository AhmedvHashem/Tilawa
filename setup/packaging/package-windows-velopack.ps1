<#
.SYNOPSIS
    Publishes Tilawa for Windows x64 and packages a Velopack Setup.exe installer plus update packages.

.EXAMPLE
    .\setup\packaging\package-windows-velopack.ps1 -Version 0.2.1 -OutputDir .\dist
    .\setup\packaging\package-windows-velopack.ps1 -Version 0.2.2 -OutputDir .\dist -PreviousReleasesDir .\prev -Sign
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version,
    [Parameter(Mandatory)]
    [string]$OutputDir,
    [string]$FeedUrl = 'https://ahmedvhashem.dev/Tilawa/windows/releases.win.json',
    [string]$PreviousReleasesDir,
    [switch]$Sign
)

$ErrorActionPreference = 'Stop'
if ((Get-Content (Join-Path $PSScriptRoot '..\..\Tilawa\shared\build\nuget\.link-mode') -ErrorAction SilentlyContinue) -ne 'release') {
    throw 'The shared core is a development build. Set TILAWA_RELEASE=true and run .\setup\dev-win.ps1 -BuildOnly first.'
}
$RepoDir = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$ProjectPath = Join-Path $RepoDir 'Tilawa\windowsApp\TilawaWindows.csproj'
$IconPath = Join-Path $RepoDir 'Tilawa\windowsApp\Assets\AppIcon.ico'

if (-not (Get-Command vpk -ErrorAction SilentlyContinue)) {
    throw 'Velopack CLI (vpk) was not found on PATH. Install it with: dotnet tool install -g vpk --version 1.2.161'
}

$Stage = Join-Path ([IO.Path]::GetTempPath()) ("tilawa-vpk-" + [guid]::NewGuid())
$PublishDir = Join-Path $Stage 'publish'
$VpkDir = Join-Path $Stage 'releases'
$CertificatePath = $null
$PreviousSignParams = $env:VPK_SIGN_PARAMS

try {
    New-Item -ItemType Directory -Force -Path $PublishDir, $VpkDir, $OutputDir | Out-Null

    if ($PreviousReleasesDir -and (Test-Path $PreviousReleasesDir -PathType Container)) {
        Get-ChildItem -Path $PreviousReleasesDir -File | Where-Object {
            $_.Name -like '*-full.nupkg' -or $_.Name -like '*-delta.nupkg' -or $_.Name -eq 'releases.win.json'
        } | Copy-Item -Destination $VpkDir -Force
    }

    # A DSN lets this build offer crash reports; without one Tilawa never asks.
    $SentryArgs = @(if ($env:SENTRY_DSN) { "-p:SentryDsn=$env:SENTRY_DSN" })
    dotnet publish $ProjectPath -c Release -r win-x64 --self-contained `
        -p:WindowsPackageType=None `
        -p:WindowsAppSDKSelfContained=true `
        "-p:Version=$Version" `
        "-p:UpdateFeedUrl=$FeedUrl" `
        @SentryArgs `
        -o $PublishDir | Out-Host
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    foreach ($File in @('TilawaWindows.exe', 'kn_tilawa_core.dll', 'coreclr.dll', 'Microsoft.UI.Xaml.dll', 'Velopack.dll')) {
        if (-not (Test-Path (Join-Path $PublishDir $File) -PathType Leaf)) {
            throw "Velopack publish is missing $File."
        }
    }

    if ($Sign) {
        if (-not ($env:WINDOWS_CERTIFICATE_PFX -and $env:WINDOWS_CERTIFICATE_PASSWORD)) {
            throw 'Configure WINDOWS_CERTIFICATE_PFX and WINDOWS_CERTIFICATE_PASSWORD when using -Sign.'
        }
        $CertificatePath = Join-Path $Stage 'signing.pfx'
        [IO.File]::WriteAllBytes($CertificatePath, [Convert]::FromBase64String($env:WINDOWS_CERTIFICATE_PFX))
        $EscapedPass = $env:WINDOWS_CERTIFICATE_PASSWORD.Replace('"', '\"')
        $env:VPK_SIGN_PARAMS = "/f `"$CertificatePath`" /p `"$EscapedPass`" /tr http://timestamp.digicert.com /td sha256 /fd sha256"
    } else {
        Remove-Item Env:VPK_SIGN_PARAMS -ErrorAction SilentlyContinue
    }

    & vpk pack `
        --packId com.hashem.Tilawa `
        --packVersion $Version `
        --packTitle Tilawa `
        --packAuthors 'Ahmed Hashem' `
        --packDir $PublishDir `
        --mainExe TilawaWindows.exe `
        --icon $IconPath `
        --runtime win-x64 `
        --channel win `
        --shortcuts Desktop,StartMenuRoot `
        --outputDir $VpkDir | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "vpk pack failed with exit code $LASTEXITCODE." }

    $SetupSrc = Join-Path $VpkDir 'com.hashem.Tilawa-win-Setup.exe'
    $FullSrc = Join-Path $VpkDir "com.hashem.Tilawa-$Version-full.nupkg"
    $DeltaSrc = Join-Path $VpkDir "com.hashem.Tilawa-$Version-delta.nupkg"
    $FeedSrc = Join-Path $VpkDir 'releases.win.json'

    foreach ($Required in @($SetupSrc, $FullSrc, $FeedSrc)) {
        if (-not (Test-Path $Required -PathType Leaf)) {
            throw "Expected Velopack output missing: $Required"
        }
    }

    $SetupDest = Join-Path $OutputDir "Tilawa-v$Version-windows-x64-Setup.exe"
    Copy-Item -Path $SetupSrc -Destination $SetupDest -Force
    Copy-Item -Path $FullSrc -Destination (Join-Path $OutputDir (Split-Path $FullSrc -Leaf)) -Force
    if (Test-Path $DeltaSrc -PathType Leaf) {
        Copy-Item -Path $DeltaSrc -Destination (Join-Path $OutputDir (Split-Path $DeltaSrc -Leaf)) -Force
    }
    Copy-Item -Path $FeedSrc -Destination (Join-Path $OutputDir 'releases.win.json') -Force

    Write-Output $SetupDest
} finally {
    if ($null -ne $PreviousSignParams) {
        $env:VPK_SIGN_PARAMS = $PreviousSignParams
    } else {
        Remove-Item Env:VPK_SIGN_PARAMS -ErrorAction SilentlyContinue
    }
    if (Test-Path $Stage) {
        Remove-Item -Recurse -Force $Stage -ErrorAction SilentlyContinue
    }
}
