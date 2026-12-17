# V-Edit installer

1. From the repo root, publish a self-contained build:

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File ./publish/publish.ps1
   ```

2. Install [Inno Setup 6](https://jrsoftware.org/isinfo.php).

3. Compile with the version you are shipping:

   ```powershell
   & "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" /DMyAppVersion=1.0.0 installer\vedit.iss
   ```

   Or run `publish/build-installer.ps1 -Version 1.0.0`, which publishes and compiles in one step. Output lands in `artifacts/installer/V-Edit-Setup-<version>.exe`.

4. Sign `CutPro.exe`, `CutPro.dll`, and `V-Edit-Setup-*.exe` with Authenticode before publishing the download link. The GitHub publish workflow does this when Azure Artifact Signing is configured, and skips signing with a log message when it is not.

ffmpeg stays separate unless counsel clears bundling a GPL build — see `FFMPEG.txt` in the publish folder.

## Publish from GitHub Actions

The workflow `.github/workflows/publish-vedit-installer.yml` builds the installer on `windows-latest`, uploads `V-Edit-Setup-<version>.exe` to the Azure Storage container `veditweb` / `releases`, updates `website/release.json` (`version`, `installer`, `sha256`, `sizeBytes`), commits that file to `main`, then deploys https://v-edit.app from a following `ubuntu-latest` job. The Azure Static Web Apps action is a Linux container action and cannot run on the Windows builder.

Do not put Azure keys or SAS tokens in the repository. Store them only as GitHub Actions secrets.

### GitHub secrets

| Secret | Purpose |
|---|---|
| `AZURE_STORAGE_RELEASES_SAS` | Container SAS for `veditweb` / `releases`. Permissions: **Create**, **Write**, and **Add**. HTTPS only. Do not use the storage account key. |
| `AZURE_STATIC_WEB_APPS_API_TOKEN_PROUD_WATER_032030910` | Already used to deploy the site. The publish workflow reuses it because a commit pushed with `GITHUB_TOKEN` does not start the existing site workflow. |
| `AZURE_CLIENT_ID` | Optional until signing is ready. Application (client) ID of the Entra app registration used by GitHub OIDC. |
| `AZURE_TENANT_ID` | Optional until signing is ready. Directory (tenant) ID for that app registration. |
| `AZURE_SUBSCRIPTION_ID` | Optional until signing is ready. Subscription that holds the Artifact Signing account. |
| `ARTIFACT_SIGNING_ENDPOINT` | Optional until signing is ready. Regional Artifact Signing URI, for example `https://eus.codesigning.azure.net`. A secret or a repository variable both work. |
| `ARTIFACT_SIGNING_ACCOUNT` | Optional until signing is ready. Artifact Signing account name. A secret or a repository variable both work. |
| `ARTIFACT_SIGNING_CERTIFICATE_PROFILE` | Optional until signing is ready. Public Trust certificate profile name. A secret or a repository variable both work. |

If none of the six signing settings are present, the publish workflow logs that signing was skipped and continues with an unsigned installer. If only some of them are present, the workflow fails. Do not put a PFX, private key, or certificate password in the repository or in these secrets.

Create the SAS in Azure: storage account **veditweb** → container **releases** → **Shared access tokens**. Allowed permissions: Create, Write, Add. Copy the SAS token query string (it starts with `sv=` or `?sv=`) into the GitHub secret. Least privilege is that container SAS. An account-wide key or connection string is broader than this workflow needs.

Optional tighter RBAC alternative: a service principal with **Storage Blob Data Contributor** scoped to the `releases` container only. This workflow reads the container SAS, not a service principal.

### First publish

1. Merge the publish workflow to `main`.
2. Add `AZURE_STORAGE_RELEASES_SAS` under the repo **Settings → Secrets and variables → Actions**.
3. Confirm `AZURE_STATIC_WEB_APPS_API_TOKEN_PROUD_WATER_032030910` is still present.
4. Allow GitHub Actions to push to `main` if branch protection requires it (**Settings → Actions → General → Workflow permissions → Read and write**).
5. Open **Actions → Publish V-Edit installer → Run workflow**. Choose `main`, enter the version, leave **dry_run** unchecked to publish. Check **dry_run** to build and hash without uploading.

### Authenticode signing

The published installer is unsigned until Azure Artifact Signing is configured. Signing uses a Public Trust profile. A newly signed build can still show a SmartScreen prompt until publisher reputation accumulates. An EV certificate is not required for that.

1. Use a paid Azure subscription. Artifact Signing does not support free, trial, or sponsored subscriptions.
2. Register the `Microsoft.CodeSigning` resource provider, create an Artifact Signing account, complete Public Trust identity validation in the Azure portal, and create a Public Trust certificate profile.
3. Create an Entra app registration for GitHub Actions. Add a federated credential for this repository on `main` (`repo:Ryan-Newman/CutPro:ref:refs/heads/main`). Do not create a client secret unless OIDC cannot be used.
4. Assign that app the **Artifact Signing Certificate Profile Signer** role on the Artifact Signing account.
5. Add the six signing settings listed above under **Settings → Secrets and variables → Actions**.
6. Run the publish workflow from `main`. The workflow signs `CutPro.exe` and `CutPro.dll` before Inno Setup packs them, then signs `V-Edit-Setup-<version>.exe`, then hashes the signed installer.

A USB hardware token cannot be plugged into the GitHub-hosted `windows-latest` runner. A newly issued public code-signing certificate also cannot be exported as a PFX for a GitHub secret.

If `AppInfo.Version` is in the tree, the workflow version must match it. Bump `AppInfo.Version`, `CutPro.csproj`, `installer/vedit.iss`, and `website/release.json` together before publishing a new version.

To deploy an already-updated `website/release.json` without rebuilding the installer, open **Actions → Azure Static Web Apps CI/CD → Run workflow** and run it from `main`. A commit pushed with `GITHUB_TOKEN` does not start that workflow.

The live download URL pattern is `https://veditweb.blob.core.windows.net/releases/V-Edit-Setup-<version>.exe`. The container already allows anonymous blob read.
