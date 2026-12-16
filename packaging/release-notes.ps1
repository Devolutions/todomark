# Writes the top of a GitHub release: the hand-written highlights, then a table of the downloads by platform, since
# GitHub lists the files only by name in alphabetical order.
param(
  [Parameter(Mandatory)] [string] $Version,
  [Parameter(Mandatory)] [string] $Repository,
  [string] $Highlights
)

$ErrorActionPreference = 'Stop'
$base = "https://github.com/$Repository/releases/download/v$Version"
function Get-FileLink([string] $Text, [string] $Rid, [string] $Extension) {
  "[$Text]($base/Devolutions.Todomark-$Version-$Rid$Extension)"
}

$lines = @()
if ($Highlights -and (Test-Path -LiteralPath $Highlights)) {
  $text = (Get-Content -LiteralPath $Highlights -Raw).Trim()
  if ($text) { $lines += $text, '' }
}

$lines += @(
  '## Downloads'
  ''
  '| Windows | x64 (most PCs) | ARM64 |'
  '|---|---|---|'
  "| **Installer with automatic updates** (recommended) | [App Installer]($base/Devolutions.Todomark-win-x64.appinstaller) | [App Installer]($base/Devolutions.Todomark-win-arm64.appinstaller) |"
  "| MSI installer, no administrator needed | $(Get-FileLink '.msi' 'win-x64' '.msi') | $(Get-FileLink '.msi' 'win-arm64' '.msi') |"
  "| Portable, unzip and run | $(Get-FileLink '.zip' 'win-x64' '.zip') | $(Get-FileLink '.zip' 'win-arm64' '.zip') |"
  "| MSIX package alone | $(Get-FileLink '.msix' 'win-x64' '.msix') | $(Get-FileLink '.msix' 'win-arm64' '.msix') |"
  ''
  '| macOS | Apple Silicon | Intel |'
  '|---|---|---|'
  "| **Disk image** (recommended) | $(Get-FileLink '.dmg' 'osx-arm64' '.dmg') | $(Get-FileLink '.dmg' 'osx-x64' '.dmg') |"
  "| Archive | $(Get-FileLink '.tar.gz' 'osx-arm64' '.tar.gz') | $(Get-FileLink '.tar.gz' 'osx-x64' '.tar.gz') |"
  ''
  '| Linux | x64 | ARM64 |'
  '|---|---|---|'
  "| Debian, Ubuntu | $(Get-FileLink '.deb' 'linux-x64' '.deb') | $(Get-FileLink '.deb' 'linux-arm64' '.deb') |"
  "| Fedora, RHEL, openSUSE | $(Get-FileLink '.rpm' 'linux-x64' '.rpm') | $(Get-FileLink '.rpm' 'linux-arm64' '.rpm') |"
  "| Portable archive | $(Get-FileLink '.tar.gz' 'linux-x64' '.tar.gz') | $(Get-FileLink '.tar.gz' 'linux-arm64' '.tar.gz') |"
  ''
  "Checksums: [SHA256SUMS.txt]($base/SHA256SUMS.txt). Install steps are in the [README](https://github.com/$Repository#installation)."
  ''
)
$lines -join "`n"
