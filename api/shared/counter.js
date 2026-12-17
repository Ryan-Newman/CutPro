const crypto = require("crypto");

const PARTITION = "vedit";
const ROW = "installer";
const API_VERSION = "2020-04-08";

function stripSas(value) {
  const sas = String(value || "").trim();
  return sas.startsWith("?") ? sas.slice(1) : sas;
}

function parseConnection(connection) {
  const parts = {};
  for (const piece of String(connection || "").split(";")) {
    if (!piece) continue;
    const index = piece.indexOf("=");
    if (index < 1) continue;
    parts[piece.slice(0, index)] = piece.slice(index + 1);
  }
  return {
    account: parts.AccountName || "",
    key: parts.AccountKey || "",
  };
}

function tableConfig() {
  const tableName = String(process.env.DOWNLOADS_TABLE_NAME || "downloads").trim() || "downloads";
  const connection = String(process.env.DOWNLOADS_STORAGE_CONNECTION || "").trim();
  const parsed = parseConnection(connection);
  const account =
    parsed.account || String(process.env.DOWNLOADS_STORAGE_ACCOUNT || "veditweb").trim() || "veditweb";
  const sas = stripSas(process.env.DOWNLOADS_TABLE_SAS);
  return { tableName, connection, account, key: parsed.key, sas };
}

function storageReady() {
  const { key, sas } = tableConfig();
  return Boolean(key || sas);
}

function entityPath(tableName) {
  return `/${tableName}(PartitionKey='${PARTITION}',RowKey='${ROW}')`;
}

function signSharedKeyLite(account, key, date, path) {
  const stringToSign = `${date}\n/${account}${path}`;
  const signature = crypto
    .createHmac("sha256", Buffer.from(key, "base64"))
    .update(stringToSign, "utf8")
    .digest("base64");
  return `SharedKeyLite ${account}:${signature}`;
}

async function tableRequest(method, path, { body, etag } = {}) {
  const { account, key, sas } = tableConfig();
  const date = new Date().toUTCString();
  const contentType = body ? "application/json" : "";
  const headers = {
    Accept: "application/json;odata=nometadata",
    "x-ms-date": date,
    "x-ms-version": API_VERSION,
    DataServiceVersion: "3.0;NetFx",
    MaxDataServiceVersion: "3.0;NetFx",
  };
  if (contentType) headers["Content-Type"] = contentType;
  if (etag) headers["If-Match"] = etag;

  let url = `https://${account}.table.core.windows.net${path}`;
  if (sas) url += `?${sas}`;
  else headers.Authorization = signSharedKeyLite(account, key, date, path);

  const response = await fetch(url, {
    method,
    headers,
    body: body ? JSON.stringify(body) : undefined,
  });
  const text = await response.text();
  let json = null;
  if (text) {
    try {
      json = JSON.parse(text);
    } catch {
      json = null;
    }
  }
  return { status: response.status, etag: response.headers.get("etag"), json };
}

function httpError(status, message) {
  const err = new Error(message);
  err.statusCode = status;
  return err;
}

async function ensureTable() {
  const { tableName } = tableConfig();
  const result = await tableRequest("POST", "/Tables", { body: { TableName: tableName } });
  if (result.status === 201 || result.status === 204 || result.status === 409) return;
  throw httpError(result.status, "could not create downloads table");
}

function readCount(entity) {
  const count = Number(entity && entity.count);
  return Number.isFinite(count) && count >= 0 ? count : 0;
}

async function getEntity() {
  const { tableName } = tableConfig();
  const result = await tableRequest("GET", entityPath(tableName));
  if (result.status === 404) return null;
  if (result.status !== 200) throw httpError(result.status, "could not read download count");
  return { ...result.json, etag: result.etag };
}

async function readCounter() {
  await ensureTable();
  const entity = await getEntity();
  if (!entity) return { count: 0, startedAt: null };
  return {
    count: readCount(entity),
    startedAt: entity.startedAt || null,
  };
}

async function incrementCounter() {
  await ensureTable();
  const { tableName } = tableConfig();
  for (let attempt = 0; attempt < 8; attempt += 1) {
    const entity = await getEntity();
    if (!entity) {
      const startedAt = new Date().toISOString();
      const created = await tableRequest("POST", `/${tableName}`, {
        body: {
          PartitionKey: PARTITION,
          RowKey: ROW,
          count: 1,
          startedAt,
          updatedAt: startedAt,
        },
      });
      if (created.status === 201 || created.status === 204) return 1;
      if (created.status === 409) continue;
      throw httpError(created.status, "could not start download count");
    }

    const next = readCount(entity) + 1;
    const updated = await tableRequest("PUT", entityPath(tableName), {
      etag: entity.etag,
      body: {
        PartitionKey: PARTITION,
        RowKey: ROW,
        count: next,
        startedAt: entity.startedAt || new Date().toISOString(),
        updatedAt: new Date().toISOString(),
      },
    });
    if (updated.status === 204) return next;
    if (updated.status === 412) continue;
    throw httpError(updated.status, "could not update download count");
  }
  throw new Error("download counter update conflicted too many times");
}

module.exports = {
  PARTITION,
  ROW,
  stripSas,
  tableConfig,
  storageReady,
  readCounter,
  incrementCounter,
};
