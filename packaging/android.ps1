#Requires -Version 7.3
# Builds the Android app (one APK for arm64 phones and x64 emulators and Chromebooks) and checks what it built.
# Needs the .NET Android workload (dotnet workload install android), a JDK 17 and the Android SDK.
#
# Signing: with -Keystore, the APK is signed with that key. Its store password and key password come from the
# environment (ANDROID_KEYSTORE_PASSWORD, ANDROID_KEY_PASSWORD, which defaults to the store password), never from the
# command line. Without -Keystore, the build signs with the machine's debug key: fine to try, but Android installs an
# update only over an app signed with the same key, so releases must always use the release key (-RequireSigned).
param(
  [Parameter(Mandatory)] [string] $OutputDirectory,
  [Parameter(Mandatory)] [string] $Version,
  [string] $Keystore,
  [string] $KeyAlias = 'todomark',
  [switch] $RequireSigned
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$parsed = [version] $Version
if ($parsed.Revision -gt 0) { throw "The Android package needs a version of three parts, got '$Version'." }
# The versionCode (see the project) is (year - 2000) * 10000000 + minor * 100000 + patch, below Android's 2100000000.
if ($parsed.Major -lt 2000 -or $parsed.Major -gt 2209 -or $parsed.Minor -gt 99 -or $parsed.Build -gt 99999) {
  throw 'The Android versionCode needs a year from 2000 through 2209, a minor version below 100 and a patch below 100000.'
}
$patch = [Math]::Max($parsed.Build, 0)
$versionCode = ($parsed.Major - 2000) * 10000000 + $parsed.Minor * 100000 + $patch
$binaryVersion = "$($parsed.Major).$($parsed.Minor).$patch.0"

if ($RequireSigned -and -not $Keystore) { throw 'A release needs the release keystore: pass -Keystore.' }
$signing = @()
if ($Keystore) {
  $keystorePath = (Resolve-Path -LiteralPath $Keystore).Path
  if (-not $env:ANDROID_KEYSTORE_PASSWORD) { throw 'Set ANDROID_KEYSTORE_PASSWORD to the keystore password.' }
  if (-not $env:ANDROID_KEY_PASSWORD) { $env:ANDROID_KEY_PASSWORD = $env:ANDROID_KEYSTORE_PASSWORD }
  # "env:" makes the build read the passwords from the environment, so they appear in no command line or log.
  $signing = @(
    '-p:AndroidKeyStore=true'
    "-p:AndroidSigningKeyStore=$keystorePath"
    "-p:AndroidSigningKeyAlias=$KeyAlias"
    '-p:AndroidSigningStorePass=env:ANDROID_KEYSTORE_PASSWORD'
    '-p:AndroidSigningKeyPass=env:ANDROID_KEY_PASSWORD'
  )
}

# The Android SDK (ANDROID_HOME, or where Android Studio puts it) and its newest build tools, to build and check the APK.
$sdk = @($env:ANDROID_HOME, $env:ANDROID_SDK_ROOT, ($env:LOCALAPPDATA ? (Join-Path $env:LOCALAPPDATA 'Android/Sdk') : $null)) |
  Where-Object { $_ -and (Test-Path -LiteralPath (Join-Path $_ build-tools)) } | Select-Object -First 1
if (-not $sdk) { throw 'Set ANDROID_HOME to the Android SDK.' }
$sdkArgs = @("-p:AndroidSdkDirectory=$sdk")
if ($env:JAVA_HOME) { $sdkArgs += "-p:JavaSdkDirectory=$env:JAVA_HOME" }

$project = Join-Path $PSScriptRoot '../editor/src/Devolutions.Todomark.Android/Devolutions.Todomark.Android.csproj'
$outputPath = (New-Item -ItemType Directory -Force $OutputDirectory).FullName
$name = "Devolutions.Todomark-$Version-android.apk"
$work = [IO.Directory]::CreateTempSubdirectory('todomark-').FullName
try {
  dotnet publish $project -c Release -f net10.0-android -o $work `
    "-p:Version=$Version" "-p:AssemblyVersion=$binaryVersion" "-p:FileVersion=$binaryVersion" `
    "-p:InformationalVersion=$Version" @sdkArgs @signing
  $apk = Join-Path $work 'net.devolutions.todomark-Signed.apk'
  if (-not (Test-Path -LiteralPath $apk -PathType Leaf)) { throw "The build made no signed APK in $work." }
  Copy-Item -LiteralPath $apk -Destination (Join-Path $outputPath $name)
} finally {
  Remove-Item -LiteralPath $work -Recurse -Force
}

# Check the package with the SDK's own tools: its identity and version, and that it is signed with the key asked for.
$tools = Get-ChildItem (Join-Path $sdk build-tools) -Directory |
  Where-Object { $_.Name -match '^\d+(\.\d+)*$' } | Sort-Object { [version] $_.Name } -Descending | Select-Object -First 1
$suffix = $IsWindows ? '.bat' : ''
$aapt = Join-Path $tools.FullName ($IsWindows ? 'aapt2.exe' : 'aapt2')
$apksigner = Join-Path $tools.FullName "apksigner$suffix"

$packaged = Join-Path $outputPath $name
$badging = & $aapt dump badging $packaged | Out-String
$expected = "package: name='net.devolutions.todomark' versionCode='$versionCode' versionName='$Version'"
if (-not $badging.Contains($expected)) {
  throw "The APK does not say $expected`n$(($badging -split "`n")[0])"
}
foreach ($abi in 'arm64-v8a', 'x86_64') {
  if ($badging -notmatch "native-code:.*'$abi'") { throw "The APK has no $abi code." }
}
$certificates = & $apksigner verify --print-certs $packaged | Out-String
if ($Keystore) {
  $keytool = $env:JAVA_HOME ? (Join-Path $env:JAVA_HOME "bin/keytool$($IsWindows ? '.exe' : '')") : 'keytool'
  $listing = & $keytool -list -v -keystore $keystorePath -alias $KeyAlias -storepass:env ANDROID_KEYSTORE_PASSWORD | Out-String
  $sha256 = [regex]::Match($listing, 'SHA256:\s*([0-9A-F:]+)').Groups[1].Value.Replace(':', '').ToLowerInvariant()
  if (-not $sha256 -or -not $certificates.Contains("SHA-256 digest: $sha256")) {
    throw "The APK is not signed with $KeyAlias from the keystore:`n$certificates"
  }
} else {
  Write-Warning 'Signed with this machine''s debug key: install it to try it, but do not publish it.'
}
Write-Host "$name`: versionCode $versionCode`n$(($certificates -split "`n" | Select-String 'certificate DN') -join "`n")"
