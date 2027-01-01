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

    # The bootstrapper stores the CRT files in cabinets appended to the exe.
    # Do not run the redistributable itself: /extract and /layout can install it.
    Expand-AppendedCabinets $redist $extract

    $found = Find-RuntimeDlls $extract
    foreach ($name in $required) {
        if (-not $found.ContainsKey($name)) { throw "vc_redist.x64.exe did not contain $name." }
    }

    New-Item -ItemType Directory -Force -Path $crt | Out-Null
    foreach ($name in $required) {
        Copy-Item $found[$name] (Join-Path $crt $name) -Force
    }
    return $crt
}

function Find-RuntimeDlls([string]$folder) {
    $found = @{}
    if (-not (Test-Path $folder)) { return $found }
    foreach ($name in $required) {
        $hit = Get-ChildItem -Path $folder -Recurse -File -ErrorAction SilentlyContinue |
            Where-Object { $_.Name -eq $name -or $_.Name -eq ($name + "_amd64") } |
            Select-Object -First 1
        if ($hit) { $found[$name] = $hit.FullName }
    }
    return $found
}

function Test-CabinetHeader([byte[]]$bytes, [int]$offset) {
    if ($offset + 36 -gt $bytes.Length) { return 0 }
    if (-not ($bytes[$offset] -eq 0x4D -and $bytes[$offset + 1] -eq 0x53 -and $bytes[$offset + 2] -eq 0x43 -and $bytes[$offset + 3] -eq 0x46)) { return 0 }
    if ([BitConverter]::ToUInt32($bytes, $offset + 4) -ne 0) { return 0 }
    if ([BitConverter]::ToUInt32($bytes, $offset + 12) -ne 0) { return 0 }
    if ([BitConverter]::ToUInt32($bytes, $offset + 20) -ne 0) { return 0 }
    if ($bytes[$offset + 25] -ne 1) { return 0 }
    $cabSize = [BitConverter]::ToUInt32($bytes, $offset + 8)
    if ($cabSize -lt 36) { return 0 }
    if ($bytes.Length -gt 36 -and ($offset + $cabSize) -gt $bytes.Length) { return 0 }
    return [int]$cabSize
}

function Read-FileHeader([string]$path, [int]$count) {
    $fs = [System.IO.File]::OpenRead($path)
    try {
        $buf = New-Object byte[] $count
        $read = $fs.Read($buf, 0, $count)
        if ($read -lt $count) { return $null }
        return $buf
    }
    finally { $fs.Dispose() }
}

function Expand-OneCabinet([string]$cabinet, [string]$destination) {
    New-Item -ItemType Directory -Force -Path $destination | Out-Null
    $expand = Join-Path $env:SystemRoot "System32\expand.exe"
    & $expand $cabinet "-F:*" $destination | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "expand.exe failed for $cabinet with exit $LASTEXITCODE" }
}

function Expand-AppendedCabinets([string]$redist, [string]$destination) {
    $bytes = [System.IO.File]::ReadAllBytes($redist)
    $cabIndex = 0
    for ($i = 0; $i -le $bytes.Length - 36; $i++) {
        $cabSize = Test-CabinetHeader $bytes $i
        if ($cabSize -le 0) { continue }
        $cabPath = Join-Path $destination ("attached-$cabIndex.cab")
        $cabBytes = New-Object byte[] $cabSize
        [Array]::Copy($bytes, $i, $cabBytes, 0, $cabSize)
        [System.IO.File]::WriteAllBytes($cabPath, $cabBytes)
        $cabOut = Join-Path $destination ("cab-$cabIndex")
        try { Expand-OneCabinet $cabPath $cabOut } catch { Write-Host "Skipped cabinet at offset $i : $($_.Exception.Message)" }
        $cabIndex++
        $i += ($cabSize - 1)
        if ((Find-RuntimeDlls $destination).Count -eq $required.Count) { return }
    }

    # Nested cabinets, including extensionless payloads such as a12. Stop once the four DLLs exist.
    $pending = New-Object System.Collections.Generic.Queue[string]
    Get-ChildItem -Path $destination -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object { $pending.Enqueue($_.FullName) }
    $expanded = 0
    while ($pending.Count -gt 0 -and $expanded -lt 40) {
        $path = $pending.Dequeue()
        $info = Get-Item $path
        if ($info.Length -lt 36 -or $info.Length -gt 80MB) { continue }
        $head = Read-FileHeader $path 36
        if ($null -eq $head) { continue }
        $cabSize = Test-CabinetHeader $head 0
        if ($cabSize -le 0 -or $cabSize -gt $info.Length) { continue }
        $nestedOut = Join-Path $info.DirectoryName ($info.BaseName + "-out")
        if (Test-Path $nestedOut) { continue }
        try { Expand-OneCabinet $path $nestedOut } catch { continue }
        $expanded++
        Get-ChildItem -Path $nestedOut -Recurse -File -ErrorAction SilentlyContinue | ForEach-Object { $pending.Enqueue($_.FullName) }
        if ((Find-RuntimeDlls $destination).Count -eq $required.Count) { return }
    }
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
