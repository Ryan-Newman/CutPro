const INSTALLER_HOST = "veditweb.blob.core.windows.net";
const INSTALLER_PATH = /^\/releases\/V-Edit-Setup-[0-9A-Za-z._-]+\.exe$/;
const LIVE_RELEASE = "https://v-edit.app/release.json";

function isAllowedInstaller(url) {
  try {
    const parsed = new URL(String(url || ""));
    return (
      parsed.protocol === "https:" &&
      parsed.hostname === INSTALLER_HOST &&
      INSTALLER_PATH.test(parsed.pathname) &&
      !parsed.search &&
      !parsed.hash
    );
  } catch {
    return false;
  }
}

function allowedReleaseHost(hostname) {
  const host = String(hostname || "").toLowerCase();
  return host === "v-edit.app" || host === "www.v-edit.app" || host.endsWith(".azurestaticapps.net");
}

function originFromUrl(value) {
  try {
    const parsed = new URL(String(value || ""));
    if ((parsed.protocol === "https:" || parsed.protocol === "http:") && allowedReleaseHost(parsed.hostname)) {
      return parsed.origin;
    }
  } catch {
    /* ignore malformed origins */
  }
  return "";
}

function requestOrigin(req, header) {
  const original = originFromUrl(header(req, "x-ms-original-url"));
  if (original) return original;

  const forwarded = String(header(req, "x-forwarded-host") || "")
    .split(",")[0]
    .trim();
  if (forwarded && allowedReleaseHost(forwarded.split(":")[0])) {
    const proto = String(header(req, "x-forwarded-proto") || "https")
      .split(",")[0]
      .trim();
    return `${proto}://${forwarded}`;
  }

  const host = String(header(req, "host") || "")
    .split(",")[0]
    .trim();
  if (host && allowedReleaseHost(host.split(":")[0])) {
    const proto = String(header(req, "x-forwarded-proto") || "https")
      .split(",")[0]
      .trim();
    return `${proto}://${host}`;
  }

  return "";
}

async function readInstaller(fetchFn, releaseUrl) {
  const response = await fetchFn(releaseUrl, { cache: "no-store" });
  if (!response.ok) throw new Error("release.json unavailable");
  const text = await response.text();
  const release = JSON.parse(String(text).replace(/^\uFEFF/, ""));
  const installer = release && release.installer;
  if (!isAllowedInstaller(installer)) throw new Error("installer URL rejected");
  return installer;
}

async function publishedInstallerUrl(req, header, fetchImpl) {
  const fetchFn = fetchImpl || fetch;
  const origins = [];
  const origin = requestOrigin(req, header);
  if (origin) origins.push(`${origin}/release.json`);
  if (!origins.includes(LIVE_RELEASE)) origins.push(LIVE_RELEASE);

  let lastError = new Error("release.json unavailable");
  for (const releaseUrl of origins) {
    try {
      return await readInstaller(fetchFn, releaseUrl);
    } catch (err) {
      lastError = err;
    }
  }
  throw lastError;
}

module.exports = {
  INSTALLER_HOST,
  LIVE_RELEASE,
  isAllowedInstaller,
  allowedReleaseHost,
  requestOrigin,
  publishedInstallerUrl,
};
