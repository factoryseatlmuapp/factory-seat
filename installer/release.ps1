# Ships a release: checks, VirusTotal, SHA256SUMS, notes, push, GitHub release, then downloads it back to verify.
#   powershell -File installer\release.ps1 -ReleaseDir <folder> [-Build] [-Publish]
#   powershell -File installer\release.ps1 -ReleaseDir <folder> -VerifyOnly
# The folder holds release-notes-<version>.md and highlights.json; SHA256SUMS.txt is written there.
# Notes may use {{SHA_WIN}}, {{VT_WIN}} and {{VT_LINUX}}, filled in from the scans.
# Without -Publish nothing leaves this PC: every check runs and the problems are listed.
# -Build builds Windows and Linux first. -VerifyOnly checks a published release against the local files.
param(
  [Parameter(Mandatory = $true)] [string]$ReleaseDir,
  [switch]$Build,
  [switch]$Publish,
  [switch]$VerifyOnly
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

$version = ([xml](Get-Content Directory.Build.props)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { throw 'No <Version> in Directory.Build.props' }
$tag = "v$version"
$prerelease = $version.Contains('-')
$ReleaseDir = (Resolve-Path $ReleaseDir).Path
$installer = Join-Path $root "publish\installer\FactorySeat-Setup-$version.exe"
$linux = Join-Path $root "publish\linux\FactorySeat-$version-linux-x64.tar.gz"
$notes = Join-Path $ReleaseDir "release-notes-$version.md"
$highlights = Join-Path $ReleaseDir 'highlights.json'
$sums = Join-Path $ReleaseDir 'SHA256SUMS.txt'
$utf8 = New-Object System.Text.UTF8Encoding $false
$script:problems = @()

function Stop-Release([string]$why) {
  Write-Host "STOPPED: $why" -ForegroundColor Red
  exit 1
}

# A dry run keeps going so one pass shows everything that's wrong; a real release stops at the first.
function Fail([string]$why) {
  if ($Publish -or $VerifyOnly) { Stop-Release $why }
  $script:problems += $why
  Write-Host "  FAIL $why" -ForegroundColor Red
}

function Pass([string]$what) { Write-Host "  ok   $what" -ForegroundColor Green }

# Git and gh write progress to stderr, which Windows PowerShell turns into errors under 'Stop'.
function Invoke-Tool([string]$exe, [string[]]$arguments) {
  $eap = $ErrorActionPreference
  $ErrorActionPreference = 'Continue'
  try { $out = & $exe @arguments 2>&1 | ForEach-Object { "$_" } } finally { $ErrorActionPreference = $eap }
  [pscustomobject]@{ Code = $LASTEXITCODE; Out = (@($out) -join "`n").Trim() }
}

function Get-Sha([string]$file) { (Get-FileHash $file -Algorithm SHA256).Hash.ToLowerInvariant() }

function Test-Published {
  Write-Host 'Published release'
  $view = Invoke-Tool gh @('release', 'view', $tag, '--json', 'assets', '--jq', '.assets[].name')
  if ($view.Code -ne 0) { Fail "No release $tag on GitHub: $($view.Out)"; return }
  $assets = $view.Out -split "`n" | ForEach-Object { $_.Trim() }
  foreach ($name in 'highlights.json', 'SHA256SUMS.txt') {
    if ($assets -contains $name) { Pass "$name attached" } else { Fail "$name isn't attached to $tag" }
  }

  $dir = Join-Path ([IO.Path]::GetTempPath()) "fs-release-check-$([guid]::NewGuid().ToString('N'))"
  New-Item -ItemType Directory $dir | Out-Null
  try {
    foreach ($file in @($installer, $linux) | Where-Object { Test-Path $_ }) {
      $name = Split-Path $file -Leaf
      $download = Invoke-Tool gh @('release', 'download', $tag, '-D', $dir, '-p', $name)
      if ($download.Code -ne 0) { Fail "Couldn't download $name from ${tag}: $($download.Out)"; continue }
      if ((Get-Sha (Join-Path $dir $name)) -eq (Get-Sha $file)) { Pass "$name on GitHub matches the local build" }
      else { Fail "$name on GitHub doesn't match the local build" }
    }
  } finally { Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue }

  if (-not $prerelease) {
    $latest = Invoke-Tool gh @('release', 'view', '--json', 'tagName', '--jq', '.tagName')
    if ($latest.Out -eq $tag) { Pass "$tag is the latest release" } else { Fail "The latest release is $($latest.Out), not $tag" }
  }
}

Write-Host "Factory Seat $version ($tag)$(if ($prerelease) { ', pre-release' })"

if ($VerifyOnly) {
  Test-Published
  Write-Host "Verified: $tag on GitHub matches this PC's build." -ForegroundColor Green
  exit 0
}

if ($Build) {
  & powershell -NoProfile -ExecutionPolicy Bypass -File installer\build.ps1 -NoScan
  if ($LASTEXITCODE -ne 0) { Stop-Release 'The Windows build failed.' }
  # Never alongside the Windows build: both publish the same projects and lock each other's files.
  & python installer\build-linux.py
  if ($LASTEXITCODE -ne 0) { Stop-Release 'The Linux build failed.' }
}

Write-Host 'Files'
if (-not (Test-Path $installer)) { Stop-Release "No installer at $installer. Build first, or pass -Build." }
Pass (Split-Path $installer -Leaf)
$hasLinux = Test-Path $linux
if ($hasLinux) { Pass (Split-Path $linux -Leaf) } else { Write-Host '  --   no Linux package: Windows only' -ForegroundColor Yellow }
if ((Get-Item $installer).LastWriteTime -lt (Get-Item Directory.Build.props).LastWriteTime) {
  Fail 'The installer is older than the version bump. Rebuild it (-Build).'
}

foreach ($file in $notes, $highlights) {
  if (Test-Path $file) { Pass (Split-Path $file -Leaf) } else { Stop-Release "Missing $file" }
}
try { $lines = Get-Content $highlights -Raw -Encoding UTF8 | ConvertFrom-Json } catch { Stop-Release "highlights.json isn't valid JSON: $($_.Exception.Message)" }
if (-not $lines.en) { Fail 'highlights.json has no "en" lines' }
foreach ($language in $lines.PSObject.Properties) {
  if (@($language.Value).Count -gt 3) { Fail "highlights.json: $($language.Name) has $(@($language.Value).Count) lines; the update card shows 3" }
}

Write-Host 'Git'
$status = Invoke-Tool git @('status', '--porcelain')
if ($status.Out) { Fail "Uncommitted changes:`n$($status.Out)" } else { Pass 'nothing uncommitted' }
$branch = (Invoke-Tool git @('rev-parse', '--abbrev-ref', 'HEAD')).Out
$upstream = Invoke-Tool git @('rev-parse', '--abbrev-ref', '--symbolic-full-name', '@{u}')
if ($upstream.Code -ne 0) { Fail "Branch $branch has no upstream to push to" }
else {
  # The repo is public, and a local timezone in a commit date gives away where the author is.
  $unpushed = (Invoke-Tool git @('log', '@{u}..HEAD', '--format=%h|%ad|%cd', '--date=iso')).Out -split "`n" | Where-Object { $_ }
  $local = $unpushed | Where-Object { $parts = $_ -split '\|'; -not ($parts[1].EndsWith('+0000') -and $parts[2].EndsWith('+0000')) }
  if ($local) { Fail "Commits not in UTC (rewrite them before pushing): $($local -join ', ')" }
  else { Pass "$(@($unpushed).Count) unpushed commit(s) on $branch, all UTC" }
}
$remoteTag = Invoke-Tool git @('ls-remote', '--tags', 'origin', "refs/tags/$tag")
if ($remoteTag.Out) { Fail "$tag is already on GitHub: this version was released. Bump the version." } else { Pass "$tag not released yet" }

Write-Host 'VirusTotal'
$vt = @{}
foreach ($file in @($installer) + @($(if ($hasLinux) { $linux }))) {
  $name = Split-Path $file -Leaf
  & powershell -NoProfile -ExecutionPolicy Bypass -File tools\vt-scan.ps1 -Path $file
  switch ($LASTEXITCODE) {
    0 { }
    1 { Stop-Release "VirusTotal flagged $name. Don't release it without asking: the engines are listed above." }
    default { Stop-Release "The VirusTotal scan of $name didn't finish. Run it again." }
  }
  $line = Get-Content "$file.vt.txt" -Raw -Encoding UTF8
  if ($line -notmatch '(\d+/\d+) \((\S+)\)') { Stop-Release "Can't read $file.vt.txt" }
  $vt[$file] = "[$($Matches[1])]($($Matches[2]))"
  Pass "$name $($Matches[1])"
}

Write-Host 'Notes and checksums'
$hashes = @{ $installer = (Get-Sha $installer) }
if ($hasLinux) { $hashes[$linux] = Get-Sha $linux }
$sumText = ($hashes.Keys | Sort-Object { $_ -ne $installer } | ForEach-Object { "$($hashes[$_])  $(Split-Path $_ -Leaf)" }) -join "`n"
[IO.File]::WriteAllText($sums, "$sumText`n", $utf8)
Pass 'SHA256SUMS.txt written'

$text = [IO.File]::ReadAllText($notes, $utf8)
$text = $text.Replace('{{SHA_WIN}}', $hashes[$installer]).Replace('{{VT_WIN}}', $vt[$installer])
if ($hasLinux) { $text = $text.Replace('{{VT_LINUX}}', $vt[$linux]) }
[IO.File]::WriteAllText($notes, $text, $utf8)
if ($text -match '\{\{\w+\}\}') { Fail "The notes still have a placeholder: $($Matches[0])" }
# A hash left over from the last release's notes would point people at the wrong file.
$stale = [regex]::Matches($text, '\b[0-9a-f]{64}\b') | ForEach-Object { $_.Value } | Where-Object { $hashes.Values -notcontains $_ } | Select-Object -Unique
if ($stale) { Fail "The notes have a hash that isn't this build's: $($stale -join ', ')" } else { Pass 'every hash in the notes is this build''s' }
if (-not $text.Contains("FactorySeat-Setup-$version.exe")) { Fail "The notes never name FactorySeat-Setup-$version.exe" } else { Pass 'notes name this version''s installer' }

# Betas stay on GitHub only, so only full releases go to OverTake.
$overtake = Join-Path $ReleaseDir "overtake-$version.txt"
$overtakeZip = Join-Path $ReleaseDir "FactorySeat-Setup-$version.zip"
if (-not $prerelease) {
  Write-Host 'OverTake'
  if (-not (Test-Path $overtake)) { Fail "Missing ${overtake}: the changelog for OverTake's update box" }
  elseif (-not ([IO.File]::ReadAllText($overtake, $utf8)).Trim()) { Fail "$(Split-Path $overtake -Leaf) is empty" }
  else { Pass (Split-Path $overtake -Leaf) }
}

if (-not $Publish) {
  if ($script:problems.Count) {
    Write-Host "Dry run: $($script:problems.Count) problem(s) to fix before -Publish." -ForegroundColor Red
    exit 1
  }
  Write-Host "Dry run: ready. Run again with -Publish to push $branch and publish $tag." -ForegroundColor Green
  exit 0
}

Write-Host 'Publishing'
$push = Invoke-Tool git @('push', 'origin', $branch)
if ($push.Code -ne 0) { Stop-Release "Push failed: $($push.Out)" }
Pass "pushed $branch"

$create = @('release', 'create', $tag, '--target', $branch, '--title', "Factory Seat $version", '--notes-file', $notes)
$create += $(if ($prerelease) { '--prerelease' } else { '--latest' })
$create += @($installer) + @($(if ($hasLinux) { $linux })) + @($highlights, $sums)
$release = Invoke-Tool gh $create
if ($release.Code -ne 0) { Stop-Release "Creating the release failed: $($release.Out)" }
Pass "published $($release.Out)"

Test-Published
Write-Host "Released $tag and verified it." -ForegroundColor Green

# OverTake has no upload API, so the upload stays a hand step; everything around it is ready
# and the reminder comes last so it's the thing left on screen.
if (-not $prerelease) {
  if (Test-Path $overtakeZip) { Remove-Item $overtakeZip }
  Compress-Archive -Path $installer -DestinationPath $overtakeZip
  Set-Clipboard -Value ([IO.File]::ReadAllText($overtake, $utf8)).Trim()
  Write-Host ''
  Write-Host '==== NOT DONE YET: upload to OverTake ====' -ForegroundColor Yellow
  Write-Host "  Version:   $version" -ForegroundColor Yellow
  Write-Host "  Zip:       $overtakeZip" -ForegroundColor Yellow
  Write-Host "  Changelog: on the clipboard (also in $overtake)" -ForegroundColor Yellow
}
