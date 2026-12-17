const { header } = require("../shared/http");
const { parsePrincipal, isOwner, ownerLogin } = require("../shared/owner");
const { storageReady, tableClient, readCounter } = require("../shared/counter");

function json(status, body) {
  return {
    status,
    headers: {
      "Cache-Control": "no-store",
      "Content-Type": "application/json; charset=utf-8",
    },
    body,
  };
}

module.exports = async function (context, req) {
  const principal = parsePrincipal(header(req, "x-ms-client-principal"));
  if (!principal) {
    context.res = json(401, { error: "Sign in to see the download count." });
    return;
  }
  if (!isOwner(principal)) {
    context.res = json(403, {
      error: `This page is only for the site owner GitHub account (${ownerLogin()}).`,
    });
    return;
  }

  if (!storageReady()) {
    context.res = json(503, {
      counting: false,
      count: null,
      startedAt: null,
      error: "Download counting is not configured yet.",
    });
    return;
  }

  try {
    const snapshot = await readCounter(tableClient());
    context.res = json(200, {
      counting: true,
      count: snapshot.count,
      startedAt: snapshot.startedAt,
    });
  } catch (err) {
    context.log.error("Download count read failed", err && err.message);
    context.res = json(502, {
      counting: false,
      count: null,
      startedAt: null,
      error: "The download count could not be read.",
    });
  }
};
