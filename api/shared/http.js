function header(req, name) {
  const headers = (req && req.headers) || {};
  const want = String(name).toLowerCase();
  for (const key of Object.keys(headers)) {
    if (key.toLowerCase() === want) return headers[key];
  }
  return "";
}

function methodOf(req) {
  return String((req && req.method) || "GET").toUpperCase();
}

module.exports = { header, methodOf };
