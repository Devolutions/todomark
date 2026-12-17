#Requires -Version 7.3
param(
  [Parameter(Mandatory)] [string] $App,
  [Parameter(Mandatory)] [string] $OutputDirectory,
  [Parameter(Mandatory)] [string] $Version,
  [Parameter(Mandatory)] [ValidateSet('osx-x64', 'osx-arm64')] [string] $Rid,
  [string] $Identity = '-'
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$name = "Devolutions.Todomark-$Version-$Rid"
$appPath = (Resolve-Path -LiteralPath $App).Path
$outputPath = (New-Item -ItemType Directory -Force $OutputDirectory).FullName
$work = [IO.Directory]::CreateTempSubdirectory('todomark-').FullName
try {
  $image = Join-Path $work image
  ditto $appPath "$image/Todomark.app"
  tar -czf "$outputPath/$name.tar.gz" -C $image Todomark.app
  ln -s /Applications "$image/Applications"
  hdiutil create -volname Todomark -srcfolder $image -format UDZO "$outputPath/$name.dmg"
  if ($Identity -cne '-') {
    codesign --force --sign $Identity --timestamp "$outputPath/$name.dmg"
  }
  hdiutil verify "$outputPath/$name.dmg"
} finally {
  Remove-Item -LiteralPath $work -Recurse -Force
}
