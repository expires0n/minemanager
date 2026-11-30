param([string]$Version = "dev")
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$changelog = Join-Path $root "CHANGELOG.md"
$out = Join-Path $root "packaging\RELEASE-NOTES.generated.md"
$text = Get-Content $changelog -Raw
$clean = $Version.TrimStart('v')
$pattern = "(?ms)^##\s*\[?" + [regex]::Escape($clean) + "\]?[^\r\n]*\r?\n(.*?)(?=^##\s|\z)"
$m = [regex]::Match($text, $pattern)
if (-not $m.Success -and $clean -match '^(?<base>.+?)-(?:beta|alpha|rc\d*)$') {
  # A beta tag such as v0.9.4-beta still uses the 0.9.4 changelog section.
  $pattern = "(?ms)^##\s*\[?" + [regex]::Escape($Matches['base']) + "\]?[^\r\n]*\r?\n(.*?)(?=^##\s|\z)"
  $m = [regex]::Match($text, $pattern)
}
if (-not $m.Success) {
  $m = [regex]::Match($text, "(?ms)^##\s*\[?Unreleased\]?[^\r\n]*\r?\n(.*?)(?=^##\s|\z)")
}
if (-not $m.Success) { throw "No CHANGELOG section for $Version and no Unreleased section." }
$body = $m.Groups[1].Value.Trim()
if ($body.Length -eq 0) { throw "The CHANGELOG section for $Version is empty." }
$header = "# MineManager $Version`r`n`r`nPortable single-file build. Verify the SHA-256 checksum before running.`r`n`r`n"
Set-Content -Path $out -Value ($header + $body + "`r`n") -Encoding UTF8
Write-Host "[OK] $out"