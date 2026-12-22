#!/usr/bin/env pwsh
<#
.SYNOPSIS
Plans, starts and approves runs of Todomark's "Release iOS" and "Release Android" workflows on GitHub.

.DESCRIPTION
Without -Go it only reads: it works out the version, build number and version code from the names of the earlier
runs and prints what it would start, and on which commit. With -Go -Commit <that commit> it starts the runs, and
refuses if the branch has moved since. With -Approve too, it approves the environment gate of the runs it has just
started. -ApproveRun approves a run started earlier.

It approves a run only when the signed-in GitHub user started it, by hand, from one of the two release workflows.

.EXAMPLE
./release.ps1 -Platform both                         # plan only: both apps, with upload
./release.ps1 -Platform ios -Go -Commit f811a2c -Approve     # start what the plan showed, and approve it
./release.ps1 -Platform android -Version 2027.1.1 -Go -Commit f811a2c
./release.ps1 -Platform both -NoUpload -Go -Commit f811a2c   # build only, nothing reaches a store
./release.ps1 -ApproveRun 1234567890                # a run started earlier, by its number
#>
[CmdletBinding()]
param(
    [ValidateSet('ios', 'android', 'both')][string] $Platform,
    # 2027.1.0, or 2027.1.0.3 where the fourth part is the build number.
    [string] $Version,
    # The iOS build number, and the fourth part of the Android version.
    [int] $Build,
    # Android only. Default: one above the highest in the earlier runs.
    [long] $VersionCode,
    # A run uploads to TestFlight / the Google Play internal track, on iOS and Android alike. This makes it build only.
    [switch] $NoUpload,
    [ValidateSet('completed', 'draft')][string] $ReleaseStatus = 'completed',
    [string] $Ref = 'master',
    # With -Go: the commit the plan showed (at least its first 7 characters). Nothing starts if the branch has moved.
    [string] $Commit,
    [string] $Repo = 'Devolutions/todomark',
    [switch] $Go,
    [switch] $Approve,
    [long[]] $ApproveRun
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
# One plain line per failure, instead of PowerShell's error frame.
trap { "ERROR    $($_.Exception.Message)"; exit 1 }

$workflows = @{
    ios     = @{ File = 'release-ios.yml'; Environment = 'build-ios'; Name = 'iOS' }
    android = @{ File = 'release-android.yml'; Environment = 'build-android'; Name = 'Android' }
}
# 2027.1.0 went to Google Play as 270100000 before codes were counted in run names (see release-android.yml).
$versionCodeFloor = 270100000

function Invoke-Gh {
    $output = & gh @args 2>&1
    if ($LASTEXITCODE -ne 0) { throw "gh $($args -join ' ') failed:`n$($output -join "`n")" }
    $output | ForEach-Object { "$_" }
}

function Get-Runs([string] $file) {
    $lines = Invoke-Gh api --paginate "repos/$Repo/actions/workflows/$file/runs?per_page=100" `
        --jq '.workflow_runs[] | [.id, .status, .display_title] | @tsv'
    foreach ($line in $lines) {
        $id, $status, $title = $line -split "`t", 3
        [pscustomobject]@{ Id = [long] $id; Status = $status; Title = $title }
    }
}

function Get-Run([long] $id) {
    (Invoke-Gh api "repos/$Repo/actions/runs/$id") -join "`n" | ConvertFrom-Json
}

# Approves the environment gate of one run, after checking that the run is the user's own release run.
function Approve-Run([long] $id, [string] $expectedTitle, [string] $expectedSha) {
    $run = Get-Run $id
    # A run shows the workflow's plain name for a few seconds before its own ("Release iOS [2027.1.0 (3)]").
    for ($try = 0; $expectedTitle -and $run.display_title -ne $expectedTitle -and $try -lt 15; $try++) {
        Start-Sleep -Seconds 2
        $run = Get-Run $id
    }
    $workflow = $workflows.Values | Where-Object { $run.path -eq ".github/workflows/$($_.File)" }
    $refused = @()
    if (-not $workflow) { $refused += "it is a run of $($run.path), not of a mobile release workflow" }
    if ($run.event -ne 'workflow_dispatch') { $refused += "it was started by '$($run.event)', not by hand" }
    if ($run.actor.login -ne $me -or $run.triggering_actor.login -ne $me) {
        $refused += "it was started by $($run.triggering_actor.login), not by $me"
    }
    if ($expectedTitle -and $run.display_title -ne $expectedTitle) {
        $refused += "its name is '$($run.display_title)', not '$expectedTitle'"
    }
    if ($expectedSha -and $run.head_sha -ne $expectedSha) {
        $refused += "it builds commit $($run.head_sha), not $expectedSha as planned"
    }
    if ($refused) {
        "NOT APPROVED  $($run.html_url)"
        $refused | ForEach-Object { "              $_" }
        return
    }

    # The gate appears a few seconds after the run starts.
    $pending = @()
    foreach ($try in 1..30) {
        $pending = @((Invoke-Gh api "repos/$Repo/actions/runs/$id/pending_deployments") -join "`n" | ConvertFrom-Json)
        if ($pending) { break }
        # Only a finished run has no gate to come: a run can show as in progress before its gate appears.
        if ((Get-Run $id).status -eq 'completed') { break }
        Start-Sleep -Seconds 3
    }
    if (-not $pending) {
        "NOT APPROVED  $($run.html_url)"
        "              nothing is waiting for approval (the run is '$((Get-Run $id).status)')"
        return
    }
    foreach ($gate in $pending) {
        $environment = $gate.environment.name
        if ($environment -ne $workflow.Environment) {
            "NOT APPROVED  $($run.html_url)"
            "              it waits on environment '$environment', and this script approves only '$($workflow.Environment)'"
            continue
        }
        if (-not $gate.current_user_can_approve) {
            "NOT APPROVED  $($run.html_url)"
            "              $me is not allowed to approve '$environment': another reviewer has to"
            continue
        }
        Invoke-Gh api -X POST "repos/$Repo/actions/runs/$id/pending_deployments" `
            -F "environment_ids[]=$($gate.environment.id)" -f state=approved `
            -f 'comment=Approved by the person who started this run, from the todomark-mobile-release skill.' | Out-Null
        "APPROVED      $($run.display_title)  ($environment)"
        "              $($run.html_url)"
    }
}

$me = (Invoke-Gh api user --jq .login) | Select-Object -First 1

# ---- Approve runs started earlier ------------------------------------------------------------------------------
if ($ApproveRun) {
    if ($Platform -or $Go) { throw 'Use -ApproveRun on its own.' }
    foreach ($id in $ApproveRun) { Approve-Run $id }
    return
}

if (-not $Platform) { throw 'Say which app: -Platform ios, android or both.' }
if ($Approve -and -not $Go) { throw '-Approve goes with -Go: it approves the runs this call starts. For an earlier run use -ApproveRun <id>.' }
$targets = if ($Platform -eq 'both') { 'ios', 'android' } else { , $Platform }

# ---- What the user asked for -----------------------------------------------------------------------------------
$askedVersion = $null
$askedBuild = if ($PSBoundParameters.ContainsKey('Build')) { $Build } else { $null }
if ($Version) {
    if ($Version -cnotmatch '\A(0|[1-9][0-9]{0,4})(\.(0|[1-9][0-9]{0,4})){2,3}\z') {
        throw "'$Version' is not a version: use 2027.1.0, or 2027.1.0.3 to give the build number too. No 'v', no leading zeros."
    }
    $parts = $Version -split '\.'
    if ($parts | Where-Object { [int] $_ -gt 65534 }) { throw 'Each part of the version goes from 0 through 65534.' }
    $askedVersion = $parts[0..2] -join '.'
    if ($parts.Count -eq 4) {
        if ($null -ne $askedBuild -and $askedBuild -ne [int] $parts[3]) {
            throw "The version says build $($parts[3]) and -Build says $askedBuild."
        }
        $askedBuild = [int] $parts[3]
    }
}
if ($null -ne $askedBuild -and ($askedBuild -lt 1 -or $askedBuild -gt 65534)) { throw 'The build number goes from 1 through 65534.' }

# ---- What the earlier runs used --------------------------------------------------------------------------------
$history = @{}
foreach ($target in $targets) {
    $runs = @(Get-Runs $workflows[$target].File)
    $entries = foreach ($run in $runs) {
        if ($target -eq 'ios' -and $run.Title -match '\ARelease iOS \[(\d+\.\d+\.\d+) \((\d+)\)\]\z') {
            [pscustomobject]@{ Version = [version] $Matches[1]; Build = [long] $Matches[2]; Code = 0L }
        }
        elseif ($target -eq 'android' -and $run.Title -match '\ARelease Android \[(\d+\.\d+\.\d+)(?:\.(\d+))?\](?:\[(\d+)\])?\z') {
            $code = if ($Matches[3]) { [long] $Matches[3] } else { 0L }
            $build = if ($Matches[2]) { [long] $Matches[2] } else { 0L }
            [pscustomobject]@{ Version = [version] $Matches[1]; Build = $build; Code = $code }
        }
    }
    # release-android.yml counts the code at the end of every run's name, whatever stands before it (a run started
    # by hand as "[v2027.1.0.5][270100005]" included), so the same rule is used here.
    $codes = foreach ($run in $runs) {
        if ($target -eq 'android' -and $run.Title -match '\]\[(\d+)\]\s*\z') { [long] $Matches[1] }
    }
    $history[$target] = @{
        Ids     = @($runs.Id)
        Active  = @($runs | Where-Object Status -ne 'completed')
        Entries = @($entries)
        Codes   = @($codes)
    }
}

$allEntries = @($targets | ForEach-Object { $history[$_].Entries })
if ($askedVersion) { $releaseVersion = [version] $askedVersion }
elseif ($allEntries) { $releaseVersion = ($allEntries.Version | Sort-Object -Descending)[0] }
else { throw 'No earlier run to take the version from: give one with -Version.' }

$next = @{}
foreach ($target in $targets) {
    $same = @($history[$target].Entries | Where-Object Version -eq $releaseVersion)
    $next[$target] = if ($same) { ($same.Build | Measure-Object -Maximum).Maximum + 1 } else { 1 }
}
# Both apps of one release carry the same build number: the higher of the two next ones.
$releaseBuild = if ($null -ne $askedBuild) { $askedBuild } else { ($next.Values | Measure-Object -Maximum).Maximum }
if ($releaseBuild -gt 65534) { throw "Build $releaseBuild is over 65534, the most a version part can be." }

# ---- The plan --------------------------------------------------------------------------------------------------
try {
    $head = (Invoke-Gh api "repos/$Repo/commits/$Ref" --jq '[.sha, (.commit.message | split("\n")[0])] | @tsv') -split "`t", 2
}
catch { throw "GitHub has no branch, tag or commit '$Ref' in $Repo." }
$sha = $head[0]
$Publish = -not $NoUpload
$publishText = if ($Publish) { 'true' } else { 'false' }
$plan = @()
$warnings = @()
$errors = @()

foreach ($target in $targets) {
    $entries = $history[$target].Entries
    $same = @($entries | Where-Object Version -eq $releaseVersion)
    $latest = $entries | Sort-Object Version, Build -Descending | Select-Object -First 1
    if ($target -eq 'ios') {
        $title = "Release iOS [$releaseVersion ($releaseBuild)]"
        $fields = @("version=$releaseVersion", "build=$releaseBuild", "publish=$publishText")
        $last = if ($latest) { "$($latest.Version) ($($latest.Build))" } else { 'none' }
        $where = if ($Publish) { 'build and upload to TestFlight' } else { 'build only, no upload' }
    }
    else {
        $highest = [Math]::Max($versionCodeFloor, [long] (($history[$target].Codes | Measure-Object -Maximum).Maximum))
        $code = if ($PSBoundParameters.ContainsKey('VersionCode')) { $VersionCode } else { $highest + 1 }
        if ($code -le $highest) { $errors += "Android: version code $code is taken, the highest so far is $highest. The workflow refuses it; use $($highest + 1)." }
        if ($code -gt 2100000000) { $errors += "Android: version code $code is over 2100000000, the largest Google Play takes." }
        $title = "Release Android [$releaseVersion.$releaseBuild][$code]"
        $fields = @("version=$releaseVersion.$releaseBuild", "version_code=$code", "publish=$publishText", "release_status=$ReleaseStatus")
        $last = if ($latest) { "$($latest.Version).$($latest.Build), code $highest" } else { "none, code $highest" }
        $where = if ($Publish) { "build and upload to the Google Play internal track ($ReleaseStatus)" } else { 'build only, no upload (the version code is used up all the same)' }
    }
    if ($target -eq 'ios') {
        $top = ($same.Build | Measure-Object -Maximum).Maximum
        if ($same -and $releaseBuild -le $top) {
            $warnings += "iOS: an earlier run has build $top of $releaseVersion. TestFlight takes only a build number higher than those it has for a version, so an upload of build $releaseBuild fails if that run uploaded."
        }
    }
    elseif ($same | Where-Object Build -eq $releaseBuild) {
        $warnings += "Android: an earlier run is already named $releaseVersion.$releaseBuild. Google Play only checks the version code, but testers would see two builds with one name."
    }
    if ($latest -and $releaseVersion -lt $latest.Version) {
        $warnings += "$($workflows[$target].Name): $releaseVersion is lower than the last version, $($latest.Version)."
    }
    if ($history[$target].Active) {
        $warnings += "$($workflows[$target].Name): $($history[$target].Active.Count) run(s) of this workflow are not finished ($(($history[$target].Active.Title) -join '; ')). A new run waits behind them."
    }
    $plan += [pscustomobject]@{ Target = $target; Title = $title; Fields = $fields; Last = $last; Where = $where }
}
if ($Ref -ne 'master') { $warnings += "This builds '$Ref', not master." }

"Repository  $Repo"
"Commit      $Ref @ $($sha.Substring(0, 7))  $($head[1])"
"Started as  $me"
''
foreach ($item in $plan) {
    "$($item.Title)"
    "    $($item.Where)"
    "    last run: $($item.Last)"
}
if ($warnings) { ''; $warnings | ForEach-Object { "WARNING  $_" } }
if ($errors) { ''; $errors | ForEach-Object { "ERROR    $_" }; 'Nothing was started.'; exit 1 }

if (-not $Go) {
    ''
    "Nothing was started: this is the plan. Add -Go -Commit $($sha.Substring(0, 7)) to start it."
    return
}

# What starts has to be what the plan showed: the caller repeats the plan's commit, and a branch that has moved
# since stops here. (GitHub starts a run on a branch, not on a commit, so the approval checks the commit again.)
if ($Commit -notmatch '\A[0-9a-fA-F]{7,40}\z') {
    throw "Nothing was started. -Go needs the commit of the plan: run without -Go first, then add -Commit $($sha.Substring(0, 7))."
}
if (-not $sha.StartsWith($Commit, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Nothing was started. '$Ref' is now at $($sha.Substring(0, 7)), not at $Commit as planned. Look at the plan above and start again with its commit."
}

# ---- Start, then approve ---------------------------------------------------------------------------------------
''
$started = @()
foreach ($item in $plan) {
    $workflow = $workflows[$item.Target]
    $ghArgs = @('workflow', 'run', $workflow.File, '-R', $Repo, '--ref', $Ref)
    foreach ($field in $item.Fields) { $ghArgs += @('-f', $field) }
    $output = Invoke-Gh @ghArgs

    $id = 0L
    if (($output -join "`n") -match '/actions/runs/(\d+)') { $id = [long] $Matches[1] }
    # Only a run that gh itself reported is certain to be this one.
    $certain = [bool] $id
    # Older gh prints no link: find the new run of that name, started by this user, to show where it is. Another
    # session of the same user can start a run of the same name, so a run found this way is never approved here.
    for ($try = 0; -not $id -and $try -lt 20; $try++) {
        Start-Sleep -Seconds 3
        $found = Invoke-Gh api "repos/$Repo/actions/workflows/$($workflow.File)/runs?event=workflow_dispatch&actor=$me&per_page=20" `
            --jq '.workflow_runs[] | [.id, .display_title] | @tsv'
        foreach ($line in $found) {
            $candidate, $title = $line -split "`t", 2
            if ($title -eq $item.Title -and [long] $candidate -notin $history[$item.Target].Ids) { $id = [long] $candidate; break }
        }
    }
    if (-not $id) {
        "STARTED       $($item.Title), but its run was not found. Look at https://github.com/$Repo/actions/workflows/$($workflow.File)"
        continue
    }
    "STARTED       $($item.Title)"
    "              https://github.com/$Repo/actions/runs/$id"
    $started += [pscustomobject]@{ Id = $id; Title = $item.Title; Certain = $certain }
}

if ($Approve) {
    foreach ($run in $started) {
        if ($run.Certain) { Approve-Run $run.Id $run.Title $sha; continue }
        "NOT APPROVED  https://github.com/$Repo/actions/runs/$($run.Id)"
        '              this gh did not say which run it started, so the run above is a guess. Check it on GitHub,'
        "              then approve it with -ApproveRun $($run.Id), or update gh."
    }
}
else {
    ''
    'Each run now waits for a reviewer. To approve one: -ApproveRun <the number at the end of its link>.'
}
