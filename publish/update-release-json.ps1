# Update website/release.json so the public site points at a published installer.
# Usage (from repo root):
#   powershell -NoProfile -ExecutionPolicy Bypass -File ./publish/update-release-json.ps1 `
#     -Version 1.0.1 -InstallerUrl https://... -Sha256 abc... -SizeBytes 123
param(
    [Parameter(Mandatory = $true)]
    [string]$Version,

    [Parameter(Mandatory = $true)]
    [string]$InstallerUrl,

    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[0-9a-fA-F]{64}$')]
    [string]$Sha256,

    [Parameter(Mandatory = $true)]
    [long]$SizeBytes,

    [string]$ReleaseJson = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if (-not $ReleaseJson) { $ReleaseJson = Join-Path $root "website\release.json" }

if (-not (Test-Path $ReleaseJson)) {
    throw "release.json not found: $ReleaseJson"
}

$raw = [System.IO.File]::ReadAllText($ReleaseJson)
$rel = $raw | ConvertFrom-Json

$rel.version = $Version
$rel.updated = [DateTime]::UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")
$rel.installer = $InstallerUrl
$rel.sha256 = $Sha256.ToLowerInvariant()
$rel.sizeBytes = $SizeBytes

$json = $rel | ConvertTo-Json -Depth 8
# ConvertTo-Json in Windows PowerShell emits UTF-16 when redirected; write UTF-8 without BOM.
$utf8 = New-Object System.Text.UTF8Encoding $false
[System.IO.File]::WriteAllText($ReleaseJson, $json + [Environment]::NewLine, $utf8)

Write-Host "Updated $ReleaseJson"
Write-Host "  version:   $($rel.version)"
Write-Host "  installer: $($rel.installer)"
Write-Host "  sha256:    $($rel.sha256)"
Write-Host "  sizeBytes: $($rel.sizeBytes)"
