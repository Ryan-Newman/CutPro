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
$appInfo = Get-Content (Join-Path $root "CutPro.Core\AppInfo.cs") -Raw
if ($appInfo -notmatch 'public const string Version = "([^"]+)"') { throw "CutPro.Core/AppInfo.cs is missing AppInfo.Version" }
$ver = $Matches[1]
$csproj = Get-Content $proj -Raw
if ($csproj -notmatch '<Version>([^<]+)</Version>' -or $Matches[1] -ne $ver) { throw "CutPro.csproj Version must match AppInfo.Version $ver" }
$core = Get-Content (Join-Path $root "CutPro.Core\CutPro.Core.csproj") -Raw
if ($core -notmatch '<Version>([^<]+)</Version>' -or $Matches[1] -ne $ver) { throw "CutPro.Core.csproj Version must match AppInfo.Version $ver" }
$rel = Get-Content (Join-Path $root "website\release.json") -Raw | ConvertFrom-Json
if ($rel.installer -notmatch [regex]::Escape("V-Edit-Setup-$($rel.version).exe")) { throw "website/release.json installer must match its own version '$($rel.version)'" }
$iss = Get-Content (Join-Path $root "installer\vedit.iss") -Raw
if ($iss -notmatch '#define MyAppVersion "([^"]+)"' -or $Matches[1] -ne $ver) { throw "installer/vedit.iss MyAppVersion must match AppInfo.Version $ver" }

Write-Host "Publishing V-Edit $ver → $OutDir"

dotnet publish $proj `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:Version=$ver `
    -p:InformationalVersion=$ver `
    -o $OutDir

# The Publish target also copies these. Run it here so a publish folder always contains the runtime
# onnxruntime.dll needs, even when the target was skipped.
& (Join-Path $PSScriptRoot "copy-vcredist.ps1") -Destination $OutDir
foreach ($name in @("onnxruntime.dll", "onnxruntime_providers_shared.dll", "DirectML.dll", "vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "msvcp140_1.dll")) {
    if (-not (Test-Path (Join-Path $OutDir $name))) { throw "Publish output is missing $name, which Auto Clip needs on a PC without the Visual C++ redistributable." }
}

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
