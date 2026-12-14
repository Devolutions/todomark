#Requires -Version 7.3
param(
  [Parameter(Mandatory)] [string] $Stage,
  [Parameter(Mandatory)] [string] $OutputDirectory,
  [Parameter(Mandatory)] [string] $Version,
  [Parameter(Mandatory)] [ValidateSet('osx-x64', 'osx-arm64')] [string] $Rid
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$name = "Devolutions.Todomark-$Version-$Rid"
$bundleVersion = ($Version -split '\.')[0..2] -join '.'
$stagePath = (Resolve-Path -LiteralPath $Stage).Path
$outputPath = (New-Item -ItemType Directory -Force $OutputDirectory).FullName
$work = [IO.Directory]::CreateTempSubdirectory('todomark-').FullName
try {
  $image = Join-Path $work image
  $app = Join-Path $image Todomark.app
  $iconset = Join-Path $work Todomark.iconset
  $null = New-Item -ItemType Directory "$app/Contents/MacOS", "$app/Contents/Resources", $iconset
  cp -R "$stagePath/." "$app/Contents/MacOS/"
  Move-Item -LiteralPath "$app/Contents/MacOS/LICENSE" -Destination "$app/Contents/Resources/LICENSE"
  (Get-Content -Raw -LiteralPath "$PSScriptRoot/Info.plist").Replace('@VERSION@', $bundleVersion) |
    Set-Content -NoNewline "$app/Contents/Info.plist"
  plutil -lint "$app/Contents/Info.plist"

  $logo = Join-Path $PSScriptRoot '../editor/src/Devolutions.Todomark.Desktop/Assets/logo-256.png'
  foreach ($size in 16, 32, 128) {
    sips -z $size $size $logo --out "$iconset/icon_${size}x${size}.png" | Out-Null
    $double = $size * 2
    sips -z $double $double $logo --out "$iconset/icon_${size}x${size}@2x.png" | Out-Null
  }
  Copy-Item -LiteralPath $logo -Destination "$iconset/icon_256x256.png"
  iconutil -c icns $iconset -o "$app/Contents/Resources/Todomark.icns"
  foreach ($library in Get-ChildItem "$app/Contents/MacOS" -File -Filter '*.dylib') {
    codesign --force --sign - $library.FullName
  }
  codesign --force --sign - $app
  codesign --verify --deep --strict $app
  tar -czf "$outputPath/$name.tar.gz" -C $image Todomark.app
  ln -s /Applications "$image/Applications"
  hdiutil create -volname Todomark -srcfolder $image -format UDZO "$outputPath/$name.dmg"
  hdiutil verify "$outputPath/$name.dmg"
} finally {
  Remove-Item -LiteralPath $work -Recurse -Force
}
