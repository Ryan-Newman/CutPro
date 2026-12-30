#!/usr/bin/env node
// Fail if website/release.json advertises a version whose installer is missing or mismatched.
// Used by the site deploy so a version bump cannot go live before the installer is uploaded.
import { readFileSync } from "node:fs";
import { resolve } from "node:path";

const releasePath = resolve(process.argv[2] || "website/release.json");
const rel = JSON.parse(readFileSync(releasePath, "utf8"));
const version = String(rel.version || "").trim();
const installer = String(rel.installer || "").trim();
const sha256 = String(rel.sha256 || "").trim().toLowerCase();

if (!/^\d+\.\d+\.\d+([.-][0-9A-Za-z.]+)?$/.test(version)) {
  throw new Error(`release.json version is not a dotted release: '${version}'`);
}
const expected = `https://veditweb.blob.core.windows.net/releases/V-Edit-Setup-${version}.exe`;
if (installer !== expected) {
  throw new Error(`release.json installer '${installer}' must be ${expected}`);
}
if (!/^[0-9a-f]{64}$/.test(sha256)) {
  throw new Error("release.json sha256 must be a 64-character hex digest");
}

const head = await fetch(installer, { method: "HEAD" });
if (!head.ok) {
  throw new Error(`Installer ${installer} is not uploaded (HTTP ${head.status}). Refusing to deploy release.json.`);
}
const length = Number(head.headers.get("content-length") || "0");
if (rel.sizeBytes && length && Number(rel.sizeBytes) !== length) {
  throw new Error(`Installer size ${length} does not match release.json sizeBytes ${rel.sizeBytes}`);
}

if (process.argv.includes("--hash")) {
  const body = Buffer.from(await (await fetch(installer)).arrayBuffer());
  const { createHash } = await import("node:crypto");
  const actual = createHash("sha256").update(body).digest("hex");
  if (actual !== sha256) {
    throw new Error(`Installer SHA-256 ${actual} does not match release.json ${sha256}`);
  }
}

console.log(`Verified published installer ${installer}`);
