// Shows the newest installer from the update list. Only our own fixed folder; nothing from the list is used as HTML.
(function () {
  var info = document.getElementById("info");
  var link = document.getElementById("download");
  var hash = document.getElementById("hash");
  fetch("updates/beta/latest.json", { cache: "no-store", credentials: "omit", redirect: "error" })
    .then(function (r) { if (!r.ok) throw new Error(r.status); return r.json(); })
    .then(function (m) {
      var full = m && m.full;
      if (!full || !/^FlightTools-Setup-\d+(\.\d+){1,3}\.exe$/.test(full.file) || !/^[0-9a-f]{64}$/.test(full.sha256)) throw new Error("shape");
      info.textContent = "Version " + m.version + " (" + (full.size / 1048576).toFixed(0) + " MB)";
      link.href = "updates/beta/" + full.file;
      link.textContent = "Download " + full.file;
      link.classList.remove("hidden");
      hash.textContent = "SHA-256: " + full.sha256;
    })
    .catch(function () { info.textContent = "The download list could not be loaded. Please try again in a minute."; });
})();
