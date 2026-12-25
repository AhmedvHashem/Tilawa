[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version,
    [Parameter(Mandatory)]
    [string]$OutputFile
)

$ErrorActionPreference = 'Stop'
if ((Get-Content (Join-Path $PSScriptRoot '..\..\Tilawa\shared\build\nuget\.link-mode') -ErrorAction SilentlyContinue) -ne 'release') {
    throw 'The shared core is a development build. Set TILAWA_RELEASE=true and run .\setup\dev-win.ps1 -BuildOnly first.'
}
$ProjectDir = Join-Path $PSScriptRoot '..\..\Tilawa\windowsApp'
$ManifestPath = (Resolve-Path (Join-Path $ProjectDir 'Package.appxmanifest')).Path
$OriginalManifest = [IO.File]::ReadAllBytes($ManifestPath)
$CertificatePath = Join-Path ([IO.Path]::GetTempPath()) ("tilawa-" + [guid]::NewGuid() + ".pfx")

if (-not ($env:WINDOWS_CERTIFICATE_PFX -and $env:WINDOWS_CERTIFICATE_PASSWORD)) {
    throw 'Configure the Windows release certificate and its password before packaging.'
}

try {
    [IO.File]::WriteAllBytes($CertificatePath, [Convert]::FromBase64String($env:WINDOWS_CERTIFICATE_PFX))
    $Password = ConvertTo-SecureString $env:WINDOWS_CERTIFICATE_PASSWORD -AsPlainText -Force
    $Certificate = (Get-PfxData -FilePath $CertificatePath -Password $Password).EndEntityCertificates |
        Select-Object -First 1
    if (-not $Certificate) {
        throw 'The Windows release PFX did not contain a signing certificate.'
    }

    $Manifest = [xml]::new()
    $Manifest.PreserveWhitespace = $true
    $Manifest.Load($ManifestPath)
    $Manifest.Package.Identity.Publisher = $Certificate.Subject
    $Manifest.Package.Identity.Version = "$Version.0"
    $Manifest.Package.Properties.PublisherDisplayName = $Certificate.GetNameInfo('SimpleName', $false)
    $Manifest.Save($ManifestPath)

    # A DSN lets this build offer crash reports; without one Tilawa never asks.
    $SentryArgs = @(if ($env:SENTRY_DSN) { '-p'; "SentryDsn=$env:SENTRY_DSN" })
    winapp package (Join-Path $ProjectDir 'TilawaWindows.csproj') -c Release --arch x64 `
        --self-contained --no-sign -p 'SelfContained=true' -p "Version=$Version" @SentryArgs --output $OutputFile
    if ($LASTEXITCODE -ne 0) { throw 'WinApp could not build the MSIX.' }
    winapp sign $OutputFile $CertificatePath --password $env:WINDOWS_CERTIFICATE_PASSWORD `
        --timestamp http://timestamp.digicert.com
    if ($LASTEXITCODE -ne 0) { throw 'WinApp could not sign the MSIX.' }
} finally {
    [IO.File]::WriteAllBytes($ManifestPath, $OriginalManifest)
    Remove-Item -LiteralPath $CertificatePath -Force -ErrorAction SilentlyContinue
}
