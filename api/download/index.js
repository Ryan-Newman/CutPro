const { header, methodOf } = require("../shared/http");
const { publishedInstallerUrl } = require("../shared/installer");
const { storageReady, tableClient, incrementCounter } = require("../shared/counter");

module.exports = async function (context, req) {
  let installer;
  try {
    installer = await publishedInstallerUrl(req, header);
  } catch (err) {
    context.log.error("Installer redirect failed", err && err.message);
    context.res = {
      status: 502,
      headers: { "Cache-Control": "no-store", "Content-Type": "text/plain; charset=utf-8" },
      body: "The installer link is unavailable.",
    };
    return;
  }

  if (methodOf(req) === "GET" && storageReady()) {
    try {
      const client = tableClient();
      if (client) await incrementCounter(client);
    } catch (err) {
      context.log.error("Download count failed", err && err.message);
    }
  }

  context.res = {
    status: 302,
    headers: {
      Location: installer,
      "Cache-Control": "no-store",
    },
  };
};
