#Requires -Version 7.3
param(
  [Parameter(Mandatory)] [string] $Stage,
  [Parameter(Mandatory)] [string] $OutputDirectory,
  [Parameter(Mandatory)] [string] $Version,
  [Parameter(Mandatory)] [ValidateSet('linux-x64', 'linux-arm64')] [string] $Rid
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$name = "Devolutions.Todomark-$Version-$Rid"
$debArch, $rpmArch = if ($Rid -eq 'linux-x64') { 'amd64', 'x86_64' } else { 'arm64', 'aarch64' }
$stagePath = (Resolve-Path -LiteralPath $Stage).Path
$outputPath = (New-Item -ItemType Directory -Force $OutputDirectory).FullName
$work = [IO.Directory]::CreateTempSubdirectory('todomark-').FullName
try {
  $root = Join-Path $work root
  $payload = Join-Path $root opt/todomark
  $null = New-Item -ItemType Directory $payload, "$root/usr/bin", "$root/DEBIAN"
  cp -R "$stagePath/." $payload
  chmod 644 "$payload/LICENSE"
  ln -s ../../opt/todomark/Todomark "$root/usr/bin/todomark"
  install -Dm644 "$PSScriptRoot/todomark.desktop" "$root/usr/share/applications/todomark.desktop"
  desktop-file-validate "$root/usr/share/applications/todomark.desktop"
  install -Dm644 "$PSScriptRoot/todomark.xml" "$root/usr/share/mime/packages/todomark.xml"
  $logo = Join-Path $PSScriptRoot '../editor/src/Devolutions.Todomark.Desktop/Assets/logo-256.png'
  install -Dm644 $logo "$root/usr/share/icons/hicolor/256x256/apps/todomark.png"
  tar -czf "$outputPath/$name.tar.gz" -C "$root/opt" todomark

  @"
Package: todomark
Version: $Version
Architecture: $debArch
Maintainer: Devolutions inc.
Section: utils
Priority: optional
Depends: libc6 (>= 2.35), libicu70 | libicu72 | libicu74 | libicu76 | libicu77 | libicu78, libssl3 | libssl3t64, libx11-6, libice6, libsm6, libfontconfig1, libgl1
Description: A desktop editor and command line for plain-text to-do lists
"@ | Set-Content "$root/DEBIAN/control"
  dpkg-deb --root-owner-group --build $root "$outputPath/$name.deb"

  rpmbuild -bb "$PSScriptRoot/todomark.spec" --target $rpmArch `
    --define "_topdir $work/rpm" --define "app_version $Version" --define "payload $root"
  Copy-Item -LiteralPath "$work/rpm/RPMS/$rpmArch/todomark-$Version-1.$rpmArch.rpm" -Destination "$outputPath/$name.rpm"
} finally {
  Remove-Item -LiteralPath $work -Recurse -Force
}
