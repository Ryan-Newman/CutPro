(() => {
  const status = document.getElementById("owner-status");
  const countEl = document.getElementById("owner-count");
  const startedEl = document.getElementById("owner-started");

  const show = (message) => {
    if (status) status.textContent = message;
  };

  fetch("/api/download-count", { cache: "no-store", credentials: "same-origin" })
    .then(async (response) => {
      const payload = await response.json().catch(() => null);
      if (response.status === 401) {
        location.replace("/.auth/login/github?post_login_redirect_uri=/owner.html");
        return;
      }
      if (!response.ok) {
        show((payload && payload.error) || "The download count is unavailable.");
        return;
      }
      const count = Number(payload && payload.count);
      show("Downloads from this site since counting started.");
      if (countEl && Number.isFinite(count)) {
        countEl.hidden = false;
        countEl.textContent = String(count);
      }
      if (startedEl) {
        startedEl.hidden = false;
        startedEl.textContent = payload.startedAt
          ? `Counting started ${new Date(payload.startedAt).toLocaleString()}.`
          : "No counted downloads yet. The first site download starts the total at 1.";
      }
    })
    .catch(() => {
      show("The download count is unavailable.");
    });
})();
