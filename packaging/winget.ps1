#Requires -Version 7.3
# Writes the winget manifests for a published release from its two per-user MSIs, checks them with winget when it is
# installed, and with -Submit opens the pull request on microsoft/winget-pkgs through wingetcreate. The MSIs are read
# from the release's own URLs, or from -MsiDirectory when they are on disk already.
param(
  [Parameter(Mandatory)] [ValidatePattern('^\d{4}\.\d+\.\d+$')] [string] $Version,
  [string] $OutputDirectory = 'winget',
  [string] $MsiDirectory,
  [ValidatePattern('^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$')] [string] $Repository = 'Devolutions/todomark',
  # Opens the pull request; the token (WINGET_TOKEN) needs public_repo, to fork winget-pkgs.
  [switch] $Submit
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

if (-not $IsWindows) { throw 'Reading an MSI needs Windows Installer: run this on Windows.' }

$id = 'Devolutions.Todomark'
# Pinned: the tool runs with the token. Raise it on purpose, after reading its release notes.
$wingetCreate = 'https://github.com/microsoft/winget-create/releases/download/v1.28.1.0/wingetcreate.exe'
$schema = '1.10.0'
$releases = "https://github.com/$Repository/releases"

# The Property table of an MSI, read through Windows Installer's COM object.
function Get-MsiProperty([string] $Path, [string] $Name) {
  $installer = New-Object -ComObject WindowsInstaller.Installer
  $database = $installer.GetType().InvokeMember('OpenDatabase', 'InvokeMethod', $null, $installer, @($Path, 0))
  $view = $database.GetType().InvokeMember('OpenView', 'InvokeMethod', $null, $database, @("SELECT Value FROM Property WHERE Property='$Name'"))
  $view.GetType().InvokeMember('Execute', 'InvokeMethod', $null, $view, $null) | Out-Null
  $record = $view.GetType().InvokeMember('Fetch', 'InvokeMethod', $null, $view, $null)
  $value = $record ? $record.GetType().InvokeMember('StringData', 'GetProperty', $null, $record, 1) : $null
  $view.GetType().InvokeMember('Close', 'InvokeMethod', $null, $view, $null) | Out-Null
  if (-not $value) { throw "$Path has no $Name." }
  $value
}

$work = Join-Path ([IO.Path]::GetTempPath()) "todomark-winget-$Version"
New-Item -ItemType Directory -Force -Path $work | Out-Null

$installers = foreach ($rid in 'win-x64', 'win-arm64') {
  $name = "Devolutions.Todomark-$Version-$rid.msi"
  $url = "$releases/download/v$Version/$name"
  $path = $MsiDirectory ? (Join-Path $MsiDirectory $name) : (Join-Path $work $name)
  if (-not $MsiDirectory) { Invoke-WebRequest -Uri $url -OutFile $path }
  if (-not (Test-Path -LiteralPath $path)) { throw "Missing $path." }
  if ((Get-AuthenticodeSignature -LiteralPath $path).Status -ne 'Valid') { throw "$name is not validly signed." }

  [pscustomobject]@{
    Architecture   = $rid -eq 'win-x64' ? 'x64' : 'arm64'
    Url            = $url
    Sha256         = (Get-FileHash -Algorithm SHA256 -LiteralPath $path).Hash
    ProductCode    = Get-MsiProperty $path 'ProductCode'
    UpgradeCode    = Get-MsiProperty $path 'UpgradeCode'
    # An MSI version's major part stops at 255, so 2027.1.4 is written 27.1.4: that is what Windows lists as
    # installed, and winget needs it mapped to the package version or it offers the same upgrade forever.
    DisplayVersion = Get-MsiProperty $path 'ProductVersion'
  }
}

# The day the release was published, also when the manifests are written later.
$published = (Invoke-RestMethod -Uri "https://api.github.com/repos/$Repository/releases/tags/v$Version").published_at
$releaseDate = ([datetime] $published).ToUniversalTime().ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)

$folder = Join-Path $OutputDirectory "manifests/d/Devolutions/Todomark/$Version"
# Absolute: the .NET writes below resolve a relative path from the process's folder, not PowerShell's location.
$folder = (New-Item -ItemType Directory -Force -Path $folder).FullName
$header = { param($type) "# yaml-language-server: `$schema=https://aka.ms/winget-manifest.$type.$schema.schema.json`n" }

$versionYaml = (& $header 'version') + @"
PackageIdentifier: $id
PackageVersion: $Version
DefaultLocale: en-US
ManifestType: version
ManifestVersion: $schema
"@

$installerYaml = (& $header 'installer') + @"
PackageIdentifier: $id
PackageVersion: $Version
InstallerType: wix
Scope: user
InstallModes:
- interactive
- silent
- silentWithProgress
UpgradeBehavior: install
Commands:
- todomark
FileExtensions:
- todomark
- todo
ReleaseDate: $releaseDate
Installers:
"@ + (($installers | ForEach-Object {
@"

- Architecture: $($_.Architecture)
  InstallerUrl: $($_.Url)
  InstallerSha256: $($_.Sha256)
  ProductCode: '$($_.ProductCode)'
  AppsAndFeaturesEntries:
  - DisplayName: Todomark
    Publisher: Devolutions Inc.
    DisplayVersion: $($_.DisplayVersion)
    ProductCode: '$($_.ProductCode)'
    UpgradeCode: '$($_.UpgradeCode)'
"@
}) -join '') + @"

ManifestType: installer
ManifestVersion: $schema
"@

$localeYaml = (& $header 'defaultLocale') + @"
PackageIdentifier: $id
PackageVersion: $Version
PackageLocale: en-US
Publisher: Devolutions Inc.
PublisherUrl: https://devolutions.net
PublisherSupportUrl: https://github.com/$Repository/issues
Author: Devolutions Inc.
PackageName: Todomark
PackageUrl: https://github.com/$Repository
License: MIT
LicenseUrl: https://github.com/$Repository/blob/master/LICENSE
Copyright: Copyright (c) Devolutions Inc.
ShortDescription: Plain-text to-do lists, with a list, a board and a calendar.
Description: |-
  Todomark keeps your tasks in a plain-text file you can read anywhere: one task per line, with dates, people,
  tags, priorities and statuses written as short markers. The editor shows the same file as a list, a board, a
  calendar and saved views, and a todomark command works on it from a terminal.
Moniker: todomark
Tags:
- todo
- tasks
- todo-list
- plain-text
- kanban
- productivity
ReleaseNotesUrl: $releases/tag/v$Version
ManifestType: defaultLocale
ManifestVersion: $schema
"@

$utf8 = [Text.UTF8Encoding]::new($false)
[IO.File]::WriteAllText((Join-Path $folder "$id.yaml"), $versionYaml.Replace("`r`n", "`n") + "`n", $utf8)
[IO.File]::WriteAllText((Join-Path $folder "$id.installer.yaml"), $installerYaml.Replace("`r`n", "`n") + "`n", $utf8)
[IO.File]::WriteAllText((Join-Path $folder "$id.locale.en-US.yaml"), $localeYaml.Replace("`r`n", "`n") + "`n", $utf8)
Write-Host "Manifests in $folder"

if (Get-Command winget -ErrorAction SilentlyContinue) {
  winget validate --manifest $folder
}

if ($Submit) {
  if (-not $env:WINGET_TOKEN) {
    Write-Warning 'WINGET_TOKEN is not set: the manifests are written but not submitted.'
    return
  }

  $create = Join-Path $work 'wingetcreate.exe'
  Invoke-WebRequest -Uri $wingetCreate -OutFile $create
  $signature = Get-AuthenticodeSignature -LiteralPath $create
  if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch '^CN=Microsoft Corporation,') {
    throw 'wingetcreate.exe is not signed by Microsoft.'
  }
  & $create submit --token $env:WINGET_TOKEN --prtitle "New version: $id version $Version" $folder
}
