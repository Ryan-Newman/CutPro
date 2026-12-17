const DEFAULT_OWNER_LOGIN = "Ryan-Newman";

function ownerLogin() {
  const configured = String(process.env.OWNER_GITHUB_LOGIN || "").trim();
  return configured || DEFAULT_OWNER_LOGIN;
}

function parsePrincipal(encoded) {
  if (!encoded) return null;
  try {
    const json = Buffer.from(String(encoded), "base64").toString("utf8");
    const principal = JSON.parse(json);
    return principal && typeof principal === "object" ? principal : null;
  } catch {
    return null;
  }
}

function isOwner(principal) {
  if (!principal) return false;
  const provider = String(principal.identityProvider || "").toLowerCase();
  const details = String(principal.userDetails || "").trim();
  if (provider !== "github" || !details) return false;
  return details.toLowerCase() === ownerLogin().toLowerCase();
}

module.exports = { DEFAULT_OWNER_LOGIN, ownerLogin, parsePrincipal, isOwner };
