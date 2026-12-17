const INSTALLER_HOST = "veditweb.blob.core.windows.net";
const INSTALLER_PATH = /^\/releases\/V-Edit-Setup-[0-9A-Za-z._-]+\.exe$/;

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

function requestOrigin(req, header) {
  const host = header(req, "x-forwarded-host") || header(req, "host");
  if (!host) return "";
  const proto = header(req, "x-forwarded-proto") || "https";
  return `${proto}://${host}`;
}

async function publishedInstallerUrl(req, header, fetchImpl) {
  const origin = requestOrigin(req, header);
  if (!origin) throw new Error("missing request host");
  const fetchFn = fetchImpl || fetch;
  const response = await fetchFn(`${origin}/release.json`, { cache: "no-store" });
  if (!response.ok) throw new Error("release.json unavailable");
  const text = await response.text();
  const release = JSON.parse(String(text).replace(/^\uFEFF/, ""));
  const installer = release && release.installer;
  if (!isAllowedInstaller(installer)) throw new Error("installer URL rejected");
  return installer;
}

module.exports = {
  INSTALLER_HOST,
  isAllowedInstaller,
  requestOrigin,
  publishedInstallerUrl,
};
