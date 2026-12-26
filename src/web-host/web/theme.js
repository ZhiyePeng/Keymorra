(function () {
  "use strict";

  var key = "api-vault-theme";

  function stored() {
    try { return localStorage.getItem(key); } catch (ignore) { return null; }
  }

  function preferred() {
    var query = new URLSearchParams(window.location.search).get("theme");
    if (query === "dark" || query === "light") return query;
    var saved = stored();
    if (saved === "dark" || saved === "light") return saved;
    return window.matchMedia && window.matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";
  }

  function apply(theme) {
    document.documentElement.dataset.theme = theme;
    document.documentElement.style.colorScheme = theme;
    var meta = document.querySelector('meta[name="theme-color"]');
    if (meta) meta.setAttribute("content", theme === "dark" ? "#042C33" : "#F6FBF9");
  }

  function set(theme, persist) {
    apply(theme);
    if (persist) {
      try { localStorage.setItem(key, theme); } catch (ignore) { }
    }
  }

  apply(preferred());

  window.KeymorraTheme = {
    current: function () { return document.documentElement.dataset.theme || "light"; },
    toggle: function () {
      var next = this.current() === "dark" ? "light" : "dark";
      set(next, true);
      return next;
    },
    syncLabel: function () {
      var button = document.getElementById("themeToggle");
      if (!button) return;
      var dark = this.current() === "dark";
      button.setAttribute("aria-label", dark ? "\u5207\u6362\u4e3a\u6d45\u8272\u6a21\u5f0f" : "\u5207\u6362\u4e3a\u6df1\u8272\u6a21\u5f0f");
      button.title = dark ? "\u5207\u6362\u4e3a\u6d45\u8272\u6a21\u5f0f" : "\u5207\u6362\u4e3a\u6df1\u8272\u6a21\u5f0f";
    }
  };

  window.addEventListener("DOMContentLoaded", function () { window.KeymorraTheme.syncLabel(); });
}());
