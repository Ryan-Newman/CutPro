const { describe, it, beforeEach, afterEach } = require("node:test");
const assert = require("node:assert/strict");
const download = require("../download/index");

describe("download redirect", () => {
  const originalFetch = global.fetch;
  const originalSas = process.env.DOWNLOADS_TABLE_SAS;
  const originalConn = process.env.DOWNLOADS_STORAGE_CONNECTION;

  beforeEach(() => {
    delete process.env.DOWNLOADS_TABLE_SAS;
    delete process.env.DOWNLOADS_STORAGE_CONNECTION;
    global.fetch = async () => ({
      ok: true,
      text: async () =>
        JSON.stringify({
          installer: "https://veditweb.blob.core.windows.net/releases/V-Edit-Setup-1.0.1.exe",
        }),
    });
  });

  afterEach(() => {
    global.fetch = originalFetch;
    if (originalSas === undefined) delete process.env.DOWNLOADS_TABLE_SAS;
    else process.env.DOWNLOADS_TABLE_SAS = originalSas;
    if (originalConn === undefined) delete process.env.DOWNLOADS_STORAGE_CONNECTION;
    else process.env.DOWNLOADS_STORAGE_CONNECTION = originalConn;
  });

  it("still sends the installer when counting is not configured", async () => {
    const context = { log: { error() {} }, res: null };
    await download(context, { method: "GET", headers: { host: "v-edit.app" } });
    assert.equal(context.res.status, 302);
    assert.equal(
      context.res.headers.Location,
      "https://veditweb.blob.core.windows.net/releases/V-Edit-Setup-1.0.1.exe"
    );
  });
});
