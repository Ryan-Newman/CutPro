# V-Edit website

Static marketing site for the public donation-supported release.

## Preview locally

Open `index.html` in a browser, or serve the folder over HTTP (needed for some browsers with local assets):

```powershell
# from the website folder
$root = Get-Location
$l = [System.Net.HttpListener]::new()
$l.Prefixes.Add("http://127.0.0.1:5173/")
$l.Start()
Write-Host "http://127.0.0.1:5173/"
# then browse that URL; Ctrl+C to stop after closing the window that owns the listener
```

A simple alternative: drag `index.html` into Edge/Chrome.

## Legal pages

- `license.html` — freeware license (mirrors root `LICENSE`)
- `privacy.html` — privacy policy
- `notices.html` — third-party notices (mirrors root `NOTICE`)

Help in the app opens these via `AppInfo.Website` (`https://V-Edit.app` by default — change before release if your host differs).

## Before going live

1. Point **Download** at the signed installer and add a SHA-256 checksum on the page.
2. Replace `hello@example.com` and the disabled donation button with your real links.
3. Host the whole `website/` folder on any static HTTPS host (GitHub Pages, Cloudflare Pages, Netlify, S3 + CloudFront, etc.).
4. Align `AppInfo.Website` with the live origin.
