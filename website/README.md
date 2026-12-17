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

1. From the repo root:

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File ./publish/publish.ps1 -Installer -StageWebsite
   ```

2. That fills `release.json` (`sha256`, size, path) and copies Setup into `downloads/` (gitignored binaries).

3. Host the whole `website/` folder on any static HTTPS host, including the staged `downloads/*.exe`, **or** upload Setup to GitHub Releases / object storage and point `release.json` → `installer` at that URL.

4. Sign the Setup with Authenticode before calling it a public 1.0.

For Azure (Storage static website + CDN, not a SPA), see [AZURE.md](AZURE.md).

## Donate / contact

PayPal and the ministry Outlook address are live on the Donate section. Change them in `AppInfo.cs`, `website/site.js`, and the Donate markup together if the processor moves.
