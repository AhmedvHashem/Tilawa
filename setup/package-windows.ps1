[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version,
    [Parameter(Mandatory)]
    [string]$OutputFile,
    [string]$AppInstallerFile,
    [string]$AppInstallerUri,
    [string]$MainPackageUri
)

$ErrorActionPreference = 'Stop'
$ProjectDir = Join-Path $PSScriptRoot '..\Tilawa\windowsApp'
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

    winapp package (Join-Path $ProjectDir 'TilawaWindows.csproj') -c Release --arch x64 `
        --self-contained --no-sign -p 'SelfContained=true' -p "Version=$Version" --output $OutputFile
    if ($LASTEXITCODE -ne 0) { throw 'WinApp could not build the MSIX.' }
    winapp sign $OutputFile $CertificatePath --password $env:WINDOWS_CERTIFICATE_PASSWORD `
        --timestamp http://timestamp.digicert.com
    if ($LASTEXITCODE -ne 0) { throw 'WinApp could not sign the MSIX.' }

    if ($AppInstallerFile) {
        if (-not ($AppInstallerUri -and $MainPackageUri)) {
            throw 'Provide both -AppInstallerUri and -MainPackageUri when writing an .appinstaller file.'
        }
        $AppInstallerDir = Split-Path -Parent $AppInstallerFile
        if ($AppInstallerDir) { New-Item -ItemType Directory -Force -Path $AppInstallerDir | Out-Null }
        $Settings = [System.Xml.XmlWriterSettings]@{
            Indent = $true
            Encoding = [System.Text.UTF8Encoding]::new($false)
        }
        $Writer = [System.Xml.XmlWriter]::Create($AppInstallerFile, $Settings)
        try {
            $Ns = 'http://schemas.microsoft.com/appx/appinstaller/2018'
            $Writer.WriteStartDocument()
            $Writer.WriteStartElement('AppInstaller', $Ns)
            $Writer.WriteAttributeString('Uri', $AppInstallerUri)
            $Writer.WriteAttributeString('Version', "$Version.0")

            $Writer.WriteStartElement('MainPackage', $Ns)
            $Writer.WriteAttributeString('Name', 'com.hashem.Tilawa')
            $Writer.WriteAttributeString('Publisher', $Certificate.Subject)
            $Writer.WriteAttributeString('Version', "$Version.0")
            $Writer.WriteAttributeString('ProcessorArchitecture', 'x64')
            $Writer.WriteAttributeString('Uri', $MainPackageUri)
            $Writer.WriteEndElement()

            $Writer.WriteStartElement('UpdateSettings', $Ns)
            $Writer.WriteStartElement('OnLaunch', $Ns)
            $Writer.WriteAttributeString('HoursBetweenUpdateChecks', '0')
            $Writer.WriteAttributeString('ShowPrompt', 'true')
            $Writer.WriteAttributeString('UpdateBlocksActivation', 'false')
            $Writer.WriteEndElement()
            $Writer.WriteStartElement('AutomaticBackgroundTask', $Ns)
            $Writer.WriteEndElement()
            $Writer.WriteEndElement()

            $Writer.WriteEndElement()
            $Writer.WriteEndDocument()
        } finally {
            $Writer.Dispose()
        }
    }
} finally {
    [IO.File]::WriteAllBytes($ManifestPath, $OriginalManifest)
    Remove-Item -LiteralPath $CertificatePath -Force -ErrorAction SilentlyContinue
}
