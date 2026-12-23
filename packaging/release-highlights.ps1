#!/usr/bin/env pwsh
# Writes the hand-written part of a GitHub release: RELEASE_NOTES.md without the highlights an earlier release already
# carried. The file is meant to be emptied after each release; when that is forgotten, nothing is announced twice.
# A highlight is one line, "- **Title**: words", known by its title: rewording one does not make it new.
param(
    [Parameter(Mandatory)] [string] $Path,
    # The text of the earlier releases, together; empty for a first release. Several and not only the last one: a release
    # this script cleaned no longer lists what it left out, and the one after would announce it again.
    [AllowEmptyString()] [AllowNull()] [string] $Previous,
    [Parameter(Mandatory)] [string] $OutFile
)

$ErrorActionPreference = 'Stop'
$title = '^\s*-\s+\*\*(.+?)\*\*'

$published = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($line in ($Previous -split '\r?\n')) {
    if ($line -match $title) {
        [void]$published.Add($Matches[1])
    }
}

# The comment at the top is for whoever edits the file, not for readers of the release.
$text = [regex]::Replace((Get-Content -LiteralPath $Path -Raw) ?? '', '(?s)<!--.*?-->', '')
$dropped = @()
$kept = @(foreach ($line in ($text -split '\r?\n')) {
    if ($line -match $title -and $published.Contains($Matches[1])) {
        $dropped += $Matches[1]
        continue
    }

    $line
})

foreach ($name in $dropped) {
    Write-Host "Already in an earlier release, left out: $name"
}

# A heading with nothing under it is not worth publishing.
$result = ($kept -join "`n").Trim()
if (-not ($kept | Where-Object { $_.Trim() -and $_ -notmatch '^\s*#' })) {
    $result = ''
}

Set-Content -LiteralPath $OutFile -Value $result -Encoding utf8NoBOM -NoNewline
