# Copy the Visual C++ 2015-2022 x64 runtime DLLs that onnxruntime.dll loads.
# App-local copies let Auto Clip and Whisper start on a PC that never installed the redistributable.
# Usage: copy-vcredist.ps1 -Destination <folder next to CutPro.exe>
param(
    [Parameter(Mandatory = $true)]
    [string]$Destination
)

$ErrorActionPreference = "Stop"
$required = @(
    "vcruntime140.dll",
    "vcruntime140_1.dll",
    "msvcp140.dll",
    "msvcp140_1.dll"
)

function Test-RuntimeFolder([string]$folder) {
    if (-not $folder -or -not (Test-Path $folder)) { return $false }
    foreach ($name in $required) {
        if (-not (Test-Path (Join-Path $folder $name))) { return $false }
    }
    return $true
}

function Find-VsCrt {
    $roots = @(
        "${env:ProgramFiles}\Microsoft Visual Studio",
        "${env:ProgramFiles(x86)}\Microsoft Visual Studio"
    )
    foreach ($root in $roots) {
        if (-not $root -or -not (Test-Path $root)) { continue }
        $hits = Get-ChildItem -Path $root -Recurse -Directory -Filter "Microsoft.VC*.CRT" -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '\\x64\\Microsoft\.VC\d+\.CRT$' -and (Test-RuntimeFolder $_.FullName) } |
            Sort-Object FullName -Descending
        if ($hits) { return $hits[0].FullName }
    }
    return $null
}

function Expand-VcRedist([string]$cacheDir) {
    $crt = Join-Path $cacheDir "crt"
    if (Test-RuntimeFolder $crt) { return $crt }

    New-Item -ItemType Directory -Force -Path $cacheDir | Out-Null
    $redist = Join-Path $cacheDir "vc_redist.x64.exe"
    if (-not (Test-Path $redist)) {
        Write-Host "Downloading the Visual C++ x64 redistributable for app-local runtime DLLs"
        Invoke-WebRequest -Uri "https://aka.ms/vs/17/release/vc_redist.x64.exe" -OutFile $redist
    }

    $extract = Join-Path $cacheDir "extract"
    if (Test-Path $extract) { Remove-Item $extract -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $extract | Out-Null

    $extracted = $false
    foreach ($args in @(
        @("/extract:$extract", "/quiet"),
        @("/layout", $extract)
    )) {
        $p = Start-Process -FilePath $redist -ArgumentList $args -Wait -PassThru
        if ($p.ExitCode -eq 0) { $extracted = $true; break }
    }

    $found = Get-ChildItem -Path $extract -Recurse -Filter "msvcp140_1.dll" -ErrorAction SilentlyContinue |
        Where-Object { Test-RuntimeFolder $_.DirectoryName } |
        Select-Object -First 1
    if ($found) {
        New-Item -ItemType Directory -Force -Path $crt | Out-Null
        foreach ($name in $required) {
            Copy-Item (Join-Path $found.DirectoryName $name) (Join-Path $crt $name) -Force
        }
        return $crt
    }

    # The bootstrapper is a WiX bundle. Windows can expand an attached cabinet with expand.exe
    # only after the payload is unpacked; if that did not happen, fail with the exit state.
    throw "Could not extract the Visual C++ runtime DLLs from vc_redist.x64.exe (extracted=$extracted)."
}

function Find-RuntimeSource {
    $system32 = Join-Path $env:SystemRoot "System32"
    if (Test-RuntimeFolder $system32) { return $system32 }
    $vs = Find-VsCrt
    if ($vs) { return $vs }
    $cache = Join-Path $env:LOCALAPPDATA "CutPro\build-cache\vcredist"
    return Expand-VcRedist $cache
}

if (-not (Test-Path $Destination)) { throw "Destination folder does not exist: $Destination" }

$source = Find-RuntimeSource
foreach ($name in $required) {
    Copy-Item (Join-Path $source $name) (Join-Path $Destination $name) -Force
    Write-Host "Copied $name from $source"
}

# Framework-dependent builds leave DirectML.dll in the NuGet package. Put the package copy
# beside CutPro.exe so DirectML does not depend on the older inbox System32 DLL.
$directMlDest = Join-Path $Destination "DirectML.dll"
if (-not (Test-Path $directMlDest)) {
    $nuget = $env:NUGET_PACKAGES
    if (-not $nuget) { $nuget = Join-Path $env:USERPROFILE ".nuget\packages" }
    $pkg = Join-Path $nuget "microsoft.ai.directml"
    if (Test-Path $pkg) {
        $dll = Get-ChildItem -Path $pkg -Recurse -Filter "DirectML.dll" -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '\\bin\\x64-win\\DirectML\.dll$' } |
            Sort-Object FullName -Descending |
            Select-Object -First 1
        if ($dll) {
            Copy-Item $dll.FullName $directMlDest -Force
            Write-Host "Copied DirectML.dll from $($dll.FullName)"
        }
    }
}

foreach ($name in $required) {
    if (-not (Test-Path (Join-Path $Destination $name))) { throw "Missing $name beside the app after copy." }
}
