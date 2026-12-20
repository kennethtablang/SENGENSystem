# Makes a new version of SEN-GEN: raises the number and dates the changelog. It commits nothing.
#
#   .\deploy\new-version.ps1 patch     fixes only                                  2.0.0 -> 2.0.1
#   .\deploy\new-version.ps1 minor     a new function in an existing part          2.0.1 -> 2.1.0
#   .\deploy\new-version.ps1 major     a new part, or an office works differently  2.1.0 -> 3.0.0
#
# The number lives in sengensystem.client\package.json. The server, the Help page, bug reports and
# the publish scripts all read it from there.

param(
    [Parameter(Mandatory = $true, Position = 0)]
    [ValidateSet('major', 'minor', 'patch')]
    [string]$Kind
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$client = Join-Path $root 'sengensystem.client'
$changelog = Join-Path $root 'CHANGELOG.md'
$utf8 = New-Object System.Text.UTF8Encoding $false   # no BOM; Windows PowerShell adds one otherwise

$current = ([IO.File]::ReadAllText((Join-Path $client 'package.json'), $utf8) | ConvertFrom-Json).version
if ($current -notmatch '^(\d+)\.(\d+)\.(\d+)$') { throw "package.json has an unexpected version: $current" }
$major, $minor, $patch = [int]$Matches[1], [int]$Matches[2], [int]$Matches[3]
switch ($Kind) {
    'major' { $new = "$($major + 1).0.0" }
    'minor' { $new = "$major.$($minor + 1).0" }
    'patch' { $new = "$major.$minor.$($patch + 1)" }
}

# A version without a word about what changed is a number nobody can use.
$text = [IO.File]::ReadAllText($changelog, $utf8)
$section = [regex]::Match($text, '(?ms)^## Unreleased[ \t]*\r?\n(.*?)(?=^## |\z)')
if (-not $section.Success) { throw 'CHANGELOG.md has no "## Unreleased" heading.' }
if ($section.Groups[1].Value -notmatch '(?m)^- ') {
    throw 'CHANGELOG.md has nothing under "Unreleased". Write what changed there first.'
}

Push-Location $client
try {
    npm version $new --no-git-tag-version | Out-Null    # package.json and package-lock.json together
    if ($LASTEXITCODE -ne 0) { throw 'npm could not change the version.' }
} finally { Pop-Location }

$eol = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }
$today = (Get-Date).ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
$heading = "## Unreleased$eol$eol## $new - $today$eol"
$start = $section.Index
$bodyAt = $section.Groups[1].Index
[IO.File]::WriteAllText($changelog, $text.Substring(0, $start) + $heading + $text.Substring($bodyAt), $utf8)

Write-Host ''
Write-Host "SEN-GEN $current -> $new" -ForegroundColor Green
Write-Host 'Read the new section of CHANGELOG.md, then:'
Write-Host "  git commit -am ""Release $new"""
Write-Host "  git tag -a v$new -m ""SEN-GEN $new"""
Write-Host '  git push --follow-tags'
