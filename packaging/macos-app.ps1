#Requires -Version 7.3
param(
  [Parameter(Mandatory)] [string] $Stage,
  [Parameter(Mandatory)] [string] $App,
  [Parameter(Mandatory)] [string] $Version,
  [string] $Identity = '-'
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$bundleVersion = ($Version -split '\.')[0..2] -join '.'
$stagePath = (Resolve-Path -LiteralPath $Stage).Path
$signing = $Identity -ceq '-' ? @() : @('--timestamp', '--options', 'runtime')
$work = [IO.Directory]::CreateTempSubdirectory('todomark-').FullName
try {
  $iconset = Join-Path $work Todomark.iconset
  $null = New-Item -ItemType Directory "$App/Contents/MacOS", "$App/Contents/Resources", $iconset
  cp -R "$stagePath/." "$App/Contents/MacOS/"
  Move-Item -LiteralPath "$App/Contents/MacOS/LICENSE" -Destination "$App/Contents/Resources/LICENSE"
  (Get-Content -Raw -LiteralPath "$PSScriptRoot/Info.plist").Replace('@VERSION@', $bundleVersion) |
    Set-Content -NoNewline "$App/Contents/Info.plist"
  plutil -lint "$App/Contents/Info.plist"

  $logo = Join-Path $PSScriptRoot '../editor/src/Devolutions.Todomark.Desktop/Assets/logo-256.png'
  foreach ($size in 16, 32, 128) {
    sips -z $size $size $logo --out "$iconset/icon_${size}x${size}.png" | Out-Null
    $double = $size * 2
    sips -z $double $double $logo --out "$iconset/icon_${size}x${size}@2x.png" | Out-Null
  }
  Copy-Item -LiteralPath $logo -Destination "$iconset/icon_256x256.png"
  iconutil -c icns $iconset -o "$App/Contents/Resources/Todomark.icns"
  foreach ($library in Get-ChildItem "$App/Contents/MacOS" -File -Filter '*.dylib') {
    codesign --force --sign $Identity @signing $library.FullName
  }
  codesign --force --sign $Identity @signing $App
  codesign --verify --deep --strict $App
} finally {
  Remove-Item -LiteralPath $work -Recurse -Force
}
