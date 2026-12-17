const { describe, it, beforeEach, afterEach } = require("node:test");
const assert = require("node:assert/strict");
const { isAllowedInstaller, publishedInstallerUrl, requestOrigin } = require("../shared/installer");
const { parsePrincipal, isOwner, ownerLogin } = require("../shared/owner");
const { stripSas, tableConfig, storageReady } = require("../shared/counter");
const { header } = require("../shared/http");

describe("installer URL", () => {
  it("accepts the public V-Edit blob", () => {
    assert.equal(
      isAllowedInstaller("https://veditweb.blob.core.windows.net/releases/V-Edit-Setup-1.0.1.exe"),
      true
    );
  });

  it("rejects other hosts and paths", () => {
    assert.equal(isAllowedInstaller("https://example.test/releases/V-Edit-Setup-1.0.1.exe"), false);
    assert.equal(
      isAllowedInstaller("https://veditweb.blob.core.windows.net/releases/other.exe"),
      false
    );
    assert.equal(
      isAllowedInstaller("http://veditweb.blob.core.windows.net/releases/V-Edit-Setup-1.0.1.exe"),
      false
    );
    assert.equal(
      isAllowedInstaller(
        "https://veditweb.blob.core.windows.net/releases/V-Edit-Setup-1.0.1.exe?sig=1"
      ),
      false
    );
  });

  it("reads the published installer from release.json", async () => {
    const req = { headers: { host: "v-edit.app", "x-forwarded-proto": "https" } };
    const url = await publishedInstallerUrl(req, header, async (href) => {
      assert.equal(href, "https://v-edit.app/release.json");
      return {
        ok: true,
        text: async () =>
          "\uFEFF" +
          JSON.stringify({
            installer: "https://veditweb.blob.core.windows.net/releases/V-Edit-Setup-1.0.1.exe",
          }),
      };
    });
    assert.equal(url, "https://veditweb.blob.core.windows.net/releases/V-Edit-Setup-1.0.1.exe");
  });

  it("uses the public Static Web Apps URL instead of the internal Functions host", async () => {
    const req = {
      headers: {
        host: "494376bb-f9c9-4a2b-917c-817b195c529c.azurewebsites.net",
        "x-ms-original-url":
          "https://proud-water-032030910-9.centralus.5.azurestaticapps.net/api/download",
      },
    };
    assert.equal(
      requestOrigin(req, header),
      "https://proud-water-032030910-9.centralus.5.azurestaticapps.net"
    );
    const seen = [];
    const url = await publishedInstallerUrl(req, header, async (href) => {
      seen.push(href);
      return {
        ok: true,
        text: async () =>
          JSON.stringify({
            installer: "https://veditweb.blob.core.windows.net/releases/V-Edit-Setup-1.0.1.exe",
          }),
      };
    });
    assert.deepEqual(seen, [
      "https://proud-water-032030910-9.centralus.5.azurestaticapps.net/release.json",
    ]);
    assert.equal(url, "https://veditweb.blob.core.windows.net/releases/V-Edit-Setup-1.0.1.exe");
  });

  it("falls back to the live site metadata when the request host is internal", async () => {
    const req = { headers: { host: "494376bb-f9c9-4a2b-917c-817b195c529c.azurewebsites.net" } };
    const url = await publishedInstallerUrl(req, header, async (href) => {
      assert.equal(href, "https://v-edit.app/release.json");
      return {
        ok: true,
        text: async () =>
          JSON.stringify({
            installer: "https://veditweb.blob.core.windows.net/releases/V-Edit-Setup-1.0.1.exe",
          }),
      };
    });
    assert.equal(url, "https://veditweb.blob.core.windows.net/releases/V-Edit-Setup-1.0.1.exe");
  });
});

describe("owner identity", () => {
  const original = process.env.OWNER_GITHUB_LOGIN;

  afterEach(() => {
    if (original === undefined) delete process.env.OWNER_GITHUB_LOGIN;
    else process.env.OWNER_GITHUB_LOGIN = original;
  });

  it("defaults to the repository owner login", () => {
    delete process.env.OWNER_GITHUB_LOGIN;
    assert.equal(ownerLogin(), "Ryan-Newman");
  });

  it("accepts the signed-in GitHub owner and rejects others", () => {
    delete process.env.OWNER_GITHUB_LOGIN;
    const encoded = Buffer.from(
      JSON.stringify({ identityProvider: "github", userDetails: "Ryan-Newman" })
    ).toString("base64");
    assert.equal(isOwner(parsePrincipal(encoded)), true);
    assert.equal(
      isOwner({ identityProvider: "github", userDetails: "someone-else" }),
      false
    );
    assert.equal(isOwner({ identityProvider: "aad", userDetails: "Ryan-Newman" }), false);
  });
});

describe("storage settings", () => {
  const keys = [
    "DOWNLOADS_STORAGE_CONNECTION",
    "DOWNLOADS_TABLE_SAS",
    "DOWNLOADS_STORAGE_ACCOUNT",
    "DOWNLOADS_TABLE_NAME",
  ];
  const snapshot = {};

  beforeEach(() => {
    for (const key of keys) {
      snapshot[key] = process.env[key];
      delete process.env[key];
    }
  });

  afterEach(() => {
    for (const key of keys) {
      if (snapshot[key] === undefined) delete process.env[key];
      else process.env[key] = snapshot[key];
    }
  });

  it("is unconfigured until a connection string or table SAS is set", () => {
    assert.equal(storageReady(), false);
    assert.equal(stripSas("?sv=2024"), "sv=2024");
    process.env.DOWNLOADS_TABLE_SAS = "?sv=2024&sig=abc";
    assert.equal(storageReady(), true);
    assert.equal(tableConfig().account, "veditweb");
    assert.equal(tableConfig().tableName, "downloads");
  });
});
