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

4. Sign `V-Edit-Setup-*.exe` (and ideally `CutPro.exe`) with Authenticode before publishing the download link.

ffmpeg stays separate unless counsel clears bundling a GPL build — see `FFMPEG.txt` in the publish folder.

After this installer is published, V-Edit can update itself: Help ▸ Check for Updates ▸ Update now downloads `V-Edit-Setup-<version>.exe`, checks `sha256` from `release.json`, runs Setup with `/SILENT /CLOSEAPPLICATIONS`, and relaunches `CutPro.exe`. Builds that shipped before the in-app updater still need one manual download.

## Publish from GitHub Actions

The workflow `.github/workflows/publish-vedit-installer.yml` builds the installer on `windows-latest`, uploads `V-Edit-Setup-<version>.exe` to the Azure Storage container `veditweb` / `releases`, updates `website/release.json` (`version`, `installer`, `sha256`, `sizeBytes`), commits that file to `main`, then deploys https://v-edit.app from a following `ubuntu-latest` job. The Azure Static Web Apps action is a Linux container action and cannot run on the Windows builder.

Do not put Azure keys or SAS tokens in the repository. Store them only as GitHub Actions secrets.

### GitHub secrets

| Secret | Purpose |
|---|---|
| `AZURE_STORAGE_RELEASES_SAS` | Container SAS for `veditweb` / `releases`. Permissions: **Create**, **Write**, and **Add**. HTTPS only. Do not use the storage account key. |
| `AZURE_STATIC_WEB_APPS_API_TOKEN_PROUD_WATER_032030910` | Already used to deploy the site. The publish workflow reuses it because a commit pushed with `GITHUB_TOKEN` does not start the existing site workflow. |

Create the SAS in Azure: storage account **veditweb** → container **releases** → **Shared access tokens**. Allowed permissions: Create, Write, Add. Copy the SAS token query string (it starts with `sv=` or `?sv=`) into the GitHub secret. Least privilege is that container SAS. An account-wide key or connection string is broader than this workflow needs.

Optional tighter RBAC alternative: a service principal with **Storage Blob Data Contributor** scoped to the `releases` container only. This workflow reads the container SAS, not a service principal.

### First publish

1. Merge the publish workflow to `main`.
2. Add `AZURE_STORAGE_RELEASES_SAS` under the repo **Settings → Secrets and variables → Actions**.
3. Confirm `AZURE_STATIC_WEB_APPS_API_TOKEN_PROUD_WATER_032030910` is still present.
4. Allow GitHub Actions to push to `main` if branch protection requires it (**Settings → Actions → General → Workflow permissions → Read and write**).
5. Open **Actions → Publish V-Edit installer → Run workflow**. Choose `main`, enter the version, leave **dry_run** unchecked to publish. Check **dry_run** to build and hash without uploading.
6. Or push a tag `v<AppInfo.Version>` (for example `v1.0.2`) on the current `main` commit. That starts the same real publish.

If `AppInfo.Version` is in the tree, the workflow version must match it. `AppInfo.Version` lives in `CutPro.Core/AppInfo.cs`. Bump `AppInfo.Version`, `CutPro.Core.csproj`, `CutPro.csproj`, and `installer/vedit.iss` together before publishing a new version. Leave `website/release.json` on the last installer that is actually uploaded; the publish workflow updates that file after the new Setup.exe is public. The site deploy refuses a `release.json` whose installer URL is missing or does not match its version.

To deploy an already-updated `website/release.json` without rebuilding the installer, open **Actions → Azure Static Web Apps CI/CD → Run workflow** and run it from `main`. A commit pushed with `GITHUB_TOKEN` does not start that workflow.

The live download URL pattern is `https://veditweb.blob.core.windows.net/releases/V-Edit-Setup-<version>.exe`. The container already allows anonymous blob read.
