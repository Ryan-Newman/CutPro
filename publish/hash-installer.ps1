# Hash the compiled V-Edit installer. Run after optional Authenticode signing,
# because signing changes the file bytes.
# Usage (from repo root, Windows):
#   powershell -NoProfile -ExecutionPolicy Bypass -File ./publish/hash-installer.ps1 -Version 1.0.1
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^\d+\.\d+\.\d+([.-][0-9A-Za-z.]+)?$')]
    [string]$Version
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$setup = Join-Path $root "artifacts\installer\V-Edit-Setup-$Version.exe"
if (-not (Test-Path $setup)) {
    throw "Expected installer was not produced: $setup"
}

$hash = (Get-FileHash -Path $setup -Algorithm SHA256).Hash.ToLowerInvariant()
$size = (Get-Item $setup).Length
Write-Host "Installer: $setup"
Write-Host "SHA-256:   $hash"
Write-Host "Size:      $size bytes"

if ($env:GITHUB_OUTPUT) {
    Add-Content -Path $env:GITHUB_OUTPUT -Value "installer_path=$setup"
    Add-Content -Path $env:GITHUB_OUTPUT -Value "sha256=$hash"
    Add-Content -Path $env:GITHUB_OUTPUT -Value "size_bytes=$size"
    Add-Content -Path $env:GITHUB_OUTPUT -Value "installer_name=V-Edit-Setup-$Version.exe"
}
