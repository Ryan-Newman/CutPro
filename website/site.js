(() => {
  const reduce = window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  const heroVideo = document.querySelector(".hero-video");
  if (heroVideo) {
    if (reduce) {
      heroVideo.pause();
      heroVideo.removeAttribute("autoplay");
    } else {
      const play = () => heroVideo.play().catch(() => {});
      if (heroVideo.readyState >= 2) play();
      else heroVideo.addEventListener("loadeddata", play, { once: true });
    }
  }

  if (!reduce) {
    const nodes = document.querySelectorAll(
      ".section-head, .feature-grid article, .upcoming > div, .checklist li, .download-panel, .trust, .gallery"
    );
    nodes.forEach((el) => el.classList.add("reveal"));

    const io = new IntersectionObserver(
      (entries) => {
        entries.forEach((entry) => {
          if (!entry.isIntersecting) return;
          entry.target.classList.add("is-in");
          io.unobserve(entry.target);
        });
      },
      { threshold: 0.12, rootMargin: "0px 0px -8% 0px" }
    );

    nodes.forEach((el, i) => {
      el.style.transitionDelay = `${Math.min(i % 4, 3) * 60}ms`;
      io.observe(el);
    });
  }

  const payUrl = "https://buy.stripe.com/4gMdR86XFgfvgos4MngUM00";
  const prayer = document.getElementById("support-prayer");
  const prayerDialog = prayer?.querySelector(".support-prayer") || null;
  let prayerShown = false;

  const closePrayer = () => {
    if (!prayer || prayer.hidden) return;
    prayer.hidden = true;
    document.body.classList.remove("support-prayer-open");
  };

  const openPrayer = () => {
    if (!prayer) return;
    prayer.hidden = false;
    prayerShown = true;
    document.body.classList.add("support-prayer-open");
    (prayerDialog || prayer).focus({ preventScroll: true });
  };

  const chooseSupport = () => {
    if (!prayer) return;
    // First click: floating prayer modal. After it has been shown once
    // (even if dismissed), another Support/Donate click opens Stripe —
    // same flow as Continue.
    if (!prayerShown) {
      openPrayer();
      return;
    }
    closePrayer();
    window.open(payUrl, "_blank", "noopener,noreferrer");
  };

  const supportDonate = document.getElementById("support-donate-btn");
  if (supportDonate) supportDonate.addEventListener("click", chooseSupport);

  if (prayer) {
    prayer.querySelectorAll("[data-support-dismiss]").forEach((el) => {
      el.addEventListener("click", closePrayer);
    });
    document.addEventListener("keydown", (event) => {
      if (event.key === "Escape" && !prayer.hidden) closePrayer();
    });
  }

  const dlBtn = document.getElementById("download-btn");
  const dlMeta = document.getElementById("download-meta");
  const dlHash = document.getElementById("download-sha");
  const dlNote = document.getElementById("download-note");
  const countedDownloadHref = (installerHref) => {
    const host = location.hostname;
    const live =
      location.protocol === "https:" &&
      (host === "v-edit.app" ||
        host === "www.v-edit.app" ||
        host.endsWith(".azurestaticapps.net"));
    return live ? "/api/download" : installerHref;
  };

  fetch("release.json", { cache: "no-store" })
    .then((r) => (r.ok ? r.json() : null))
    .then((rel) => {
      if (!rel || !dlBtn) return;
      const ver = rel.version || "1.0.0";
      const href = rel.installer || `downloads/V-Edit-Setup-${ver}.exe`;
      const hasHash = !!(rel.sha256 && String(rel.sha256).length >= 32);

      if (dlMeta) {
        dlMeta.textContent = `Version ${ver} · Windows 10 / 11 · 64-bit · ffmpeg 7+ required · optional AI models on consent`;
      }

      if (hasHash) {
        dlBtn.href = countedDownloadHref(href);
        dlBtn.removeAttribute("aria-disabled");
        dlBtn.classList.remove("btn-disabled");
        dlBtn.textContent = `Download V-Edit ${ver}`;
        if (dlNote) {
          dlNote.textContent =
            rel.notes ||
            "Verify the SHA-256 below after download. Authenticode signing lands with the public certificate.";
        }
        if (dlHash) {
          dlHash.hidden = false;
          dlHash.innerHTML = `<strong>SHA-256</strong> <code>${rel.sha256}</code>`;
        }
      } else if (dlNote) {
        dlNote.textContent =
          "Installer binary is built with publish/publish.ps1 -Installer -StageWebsite. Until the Setup.exe is hosted next to this site, the button stays disabled.";
      }
    })
    .catch(() => {
      /* file:// or missing release.json — leave markup defaults */
    });
})();
