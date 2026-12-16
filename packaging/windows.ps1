#Requires -Version 7.3
# Builds the MSI, the MSIX, and the MSIX's App Installer feed from a staged Windows build.
param(
  [Parameter(Mandatory)] [string] $Stage,
  [Parameter(Mandatory)] [string] $OutputDirectory,
  [Parameter(Mandatory)] [string] $Version,
  [Parameter(Mandatory)] [ValidateSet('win-x64', 'win-arm64')] [string] $Rid,
  [Parameter(Mandatory)] [ValidatePattern('^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$')] [string] $Repository,
  # Fail instead of falling back to an unsigned test publisher when Todomark.exe is not signed.
  [switch] $RequireSigned
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$parsed = [version] $Version
if ($parsed.Revision -gt 0) { throw "The Windows packages need a version ending in .0, got '$Version'." }
if ($parsed.Major -lt 2000 -or $parsed.Major -gt 2255 -or $parsed.Minor -gt 255) {
  throw 'The Windows MSI needs a year from 2000 through 2255 and a second component from 0 through 255.'
}
$packageVersion = "$($parsed.ToString(3)).0"
# Windows Installer caps the major and minor parts at 255, so the MSI counts years from 2000.
$msiVersion = "$($parsed.Major - 2000).$($parsed.Minor).$($parsed.Build)"
$arch = $Rid.Substring(4)
$stem = "Devolutions.Todomark-$Version-$Rid"
$feedName = "Devolutions.Todomark-$Rid.appinstaller"

$stagePath = (Resolve-Path -LiteralPath $Stage).Path
foreach ($required in 'Todomark.exe', 'Todomark.com') {
  if (-not (Test-Path -LiteralPath (Join-Path $stagePath $required) -PathType Leaf)) { throw "The stage is missing $required." }
}
$outputPath = (New-Item -ItemType Directory -Force $OutputDirectory).FullName

# The MSIX publisher must equal the subject of the certificate that signs it, and must stay the
# same between releases for Windows to update an installed package.
$signature = Get-AuthenticodeSignature -LiteralPath (Join-Path $stagePath 'Todomark.exe')
$publisher = if ($signature.Status -eq 'Valid' -and $signature.SignerCertificate.Subject) {
  $signature.SignerCertificate.Subject
} elseif ($RequireSigned) {
  throw "Todomark.exe must be signed to set the MSIX publisher ($($signature.Status)): $($signature.StatusMessage)"
} else {
  'CN=Devolutions Todomark CI'
}

$sdk = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Directory |
  Where-Object { $_.Name -match '^10\.\d+\.\d+\.\d+$' -and (Test-Path "$($_.FullName)\x64\makeappx.exe") } |
  Sort-Object { [version] $_.Name } -Descending | Select-Object -First 1
if (-not $sdk) { throw 'A Windows SDK with MakeAppx is required.' }
if (-not (Test-Path "$($sdk.FullName)\x64\makepri.exe")) { throw 'A Windows SDK with MakePri is required.' }

function ConvertTo-AppInstallerFeed {
  param([string] $Name, [string] $Publisher)

  $releases = "https://github.com/$Repository/releases"
  $namespace = 'http://schemas.microsoft.com/appx/appinstaller/2021'
  $document = [xml]::new()
  $null = $document.AppendChild($document.CreateXmlDeclaration('1.0', 'utf-8', $null))
  $installer = $document.AppendChild($document.CreateElement('AppInstaller', $namespace))
  $installer.SetAttribute('Version', $packageVersion)
  # The feed always names the latest release, so Windows follows it to newer versions;
  # the package URI names the exact asset of this release.
  $installer.SetAttribute('Uri', "$releases/latest/download/$feedName")
  $package = $installer.AppendChild($document.CreateElement('MainPackage', $namespace))
  $package.SetAttribute('Name', $Name)
  $package.SetAttribute('Publisher', $Publisher)
  $package.SetAttribute('Version', $packageVersion)
  $package.SetAttribute('ProcessorArchitecture', $arch)
  $package.SetAttribute('Uri', "$releases/download/v$Version/$stem.msix")
  # Check on every launch without prompting or blocking it, and in the background.
  $settings = $installer.AppendChild($document.CreateElement('UpdateSettings', $namespace))
  $onLaunch = $settings.AppendChild($document.CreateElement('OnLaunch', $namespace))
  $onLaunch.SetAttribute('HoursBetweenUpdateChecks', '0')
  $onLaunch.SetAttribute('ShowPrompt', 'false')
  $onLaunch.SetAttribute('UpdateBlocksActivation', 'false')
  $null = $settings.AppendChild($document.CreateElement('AutomaticBackgroundTask', $namespace))

  $writerSettings = [Xml.XmlWriterSettings]@{ Encoding = [Text.UTF8Encoding]::new($false); Indent = $true; NewLineChars = "`n" }
  $stream = [IO.MemoryStream]::new()
  try {
    $writer = [Xml.XmlWriter]::Create($stream, $writerSettings)
    try { $document.Save($writer) } finally { $writer.Dispose() }
    , $stream.ToArray()
  } finally { $stream.Dispose() }
}

$tempRoot = $env:RUNNER_TEMP ? $env:RUNNER_TEMP : [IO.Path]::GetTempPath()
$work = (New-Item -ItemType Directory (Join-Path $tempRoot "todomark-windows-$([guid]::NewGuid())")).FullName
try {
  $msi = Join-Path $outputPath "$stem.msi"
  wix build (Join-Path $PSScriptRoot 'Todomark.wxs') -arch $arch -d "Stage=$stagePath" `
    -d "MsiVersion=$msiVersion" -pdbtype none -out $msi

  $layout = (New-Item -ItemType Directory (Join-Path $work layout)).FullName
  Copy-Item -Path "$stagePath\*" -Destination $layout -Recurse
  # The "todomark" alias in the manifest must name an .exe: the console twin takes that name inside the package.
  Rename-Item -LiteralPath (Join-Path $layout 'Todomark.com') -NewName 'TodomarkCli.exe'

  # One picture per size Windows asks for, so the Start menu, the taskbar and the file icons stay sharp on dense
  # screens. "unplated" is the icon drawn alone, without the coloured square Windows otherwise puts behind it.
  # Nothing is larger than the 256-pixel source.
  $assets = (New-Item -ItemType Directory (Join-Path $layout Assets)).FullName
  Add-Type -AssemblyName System.Drawing.Common
  $logo = [Drawing.Image]::FromFile((Join-Path $PSScriptRoot '..\editor\src\Devolutions.Todomark.Desktop\Assets\logo-256.png'))
  function Save-Logo([string] $Name, [int] $Size) {
    $bitmap = [Drawing.Bitmap]::new($Size, $Size, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    try {
      $graphics = [Drawing.Graphics]::FromImage($bitmap)
      try {
        $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $graphics.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.CompositingQuality = [Drawing.Drawing2D.CompositingQuality]::HighQuality
        $graphics.DrawImage($logo, 0, 0, $Size, $Size)
      } finally { $graphics.Dispose() }
      $bitmap.Save((Join-Path $assets "$Name.png"), [Drawing.Imaging.ImageFormat]::Png)
    } finally { $bitmap.Dispose() }
  }
  try {
    foreach ($scale in 100, 125, 150, 200, 400) {
      Save-Logo "Square44x44Logo.scale-$scale" ([int] [Math]::Round(44 * $scale / 100))
      Save-Logo "StoreLogo.scale-$scale" ([int] [Math]::Round(50 * $scale / 100))
    }
    foreach ($scale in 100, 125, 150) {
      Save-Logo "Square150x150Logo.scale-$scale" ([int] [Math]::Round(150 * $scale / 100))
    }
    foreach ($size in 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256) {
      Save-Logo "Square44x44Logo.targetsize-$size" $size
      Save-Logo "Square44x44Logo.targetsize-${size}_altform-unplated" $size
      Save-Logo "Square44x44Logo.targetsize-${size}_altform-lightunplated" $size
    }
  } finally { $logo.Dispose() }

  [xml] $manifest = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'AppxManifest.xml')
  $identity = $manifest.Package.Identity
  $identity.SetAttribute('Version', $packageVersion)
  $identity.SetAttribute('ProcessorArchitecture', $arch)
  $identity.SetAttribute('Publisher', $publisher)
  $manifest.Save((Join-Path $layout 'AppxManifest.xml'))

  $feed = ConvertTo-AppInstallerFeed -Name $identity.Name -Publisher $publisher
  [IO.File]::WriteAllBytes((Join-Path $layout 'Update.appinstaller'), $feed)
  [IO.File]::WriteAllBytes((Join-Path $outputPath $feedName), $feed)

  # The index that tells Windows which picture fits which size and theme.
  $priConfig = Join-Path $work 'priconfig.xml'
  & "$($sdk.FullName)\x64\makepri.exe" createconfig /cf $priConfig /dq en-US /o
  # Without this the index is split into one file per scale and language, which only a Store bundle can carry.
  [xml] $pri = Get-Content -Raw -LiteralPath $priConfig
  foreach ($split in @($pri.resources.SelectNodes('packaging'))) { $null = $pri.resources.RemoveChild($split) }
  $pri.Save($priConfig)
  & "$($sdk.FullName)\x64\makepri.exe" new /pr $layout /cf $priConfig /mn (Join-Path $layout 'AppxManifest.xml') `
    /of (Join-Path $layout 'resources.pri') /o

  $msix = Join-Path $outputPath "$stem.msix"
  & "$($sdk.FullName)\x64\makeappx.exe" pack /d $layout /p $msix /o

  # The embedded feed tells Windows where to look for updates, so it must be the published one.
  Add-Type -AssemblyName System.IO.Compression.FileSystem
  $archive = [IO.Compression.ZipFile]::OpenRead($msix)
  try {
    $entry = $archive.GetEntry('Update.appinstaller')
    if (-not $entry) { throw 'The MSIX does not contain Update.appinstaller.' }
    $reader = [IO.MemoryStream]::new()
    try {
      $source = $entry.Open()
      try { $source.CopyTo($reader) } finally { $source.Dispose() }
      if (-not [Linq.Enumerable]::SequenceEqual([byte[]] $reader.ToArray(), [byte[]] $feed)) {
        throw 'The App Installer feed embedded in the MSIX differs from the published feed.'
      }
    } finally { $reader.Dispose() }
  } finally { $archive.Dispose() }
} finally {
  Remove-Item -LiteralPath $work -Recurse -Force
}
