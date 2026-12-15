# Self-contained win-x64 publish for VEdiT (assembly remains CutPro.exe).
# Usage (from repo root):  powershell -NoProfile -ExecutionPolicy Bypass -File ./publish/publish.ps1
param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [string]$OutDir = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if (-not $OutDir) { $OutDir = Join-Path $root "artifacts\publish\$Runtime" }

$proj = Join-Path $root "CutPro\CutPro.csproj"
Write-Host "Publishing VEdiT → $OutDir"

dotnet publish $proj `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -o $OutDir

Copy-Item (Join-Path $root "LICENSE") (Join-Path $OutDir "LICENSE.txt") -Force
Copy-Item (Join-Path $root "NOTICE") (Join-Path $OutDir "NOTICE.txt") -Force

$ffmpegNote = @"
ffmpeg / ffprobe are NOT bundled in this folder by default.

Install with:  winget install Gyan.FFmpeg
Or place ffmpeg.exe and ffprobe.exe next to CutPro.exe.

If you later ship ffmpeg inside an installer, include GPL license text and a
source offer — see NOTICE.txt and https://ffmpeg.org/
"@
Set-Content -Path (Join-Path $OutDir "FFMPEG.txt") -Value $ffmpegNote -Encoding UTF8

Write-Host "Done. Run CutPro.exe from: $OutDir"
Write-Host "Next: sign binaries (Authenticode), then build installer/vedit.iss with Inno Setup."
