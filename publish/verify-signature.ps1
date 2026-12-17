# Confirm Authenticode signatures after Azure Artifact Signing.
# Usage:
#   powershell -NoProfile -ExecutionPolicy Bypass -File ./publish/verify-signature.ps1 -Path artifacts\publish\win-x64\CutPro.exe
param(
    [Parameter(Mandatory = $true)]
    [string[]]$Path
)

$ErrorActionPreference = "Stop"

foreach ($item in $Path) {
    if (-not (Test-Path $item)) {
        throw "Signed file was not found: $item"
    }
    $sig = Get-AuthenticodeSignature -FilePath $item
    if ($sig.Status -ne "Valid") {
        throw "Authenticode signature on $item is $($sig.Status): $($sig.StatusMessage)"
    }
    $publisher = $sig.SignerCertificate.Subject
    Write-Host "Valid signature on $item"
    Write-Host "  Publisher: $publisher"
}
