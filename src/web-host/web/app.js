(function () {
  "use strict";

  function byId(id) { return document.getElementById(id); }

  var state = {
    csrf: null,
    entries: [],
    backups: [],
    selectedBackups: new Set(),
    backupDirectory: "",
    defaultBackupDirectory: "",
    revealed: new Map(),
    scan: { at: null, found: 0, imported: 0 },
    account: "",
    avatarDataUrl: "",
    port: 47821,
    currentView: "keys",
    confirmResolver: null,
    toastTimer: null,
    qrTimer: null
  };

  async function api(path, options) {
    options = options || {};
    var headers = { "Accept": "application/json" };
    var init = {
      method: options.method || "GET",
      credentials: "same-origin",
      cache: "no-store",
      headers: headers
    };
    if (options.body !== undefined) {
      headers["Content-Type"] = "application/json";
      init.body = JSON.stringify(options.body);
    }
    if (init.method !== "GET" && options.auth !== false && state.csrf) {
      headers["X-CSRF-Token"] = state.csrf;
    }
    var response;
    try {
      response = await fetch(path, init);
    } catch (error) {
      var offline = new Error("\u65e0\u6cd5\u8fde\u63a5\u672c\u673a\u670d\u52a1\uff0c\u8bf7\u786e\u8ba4\u670d\u52a1\u5df2\u542f\u52a8\u3002");
      offline.network = true;
      throw offline;
    }
    var payload = {};
    try { payload = await response.json(); } catch (ignore) { }
    if (!response.ok) {
      var failure = new Error(payload.error || "\u64cd\u4f5c\u672a\u5b8c\u6210\u3002");
      failure.status = response.status;
      if (response.status === 401 && options.auth !== false && path !== "/api/login") {
        showAuth("login");
      }
      throw failure;
    }
    return payload;
  }

  function showOnly(element) {
    byId("loadingScreen").hidden = true;
    byId("authScreen").hidden = true;
    byId("appShell").hidden = true;
    element.hidden = false;
  }

  function showAuth(mode) {
    clearSecrets();
    state.csrf = null;
    state.entries = [];
    showOnly(byId("authScreen"));
    var setup = mode === "setup";
    document.title = (setup ? "\u9996\u6b21\u8bbe\u7f6e" : "\u9a8c\u8bc1\u5bc6\u7801") + " \u00b7 \u94a5\u5319\u7c3f";
    byId("setupForm").hidden = !setup;
    byId("loginForm").hidden = setup;
    byId("setupError").hidden = true;
    byId("loginError").hidden = true;
    window.setTimeout(function () {
      var target = setup ? byId("setupUsername") : byId("loginPassword");
      if (target) target.focus();
    }, 20);
  }

  async function enterApp(status) {
    state.csrf = status.csrfToken;
    state.port = status.port || state.port;
    byId("portLabel").textContent = String(state.port);
    hideDialog("entryDialog");
    hideDialog("confirmDialog");
    showOnly(byId("appShell"));
    await loadEntries();
    navigate(state.currentView || "keys");
  }

  function setFormError(id, message) {
    var element = byId(id);
    element.textContent = message || "";
    element.hidden = !message;
  }

  function setBusy(button, busy, text) {
    if (!button.dataset.label) button.dataset.label = button.textContent;
    button.disabled = busy;
    button.textContent = busy ? text : button.dataset.label;
  }

  function showToast(message) {
    var toast = byId("toast");
    toast.textContent = message;
    toast.hidden = false;
    window.clearTimeout(state.toastTimer);
    state.toastTimer = window.setTimeout(function () { toast.hidden = true; }, 3600);
  }

  function formatDate(value, fallback) {
    if (!value) return fallback || "\u2014";
    var date = new Date(value);
    if (Number.isNaN(date.getTime())) return fallback || "\u2014";
    return new Intl.DateTimeFormat("zh-CN", {
      year: "numeric", month: "2-digit", day: "2-digit",
      hour: "2-digit", minute: "2-digit", hour12: false
    }).format(date);
  }

  function formatBytes(bytes) {
    if (bytes < 1024) return bytes + " B";
    if (bytes < 1024 * 1024) return (bytes / 1024).toFixed(1) + " KB";
    return (bytes / 1024 / 1024).toFixed(1) + " MB";
  }

  function node(tag, className, text) {
    var element = document.createElement(tag);
    if (className) element.className = className;
    if (text !== undefined && text !== null) element.textContent = text;
    return element;
  }

  function button(text, className, action, id) {
    var element = node("button", className, text);
    element.type = "button";
    if (action) element.dataset.action = action;
    if (id) element.dataset.id = id;
    return element;
  }

  function iconButton(label, action, id, icon) {
    var glyphs = {
      view: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M2.5 12s3.5-6 9.5-6 9.5 6 9.5 6-3.5 6-9.5 6-9.5-6-9.5-6Z"/><circle cx="12" cy="12" r="2.7"/></svg>',
      copy: '<svg viewBox="0 0 24 24" aria-hidden="true"><rect x="8" y="8" width="11" height="11" rx="2"/><path d="M16 8V6a2 2 0 0 0-2-2H6a2 2 0 0 0-2 2v8a2 2 0 0 0 2 2h2"/></svg>',
      edit: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="m4 20 4.2-1 10.6-10.6-3.2-3.2L5 15.8 4 20ZM14 7l3 3"/></svg>',
      delete: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 7h16M9 7V4h6v3m3 0-1 13H7L6 7m4 4v5m4-5v5"/></svg>',
      download: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 3v12m-4-4 4 4 4-4M5 20h14"/></svg>',
      restore: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 12a8 8 0 1 0 2.3-5.7L4 8.6M4 4v4.6h4.6M12 8v4l3 2"/></svg>'
      ,qr: '<svg viewBox="0 0 24 24" aria-hidden="true"><rect x="3" y="3" width="7" height="7"/><rect x="14" y="3" width="7" height="7"/><rect x="3" y="14" width="7" height="7"/><path d="M14 14h3v3h-3zm4 0h3v3M14 18h3v3m3-3v3h-3"/></svg>'
    };
    var element = node("button", "icon-action");
    element.type = "button";
    element.dataset.action = action;
    element.dataset.id = id;
    element.setAttribute("aria-label", label);
    element.title = label;
    element.innerHTML = glyphs[icon] || "";
    return element;
  }

  async function loadEntries() {
    var result = await api("/api/entries");
    state.entries = result.items || [];
    state.account = result.account || "";
    state.avatarDataUrl = result.avatarDataUrl || "";
    state.scan = {
      at: result.lastScanAtUtc,
      found: result.lastScanFound || 0,
      imported: result.lastScanImported || 0
    };
    updateMetrics();
    renderProfile();
    updateScanSummary();
    updateProviderFilter();
    renderEntries();
  }

  function updateScanSummary() {
    byId("lastScanTime").textContent = formatDate(state.scan.at, "\u5c1a\u672a\u626b\u63cf");
    byId("lastScanFound").textContent = String(state.scan.found || 0);
    byId("lastScanImported").textContent = String(state.scan.imported || 0);
  }

  function renderProfile() {
    byId("railAccountName").textContent = state.account;
    byId("railAccountName").title = state.account;
    var username = byId("accountUsername");
    if (username && document.activeElement !== username) username.value = state.account;
    [
      [byId("railAvatarImage"), byId("railAvatarFallback")],
      [byId("profileAvatarImage"), byId("profileAvatarFallback")]
    ].forEach(function (pair) {
      if (!pair[0] || !pair[1]) return;
      if (state.avatarDataUrl) {
        pair[0].src = state.avatarDataUrl;
        pair[0].hidden = false;
        pair[1].hidden = true;
      } else {
        pair[0].removeAttribute("src");
        pair[0].hidden = true;
        pair[1].hidden = false;
      }
    });
  }

  function updateMetrics() {
    var entries = state.entries || [];
    var providers = new Set();
    entries.forEach(function (entry) {
      if (entry.provider) providers.add(entry.provider);
    });
    var entryMetric = byId("metricEntries");
    var providerMetric = byId("metricProviders");
    if (entryMetric) entryMetric.textContent = String(entries.length);
    if (providerMetric) providerMetric.textContent = String(providers.size);
  }

  function updateProviderFilter() {
    var select = byId("providerFilter");
    var selected = select.value;
    var providers = Array.from(new Set(state.entries.map(function (entry) {
      return entry.provider || "\u5176\u4ed6";
    }))).sort(function (a, b) { return a.localeCompare(b, "zh-CN"); });
    select.replaceChildren();
    var all = node("option", "", "\u5168\u90e8");
    all.value = "";
    select.appendChild(all);
    providers.forEach(function (provider) {
      var option = node("option", "", provider);
      option.value = provider;
      select.appendChild(option);
    });
    if (providers.indexOf(selected) >= 0) select.value = selected;
  }

  function filteredEntries() {
    var query = byId("entrySearch").value.trim().toLowerCase();
    var provider = byId("providerFilter").value;
    return state.entries.filter(function (entry) {
      if (provider && entry.provider !== provider) return false;
      if (!query) return true;
      return [entry.name, entry.provider, entry.source, entry.notes].join(" ").toLowerCase().indexOf(query) >= 0;
    });
  }

  function renderEntries() {
    var body = byId("entriesBody");
    var items = filteredEntries();
    body.replaceChildren();
    byId("entryCount").textContent = items.length + " / " + state.entries.length + " \u9879";
    byId("entriesEmpty").hidden = items.length !== 0;
    document.querySelector("#view-keys .data-table").hidden = state.entries.length === 0;
    byId("entriesEmpty").querySelector("strong").textContent = state.entries.length === 0
      ? "\u6682\u65e0\u5bc6\u94a5"
      : "\u6ca1\u6709\u7b26\u5408\u6761\u4ef6\u7684\u5bc6\u94a5";

    items.forEach(function (entry) {
      var row = document.createElement("tr");

      var nameCell = node("td", "name-cell");
      nameCell.appendChild(node("strong", "", entry.name));
      if (entry.notes) {
        var note = node("small", "", entry.notes);
        note.title = entry.notes;
        nameCell.appendChild(note);
      }
      row.appendChild(nameCell);

      var providerCell = node("td");
      providerCell.appendChild(node("span", "provider-tag", entry.provider));
      row.appendChild(providerCell);

      var secretCell = node("td");
      var revealed = state.revealed.get(entry.id);
      if (revealed) {
        secretCell.appendChild(node("code", "revealed-key", revealed.key));
      } else {
        secretCell.appendChild(node("span", "secret-value", entry.masked));
      }
      row.appendChild(secretCell);

      var source = node("td");
      var sourceText = node("span", "source-cell", entry.source || "\u672c\u673a");
      sourceText.title = entry.source || "";
      source.appendChild(sourceText);
      row.appendChild(source);

      row.appendChild(node("td", "source-cell", formatDate(entry.updatedAtUtc)));

      var actions = node("td", "action-col");
      var wrap = node("div", "row-actions");
      wrap.appendChild(iconButton(revealed ? "\u9690\u85cf\u5bc6\u94a5" : "\u67e5\u770b\u5bc6\u94a5", "reveal", entry.id, "view"));
      wrap.appendChild(iconButton("\u590d\u5236\u5bc6\u94a5", "copy", entry.id, "copy"));
      wrap.appendChild(iconButton("\u4e8c\u7ef4\u7801\u5206\u4eab\u5bc6\u94a5", "qr", entry.id, "qr"));
      wrap.appendChild(iconButton("\u7f16\u8f91\u5bc6\u94a5", "edit", entry.id, "edit"));
      wrap.appendChild(iconButton("\u5220\u9664\u5bc6\u94a5", "delete", entry.id, "delete"));
      actions.appendChild(wrap);
      row.appendChild(actions);
      body.appendChild(row);
    });
  }

  function clearSecrets() {
    state.revealed.forEach(function (item) { window.clearTimeout(item.timer); item.key = ""; });
    state.revealed.clear();
  }

  async function fetchSecret(id) {
    var result = await api("/api/entries/secret", { method: "POST", body: { id: id } });
    return result.key;
  }

  async function revealEntry(id) {
    if (state.revealed.has(id)) {
      var existing = state.revealed.get(id);
      state.revealed.delete(id);
      existing.key = "";
      window.clearTimeout(existing.timer);
      renderEntries();
      return;
    }
    var key;
    try { key = await fetchSecret(id); } catch (error) { showToast(error.message); return; }
    var record = { key: key, timer: null };
    record.timer = window.setTimeout(function () {
      var current = state.revealed.get(id);
      if (current) current.key = "";
      state.revealed.delete(id);
      renderEntries();
    }, 30000);
    state.revealed.set(id, record);
    renderEntries();
  }

  async function copyText(text) {
    if (navigator.clipboard && window.isSecureContext) {
      await navigator.clipboard.writeText(text);
      return;
    }
    var area = document.createElement("textarea");
    area.value = text;
    area.style.position = "fixed";
    area.style.opacity = "0";
    document.body.appendChild(area);
    area.select();
    var ok = document.execCommand("copy");
    area.remove();
    if (!ok) throw new Error("\u6d4f\u89c8\u5668\u62d2\u7edd\u4e86\u526a\u8d34\u677f\u8bbf\u95ee\u3002");
  }

  async function copyEntry(id) {
    try {
      var key = await fetchSecret(id);
      await copyText(key);
      key = "";
      showToast("\u5df2\u590d\u5236\u5230\u526a\u8d34\u677f\u3002");
    } catch (error) {
      showToast(error.message);
    }
  }

  async function showQr(id) {
    var entry = state.entries.find(function (item) { return item.id === id; });
    if (!entry) return;
    setFormError("qrError", "");
    byId("qrSubtitle").textContent = entry.name;
    byId("qrCanvas").replaceChildren();
    byId("qrExpiry").textContent = "\u6b63\u5728\u751f\u6210\u4e00\u6b21\u6027\u4e8c\u7ef4\u7801\u2026";
    hideDialog("qrDialog");
    byId("qrDialog").showModal();
    try {
      var share = await api("/api/entries/qr", { method: "POST", body: { id: id } });
      if (typeof qrcode !== "function") throw new Error("\u4e8c\u7ef4\u7801\u7ec4\u4ef6\u672a\u52a0\u8f7d\u3002");
      var qr = qrcode(0, "M");
      qr.addData(share.url);
      qr.make();
      byId("qrCanvas").innerHTML = qr.createSvgTag(7, 18);
      var expires = new Date(share.expiresAtUtc).getTime();
      window.clearInterval(state.qrTimer);
      function updateQrCountdown() {
        var remaining = Math.max(0, Math.ceil((expires - Date.now()) / 1000));
        var minutes = Math.floor(remaining / 60);
        var seconds = remaining % 60;
        byId("qrExpiry").textContent = remaining > 0
          ? "\u4ec5\u9650\u672c\u673a\u5b50\u7f51 \u00b7 \u9996\u6b21\u8bfb\u53d6\u540e\u5931\u6548 \u00b7 " + minutes + ":" + String(seconds).padStart(2, "0")
          : "\u4e8c\u7ef4\u7801\u5df2\u8fc7\u671f\uff0c\u8bf7\u5173\u95ed\u540e\u91cd\u65b0\u751f\u6210\u3002";
        if (remaining <= 0) {
          window.clearInterval(state.qrTimer);
          state.qrTimer = null;
        }
      }
      updateQrCountdown();
      state.qrTimer = window.setInterval(updateQrCountdown, 1000);
    } catch (error) {
      byId("qrCanvas").replaceChildren();
      byId("qrExpiry").textContent = "";
      setFormError("qrError", error.message);
    }
  }

  function openEntryDialog(entry) {
    hideDialog("entryDialog");
    var editing = Boolean(entry);
    byId("entryDialogTitle").textContent = editing ? "\u7f16\u8f91\u5bc6\u94a5" : "\u6dfb\u52a0\u5bc6\u94a5";
    byId("entryId").value = editing ? entry.id : "";
    byId("entryName").value = editing ? entry.name : "";
    byId("entryProvider").value = editing ? entry.provider : "";
    byId("entryKey").value = "";
    byId("entryKey").type = "password";
    byId("entryKey").required = !editing;
    byId("entryKey").placeholder = editing ? "\u5f53\u524d\u5bc6\u94a5\u4fdd\u6301\u4e0d\u53d8" : "\u7c98\u8d34\u5bc6\u94a5";
    byId("entryKeyNote").hidden = !editing;
    byId("toggleEntryKey").textContent = "\u663e\u793a";
    byId("entryNotes").value = editing ? entry.notes : "";
    setFormError("entryError", "");
    byId("entryDialog").showModal();
    window.setTimeout(function () { byId("entryName").focus(); }, 20);
  }

  async function saveEntry(event) {
    event.preventDefault();
    setFormError("entryError", "");
    var id = byId("entryId").value;
    var key = byId("entryKey").value.trim();
    if (!id && key.length < 8) {
      setFormError("entryError", "\u8bf7\u8f93\u5165\u6709\u6548\u7684\u5bc6\u94a5\u3002");
      return;
    }
    var submit = event.submitter || event.target.querySelector('button[type="submit"]');
    setBusy(submit, true, "\u4fdd\u5b58\u4e2d\u2026");
    try {
      await api("/api/entries/save", {
        method: "POST",
        body: {
          id: id,
          name: byId("entryName").value,
          provider: byId("entryProvider").value,
          key: key,
          notes: byId("entryNotes").value
        }
      });
      byId("entryKey").value = "";
      hideDialog("entryDialog");
      await loadEntries();
      showToast(id ? "\u5bc6\u94a5\u5df2\u66f4\u65b0\u3002" : "\u5bc6\u94a5\u5df2\u6dfb\u52a0\u3002");
    } catch (error) {
      setFormError("entryError", error.message);
    } finally {
      setBusy(submit, false);
    }
  }

  async function deleteEntry(id) {
    var entry = state.entries.find(function (item) { return item.id === id; });
    if (!entry) return;
    var confirmed = await askConfirm(
      "\u5220\u9664\u8fd9\u9879\u5bc6\u94a5\uff1f",
      "\u201c" + entry.name + "\u201d\u4f1a\u4ece\u4fdd\u9669\u5e93\u4e2d\u79fb\u9664\u3002\u64cd\u4f5c\u524d\u4f1a\u81ea\u52a8\u7559\u4e0b\u5907\u4efd\u3002",
      "\u5220\u9664"
    );
    if (!confirmed) return;
    try {
      await api("/api/entries/delete", { method: "POST", body: { id: id } });
      state.revealed.delete(id);
      await loadEntries();
      showToast("\u5df2\u5220\u9664\u3002");
    } catch (error) { showToast(error.message); }
  }

  function hideDialog(id) {
    var dialog = byId(id);
    if (id === "qrDialog" && state.qrTimer) {
      window.clearInterval(state.qrTimer);
      state.qrTimer = null;
    }
    if (dialog && dialog.open) dialog.close();
  }

  function askConfirm(title, message, actionLabel) {
    if (state.confirmResolver) {
      state.confirmResolver(false);
      state.confirmResolver = null;
    }
    byId("confirmTitle").textContent = title;
    byId("confirmMessage").textContent = message;
    byId("confirmAction").textContent = actionLabel || "\u786e\u8ba4";
    byId("confirmDialog").showModal();
    return new Promise(function (resolve) { state.confirmResolver = resolve; });
  }

  function settleConfirm(value) {
    var resolver = state.confirmResolver;
    state.confirmResolver = null;
    hideDialog("confirmDialog");
    if (resolver) resolver(value);
  }

  async function scanLocal() {
    var trigger = byId("scanButton");
    setBusy(trigger, true, "\u626b\u63cf\u4e2d\u2026");
    byId("scanMessage").textContent = "\u6b63\u5728\u68c0\u67e5\u73af\u5883\u53d8\u91cf\u548c\u5e38\u89c1\u914d\u7f6e\u6587\u4ef6\u2026";
    try {
      var result = await api("/api/import-local", { method: "POST", body: {} });
      state.scan = { at: result.scannedAtUtc, found: result.found, imported: result.imported };
      updateScanSummary();
      byId("scanMessage").textContent = result.imported > 0
        ? "\u65b0\u589e\u5bfc\u5165 " + result.imported + " \u9879\uff0c\u5176\u4f59 " + result.skipped + " \u9879\u5df2\u5728\u4fdd\u9669\u5e93\u4e2d\u3002"
        : (result.found > 0 ? "\u53d1\u73b0\u7684\u5019\u9009\u90fd\u5df2\u5728\u4fdd\u9669\u5e93\u4e2d\u3002" : "\u672a\u53d1\u73b0\u65b0\u7684\u5bc6\u94a5\u3002");
      await loadEntries();
      byId("scanMessage").textContent = result.imported > 0
        ? "\u65b0\u589e\u5bfc\u5165 " + result.imported + " \u9879\uff0c\u5176\u4f59 " + result.skipped + " \u9879\u5df2\u5728\u4fdd\u9669\u5e93\u4e2d\u3002"
        : (result.found > 0 ? "\u53d1\u73b0\u7684\u5019\u9009\u90fd\u5df2\u5728\u4fdd\u9669\u5e93\u4e2d\u3002" : "\u672a\u53d1\u73b0\u65b0\u7684\u5bc6\u94a5\u3002");
      showToast(result.imported > 0 ? "\u5df2\u5bfc\u5165 " + result.imported + " \u9879\u3002" : "\u626b\u63cf\u5b8c\u6210\uff0c\u6ca1\u6709\u65b0\u5bc6\u94a5\u3002");
    } catch (error) {
      byId("scanMessage").textContent = error.message;
      showToast(error.message);
    } finally {
      setBusy(trigger, false);
    }
  }

  async function loadBackups() {
    try {
      var results = await Promise.all([api("/api/backups"), api("/api/backups/config")]);
      state.backups = results[0].items || [];
      var existingNames = new Set(state.backups.map(function (item) { return item.fileName; }));
      state.selectedBackups.forEach(function (name) {
        if (!existingNames.has(name)) state.selectedBackups.delete(name);
      });
      state.backupDirectory = results[1].backupDirectory || "";
      state.defaultBackupDirectory = results[1].defaultDirectory || "";
      if (document.activeElement !== byId("backupDirectory")) byId("backupDirectory").value = state.backupDirectory;
      byId("backupDirectoryNote").textContent = "\u5f53\u524d\u76ee\u5f55\uff1a" + state.backupDirectory + "\u3002\u66f4\u6539\u65f6\u4f1a\u590d\u5236\u73b0\u6709\u5907\u4efd\uff0c\u65e7\u76ee\u5f55\u6587\u4ef6\u4fdd\u7559\u3002";
      renderBackups();
    } catch (error) { showToast(error.message); }
  }

  async function saveBackupDirectory(directory) {
    setFormError("backupConfigMessage", "");
    try {
      var result = await api("/api/backups/config", {
        method: "POST",
        body: { directory: directory }
      });
      state.backupDirectory = result.backupDirectory;
      state.backups = result.items || [];
      byId("backupDirectory").value = state.backupDirectory;
      byId("backupDirectoryNote").textContent = "\u5f53\u524d\u76ee\u5f55\uff1a" + state.backupDirectory + "\u3002\u66f4\u6539\u65f6\u4f1a\u590d\u5236\u73b0\u6709\u5907\u4efd\uff0c\u65e7\u76ee\u5f55\u6587\u4ef6\u4fdd\u7559\u3002";
      renderBackups();
      showToast("\u5907\u4efd\u76ee\u5f55\u5df2\u66f4\u65b0\u3002");
    } catch (error) {
      setFormError("backupConfigMessage", error.message);
    }
  }

  async function importExternalBackup() {
    var file = byId("importBackupFile").files[0];
    if (!file) return;
    setFormError("backupConfigMessage", "");
    try {
      var response = await fetch("/api/backups/import", {
        method: "POST",
        credentials: "same-origin",
        cache: "no-store",
        headers: { "Content-Type": "application/octet-stream", "X-CSRF-Token": state.csrf },
        body: await file.arrayBuffer()
      });
      var payload = {};
      try { payload = await response.json(); } catch (ignore) { }
      if (!response.ok) throw new Error(payload.error || "\u5907\u4efd\u5bfc\u5165\u5931\u8d25\u3002");
      state.backups = payload.items || [];
      renderBackups();
      showToast("\u5df2\u5bfc\u5165\u5916\u90e8\u5907\u4efd\uff0c\u53ef\u5728\u5217\u8868\u4e2d\u9009\u62e9\u6062\u590d\u3002");
    } catch (error) {
      setFormError("backupConfigMessage", error.message);
    } finally {
      byId("importBackupFile").value = "";
    }
  }

  function renderBackups() {
    var body = byId("backupsBody");
    body.replaceChildren();
    byId("backupsEmpty").hidden = state.backups.length !== 0;
    document.querySelector(".backups-table").hidden = state.backups.length === 0;
    state.backups.forEach(function (backup) {
      var row = document.createElement("tr");
      var selectCell = node("td");
      var checkbox = document.createElement("input");
      checkbox.type = "checkbox";
      checkbox.className = "backup-checkbox";
      checkbox.dataset.fileName = backup.fileName;
      checkbox.checked = state.selectedBackups.has(backup.fileName);
      checkbox.setAttribute("aria-label", "\u9009\u62e9\u5907\u4efd " + formatDate(backup.createdAtUtc));
      selectCell.appendChild(checkbox);
      row.appendChild(selectCell);
      row.appendChild(node("td", "", formatDate(backup.createdAtUtc)));
      var kind = node("td");
      kind.appendChild(node("span", "provider-tag", backup.kind));
      row.appendChild(kind);
      row.appendChild(node("td", "source-cell", formatBytes(backup.size)));
      row.appendChild(node("td", "source-cell", backup.valid ? "\u53ef\u7528" : "\u65e0\u6cd5\u8bfb\u53d6"));
      var cell = node("td", "action-col");
      var actions = node("div", "row-actions");
      if (backup.valid) {
        var download = iconButton("\u4e0b\u8f7d\u5907\u4efd", "backup-download", backup.fileName, "download");
        var restore = iconButton("\u6062\u590d\u5907\u4efd", "backup-restore", backup.fileName, "restore");
        actions.appendChild(download);
        actions.appendChild(restore);
      } else {
        actions.appendChild(node("span", "source-cell", "\u4e0d\u53ef\u7528"));
      }
      actions.appendChild(iconButton("\u5220\u9664\u5907\u4efd", "backup-delete", backup.fileName, "delete"));
      cell.appendChild(actions);
      row.appendChild(cell);
      body.appendChild(row);
    });
    updateBackupSelectionUi();
  }

  function updateBackupSelectionUi() {
    var validNames = state.backups.map(function (item) { return item.fileName; });
    var selectedCount = validNames.filter(function (name) { return state.selectedBackups.has(name); }).length;
    var selectAll = byId("selectAllBackups");
    selectAll.checked = validNames.length > 0 && selectedCount === validNames.length;
    selectAll.indeterminate = selectedCount > 0 && selectedCount < validNames.length;
    byId("selectedBackupCount").textContent = selectedCount > 0 ? "\u5df2\u9009 " + selectedCount + " \u9879" : "\u672a\u9009\u62e9\u5907\u4efd";
    byId("deleteSelectedBackups").disabled = selectedCount === 0;
  }

  async function createBackup() {
    var trigger = byId("backupButton");
    setBusy(trigger, true, "\u5907\u4efd\u4e2d\u2026");
    try {
      var result = await api("/api/backups/create", { method: "POST", body: {} });
      state.backups = result.items || [];
      renderBackups();
      showToast("\u5df2\u521b\u5efa\u52a0\u5bc6\u5907\u4efd\u3002");
    } catch (error) { showToast(error.message); }
    finally { setBusy(trigger, false); }
  }

  async function downloadBackup(fileName) {
    try {
      var response = await fetch("/api/backups/download", {
        method: "POST",
        credentials: "same-origin",
        cache: "no-store",
        headers: { "Content-Type": "application/json", "X-CSRF-Token": state.csrf },
        body: JSON.stringify({ fileName: fileName })
      });
      if (!response.ok) {
        var payload = {};
        try { payload = await response.json(); } catch (ignore) { }
        throw new Error(payload.error || "\u4e0b\u8f7d\u5931\u8d25\u3002");
      }
      var blob = await response.blob();
      var url = URL.createObjectURL(blob);
      var link = document.createElement("a");
      link.href = url;
      link.download = fileName;
      document.body.appendChild(link);
      link.click();
      link.remove();
      window.setTimeout(function () { URL.revokeObjectURL(url); }, 1000);
    } catch (error) { showToast(error.message); }
  }

  async function restoreBackup(fileName) {
    var confirmed = await askConfirm(
      "\u6062\u590d\u8fd9\u4efd\u5907\u4efd\uff1f",
      "\u5f53\u524d\u8d26\u53f7\u3001\u5bc6\u7801\u548c\u5bc6\u94a5\u4f1a\u56de\u9000\u5230\u8be5\u5907\u4efd\u7684\u72b6\u6001\u3002\u6062\u590d\u524d\u4f1a\u5148\u4e3a\u5f53\u524d\u6570\u636e\u7559\u4e00\u4efd\u5907\u4efd\u3002",
      "\u6062\u590d"
    );
    if (!confirmed) return;
    try {
      await api("/api/backups/restore", { method: "POST", body: { fileName: fileName } });
      showToast("\u5df2\u6062\u590d\u5907\u4efd\uff0c\u8bf7\u91cd\u65b0\u8f93\u5165\u5bc6\u7801\u3002");
      showAuth("login");
    } catch (error) { showToast(error.message); }
  }

  async function deleteBackupFiles(fileNames) {
    if (!fileNames || !fileNames.length) return;
    var confirmed = await askConfirm(
      fileNames.length === 1 ? "\u5220\u9664\u8fd9\u4efd\u5907\u4efd\uff1f" : "\u5220\u9664\u9009\u4e2d\u7684 " + fileNames.length + " \u4efd\u5907\u4efd\uff1f",
      "\u5220\u9664\u540e\u8fd9\u4e9b\u5907\u4efd\u6587\u4ef6\u4e0d\u518d\u53ef\u6062\u590d\u3002\u5f53\u524d\u4fdd\u9669\u5e93\u4e3b\u6570\u636e\u4e0d\u53d7\u5f71\u54cd\u3002",
      "\u5220\u9664"
    );
    if (!confirmed) return;
    try {
      var result = await api("/api/backups/delete", {
        method: "POST",
        body: { fileNames: fileNames }
      });
      fileNames.forEach(function (name) { state.selectedBackups.delete(name); });
      state.backups = result.items || [];
      renderBackups();
      showToast("\u5df2\u5220\u9664 " + result.deleted + " \u4efd\u5907\u4efd\u3002");
    } catch (error) {
      showToast(error.message);
    }
  }

  async function changePassword(event) {
    event.preventDefault();
    setFormError("passwordError", "");
    var current = byId("currentPassword").value;
    var next = byId("newPassword").value;
    if (next !== byId("confirmNewPassword").value) {
      setFormError("passwordError", "\u4e24\u6b21\u8f93\u5165\u7684\u65b0\u5bc6\u7801\u4e0d\u4e00\u81f4\u3002");
      return;
    }
    var submit = event.submitter || event.target.querySelector('button[type="submit"]');
    setBusy(submit, true, "\u66f4\u65b0\u4e2d\u2026");
    try {
      var result = await api("/api/account/password", {
        method: "POST",
        body: { currentPassword: current, newPassword: next }
      });
      state.csrf = result.csrfToken;
      byId("passwordForm").reset();
      showToast("\u5bc6\u7801\u5df2\u66f4\u65b0\uff0c\u5176\u4ed6\u4f1a\u8bdd\u5df2\u9000\u51fa\u3002");
    } catch (error) {
      setFormError("passwordError", error.message);
    } finally { setBusy(submit, false); }
  }

  async function saveUsername(event) {
    event.preventDefault();
    setFormError("profileMessage", "");
    var submit = event.submitter || event.currentTarget.querySelector('button[type="submit"]');
    setBusy(submit, true, "\u4fdd\u5b58\u4e2d\u2026");
    try {
      var result = await api("/api/account/username", {
        method: "POST",
        body: { username: byId("accountUsername").value.trim() }
      });
      state.account = result.username;
      renderProfile();
      showToast("\u7528\u6237\u540d\u5df2\u66f4\u65b0\u3002");
    } catch (error) {
      setFormError("profileMessage", error.message);
    } finally {
      setBusy(submit, false);
    }
  }

  function avatarPreview(file) {
    return new Promise(function (resolve, reject) {
      if (!file || !/^image\/(png|jpeg|webp)$/.test(file.type)) {
        reject(new Error("\u8bf7\u9009\u62e9 PNG\u3001JPEG \u6216 WebP \u56fe\u7247\u3002"));
        return;
      }
      var objectUrl = URL.createObjectURL(file);
      var image = new Image();
      image.onload = function () {
        var size = 180;
        var canvas = document.createElement("canvas");
        canvas.width = size;
        canvas.height = size;
        var side = Math.min(image.naturalWidth, image.naturalHeight);
        canvas.getContext("2d").drawImage(
          image, (image.naturalWidth - side) / 2, (image.naturalHeight - side) / 2,
          side, side, 0, 0, size, size
        );
        URL.revokeObjectURL(objectUrl);
        resolve(canvas.toDataURL("image/jpeg", .84));
      };
      image.onerror = function () {
        URL.revokeObjectURL(objectUrl);
        reject(new Error("\u65e0\u6cd5\u8bfb\u53d6\u8be5\u56fe\u7247\u3002"));
      };
      image.src = objectUrl;
    });
  }

  async function uploadAvatar() {
    var file = byId("avatarFile").files[0];
    if (!file) return;
    setFormError("profileMessage", "");
    try {
      var dataUrl = await avatarPreview(file);
      await api("/api/account/avatar", { method: "POST", body: { dataUrl: dataUrl } });
      state.avatarDataUrl = dataUrl;
      renderProfile();
      showToast("\u5934\u50cf\u5df2\u66f4\u65b0\u3002");
    } catch (error) {
      setFormError("profileMessage", error.message);
    } finally {
      byId("avatarFile").value = "";
    }
  }

  async function resetAvatar() {
    setFormError("profileMessage", "");
    try {
      await api("/api/account/avatar", { method: "POST", body: { dataUrl: "" } });
      state.avatarDataUrl = "";
      renderProfile();
      showToast("\u5df2\u6062\u590d\u9ed8\u8ba4\u5934\u50cf\u3002");
    } catch (error) {
      setFormError("profileMessage", error.message);
    }
  }

  function navigate(view) {
    state.currentView = view;
    var titles = {
      keys: "API \u5bc6\u94a5",
      import: "\u540c\u6b65\u672c\u673a",
      backups: "\u5907\u4efd",
      security: "\u8d26\u53f7\u4e0e\u5b89\u5168",
      docs: "\u4f7f\u7528\u8bf4\u660e"
    };
    document.title = (titles[view] || "\u94a5\u5319\u7c3f") + " \u00b7 \u94a5\u5319\u7c3f";
    document.querySelectorAll(".view").forEach(function (section) { section.hidden = true; });
    var target = byId("view-" + view);
    if (target) target.hidden = false;
    document.querySelectorAll(".nav-item").forEach(function (item) {
      item.classList.toggle("active", item.dataset.view === view);
    });
    if (view === "backups") loadBackups();
  }

  async function logout() {
    try { await api("/api/logout", { method: "POST", body: {} }); } catch (ignore) { }
    showAuth("login");
  }

  async function init() {
    try {
      var status = await api("/api/status", { auth: false });
      state.port = status.port || state.port;
      byId("portLabel").textContent = String(state.port);
      if (!status.setup && status.authenticated) await enterApp(status);
      else showAuth(status.setup ? "setup" : "login");
    } catch (error) {
      var loading = byId("loadingScreen");
      loading.querySelector("span:last-child").textContent = error.message;
      var retry = node("button", "button secondary", "\u91cd\u65b0\u5c1d\u8bd5");
      retry.type = "button";
      retry.addEventListener("click", function () { window.location.reload(); });
      loading.appendChild(retry);
    }
  }

  byId("setupForm").addEventListener("submit", async function (event) {
    event.preventDefault();
    setFormError("setupError", "");
    var username = byId("setupUsername").value.trim();
    var password = byId("setupPassword").value;
    if (password.length < 10) { setFormError("setupError", "\u5bc6\u7801\u81f3\u5c11\u9700\u8981 10 \u4e2a\u5b57\u7b26\u3002"); return; }
    if (password !== byId("setupConfirm").value) { setFormError("setupError", "\u4e24\u6b21\u8f93\u5165\u7684\u5bc6\u7801\u4e0d\u4e00\u81f4\u3002"); return; }
    var submit = event.submitter || event.target.querySelector('button[type="submit"]');
    setBusy(submit, true, "\u6b63\u5728\u5efa\u7acb\u2026");
    try {
      var result = await api("/api/setup", { method: "POST", auth: false, body: { username: username, password: password } });
      byId("setupPassword").value = "";
      byId("setupConfirm").value = "";
      await enterApp({ csrfToken: result.csrfToken, port: state.port });
      showToast(result.imported > 0 ? "\u8bbe\u7f6e\u5b8c\u6210\uff0c\u5df2\u540c\u6b65 " + result.imported + " \u9879\u672c\u673a\u5bc6\u94a5\u3002" : "\u8bbe\u7f6e\u5b8c\u6210\u3002");
    } catch (error) {
      setFormError("setupError", error.message);
    } finally { setBusy(submit, false); }
  });

  byId("loginForm").addEventListener("submit", async function (event) {
    event.preventDefault();
    setFormError("loginError", "");
    var submit = event.submitter || event.target.querySelector('button[type="submit"]');
    setBusy(submit, true, "\u9a8c\u8bc1\u4e2d\u2026");
    try {
      var result = await api("/api/login", { method: "POST", auth: false, body: { password: byId("loginPassword").value } });
      byId("loginPassword").value = "";
      await enterApp({ csrfToken: result.csrfToken, port: state.port });
    } catch (error) {
      setFormError("loginError", error.message);
    } finally { setBusy(submit, false); }
  });

  document.querySelectorAll(".nav-item").forEach(function (item) {
    item.addEventListener("click", function () { navigate(item.dataset.view); });
  });
  byId("logoutButton").addEventListener("click", logout);
  byId("railAvatarButton").addEventListener("click", function () { navigate("security"); });
  byId("themeToggle").addEventListener("click", function () {
    if (window.KeymorraTheme) {
      window.KeymorraTheme.toggle();
      window.KeymorraTheme.syncLabel();
    }
  });
  byId("addEntryButton").addEventListener("click", function () { openEntryDialog(null); });
  byId("usernameForm").addEventListener("submit", saveUsername);
  byId("avatarUploadButton").addEventListener("click", function () { byId("avatarFile").click(); });
  byId("avatarFile").addEventListener("change", uploadAvatar);
  byId("avatarResetButton").addEventListener("click", resetAvatar);
  byId("entryForm").addEventListener("submit", saveEntry);
  byId("passwordForm").addEventListener("submit", changePassword);
  byId("scanButton").addEventListener("click", scanLocal);
  byId("backupButton").addEventListener("click", createBackup);
  byId("saveBackupDirectory").addEventListener("click", function () {
    saveBackupDirectory(byId("backupDirectory").value.trim());
  });
  byId("defaultBackupDirectory").addEventListener("click", function () {
    saveBackupDirectory(state.defaultBackupDirectory);
  });
  byId("importBackupButton").addEventListener("click", function () {
    byId("importBackupFile").click();
  });
  byId("importBackupFile").addEventListener("change", importExternalBackup);
  byId("entrySearch").addEventListener("input", renderEntries);
  byId("providerFilter").addEventListener("change", renderEntries);
  byId("toggleEntryKey").addEventListener("click", function () {
    var input = byId("entryKey");
    var showing = input.type === "text";
    input.type = showing ? "password" : "text";
    this.textContent = showing ? "\u663e\u793a" : "\u9690\u85cf";
    input.focus();
  });
  document.querySelectorAll("[data-close-dialog]").forEach(function (element) {
    element.addEventListener("click", function () {
      hideDialog(element.dataset.closeDialog);
      if (element.dataset.closeDialog === "entryDialog") byId("entryKey").value = "";
    });
  });
  document.querySelectorAll("dialog").forEach(function (dialog) {
    dialog.addEventListener("click", function (event) {
      if (event.target === dialog) {
        if (dialog.id === "confirmDialog") settleConfirm(false);
        else hideDialog(dialog.id);
      }
    });
  });
  byId("confirmDialog").addEventListener("cancel", function (event) {
    event.preventDefault();
    settleConfirm(false);
  });
  byId("confirmCancel").addEventListener("click", function () { settleConfirm(false); });
  byId("confirmAction").addEventListener("click", function () { settleConfirm(true); });
  byId("entriesBody").addEventListener("click", function (event) {
    var target = event.target.closest("button[data-action]");
    if (!target) return;
    var id = target.dataset.id;
    if (target.dataset.action === "reveal") revealEntry(id);
    else if (target.dataset.action === "copy") copyEntry(id);
    else if (target.dataset.action === "qr") showQr(id);
    else if (target.dataset.action === "edit") openEntryDialog(state.entries.find(function (item) { return item.id === id; }));
    else if (target.dataset.action === "delete") deleteEntry(id);
  });
  byId("backupsBody").addEventListener("click", function (event) {
    var target = event.target.closest("button[data-action]");
    if (!target) return;
    if (target.dataset.action === "backup-download") downloadBackup(target.dataset.id);
    else if (target.dataset.action === "backup-restore") restoreBackup(target.dataset.id);
    else if (target.dataset.action === "backup-delete") deleteBackupFiles([target.dataset.id]);
  });
  byId("backupsBody").addEventListener("change", function (event) {
    var target = event.target;
    if (!target || target.className !== "backup-checkbox") return;
    if (target.checked) state.selectedBackups.add(target.dataset.fileName);
    else state.selectedBackups.delete(target.dataset.fileName);
    updateBackupSelectionUi();
  });
  byId("selectAllBackups").addEventListener("change", function () {
    var checked = this.checked;
    state.backups.forEach(function (item) {
      if (checked) state.selectedBackups.add(item.fileName);
      else state.selectedBackups.delete(item.fileName);
    });
    renderBackups();
  });
  byId("deleteSelectedBackups").addEventListener("click", function () {
    deleteBackupFiles(state.backups.filter(function (item) {
      return state.selectedBackups.has(item.fileName);
    }).map(function (item) { return item.fileName; }));
  });

  init();
}());
