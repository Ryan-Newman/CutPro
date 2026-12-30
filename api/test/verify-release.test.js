const { describe, it } = require("node:test");
const assert = require("node:assert/strict");
const { spawnSync } = require("node:child_process");
const { mkdtempSync, writeFileSync } = require("node:fs");
const { tmpdir } = require("node:os");
const { join } = require("node:path");

const script = join(__dirname, "..", "..", "publish", "verify-release.mjs");

function writeRelease(dir, body) {
  const path = join(dir, "release.json");
  writeFileSync(path, JSON.stringify(body, null, 2));
  return path;
}

describe("verify-release", () => {
  it("rejects a version whose installer filename does not match", () => {
    const dir = mkdtempSync(join(tmpdir(), "vedit-rel-"));
    const path = writeRelease(dir, {
      version: "1.0.2",
      installer: "https://veditweb.blob.core.windows.net/releases/V-Edit-Setup-1.0.1.exe",
      sha256: "357e351df93a9c0516296ddae5b7da66de7e7e17d976298c7d33671c876c9e81",
      sizeBytes: 65977175,
    });
    const run = spawnSync(process.execPath, [script, path], { encoding: "utf8" });
    assert.notEqual(run.status, 0);
    assert.match(run.stderr + run.stdout, /must be .*V-Edit-Setup-1\.0\.2\.exe/);
  });

  it("accepts the live 1.0.1 installer metadata", () => {
    const dir = mkdtempSync(join(tmpdir(), "vedit-rel-"));
    const path = writeRelease(dir, {
      version: "1.0.1",
      installer: "https://veditweb.blob.core.windows.net/releases/V-Edit-Setup-1.0.1.exe",
      sha256: "357e351df93a9c0516296ddae5b7da66de7e7e17d976298c7d33671c876c9e81",
      sizeBytes: 65977175,
    });
    const run = spawnSync(process.execPath, [script, path], { encoding: "utf8" });
    assert.equal(run.status, 0, run.stderr + run.stdout);
    assert.match(run.stdout, /Verified published installer/);
  });
});
