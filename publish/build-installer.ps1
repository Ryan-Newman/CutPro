# Build a self-contained win-x64 publish and compile the V-Edit Inno Setup installer.
# Usage (from repo root, Windows):
#   powershell -NoProfile -ExecutionPolicy Bypass -File ./publish/build-installer.ps1 -Version 1.0.1
# GitHub Actions publishes first, optionally signs CutPro.exe / CutPro.dll, then compiles with -SkipPublish.
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^\d+\.\d+\.\d+([.-][0-9A-Za-z.]+)?$')]
    [string]$Version,

    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [switch]$SkipPublish
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

function Find-Iscc {
    $candidates = @(
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    )
    foreach ($path in $candidates) {
        if ($path -and (Test-Path $path)) { return $path }
    }
    $cmd = Get-Command iscc -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    throw "Inno Setup 6 compiler (ISCC.exe) was not found. Install Inno Setup 6 and retry."
}

$publishScript = Join-Path $PSScriptRoot "publish.ps1"
$publishOut = Join-Path $root "artifacts\publish\$Runtime"
if ($SkipPublish) {
    $appExe = Join-Path $publishOut "CutPro.exe"
    if (-not (Test-Path $appExe)) {
        throw "SkipPublish was set, but the published app was not found: $appExe"
    }
    Write-Host "Skipping publish; using existing $publishOut"
} else {
    & $publishScript -Configuration $Configuration -Runtime $Runtime -OutDir $publishOut
    if ($LASTEXITCODE -ne 0) { throw "publish.ps1 failed with exit code $LASTEXITCODE" }
}

$iscc = Find-Iscc
$iss = Join-Path $root "installer\vedit.iss"
$installerDir = Join-Path $root "artifacts\installer"
New-Item -ItemType Directory -Force -Path $installerDir | Out-Null

Write-Host "Compiling installer $Version with $iscc"
& $iscc "/DMyAppVersion=$Version" $iss
if ($LASTEXITCODE -ne 0) { throw "ISCC failed with exit code $LASTEXITCODE" }

$setup = Join-Path $installerDir "V-Edit-Setup-$Version.exe"
if (-not (Test-Path $setup)) {
    throw "Expected installer was not produced: $setup"
}

$hash = (Get-FileHash -Path $setup -Algorithm SHA256).Hash.ToLowerInvariant()
$size = (Get-Item $setup).Length
Write-Host "Installer: $setup"
Write-Host "SHA-256:   $hash"
Write-Host "Size:      $size bytes"

# GitHub Actions: expose outputs when running in a workflow.
if ($env:GITHUB_OUTPUT) {
    Add-Content -Path $env:GITHUB_OUTPUT -Value "installer_path=$setup"
    Add-Content -Path $env:GITHUB_OUTPUT -Value "sha256=$hash"
    Add-Content -Path $env:GITHUB_OUTPUT -Value "size_bytes=$size"
    Add-Content -Path $env:GITHUB_OUTPUT -Value "installer_name=V-Edit-Setup-$Version.exe"
}
