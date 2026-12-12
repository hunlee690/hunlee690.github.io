(function () {
  "use strict";
  function trusted(value) {
    try {
      const url = new URL(value);
      return url.protocol === "https:" && (url.hostname === "hunlee690.github.io" ||
        url.hostname === "github.com" && url.pathname.toLowerCase().startsWith("/hunlee690/"));
    } catch (_) { return false; }
  }
  fetch(new URL("releases/latest.json", document.baseURI), { cache: "no-store" })
    .then(response => { if (!response.ok) throw new Error("Download list unavailable"); return response.json(); })
    .then(manifest => {
      if (manifest.schemaVersion !== 1) return;
      for (const platform of ["windows", "android"]) {
        const release = manifest[platform];
        const link = document.getElementById("download-" + platform);
        if (!link || !release || !release.available || !trusted(release.url)) continue;
        link.href = release.url;
        link.removeAttribute("aria-disabled");
        link.textContent = platform === "windows" ? "Download for Windows" : "Download Android APK";
        const version = document.getElementById("version-" + platform);
        if (version) version.textContent = "Version " + String(release.version || "");
      }
    }).catch(() => { /* Keep honest unavailable labels if no build has been published. */ });
}());
