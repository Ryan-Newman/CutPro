# V-Edit website

Static marketing site for the public donation-supported release.

## Preview locally

Serve the folder over HTTP (needed for `release.json` fetch):

```powershell
# from the website folder
$root = Get-Location
$l = [System.Net.HttpListener]::new()
$l.Prefixes.Add("http://127.0.0.1:5173/")
$l.Start()
Write-Host "http://127.0.0.1:5173/"
Get-Content -Wait -Path NUL  # Ctrl+C to stop — or close the window
```

While the listener is running, open that URL in a browser. A plain `file://` open works for layout but skips the download button wiring.

## Legal pages

- `license.html` — freeware license (mirrors root `LICENSE`)
- `privacy.html` — privacy policy
- `notices.html` — third-party notices (mirrors root `NOTICE`)

Help in the app opens these via `AppInfo.Website` (`https://v-edit.app`). On startup the installed app also reads `https://v-edit.app/release.json` and, when that `version` is newer than `AppInfo.Version`, offers the download page. It does not download or install.

## Release artifacts

The live site is https://v-edit.app, deployed from this `website/` folder by GitHub Actions. The Windows installer is hosted separately in Azure Blob Storage:

`https://veditweb.blob.core.windows.net/releases/V-Edit-Setup-<version>.exe`

`release.json` holds the version, installer URL, SHA-256, and size. The download button reads that file.

To ship a new installer without a manual Azure portal upload, merge the **Publish V-Edit installer** workflow, add the GitHub secret `AZURE_STORAGE_RELEASES_SAS`, and run the workflow from `main`. To redeploy the site after `website/release.json` is already on `main`, run **Actions → Azure Static Web Apps CI/CD** from `main`. Setup steps are in [`installer/README.md`](../installer/README.md).

Sign the Setup with Authenticode before calling a build a public signed release. The publish workflow signs the app and installer when Azure Artifact Signing is configured; see [`installer/README.md`](../installer/README.md).

## Donate / contact

PayPal and the ministry Outlook address are live on the Donate section. Change them in `AppInfo.cs`, `website/site.js`, and the Donate markup together if the processor moves.
