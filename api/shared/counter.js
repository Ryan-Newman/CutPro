const { TableClient, AzureSASCredential } = require("@azure/data-tables");

const PARTITION = "vedit";
const ROW = "installer";

function stripSas(value) {
  const sas = String(value || "").trim();
  return sas.startsWith("?") ? sas.slice(1) : sas;
}

function tableConfig() {
  const tableName = String(process.env.DOWNLOADS_TABLE_NAME || "downloads").trim() || "downloads";
  const connection = String(process.env.DOWNLOADS_STORAGE_CONNECTION || "").trim();
  const account = String(process.env.DOWNLOADS_STORAGE_ACCOUNT || "veditweb").trim() || "veditweb";
  const sas = stripSas(process.env.DOWNLOADS_TABLE_SAS);
  return { tableName, connection, account, sas };
}

function storageReady() {
  const { connection, sas } = tableConfig();
  return Boolean(connection || sas);
}

function tableClient() {
  const { tableName, connection, account, sas } = tableConfig();
  if (connection) return TableClient.fromConnectionString(connection, tableName);
  if (!sas) return null;
  return new TableClient(
    `https://${account}.table.core.windows.net`,
    tableName,
    new AzureSASCredential(sas)
  );
}

async function ensureTable(client) {
  try {
    await client.createTable();
  } catch (err) {
    if (err && (err.statusCode === 409 || err.code === "TableAlreadyExists")) return;
    throw err;
  }
}

function readCount(entity) {
  const count = Number(entity && entity.count);
  return Number.isFinite(count) && count >= 0 ? count : 0;
}

async function readCounter(client) {
  await ensureTable(client);
  try {
    const entity = await client.getEntity(PARTITION, ROW);
    return {
      count: readCount(entity),
      startedAt: entity.startedAt || null,
    };
  } catch (err) {
    if (err && err.statusCode === 404) return { count: 0, startedAt: null };
    throw err;
  }
}

async function incrementCounter(client) {
  await ensureTable(client);
  for (let attempt = 0; attempt < 8; attempt += 1) {
    try {
      const entity = await client.getEntity(PARTITION, ROW);
      const next = readCount(entity) + 1;
      await client.updateEntity(
        {
          partitionKey: PARTITION,
          rowKey: ROW,
          count: next,
          startedAt: entity.startedAt || new Date().toISOString(),
          updatedAt: new Date().toISOString(),
        },
        "Replace",
        { etag: entity.etag }
      );
      return next;
    } catch (err) {
      if (err && err.statusCode === 404) {
        const startedAt = new Date().toISOString();
        try {
          await client.createEntity({
            partitionKey: PARTITION,
            rowKey: ROW,
            count: 1,
            startedAt,
            updatedAt: startedAt,
          });
          return 1;
        } catch (createErr) {
          if (createErr && createErr.statusCode === 409) continue;
          throw createErr;
        }
      }
      if (err && err.statusCode === 412) continue;
      throw err;
    }
  }
  throw new Error("download counter update conflicted too many times");
}

module.exports = {
  PARTITION,
  ROW,
  stripSas,
  tableConfig,
  storageReady,
  tableClient,
  readCounter,
  incrementCounter,
};
