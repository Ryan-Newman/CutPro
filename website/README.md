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

## SEO / discovery

Public pages ship with distinct title and description, canonical URL, Open Graph / Twitter cards (including image alt text), and JSON-LD (`WebSite` + `SoftwareApplication` on the home page; `WebPage` on other marketing pages). The home page also has a short `keywords` meta tag for parity with some product sites; Google does not use that tag for ranking. `robots.txt` allows crawl of the marketing pages and points crawlers at `sitemap.xml`. The owner console, auth routes, and API routes are disallowed / `noindex`.

Indexing still needs the site owner to verify the property in Google Search Console (and optionally Bing Webmaster Tools), submit the sitemap, and request URL inspection. Those steps cannot be done from this repository.

### Bing and DuckDuckGo

Bing and Google read the same on-page signals on static HTML sites: `title`, `meta description`, `link rel="canonical"`, Open Graph tags, JSON-LD, and URLs listed in `sitemap.xml` (also referenced from `robots.txt`). No separate “Bing meta tags” are required beyond what the public HTML already ships.

DuckDuckGo’s web results are largely sourced from Bing (plus its own crawlers for some properties), so **getting the site into Bing’s index is what matters for both**.

**Bing Webmaster Tools (owner-only):**

1. Sign in at [Bing Webmaster Tools](https://www.bing.com/webmasters) and add `https://v-edit.app`.
2. Verify ownership using one of Microsoft’s methods (DNS CNAME, XML file upload, or `meta` tag). Bing assigns a unique verification token; do **not** commit a placeholder—add `BingSiteAuth.xml` or the `msvalidate.01` meta tag only after copying the real value from the Bing portal.
3. Under **Sitemaps**, submit `https://v-edit.app/sitemap.xml` (same file as Google).
4. Use **URL Inspection** / **Submit URL** for `https://v-edit.app/` after deploys.

**IndexNow (optional, owner-generated key):**

IndexNow notifies Bing (and other participants) when URLs change. It requires a random key the **site owner** generates in Bing Webmaster Tools or the [IndexNow](https://www.indexnow.org/) documentation. Host the key as a plain-text file at `https://v-edit.app/<your-key>.txt` containing only that key, then enable IndexNow in Bing for the property. This repository does not ship a key file because the key must come from the owner’s Bing/IndexNow setup—not from the repo.

## Legal pages

- `license.html` — freeware license (mirrors root `LICENSE`)
- `privacy.html` — privacy policy
- `oauth.html` — Publish setup (bring-your-own developer app + local OAuth)
- `notices.html` — third-party notices (mirrors root `NOTICE`)

Help in the app opens these via `AppInfo.Website` (`https://v-edit.app`). On startup the installed app also reads `https://v-edit.app/release.json` and, when that `version` is newer than `AppInfo.Version`, offers **Update now**. That downloads the installer, checks `sha256`, runs Setup with `/SILENT /CLOSEAPPLICATIONS`, and relaunches V-Edit. Builds before the in-app updater still open the download page, so those installs need one manual download of the first updater-capable release.

## Release artifacts

The live site is https://v-edit.app, deployed from this `website/` folder by GitHub Actions. The Windows installer is hosted separately in Azure Blob Storage:

`https://veditweb.blob.core.windows.net/releases/V-Edit-Setup-<version>.exe`

`release.json` holds the version, installer URL, SHA-256, and size. The download button reads that file. Keep that file on the last installer that is actually uploaded. The site deploy runs `publish/verify-release.mjs` and refuses a version whose Setup.exe is missing or whose filename does not match `version`.

## Download count

The site is static, so it cannot keep a reliable download total by itself. On https://v-edit.app the Download button goes to `/api/download`. That Azure Static Web Apps function adds one to a table counter, then redirects to the public installer blob. Direct visits to the blob URL are not counted. The total starts at zero when counting is first turned on; past downloads are not reconstructed.

The site owner sees the count at https://v-edit.app/owner.html after signing in with GitHub. The page is limited to the GitHub login `Ryan-Newman`, or to `OWNER_GITHUB_LOGIN` if that Static Web Apps setting is set. Do not put storage keys or SAS tokens in this repository.

### Turn counting on

Counting stays off until these Azure values exist. Downloads still work before then: `/api/download` redirects to the installer and does not add to the total.

1. In the Azure Storage account **veditweb**, create a table named `downloads` (or let the first counted download create it).
2. Create a table SAS for that account. Allowed services: **Table**. Allowed resource types: **Service**, **Container**, and **Object**. Allowed permissions: **Read**, **Add**, **Create**, **Update**, and **Query**. HTTPS only. Copy the SAS query string.
3. Open the Static Web App for https://v-edit.app → **Environment variables** (application settings). Add:
   - `DOWNLOADS_STORAGE_ACCOUNT` = `veditweb`
   - `DOWNLOADS_TABLE_SAS` = the table SAS
   - optional `OWNER_GITHUB_LOGIN` if the owner GitHub login is not `Ryan-Newman`
   A storage connection string in `DOWNLOADS_STORAGE_CONNECTION` also works, but the table SAS is the smaller permission.
4. Open https://v-edit.app/owner.html and sign in with the owner GitHub account. The first counted download makes the total `1`.

A later installer publish deploys this API as well as the site. Both workflows set `api_location` to `api`.

To ship a new installer without a manual Azure portal upload, merge the **Publish V-Edit installer** workflow, add the GitHub secret `AZURE_STORAGE_RELEASES_SAS`, and run the workflow from `main`. To redeploy the site after `website/release.json` is already on `main`, run **Actions → Azure Static Web Apps CI/CD** from `main`. Setup steps are in [`installer/README.md`](../installer/README.md).

Sign the Setup with Authenticode before calling a build a public signed release.

## Support/Donate / contact

The Stripe Payment Link is live on the Support/Donate section. The first Support/Donate click opens a floating prayer modal (dimmed page behind it); Continue or a later Support/Donate click opens Stripe. Change the link in `website/site.js` and the Support/Donate markup together if the processor moves. The ministry Outlook address is on the privacy page.

## Suggest improvements

`suggest.html` is a small form that builds a `mailto:` to `AllGloryToGod.Ministries@Outlook.com`. The site does not store or forward the text. The app Help menu opens the same page via `AppInfo.SuggestUrl`.
