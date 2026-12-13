# Scans a build on VirusTotal and prints the line for the release notes.
#   powershell -File tools\vt-scan.ps1 [-Path <file>]
# With no -Path it scans the newest installer in publish\installer.
# The API key comes from $env:VT_API_KEY, else %APPDATA%\FactorySeat-dev\vt-api-key.gpg (gpg asks for the passphrase).
# Exit codes: 0 clean, 1 at least one engine says malicious, 2 the scan couldn't finish.
param(
  [string]$Path,
  [int]$TimeoutMinutes = 20
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http

$api = 'https://www.virustotal.com/api/v3'

function Get-VtKey {
  if ($env:VT_API_KEY) { return $env:VT_API_KEY.Trim() }

  $file = Join-Path $env:APPDATA 'FactorySeat-dev\vt-api-key.gpg'
  if (-not (Test-Path $file)) { throw "No API key: set VT_API_KEY or create $file" }

  # Git for Windows ships a gpg too, but its passphrase prompt needs a terminal; Gpg4win's pops a window.
  $gpg = @("$env:ProgramFiles\GnuPG\bin\gpg.exe", "${env:ProgramFiles(x86)}\GnuPG\bin\gpg.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
  if (-not $gpg) { throw 'Gpg4win not found. Install it with: winget install GnuPG.Gpg4win' }

  $key = & $gpg --quiet --decrypt $file 2>$null
  if ($LASTEXITCODE -ne 0 -or -not $key) { throw 'Could not decrypt the API key (wrong passphrase or prompt cancelled).' }
  return ($key | Out-String).Trim()
}

function Read-Json([System.Net.Http.HttpResponseMessage]$response) {
  $body = $response.Content.ReadAsStringAsync().Result
  if (-not $response.IsSuccessStatusCode) {
    throw "VirusTotal answered $([int]$response.StatusCode): $body"
  }
  return $body | ConvertFrom-Json
}

if (-not $Path) {
  $root = Split-Path $PSScriptRoot -Parent
  $Path = Get-ChildItem (Join-Path $root 'publish\installer\*.exe') -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1 -ExpandProperty FullName
  if (-not $Path) { throw 'No installer in publish\installer. Build first, or pass -Path.' }
}
$Path = (Resolve-Path $Path).Path
$item = Get-Item $Path
$sha = (Get-FileHash $Path -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host "File:    $($item.Name) ($([math]::Round($item.Length / 1MB, 1)) MB)"
Write-Host "SHA-256: $sha"

$http = New-Object System.Net.Http.HttpClient
$http.Timeout = [TimeSpan]::FromMinutes(30)
try {
  $http.DefaultRequestHeaders.Add('x-apikey', (Get-VtKey))

  # A hash VirusTotal already has gets its existing analysis; uploading again would just burn quota.
  $known = $http.GetAsync("$api/files/$sha").Result
  if ($known.StatusCode -eq [System.Net.HttpStatusCode]::NotFound) {
    # Over 32 MB the plain endpoint refuses the file, so it goes to a one-time upload URL instead.
    $target = "$api/files"
    if ($item.Length -gt 32MB) { $target = (Read-Json $http.GetAsync("$api/files/upload_url").Result).data }

    $stream = [System.IO.File]::OpenRead($Path)
    try {
      # Windows PowerShell's .NET leaves name and filename unquoted, which VirusTotal rejects as a malformed body.
      $part = New-Object System.Net.Http.StreamContent $stream
      $part.Headers.ContentType = New-Object System.Net.Http.Headers.MediaTypeHeaderValue 'application/octet-stream'
      $part.Headers.ContentDisposition = New-Object System.Net.Http.Headers.ContentDispositionHeaderValue 'form-data'
      $part.Headers.ContentDisposition.Name = '"file"'
      $part.Headers.ContentDisposition.FileName = '"' + $item.Name + '"'
      $form = New-Object System.Net.Http.MultipartFormDataContent
      $form.Add($part)
      Write-Host 'Uploading...'
      $analysisId = (Read-Json $http.PostAsync($target, $form).Result).data.id
    } finally { $stream.Dispose() }

    # The free API allows 4 requests a minute, so poll gently.
    $deadline = (Get-Date).AddMinutes($TimeoutMinutes)
    do {
      if ((Get-Date) -gt $deadline) { throw "No result after $TimeoutMinutes minutes. Check later: https://www.virustotal.com/gui/file/$sha" }
      Start-Sleep -Seconds 30
      $analysis = Read-Json $http.GetAsync("$api/analyses/$analysisId").Result
      Write-Host "  $($analysis.data.attributes.status)..."
    } while ($analysis.data.attributes.status -ne 'completed')

    $stats = $analysis.data.attributes.stats
    $results = $analysis.data.attributes.results
  } else {
    $file = Read-Json $known
    Write-Host 'Already on VirusTotal; using its latest analysis.'
    $stats = $file.data.attributes.last_analysis_stats
    $results = $file.data.attributes.last_analysis_results
  }
} catch {
  Write-Host "VirusTotal scan failed: $($_.Exception.Message)" -ForegroundColor Red
  exit 2
} finally { $http.Dispose() }

# Engines that can't handle the file type or timed out don't count, same as the VirusTotal page.
$flagged = [int]$stats.malicious
$total = $flagged + [int]$stats.suspicious + [int]$stats.undetected + [int]$stats.harmless
$link = "https://www.virustotal.com/gui/file/$sha"
$line = "VirusTotal: $flagged/$total ($link)"

foreach ($engine in $results.PSObject.Properties) {
  if ($engine.Value.category -in 'malicious', 'suspicious') {
    Write-Host ("  {0} ({1}): {2}" -f $engine.Name, $engine.Value.category, $engine.Value.result) -ForegroundColor Yellow
  }
}
if ([int]$stats.suspicious -gt 0) { Write-Host "  Suspicious, not counted above: $($stats.suspicious)" -ForegroundColor Yellow }

Set-Content -Path "$Path.vt.txt" -Value $line -Encoding UTF8
Write-Host ''
Write-Host $line -ForegroundColor $(if ($flagged -gt 0) { 'Red' } else { 'Green' })
if ($flagged -gt 0) { exit 1 }
exit 0
