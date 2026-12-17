# Decide whether the publish workflow should Authenticode-sign this build.
# Required settings (GitHub secrets or variables; never commit values):
#   AZURE_CLIENT_ID
#   AZURE_TENANT_ID
#   AZURE_SUBSCRIPTION_ID
#   ARTIFACT_SIGNING_ENDPOINT
#   ARTIFACT_SIGNING_ACCOUNT
#   ARTIFACT_SIGNING_CERTIFICATE_PROFILE
#
# None present: skip signing and continue with an unsigned installer.
# Some but not all present: fail, so a half-configured publish cannot ship unsigned by accident.
$ErrorActionPreference = "Stop"

$required = [ordered]@{
    AZURE_CLIENT_ID = $env:AZURE_CLIENT_ID
    AZURE_TENANT_ID = $env:AZURE_TENANT_ID
    AZURE_SUBSCRIPTION_ID = $env:AZURE_SUBSCRIPTION_ID
    ARTIFACT_SIGNING_ENDPOINT = $env:ARTIFACT_SIGNING_ENDPOINT
    ARTIFACT_SIGNING_ACCOUNT = $env:ARTIFACT_SIGNING_ACCOUNT
    ARTIFACT_SIGNING_CERTIFICATE_PROFILE = $env:ARTIFACT_SIGNING_CERTIFICATE_PROFILE
}

$missing = @()
$present = @()
foreach ($name in $required.Keys) {
    if ([string]::IsNullOrWhiteSpace([string]$required[$name])) {
        $missing += $name
    } else {
        $present += $name
    }
}

if ($present.Count -eq 0) {
    Write-Host "Code signing skipped: Azure Artifact Signing is not configured."
    Write-Host "The app and installer will be built unsigned."
    Write-Host "To sign a later publish, add these GitHub Actions secrets or variables:"
    Write-Host "  AZURE_CLIENT_ID, AZURE_TENANT_ID, AZURE_SUBSCRIPTION_ID,"
    Write-Host "  ARTIFACT_SIGNING_ENDPOINT, ARTIFACT_SIGNING_ACCOUNT, ARTIFACT_SIGNING_CERTIFICATE_PROFILE."
    Write-Host "Do not paste a private key or certificate password into the repository or chat."
    if ($env:GITHUB_OUTPUT) {
        Add-Content -Path $env:GITHUB_OUTPUT -Value "enabled=false"
    }
    exit 0
}

if ($missing.Count -gt 0) {
    Write-Error ("Code signing is only partly configured. Missing: " + ($missing -join ", ") + ". Add the missing settings, or remove the partial signing settings to publish unsigned.")
    exit 1
}

$endpoint = $env:ARTIFACT_SIGNING_ENDPOINT.Trim().TrimEnd("/")
if ($endpoint -notmatch '^https://[a-z0-9]+\.codesigning\.azure\.net$') {
    Write-Error "ARTIFACT_SIGNING_ENDPOINT must be a regional Artifact Signing URI such as https://eus.codesigning.azure.net."
    exit 1
}

Write-Host "Code signing enabled with Azure Artifact Signing."
Write-Host "Endpoint: $endpoint"
Write-Host "Account:  $($env:ARTIFACT_SIGNING_ACCOUNT)"
Write-Host "Profile:  $($env:ARTIFACT_SIGNING_CERTIFICATE_PROFILE)"
if ($env:GITHUB_ENV) {
    Add-Content -Path $env:GITHUB_ENV -Value "ARTIFACT_SIGNING_ENDPOINT=$endpoint"
}
if ($env:GITHUB_OUTPUT) {
    Add-Content -Path $env:GITHUB_OUTPUT -Value "enabled=true"
    Add-Content -Path $env:GITHUB_OUTPUT -Value "endpoint=$endpoint"
}
