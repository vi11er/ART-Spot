(function () {
  "use strict";

  const RULE_TARGETS = [
    { key: "PID", label: "PID (Периметр)", subtypeHint: "pid", presetId: "intrusion" },
    { key: "LCD", label: "LCD (Линия)", subtypeHint: "lcd", presetId: "lcd" },
    { key: "SOD", label: "SOD (Предметы)", subtypeHint: "sod", presetId: "sod" },
    { key: "INTRUSION", label: "Intrusion (Вторжение)", subtypeHint: "intrusion", presetId: "intrusion" },
    { key: "ENTER_REGION", label: "Entrance (Вход)", subtypeHint: "region_entrance", presetId: "enter_exit" },
    { key: "EXIT_REGION", label: "Exiting (Выход)", subtypeHint: "region_exiting", presetId: "enter_exit" },
    { key: "PD_VD", label: "PD&VD (Люди и авто)", subtypeHint: "pd_vd", presetId: "pd_vd" }
  ];

  const LPR_MODES = [
    { id: "approach", label: "Приближение" },
    { id: "rotate", label: "Поворот" },
    { id: "night_glow", label: "Ночной" },
    { id: "static", label: "Статика" }
  ];

  const LPR_SPEEDS = [
    { val: 3, label: "3 с" },
    { val: 5, label: "5 с" },
    { val: 8, label: "8 с" }
  ];

  const LPR_SCALES = [
    { val: 0.65, label: "Мелкий" },
    { val: 1.0, label: "Средний" },
    { val: 1.35, label: "Крупный" }
  ];

  const LPR_BACKDROPS = [
    { id: "road", label: "Асфальт" },
    { id: "#ffffff", label: "Белый" },
    { id: "#6b7280", label: "Серый" },
    { id: "#000000", label: "Чёрный" }
  ];

  const LPR_REGIONS = [
    { id: "all", label: "Все" },
    { id: "ru", label: "Россия" },
    { id: "group:cis", label: "СНГ" },
    { id: "group:arab", label: "Арабские" },
    { id: "us", label: "США" },
    { id: "group:europe", label: "Европа" }
  ];

  const SVG_PLAY = '<svg viewBox="0 0 24 24" width="13" height="13" fill="currentColor" stroke="none"><polygon points="6 4 20 12 6 20 6 4"></polygon></svg>';
  const SVG_PLAY_LG = '<svg viewBox="0 0 24 24" width="18" height="18" fill="currentColor" stroke="none"><polygon points="7 4 20 12 7 20 7 4"></polygon></svg>';
  const SVG_PAUSE = '<svg viewBox="0 0 24 24" width="13" height="13" fill="currentColor" stroke="none"><rect x="6" y="4" width="4" height="16" rx="1"></rect><rect x="14" y="4" width="4" height="16" rx="1"></rect></svg>';
  const SVG_PAUSE_LG = '<svg viewBox="0 0 24 24" width="18" height="18" fill="currentColor" stroke="none"><rect x="6" y="5" width="4" height="14" rx="1"></rect><rect x="14" y="5" width="4" height="14" rx="1"></rect></svg>';
  const SVG_OK = '<svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><polyline points="20 6 9 17 4 12"></polyline></svg>';
  const SVG_FAIL = '<svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"><line x1="18" y1="6" x2="6" y2="18"></line><line x1="6" y1="6" x2="18" y2="18"></line></svg>';
  const SVG_WARN = '<svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M10.29 3.86L1.82 18a2 2 0 0 0 1.71 3h16.94a2 2 0 0 0 1.71-3L13.71 3.86a2 2 0 0 0-3.42 0z"></path><line x1="12" y1="9" x2="12" y2="13"></line><line x1="12" y1="17" x2="12.01" y2="17"></line></svg>';
  const SVG_INFO = '<svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="9"></circle><line x1="12" y1="8" x2="12" y2="8.01"></line><line x1="12" y1="12" x2="12" y2="16"></line></svg>';
  const SVG_EYE = '<svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" stroke-width="1.85" stroke-linecap="round" stroke-linejoin="round"><path d="M1 12s4-8 11-8 11 8 11 8-4 8-11 8-11-8-11-8z"></path><circle cx="12" cy="12" r="3"></circle></svg>';
  const SVG_EYE_OFF = '<svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" stroke-width="1.85" stroke-linecap="round" stroke-linejoin="round"><path d="M17.94 17.94A10.07 10.07 0 0 1 12 20c-7 0-11-8-11-8a18.45 18.45 0 0 1 5.06-5.94M9.9 4.24A9.12 9.12 0 0 1 12 4c7 0 11 8 11 8a18.5 18.5 0 0 1-2.16 3.19m-6.72-1.07a3 3 0 1 1-4.24-4.24"></path><line x1="1" y1="1" x2="23" y2="23"></line></svg>';
  const SVG_X = '<svg viewBox="0 0 24 24" width="14" height="14" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><line x1="18" y1="6" x2="6" y2="18"></line><line x1="6" y1="6" x2="18" y2="18"></line></svg>';
  const SVG_AUDIO = '<svg viewBox="0 0 24 24" width="22" height="22" fill="none" stroke="currentColor" stroke-width="1.75" stroke-linecap="round" stroke-linejoin="round"><polygon points="11 5 6 9 2 9 2 15 6 15 11 19 11 5"></polygon><path d="M15.54 8.46a5 5 0 0 1 0 7.07"></path><path d="M19.07 4.93a10 10 0 0 1 0 14.14"></path></svg>';
  const SVG_STAND_PLAY = '<svg viewBox="0 0 24 24" width="13" height="13" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polygon points="7 5 19 12 7 19 7 5"></polygon></svg>';
  const SVG_STAR_FILLED = '<svg viewBox="0 0 24 24" width="12" height="12" fill="currentColor" stroke="currentColor" stroke-width="1.5" stroke-linejoin="round"><polygon points="12 2 15.09 8.26 22 9.27 17 14.14 18.18 21.02 12 17.77 5.82 21.02 7 14.14 2 9.27 8.91 8.26 12 2"></polygon></svg>';
  const SVG_STAR_OUTLINE = '<svg viewBox="0 0 24 24" width="12" height="12" fill="none" stroke="currentColor" stroke-width="1.85" stroke-linejoin="round"><polygon points="12 2 15.09 8.26 22 9.27 17 14.14 18.18 21.02 12 17.77 5.82 21.02 7 14.14 2 9.27 8.91 8.26 12 2"></polygon></svg>';

  function cleanVariantLabel(label) {
    return String(label || "").replace(/\s*\(zen_[A-Za-z0-9_-]+\)\s*$/i, "").trim();
  }

  const GROUP_NAMES = {
    regions: "Регионы",
    russia: "Россия",
    all: "Все страны",
    cis: "СНГ и регионы",
    arab: "Арабские страны",
    usa: "США",
    europe: "Европа"
  };

  const state = {
    config: null,
    configPath: "",
    status: { Connected: false, Polling: false },
    events: [],
    selectedEventId: null,
    selectedEventDetail: null,
    showBoxOverlay: true,
    activeDetector: "ALL",
    searchText: "",
    hideNoise: true,
    diagnostics: [],
    presets: [],
    lprCatalog: { Countries: [], PlateTypes: [], Plates: [] },
    mediaRoots: [],
    mediaTree: [],
    expandedFolders: {},
    standState: { Mode: "idle", CurrentIndex: -1, TotalItems: 0 },
    standItems: [],
    standWin: null,
    sessionId: "default",
    isRemoteClient: (location.hostname !== "127.0.0.1" && location.hostname !== "localhost")
  };

  let standChannel = (typeof BroadcastChannel !== "undefined")
    ? new BroadcastChannel("detector_qa_lab_stand")
    : null;

  function getStandUrl() {
    if (state.sessionId && state.sessionId !== "default") {
      return window.location.origin + "/stand?sid=" + encodeURIComponent(state.sessionId);
    }
    return window.location.origin + "/stand";
  }

  function updateStandChannel() {
    if (typeof BroadcastChannel === "undefined") return;
    const chName = (state.sessionId && state.sessionId !== "default")
      ? ("detector_qa_lab_stand_" + state.sessionId)
      : "detector_qa_lab_stand";
    try { if (standChannel) standChannel.close(); } catch (_) {}
    standChannel = new BroadcastChannel(chName);
  }

  const $ = (id) => document.getElementById(id);

  async function api(url, opts) {
    const res = await fetch(url, opts || {});
    const text = await res.text();
    let data = {};
    try { data = text ? JSON.parse(text) : {}; } catch (e) { data = { raw: text }; }
    if (!res.ok) {
      throw new Error(data.error || ("HTTP " + res.status));
    }
    return data;
  }

  function toast(msg, type, actionLabel, actionFn) {
    const wrap = $("toastWrap");
    const el = document.createElement("div");
    el.className = "toast " + (type === "ok" ? "toast-ok" : type === "err" ? "toast-err" : "");
    const span = document.createElement("span");
    span.textContent = msg;
    el.appendChild(span);

    if (actionLabel && actionFn) {
      const btn = document.createElement("button");
      btn.className = "btn btn-sm";
      btn.textContent = actionLabel;
      btn.onclick = actionFn;
      el.appendChild(btn);
    }
    wrap.appendChild(el);
    setTimeout(() => { if (el.parentNode) el.parentNode.removeChild(el); }, 4500);
  }

  function esc(str) {
    return String(str == null ? "" : str)
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;")
      .replace(/"/g, "&quot;");
  }

  window.closeModal = function (id) {
    $(id).classList.remove("open");
  };

  function openModal(id) {
    $(id).classList.add("open");
  }

  document.querySelectorAll(".modal-backdrop").forEach((backdrop) => {
    backdrop.addEventListener("click", (e) => {
      if (e.target === backdrop) backdrop.classList.remove("open");
    });
  });
  function setCamPassVisible(visible) {
    const inp = $("camPass");
    const btn = $("btnToggleCamPass");
    if (!inp || !btn) return;
    inp.type = visible ? "text" : "password";
    btn.innerHTML = visible ? SVG_EYE_OFF : SVG_EYE;
    btn.classList.toggle("is-shown", !!visible);
    btn.setAttribute("aria-pressed", visible ? "true" : "false");
    const tip = visible ? "Скрыть пароль" : "Показать пароль";
    btn.setAttribute("aria-label", tip);
    btn.title = tip;
  }

  function toggleCamPopover(force) {
    const pop = $("camPopover");
    const btn = $("btnCamPopover");
    if (!pop || !btn) return;
    const open = typeof force === "boolean" ? force : !pop.classList.contains("open");
    pop.classList.toggle("open", open);
    btn.setAttribute("aria-expanded", open ? "true" : "false");
    if (!open) setCamPassVisible(false);
  }

  if ($("btnToggleCamPass")) {
    $("btnToggleCamPass").addEventListener("click", (e) => {
      e.stopPropagation();
      const inp = $("camPass");
      if (inp) setCamPassVisible(inp.type === "password");
    });
  }

  if ($("btnCamPopover")) {
    $("btnCamPopover").addEventListener("click", (e) => {
      e.stopPropagation();
      toggleCamPopover();
    });
  }
  document.addEventListener("click", (e) => {
    const pop = $("camPopover");
    const wrap = e.target.closest ? e.target.closest(".cam-popover-wrap") : null;
    if (pop && pop.classList.contains("open") && !wrap) {
      toggleCamPopover(false);
    }
  });
  document.addEventListener("keydown", (e) => {
    if (e.key === "Escape") {
      document.querySelectorAll(".modal-backdrop.open").forEach((m) => m.classList.remove("open"));
      toggleCamPopover(false);
      return;
    }
    const tag = (e.target && e.target.tagName) ? e.target.tagName.toUpperCase() : "";
    if (tag === "INPUT" || tag === "SELECT" || tag === "TEXTAREA") return;
    if (document.querySelector(".modal-backdrop.open")) return;
    const pop = $("camPopover");
    if (pop && pop.classList.contains("open")) return;
    const standTab = $("tab-stand");
    if (!standTab || !standTab.classList.contains("active")) return;
    if (e.key === "ArrowRight") {
      e.preventDefault();
      sendStandCommand({ action: "next" });
    } else if (e.key === "ArrowLeft") {
      e.preventDefault();
      sendStandCommand({ action: "prev" });
    }
  });

  // ==================== THEME & TABS ====================
  const THEME_LABELS = {
    dark: "Тёмная",
    light: "Светлая"
  };

  let settingsDraftTheme = "dark";

  function syncThemeOptButtons(theme) {
    const t = theme === "light" ? "light" : "dark";
    document.querySelectorAll(".theme-opt").forEach((b) => {
      b.classList.toggle("active", b.dataset.themeSet === t);
    });
  }

  function applyTheme(theme) {
    const t = theme === "light" ? "light" : "dark";
    document.documentElement.setAttribute("data-theme", t);
    try { localStorage.setItem("dqalab_theme_v2", t); } catch (_) {}
    syncThemeOptButtons(t);
    fetch("/api/ui/theme", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ theme: t })
    }).catch(() => {});
  }
  document.querySelectorAll(".theme-opt").forEach((b) => {
    b.addEventListener("click", () => {
      settingsDraftTheme = b.dataset.themeSet === "light" ? "light" : "dark";
      syncThemeOptButtons(settingsDraftTheme);
    });
  });
  applyTheme(document.documentElement.getAttribute("data-theme") || "dark");

  // ==================== OPTIONAL NEW YEAR MODE (SNOW & WINTER LOGO) ====================
  const snowState = { raf: 0, flakes: [], w: 0, h: 0 };

  function resizeSnowCanvas() {
    const c = $("snowCanvas");
    if (!c) return;
    snowState.w = window.innerWidth;
    snowState.h = window.innerHeight;
    c.width = snowState.w;
    c.height = snowState.h;
  }

  function startSnow() {
    const c = $("snowCanvas");
    if (!c || snowState.raf) return;
    resizeSnowCanvas();
    const ctx = c.getContext("2d");
    const count = 34;
    if (snowState.flakes.length === 0) {
      for (let i = 0; i < count; i++) {
        snowState.flakes.push({
          x: Math.random() * snowState.w,
          y: Math.random() * snowState.h,
          r: 1.1 + Math.random() * 2.1,
          vy: 0.35 + Math.random() * 0.65,
          vx: (Math.random() - 0.5) * 0.25,
          drift: Math.random() * Math.PI * 2,
          a: 0.28 + Math.random() * 0.42
        });
      }
    }
    const tick = () => {
      if (document.documentElement.getAttribute("data-newyear") !== "1") {
        snowState.raf = 0;
        ctx.clearRect(0, 0, c.width, c.height);
        return;
      }
      if (!document.hidden) {
        ctx.clearRect(0, 0, c.width, c.height);
        const isLight = document.documentElement.getAttribute("data-theme") === "light";
        for (let i = 0; i < snowState.flakes.length; i++) {
          const f = snowState.flakes[i];
          f.drift += 0.012;
          f.y += f.vy;
          f.x += f.vx + Math.sin(f.drift) * 0.22;
          if (f.y > snowState.h + 6) { f.y = -6; f.x = Math.random() * snowState.w; }
          if (f.x > snowState.w + 6) f.x = -6;
          if (f.x < -6) f.x = snowState.w + 6;
          ctx.beginPath();
          ctx.arc(f.x, f.y, f.r, 0, Math.PI * 2);
          ctx.fillStyle = isLight ? ("rgba(102, 150, 212, " + (f.a * 0.85).toFixed(2) + ")") : ("rgba(224, 242, 254, " + f.a.toFixed(2) + ")");
          ctx.fill();
        }
      }
      snowState.raf = requestAnimationFrame(tick);
    };
    snowState.raf = requestAnimationFrame(tick);
  }

  function stopSnow() {
    if (snowState.raf) { cancelAnimationFrame(snowState.raf); snowState.raf = 0; }
    const c = $("snowCanvas");
    if (c) {
      const ctx = c.getContext("2d");
      if (ctx) ctx.clearRect(0, 0, c.width, c.height);
    }
  }

  function isWinterSeason() {
    const m = new Date().getMonth();
    return m === 11 || m === 0;
  }

  function getWinterSeasonId() {
    const now = new Date();
    const m = now.getMonth();
    if (m === 11) return now.getFullYear() + "-12";
    if (m === 0) return (now.getFullYear() - 1) + "-12";
    return "";
  }

  let _lastWinterSeasonId = "";
  let _winterIntroPlayed = false;
  let _winterFlying = false;

  function triggerWinterIntroGlow() {
    const btn = $("btnQuickWinter");
    if (!btn) return;
    btn.classList.remove("winter-intro");
    void btn.offsetWidth;
    btn.classList.add("winter-intro");
    setTimeout(() => btn.classList.remove("winter-intro"), 1850);
  }

  function flySnowflakeToSettings(fromRect, toRect) {
    if (!fromRect || !toRect || !fromRect.width || !toRect.width) return;
    const p0x = fromRect.left + fromRect.width / 2;
    const p0y = fromRect.top + fromRect.height / 2;
    const p3x = toRect.left + toRect.width / 2;
    const p3y = toRect.top + toRect.height / 2;
    const p1x = p0x + 10;
    const p1y = Math.max(14, p0y - 30);
    const p2x = p3x + 4;
    const p2y = Math.max(14, p3y - 32);

    const el = document.createElement("div");
    el.className = "flying-snowflake-badge";
    el.style.left = (p0x - 16) + "px";
    el.style.top = (p0y - 16) + "px";
    el.innerHTML =
      '<svg viewBox="0 0 24 24" width="17" height="17" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round">' +
      '<line x1="2" y1="12" x2="22" y2="12"></line><line x1="12" y1="2" x2="12" y2="22"></line>' +
      '<path d="M20 16l-4-4 4-4"></path><path d="M4 8l4 4-4 4"></path>' +
      '<path d="M16 4l-4 4-4-4"></path><path d="M8 20l4-4 4 4"></path></svg>';
    document.body.appendChild(el);

    const frames = [];
    const steps = 12;
    for (let i = 0; i <= steps; i++) {
      const u = i / steps;
      const t = u < 0.5 ? (2 * u * u) : (1 - Math.pow(-2 * u + 2, 2) / 2);
      const inv = 1 - t;
      const x = inv * inv * inv * p0x + 3 * inv * inv * t * p1x + 3 * inv * t * t * p2x + t * t * t * p3x;
      const y = inv * inv * inv * p0y + 3 * inv * inv * t * p1y + 3 * inv * t * t * p2y + t * t * t * p3y;
      const scale = t < 0.28 ? (1.08 + 0.16 * (t / 0.28)) : (1.24 - 0.90 * ((t - 0.28) / 0.72));
      const deg = 220 * t;
      const opacity = t < 0.76 ? 1 : Math.max(0, 1 - (t - 0.76) / 0.24);
      frames.push({
        transform: "translate(" + (x - p0x).toFixed(1) + "px, " + (y - p0y).toFixed(1) + "px) scale(" + scale.toFixed(2) + ") rotate(" + deg.toFixed(0) + "deg)",
        opacity: opacity
      });
    }

    if (el.animate) {
      const anim = el.animate(frames, { duration: 560, easing: "linear", fill: "forwards" });
      anim.onfinish = () => el.remove();
    } else {
      setTimeout(() => el.remove(), 580);
    }

    setTimeout(() => {
      const gear = $("btnSettings");
      if (!gear) return;
      gear.classList.remove("settings-absorb");
      void gear.offsetWidth;
      gear.classList.add("settings-absorb");
      setTimeout(() => gear.classList.remove("settings-absorb"), 520);
    }, 460);
  }

  function acceptWinterWithFlight() {
    const wrap = $("winterBtnWrap");
    const btn = $("btnQuickWinter");
    const gear = $("btnSettings");
    const fromRect = (btn && wrap && wrap.style.display !== "none") ? btn.getBoundingClientRect() : null;
    const toRect = gear ? gear.getBoundingClientRect() : null;

    const canFly = !!(fromRect && toRect && fromRect.width && toRect.width);
    if (canFly && wrap) {
      _winterFlying = true;
      wrap.style.visibility = "hidden";
      wrap.style.pointerEvents = "none";
    }

    setWinterHintOpen(false);
    markWinterHintSeen(true);
    applyNewYearMode(true);
    if (!state.isRemoteClient) {
      api("/api/ui/prefs", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ newYearMode: true, snowHintSeenSeason: getWinterSeasonId() })
      }).catch(() => {});
    }
    if (canFly) {
      flySnowflakeToSettings(fromRect, toRect);
      setTimeout(() => {
        _winterFlying = false;
        if (wrap) {
          wrap.style.visibility = "";
          wrap.style.pointerEvents = "";
        }
        syncWinterButton();
      }, 860);
    } else {
      syncWinterButton();
    }
  }

  function isWinterHintUnseen() {
    const sid = getWinterSeasonId();
    if (!sid) return false;
    let ls = "";
    try { ls = localStorage.getItem("dqalab_snow_hint_season") || ""; } catch (_) {}
    if (ls.toLowerCase() === sid.toLowerCase()) return false;
    const cfgSeen = (state && state.config && state.config.SnowHintSeenSeason) ? String(state.config.SnowHintSeenSeason) : "";
    if (!state.isRemoteClient && cfgSeen.toLowerCase() === sid.toLowerCase()) return false;
    return true;
  }

  function markWinterHintSeen(persistApi) {
    const sid = getWinterSeasonId();
    if (!sid) return;
    try { localStorage.setItem("dqalab_snow_hint_season", sid); } catch (_) {}
    if (state && state.config) state.config.SnowHintSeenSeason = sid;
    if (persistApi && !state.isRemoteClient) {
      api("/api/ui/prefs", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ snowHintSeenSeason: sid })
      }).catch(() => {});
    }
  }

  function setWinterHintOpen(open) {
    const pop = $("winterHintPopover");
    if (!pop) return;
    if (open && $("camPopover")) $("camPopover").classList.remove("open");
    pop.classList.toggle("open", !!open);
  }

  function syncWinterButton() {
    if (_winterFlying) return;
    const wrap = $("winterBtnWrap");
    const btn = $("btnQuickWinter");
    const dot = $("winterNewDot");
    if (!wrap || !btn) return;
    const isOn = document.documentElement.getAttribute("data-newyear") === "1";
    const showBannerIcon = isWinterSeason() && !isOn && isWinterHintUnseen();
    wrap.style.display = showBannerIcon ? "" : "none";
    btn.classList.toggle("winter-on", false);
    btn.classList.toggle("winter-new", showBannerIcon);
    if (dot) dot.style.display = showBannerIcon ? "" : "none";
    if (!showBannerIcon) {
      setWinterHintOpen(false);
      return;
    }
    btn.setAttribute("data-tip", "Открылась снежная тема (декабрь – январь)");
  }

  function dismissWinterHint(markSeen) {
    setWinterHintOpen(false);
    if (markSeen) markWinterHintSeen(true);
    syncWinterButton();
  }

  function checkSeasonRollover(showPromptIfUnseen) {
    const cur = getWinterSeasonId();
    const changed = cur !== _lastWinterSeasonId;
    _lastWinterSeasonId = cur;
    if (!cur) {
      _winterIntroPlayed = false;
      if (document.documentElement.getAttribute("data-newyear") === "1") {
        applyNewYearMode(false);
      }
      syncWinterButton();
      return;
    }
    syncWinterButton();
    const isOn = document.documentElement.getAttribute("data-newyear") === "1";
    if ((showPromptIfUnseen || changed) && !isOn && isWinterHintUnseen()) {
      setWinterHintOpen(true);
      if (changed || !_winterIntroPlayed) {
        _winterIntroPlayed = true;
        triggerWinterIntroGlow();
      }
    }
  }

  function applyNewYearMode(enabled) {
    const allowed = isWinterSeason();
    const on = allowed && !!enabled;
    if ($("winterToggleRow")) $("winterToggleRow").style.display = allowed ? "" : "none";
    if (on) {
      document.documentElement.setAttribute("data-newyear", "1");
    } else {
      document.documentElement.removeAttribute("data-newyear");
    }
    if (allowed) {
      try { localStorage.setItem("dqalab_newyear", on ? "1" : "0"); } catch (_) {}
    }
    document.querySelectorAll(".brand-logo-img").forEach((img) => {
      img.src = on ? "/logo_winter.png?v=2" : "/logo.png?v=3";
    });
    if ($("chkNewYearMode")) $("chkNewYearMode").checked = on;
    if (on) {
      setWinterHintOpen(false);
      startSnow();
    } else {
      stopSnow();
    }
    syncWinterButton();
  }

  if ($("btnQuickWinter")) {
    $("btnQuickWinter").addEventListener("click", (e) => {
      e.stopPropagation();
      if (!isWinterSeason()) return;
      const pop = $("winterHintPopover");
      if (pop && !pop.classList.contains("open")) {
        setWinterHintOpen(true);
      } else {
        acceptWinterWithFlight();
      }
    });
  }
  if ($("btnWinterHintEnable")) {
    $("btnWinterHintEnable").addEventListener("click", () => acceptWinterWithFlight());
  }
  if ($("btnWinterHintLater")) $("btnWinterHintLater").addEventListener("click", () => dismissWinterHint(true));
  if ($("btnWinterHintClose")) $("btnWinterHintClose").addEventListener("click", () => dismissWinterHint(true));
  document.addEventListener("click", (e) => {
    const pop = $("winterHintPopover");
    const wrap = $("winterBtnWrap");
    if (pop && pop.classList.contains("open") && wrap && !wrap.contains(e.target)) {
      dismissWinterHint(true);
    }
  });
  document.addEventListener("keydown", (e) => {
    const pop = $("winterHintPopover");
    if (e.key === "Escape" && pop && pop.classList.contains("open")) {
      dismissWinterHint(true);
    }
  });

  window.addEventListener("resize", resizeSnowCanvas);
  applyNewYearMode(document.documentElement.getAttribute("data-newyear") === "1");
  setInterval(() => { if (!document.hidden) checkSeasonRollover(false); }, 60000);

  document.querySelectorAll(".tab-btn").forEach((btn) => {
    btn.addEventListener("click", () => {
      document.querySelectorAll(".tab-btn").forEach((b) => b.classList.remove("active"));
      document.querySelectorAll(".tab-pane").forEach((p) => p.classList.remove("active"));
      btn.classList.add("active");
      $("tab-" + btn.dataset.tab).classList.add("active");
      if ($("pageTitle")) {
        const titles = { stand: "Стенд прогона", lpr_bbox: "LPR BBox", rule_check: "Правила Rule", logs: "Журнал логов" };
        $("pageTitle").textContent = titles[btn.dataset.tab] || "Стенд прогона";
      }
      if (btn.dataset.tab === "lpr_bbox") {
        renderLprSuite();
      } else if (btn.dataset.tab === "rule_check") {
        renderRuleSuite();
      } else if (btn.dataset.tab === "logs") {
        loadLogs();
      }
    });
  });

  // ==================== CAMERA BAR ====================
  function updateCamPill() {
    const dot = $("camStatusDot");
    const txt = $("camPillText");
    const btn = $("btnCamPopover");
    if (!dot || !txt || !btn) return;
    const st = state.status || {};
    const sel = $("camProfileSelect");
    const cams = (state.config && state.config.Cameras) || [];
    const selCam = sel ? cams.find((c) => c.Id === sel.value) : null;
    const ip = ($("camIp") && $("camIp").value.trim()) || st.CameraIp || (selCam && selCam.Ip) || "";
    const labelName = (st.Connected && (st.DeviceModel || st.DeviceType)) || (selCam && selCam.Name) || "";

    if (st.Connecting) {
      dot.className = "dot dot-yellow";
      txt.textContent = ip ? ("Подключение · " + ip) : "Подключение...";
    } else if (st.Connected) {
      dot.className = "dot dot-green";
      txt.textContent = (labelName && labelName !== ip) ? (labelName + " · " + ip) : (ip || "Подключено");
    } else if (st.LastError) {
      dot.className = "dot dot-red";
      txt.textContent = ip ? ("Ошибка · " + ip) : "Ошибка камеры";
    } else {
      dot.className = "dot";
      txt.textContent = (labelName && ip && labelName !== ip)
        ? (labelName + " · " + ip)
        : (ip || "Подключить камеру");
    }
    btn.title = txt.textContent;
  }

  function renderCameraProfiles() {
    const sel = $("camProfileSelect");
    const cams = (state.config && state.config.Cameras) || [];
    const curVal = sel.value || (state.config && state.config.LastCameraId) || "";
    sel.innerHTML = '<option value="">— Новая камера —</option>';
    cams.forEach((c) => {
      const opt = document.createElement("option");
      opt.value = c.Id;
      opt.textContent = (c.Name && c.Name !== c.Ip) ? (c.Name + " (" + c.Ip + ")") : c.Ip;
      sel.appendChild(opt);
    });
    if (curVal && cams.some((c) => c.Id === curVal)) {
      sel.value = curVal;
      fillCameraInputs(cams.find((c) => c.Id === curVal));
    }
    updateCamPill();
  }

  function fillCameraInputs(cam) {
    if (!cam) return;
    $("camProto").value = cam.Protocol || "http";
    $("camIp").value = cam.Ip || "";
    $("camPort").value = cam.Port || 80;
    $("camUser").value = cam.Username || "admin";
    $("camPass").value = cam.Password || "";
    updateCamPill();
  }

  $("camProfileSelect").addEventListener("change", () => {
    setCamPassVisible(false);
    const id = $("camProfileSelect").value;
    const cams = (state.config && state.config.Cameras) || [];
    const cam = cams.find((c) => c.Id === id);
    if (cam) fillCameraInputs(cam);
    else updateCamPill();
  });
  if ($("camIp")) $("camIp").addEventListener("input", updateCamPill);

  $("btnSaveCam").addEventListener("click", async () => {
    const ip = $("camIp").value.trim();
    if (!ip) { toast("Введите IP камеры", "err"); return; }
    const existingId = $("camProfileSelect").value;
    const cams = (state.config && state.config.Cameras) || [];
    const existing = cams.find((c) => c.Id === existingId);
    const defaultName = existing ? existing.Name : ((state.status && state.status.SiteVersion) || ip);
    const name = prompt("Название профиля камеры:", defaultName);
    if (name === null) return;

    try {
      const res = await api("/api/cameras", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          Id: existingId || "",
          Name: name.trim() || ip,
          Ip: ip,
          Port: parseInt($("camPort").value, 10) || 80,
          Protocol: $("camProto").value,
          Username: $("camUser").value.trim() || "admin",
          Password: $("camPass").value
        })
      });
      state.config.Cameras = res.cameras || [];
      state.config.LastCameraId = res.camera.Id;
      renderCameraProfiles();
      $("camProfileSelect").value = res.camera.Id;
      toast("Профиль камеры сохранён", "ok");
    } catch (e) {
      toast("Ошибка сохранения: " + e.message, "err");
    }
  });

  $("btnDelCam").addEventListener("click", async () => {
    const id = $("camProfileSelect").value;
    if (!id) { toast("Выберите сохранённый профиль", "err"); return; }
    if (!confirm("Удалить выбранный профиль камеры?")) return;
    try {
      const res = await api("/api/cameras/" + encodeURIComponent(id), { method: "DELETE" });
      state.config.Cameras = res.cameras || [];
      state.config.LastCameraId = "";
      $("camProfileSelect").value = "";
      renderCameraProfiles();
      toast("Профиль удалён", "ok");
    } catch (e) {
      toast("Ошибка удаления: " + e.message, "err");
    }
  });

  $("btnConnect").addEventListener("click", async () => {
    if (state.status.Connected || state.status.Connecting) {
      await api("/api/camera/disconnect", { method: "POST" });
      return;
    }
    const ip = $("camIp").value.trim();
    if (!ip) { toast("Укажите IP камеры", "err"); return; }
    state.status.Connecting = true;
    applyStatus(state.status);
    try {
      const st = await api("/api/camera/connect", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          ip: ip,
          port: parseInt($("camPort").value, 10) || 80,
          protocol: $("camProto").value,
          username: $("camUser").value.trim() || "admin",
          password: $("camPass").value,
          startMonitor: true
        })
      });
      applyStatus(st);
      if (st.Connected) {
        toast("Подключено к " + st.CameraIp, "ok");
        syncEnvFromStatus(st);
        probeCamera(true);
      } else if (st.LastError) {
        toast(st.LastError, "err");
      }
    } catch (e) {
      state.status.Connecting = false;
      applyStatus(state.status);
      toast("Ошибка: " + e.message, "err");
    }
  });

  function applyStatus(st) {
    const wasConnected = !!(state.status && state.status.Connected);
    state.status = st || {};
    const btnConn = $("btnConnect");
    const pollBtns = [$("btnLprTogglePoll"), $("btnRuleTogglePoll")].filter(Boolean);

    if (st.Connecting) {
      btnConn.textContent = "Отмена";
      btnConn.className = "btn btn-warn";
      pollBtns.forEach((b) => { b.disabled = true; });
    } else if (st.Connected) {
      btnConn.textContent = "Отключить";
      btnConn.className = "btn btn-danger";
      pollBtns.forEach((b) => { b.disabled = false; });
      syncEnvFromStatus(st);
      if (!wasConnected) toggleCamPopover(false);
    } else {
      btnConn.textContent = "Подключиться";
      btnConn.className = "btn btn-primary";
      pollBtns.forEach((b) => { b.disabled = true; });
    }

    pollBtns.forEach((b) => {
      if (st.Polling) {
        b.innerHTML = SVG_PAUSE + "<span>Стоп опроса</span>";
        b.className = "btn btn-warn btn-sm";
      } else {
        b.innerHTML = SVG_PLAY + "<span>Старт опроса</span>";
        b.className = "btn btn-success btn-sm";
      }
    });

    const parts = [];
    if (st.DeviceModel || st.DeviceType) parts.push(st.DeviceModel || st.DeviceType);
    if (st.FirmwareVersion) parts.push(st.FirmwareVersion);
    if (parts.length === 0 && st.SiteVersion) parts.push(st.SiteVersion);
    $("camModelText").textContent = st.Connected ? parts.join(" · ") : "";
    $("hbText").textContent = "";
    $("errText").textContent = st.LastError || "";
    const evTxt = state.events.length > 0 ? ("Событий: " + state.events.length) : "";
    if ($("readerText")) $("readerText").textContent = evTxt;
    if ($("standEventStat")) $("standEventStat").textContent = evTxt;
    updateCamPill();

    if (st.Connected && st.HasEnabledSnapshot && Array.isArray(st.EnabledDetectors)) {
      const enabledMap = {};
      st.EnabledDetectors.forEach((k) => { enabledMap[String(k || "").toUpperCase()] = true; });
      let capsChanged = false;
      const syncKeys = ["LPR", "PID", "LCD", "SOD", "INTRUSION", "ENTER_REGION", "EXIT_REGION", "PD_VD"];
      syncKeys.forEach((k) => {
        const cap = suiteState.caps[k];
        if (cap && cap.Supported === "yes") {
          const isOn = !!enabledMap[k];
          if (cap.Enabled !== isOn) {
            cap.Enabled = isOn;
            capsChanged = true;
          }
        }
      });
      if (capsChanged) renderCheckSuites();
    }
  }

  function syncEnvFromStatus(st) {
    if (!st) return;
    const label = [st.DeviceModel || st.DeviceType || "", st.FirmwareVersion || ""].filter(Boolean).join(" ").trim() || st.SiteVersion || "";
    if (!label) return;
    if ($("lprEnvInput") && !$("lprEnvInput").value.trim()) $("lprEnvInput").value = label;
    if ($("ruleEnvInput") && !$("ruleEnvInput").value.trim()) $("ruleEnvInput").value = label;
  }

  function togglePolling() {
    const url = state.status.Polling ? "/api/monitor/stop" : "/api/monitor/start";
    api(url, { method: "POST" }).then(applyStatus).catch((e) => toast("Ошибка: " + e.message, "err"));
  }

  function upsertEventInMemory(ev) {
    if (!ev || !ev.Id) return false;
    if (state.events.some((x) => x.Id === ev.Id)) return false;
    state.events.unshift(ev);
    if (state.events.length > 500) state.events.length = 500;
    return true;
  }

  function renderEventList() {
    renderCheckSuites();
  }

  // ==================== DETECTOR PRESETS & CONSOLE ====================
  const PRESET_ICONS = {
    lcd: {
      tone: "ico-violet",
      svg: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M3 16c2.5-5 5-5 7.5 0s5 5 7.5 0 3-5 3-5"></path><line x1="2" y1="12" x2="22" y2="12" stroke-dasharray="2 3"></line></svg>'
    },
    qd: {
      tone: "ico-cyan",
      svg: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="7" cy="7" r="2.2"></circle><circle cx="15" cy="7" r="2.2"></circle><path d="M4 18v-2a3 3 0 0 1 6 0v2"></path><path d="M12 18v-2a3 3 0 0 1 6 0v2"></path><polyline points="19 4 21 6 19 8"></polyline></svg>'
    },
    intrusion: {
      tone: "ico-amber",
      svg: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M10.29 3.86L1.82 18a2 2 0 0 0 1.71 3h16.94a2 2 0 0 0 1.71-3L13.71 3.86a2 2 0 0 0-3.42 0z"></path><line x1="12" y1="9" x2="12" y2="13"></line><line x1="12" y1="17" x2="12.01" y2="17"></line></svg>'
    },
    enter_exit: {
      tone: "ico-amber",
      svg: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M14 3h5a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2h-5"></path><polyline points="10 17 15 12 10 7"></polyline><line x1="15" y1="12" x2="3" y2="12"></line></svg>'
    },
    cc: {
      tone: "ico-violet",
      svg: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="4" width="18" height="16" rx="2.5"></rect><path d="M8 9v6M12 11v4M16 8v7"></path></svg>'
    },
    cd: {
      tone: "ico-violet",
      svg: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M17 21v-2a4 4 0 0 0-4-4H5a4 4 0 0 0-4 4v2"></path><circle cx="9" cy="7" r="3.5"></circle><path d="M23 21v-2a4 4 0 0 0-3-3.87"></path><path d="M16 3.13a3.5 3.5 0 0 1 0 6.75"></path></svg>'
    },
    heatmap: {
      tone: "ico-coral",
      svg: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M14 14.76V3.5a2.5 2.5 0 0 0-5 0v11.26a4.5 4.5 0 1 0 5 0z"></path></svg>'
    },
    pd_vd: {
      tone: "ico-cyan",
      svg: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="6.5" cy="17.5" r="2.5"></circle><circle cx="17.5" cy="17.5" r="2.5"></circle><path d="M4 17.5H2v-4l3-5h9l3 5h3v4h-2"></path></svg>'
    },
    fd: {
      tone: "ico-violet",
      svg: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M4 7V5a2 2 0 0 1 2-2h2M20 7V5a2 2 0 0 0-2-2h-2M4 17v2a2 2 0 0 0 2 2h2M20 17v2a2 2 0 0 1-2 2h-2"></path><circle cx="12" cy="10" r="2.6"></circle><path d="M8.5 17a4.5 4.5 0 0 1 7 0"></path></svg>'
    },
    lpr: {
      tone: "ico-cyan",
      svg: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="2" y="7" width="20" height="10" rx="2"></rect><line x1="6" y1="12" x2="10" y2="12"></line><line x1="13" y1="12" x2="18" y2="12"></line></svg>'
    },
    fall: {
      tone: "ico-amber",
      svg: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="17" cy="6" r="2.2"></circle><path d="M5 19h14"></path><path d="M7 15l5-5 4 3 3 2"></path></svg>'
    },
    fire_smoke: {
      tone: "ico-coral",
      svg: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M8.5 14.5A4.5 4.5 0 0 0 16 12c0-2.5-1.8-4.5-3-6.5-1.2 2-3.5 3.5-3.5 6.5"></path><path d="M12 22a7 7 0 0 0 7-7c0-4-3-7.5-5.5-10.5C11 7.5 8 10 8 15a7 7 0 0 0 4 7z"></path></svg>'
    },
    rsd: {
      tone: "ico-green",
      svg: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polygon points="11 5 6 9 2 9 2 15 6 15 11 19 11 5"></polygon><path d="M15.54 8.46a5 5 0 0 1 0 7.07"></path><path d="M19.07 4.93a10 10 0 0 1 0 14.14"></path></svg>'
    },
    sod: {
      tone: "ico-violet",
      svg: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="7" width="18" height="13" rx="2"></rect><path d="M8 7V5a2 2 0 0 1 2-2h4a2 2 0 0 1 2 2v2"></path></svg>'
    },
    transport: {
      tone: "ico-cyan",
      svg: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="5.5" cy="17.5" r="2.5"></circle><circle cx="18.5" cy="17.5" r="2.5"></circle><path d="M15 6h-5l-3 11.5M15 6l3.5 11.5M8 11h8"></path></svg>'
    },
    vehicle_attrs: {
      tone: "ico-amber",
      svg: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="13.5" cy="6.5" r=".5" fill="currentColor"></circle><circle cx="17.5" cy="10.5" r=".5" fill="currentColor"></circle><circle cx="8.5" cy="7.5" r=".5" fill="currentColor"></circle><circle cx="6.5" cy="12.5" r=".5" fill="currentColor"></circle><path d="M12 2C6.5 2 2 6.5 2 12s4.5 10 10 10c.926 0 1.648-.746 1.648-1.688 0-.437-.18-.835-.437-1.125-.29-.289-.438-.652-.438-1.125a1.64 1.64 0 0 1 1.668-1.668h1.996c3.051 0 5.555-2.503 5.555-5.554C21.965 6.012 17.461 2 12 2z"></path></svg>'
    },
    human_attrs: {
      tone: "ico-violet",
      svg: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="5" r="2.5"></circle><path d="M9 10h6l1 6h-2v5h-4v-5H8l1-6z"></path></svg>'
    }
  };
  const DEFAULT_PRESET_ICON = {
    tone: "ico-violet",
    svg: '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><circle cx="12" cy="12" r="8"></circle><circle cx="12" cy="12" r="3"></circle></svg>'
  };

  function makePresetCard(p, isExtra) {
    const card = document.createElement("button");
    card.className = "preset-card" + (isExtra ? " extra-card" : "") + (state.standState.ActivePresetId === p.Id ? " active" : "");
    card.title = p.Description || "";
    card.onclick = () => launchPreset(p.Id, "");

    const defVar = (p.Variants || []).find((v) => v.IsFavorite) || (p.Variants && p.Variants[0]) || null;
    const cList = (state.lprCatalog && state.lprCatalog.Countries) || [];
    const cCount = Math.max(0, cList.filter((c) => c.Id !== "all").length);
    const pCount = (state.lprCatalog && state.lprCatalog.Plates && state.lprCatalog.Plates.length) || 0;
    const countBadge = p.Id === "lpr"
      ? (cCount > 0 ? (cCount + " стран · " + pCount + " фото") : "Номера")
      : (defVar && defVar.ItemCount > 1 ? (defVar.ItemCount + " шт.")
      : (p.Kind === "video" ? "Видео ∞" : p.Kind === "audio" ? "Звук" : "Слайд"));

    const ico = PRESET_ICONS[p.Id] || DEFAULT_PRESET_ICON;

    const rawDefLabel = defVar ? defVar.Label : "";
    const defLabel = cleanVariantLabel(rawDefLabel);
    card.innerHTML =
      '<div class="preset-head">' +
        '<span class="preset-icon-badge">' + ico.svg + '</span>' +
        '<span class="pill pill-code">' + esc(p.Code) + '</span>' +
      '</div>' +
      '<div class="preset-title">' + esc(p.Title) + '</div>' +
      '<div class="preset-foot" title="' + esc(rawDefLabel + ' · ' + countBadge) + '">' + esc(defLabel) + ' · ' + esc(countBadge) + '</div>';

    return card;
  }

  function renderPresetsGrid() {
    const container = $("presetsGrid");
    const list = state.presets || [];
    if (list.length === 0) {
      container.className = "presets-grid";
      container.innerHTML = '<div class="empty-box">Пресеты не найдены (проверьте <code>media/presets.json</code>).</div>';
      return;
    }

    container.className = "presets-sections";
    container.innerHTML = "";

    const detectorsList = list.filter((p) => (p.Category || "detectors") !== "extra");
    const extraList = list.filter((p) => (p.Category || "detectors") === "extra");

    if (detectorsList.length > 0) {
      const h1 = document.createElement("div");
      h1.className = "preset-section-head";
      h1.innerHTML =
        '<span class="section-title-group">' +
          '<svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" stroke-width="1.85" style="color:var(--time);"><circle cx="12" cy="12" r="9"></circle><circle cx="12" cy="12" r="4"></circle><circle cx="12" cy="12" r="1" fill="currentColor"></circle></svg>' +
          '<span>Детекторы</span>' +
        '</span>' +
        '<span class="pill">' + detectorsList.length + '</span>';
      container.appendChild(h1);

      const g1 = document.createElement("div");
      g1.className = "presets-grid";
      detectorsList.forEach((p) => g1.appendChild(makePresetCard(p, false)));
      container.appendChild(g1);
    }

    if (extraList.length > 0) {
      const div = document.createElement("div");
      div.className = "preset-section-divider";
      const h2 = document.createElement("div");
      h2.className = "preset-section-head";
      h2.innerHTML =
        '<span class="section-title-group">' +
          '<svg viewBox="0 0 24 24" width="15" height="15" fill="none" stroke="currentColor" stroke-width="1.85" style="color:var(--time);"><circle cx="12" cy="12" r="3"></circle><path d="M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 1 1-2.83 2.83l-.06-.06a1.65 1.65 0 0 0-1.82-.33 1.65 1.65 0 0 0-1 1.51V21a2 2 0 1 1-4 0v-.09A1.65 1.65 0 0 0 9 19.4a1.65 1.65 0 0 0-1.82.33l-.06.06a2 2 0 1 1-2.83-2.83l.06-.06a1.65 1.65 0 0 0 .33-1.82 1.65 1.65 0 0 0-1.51-1H3a2 2 0 1 1 0-4h.09A1.65 1.65 0 0 0 4.6 9a1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 1 1 2.83-2.83l.06.06a1.65 1.65 0 0 0 1.82.33H9a1.65 1.65 0 0 0 1-1.51V3a2 2 0 1 1 4 0v.09a1.65 1.65 0 0 0 1 1.51 1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 1 1 2.83 2.83l-.06.06a1.65 1.65 0 0 0-.33 1.82V9c.26.6.77 1 1.51 1H21a2 2 0 1 1 0 4h-.09a1.65 1.65 0 0 0-1.51 1z"></path></svg>' +
          '<span>Атрибуты</span>' +
        '</span>' +
        '<span class="pill">' + extraList.length + '</span>';
      div.appendChild(h2);
      container.appendChild(div);

      const g2 = document.createElement("div");
      g2.className = "presets-grid";
      extraList.forEach((p) => g2.appendChild(makePresetCard(p, true)));
      container.appendChild(g2);
    }
  }

  async function launchPreset(presetId, variantId) {
    if ($("chkAutoOpenStand").checked && (!state.standWin || state.standWin.closed)) {
      openStandWindow();
    }
    await sendStandCommand({
      action: "launch_preset",
      presetId: presetId,
      variantId: variantId || ""
    });
  }

  async function setFavoriteVariant(presetId, variantId, label) {
    try {
      const res = await api("/api/presets/favorite", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ presetId: presetId, variantId: variantId })
      });
      if (res && res.presets) state.presets = res.presets;
      renderPresetsGrid();
      renderActivePresetConsole(state.standState);
      toast("Избранное: " + label, "ok");
    } catch (e) {
      toast("Ошибка сохранения избранного: " + e.message, "err");
    }
  }

  function renderActivePresetConsole(st) {
    const preset = (state.presets || []).find((p) => p.Id === st.ActivePresetId);
    const wrap = $("variantsWrap");
    wrap.innerHTML = "";
    const subEl = $("consoleSub");

    if (preset) {
      $("consoleTitle").textContent = preset.Title;
      if (subEl) {
        const modeTxt = preset.Kind === "lpr_animator" ? "Анимация номеров"
          : preset.Kind === "video" ? "Видео ∞"
          : preset.Kind === "audio" ? "Аудио"
          : "Слайд-шоу";
        subEl.textContent = preset.Code + " · " + modeTxt;
      }
      if (preset.Id !== "lpr") {
        const showStars = (preset.Variants || []).length > 1;
        (preset.Variants || []).forEach((v) => {
          const cleanLbl = cleanVariantLabel(v.Label);
          const dispLabel = cleanLbl + (v.ItemCount > 1 ? (" (" + v.ItemCount + ")") : "");
          const isActive = st.ActiveVariantId === v.Id;
          if (showStars || v.IsCustom) {
            const chipWrap = document.createElement("span");
            chipWrap.className = "variant-chip-wrap";
            const btn = document.createElement("button");
            btn.className = "variant-btn has-side" + (isActive ? " active" : "");
            btn.disabled = !v.Available;
            btn.textContent = dispLabel;
            btn.title = v.Label;
            btn.onclick = () => launchPreset(preset.Id, v.Id);
            chipWrap.appendChild(btn);

            if (showStars) {
              const starBtn = document.createElement("button");
              starBtn.type = "button";
              starBtn.className = "variant-star-btn" + (v.IsFavorite ? " is-fav" : "") + (isActive ? " parent-active" : "") + (v.IsCustom ? " mid" : "");
              starBtn.innerHTML = v.IsFavorite ? SVG_STAR_FILLED : SVG_STAR_OUTLINE;
              starBtn.title = v.IsFavorite ? "Избранное видео по умолчанию" : "Сделать избранным по умолчанию";
              starBtn.onclick = (e) => {
                e.stopPropagation();
                setFavoriteVariant(preset.Id, v.Id, cleanLbl);
              };
              chipWrap.appendChild(starBtn);
            }

            if (v.IsCustom) {
              const del = document.createElement("button");
              del.className = "variant-del-x";
              del.innerHTML = SVG_X;
              del.title = "Удалить свой вариант";
              del.onclick = (e) => {
                e.stopPropagation();
                deleteCustomVariant(preset.Id, v.Id, v.Label);
              };
              chipWrap.appendChild(del);
            }
            wrap.appendChild(chipWrap);
          } else {
            const btn = document.createElement("button");
            btn.className = "variant-btn" + (isActive ? " active" : "");
            btn.disabled = !v.Available;
            btn.textContent = dispLabel;
            btn.title = v.Label;
            btn.onclick = () => launchPreset(preset.Id, v.Id);
            wrap.appendChild(btn);
          }
        });
        const addV = document.createElement("button");
        addV.type = "button";
        addV.className = "variant-add-btn";
        addV.textContent = "+ Видео";
        addV.title = "Добавить свои файлы к этому детектору";
        addV.onclick = () => openCustomFilesModal("custom-add-variant", preset.Id);
        wrap.appendChild(addV);
      }
    } else if (st.ActiveFolderName) {
      $("consoleTitle").textContent = st.ActiveFolderName;
      if (subEl) subEl.textContent = "Пользовательская папка";
    } else {
      $("consoleTitle").textContent = "QA Стенд";
      if (subEl) subEl.textContent = "ART Spot";
    }

    const lprPanel = $("lprAnimatorPanel");
    if (st.ActiveKind === "lpr_animator") {
      lprPanel.style.display = "flex";
      renderLprControls(st);
    } else {
      lprPanel.style.display = "none";
    }
  }

  function renderLprControls(st) {
    const cSel = $("lprCountrySelect");
    const countries = (state.lprCatalog && state.lprCatalog.Countries) || [];
    const curCountry = st.LprCountry || "ru";

    const regWrap = $("lprRegionPills");
    if (regWrap) {
      regWrap.innerHTML = "";
      LPR_REGIONS.forEach((rg) => {
        const b = document.createElement("button");
        b.className = "variant-btn" + (curCountry === rg.id ? " active" : "");
        b.textContent = rg.label;
        b.onclick = () => sendStandCommand({ action: "set_lpr_options", lprCountry: rg.id, lprPlateType: "all" });
        regWrap.appendChild(b);
      });
    }

    if (cSel.options.length === 0 && countries.length > 0) {
      const grouped = {};
      const groupOrder = ["regions", "cis", "arab", "europe"];
      countries.forEach((c) => {
        const g = c.Group || "other";
        if (!grouped[g]) grouped[g] = [];
        grouped[g].push(c);
      });

      groupOrder.forEach((g) => {
        const list = grouped[g];
        if (!list || list.length === 0) return;
        const og = document.createElement("optgroup");
        og.label = GROUP_NAMES[g] || g;
        list.forEach((c) => {
          const opt = document.createElement("option");
          opt.value = c.Id;
          opt.textContent = c.Label + " (" + c.Count + ")";
          og.appendChild(opt);
        });
        cSel.appendChild(og);
      });
    }
    if (cSel.value !== curCountry) cSel.value = curCountry;

    // Populate Plate Types based on selected region/country
    const tSel = $("lprTypeSelect");
    const allTypes = (state.lprCatalog && state.lprCatalog.PlateTypes) || [];
    const cInfo = countries.find((c) => c.Id === curCountry);
    const allowedTypes = cInfo && cInfo.Types ? cInfo.Types : [];
    const curType = st.LprPlateType || "all";

    tSel.innerHTML = "";
    allTypes.forEach((pt) => {
      if (pt.Id === "all") {
        const opt = document.createElement("option");
        opt.value = "all";
        opt.textContent = pt.Label + (cInfo ? (" (" + cInfo.Count + ")") : "");
        tSel.appendChild(opt);
        return;
      }
      if (allowedTypes.length > 0 && allowedTypes.indexOf(pt.Id) === -1) return;
      const count = (state.lprCatalog.Plates || []).filter((p) => {
        if (p.PlateType !== pt.Id) return false;
        if (curCountry === "all") return true;
        if (curCountry.indexOf("group:") === 0) return p.RegionGroup === curCountry.slice(6);
        return p.CountryId === curCountry;
      }).length;
      if (count === 0) return;
      const opt = document.createElement("option");
      opt.value = pt.Id;
      opt.textContent = pt.Label + " (" + count + ")";
      tSel.appendChild(opt);
    });
    if (Array.from(tSel.options).some((o) => o.value === curType)) {
      tSel.value = curType;
    } else if (tSel.options.length > 0) {
      tSel.selectedIndex = 0;
    }

    const modeWrap = $("lprModePills");
    modeWrap.innerHTML = "";
    LPR_MODES.forEach((m) => {
      const b = document.createElement("button");
      b.className = "variant-btn" + ((st.LprAnimMode || "approach") === m.id ? " active" : "");
      b.textContent = m.label;
      b.onclick = () => sendStandCommand({ action: "set_lpr_options", lprAnimMode: m.id });
      modeWrap.appendChild(b);
    });

    const spdWrap = $("lprSpeedPills");
    spdWrap.innerHTML = "";
    LPR_SPEEDS.forEach((s) => {
      const b = document.createElement("button");
      b.className = "variant-btn" + (Math.abs((st.LprAnimDurationSec || 5) - s.val) < 0.2 ? " active" : "");
      b.textContent = s.label;
      b.onclick = () => sendStandCommand({ action: "set_lpr_options", lprAnimDurationSec: s.val });
      spdWrap.appendChild(b);
    });

    const scWrap = $("lprScalePills");
    scWrap.innerHTML = "";
    LPR_SCALES.forEach((sc) => {
      const b = document.createElement("button");
      b.className = "variant-btn" + (Math.abs((st.LprPlateScale || 1) - sc.val) < 0.1 ? " active" : "");
      b.textContent = sc.label;
      b.onclick = () => sendStandCommand({ action: "set_lpr_options", lprPlateScale: sc.val });
      scWrap.appendChild(b);
    });

    const bgWrap = $("lprBackdropPills");
    bgWrap.innerHTML = "";
    const curBg = st.LprBgColor || "road";
    LPR_BACKDROPS.forEach((bg) => {
      const b = document.createElement("button");
      b.className = "variant-btn" + (curBg.toLowerCase() === bg.id.toLowerCase() ? " active" : "");
      b.textContent = bg.label;
      b.onclick = () => sendStandCommand({ action: "set_lpr_options", lprBgColor: bg.id });
      bgWrap.appendChild(b);
    });

    if (curBg.startsWith("#") && document.activeElement !== $("lprColorPicker")) {
      $("lprColorPicker").value = curBg;
    }

    $("chkLprLoopSingle").checked = !!st.LprLoopSingle;
  }

  $("lprCountrySelect").addEventListener("change", () => {
    const cid = $("lprCountrySelect").value;
    sendStandCommand({
      action: "set_lpr_options",
      lprCountry: cid,
      lprPlateType: "all"
    });
  });

  $("lprTypeSelect").addEventListener("change", () => {
    sendStandCommand({
      action: "set_lpr_options",
      lprCountry: $("lprCountrySelect").value,
      lprPlateType: $("lprTypeSelect").value
    });
  });

  $("lprColorPicker").addEventListener("input", () => {
    sendStandCommand({ action: "set_lpr_options", lprBgColor: $("lprColorPicker").value });
  });

  $("chkLprLoopSingle").addEventListener("change", () => {
    sendStandCommand({ action: "set_lpr_options", lprLoopSingle: $("chkLprLoopSingle").checked });
  });

  // ==================== CUSTOM FILES & DETECTORS MODAL ====================
  const customDraft = {
    cvFiles: [],
    cvFolder: "",
    cpFiles: [],
    cpFolder: ""
  };

  function switchCustomTab(tabId) {
    document.querySelectorAll(".modal-tab-btn").forEach((b) => b.classList.toggle("active", b.dataset.ctab === tabId));
    document.querySelectorAll(".modal-tab-pane").forEach((p) => p.classList.toggle("active", p.id === "ctab-" + tabId));
  }
  document.querySelectorAll(".modal-tab-btn").forEach((b) => {
    b.addEventListener("click", () => switchCustomTab(b.dataset.ctab));
  });

  function openCustomFilesModal(initialTab, preselectPresetId) {
    renderCustomPresetSelect(preselectPresetId || "");
    renderCustomExistingLists();
    renderMediaRoots();
    renderFolderTree();
    switchCustomTab(initialTab || "custom-add-variant");
    openModal("modalCustomFiles");
  }
  $("btnCustomMediaModal").onclick = () => openCustomFilesModal("custom-add-variant");

  function renderCustomPresetSelect(preselectId) {
    const sel = $("cvPresetSelect");
    if (!sel) return;
    const prev = preselectId || sel.value;
    sel.innerHTML = "";
    (state.presets || []).filter((p) => p.Id !== "lpr").forEach((p) => {
      const opt = document.createElement("option");
      opt.value = p.Id;
      opt.textContent = p.Title + " (" + p.Code + ")";
      sel.appendChild(opt);
    });
    if (prev && Array.from(sel.options).some((o) => o.value === prev)) sel.value = prev;
  }

  function formatPickedSummary(files, folder) {
    if (folder) return "Папка: " + folder.split(/[\\/]/).pop();
    if (files.length === 1) return files[0].split(/[\\/]/).pop();
    if (files.length > 1) return "Файлов: " + files.length;
    return "Ничего не выбрано";
  }

  function renderCustomExistingLists() {
    const cvList = $("cvExistingList");
    if (cvList) {
      const items = [];
      (state.presets || []).forEach((p) => {
        (p.Variants || []).forEach((v) => {
          if (v.IsCustom) items.push({ preset: p, variant: v });
        });
      });
      if (items.length === 0) {
        cvList.innerHTML = '<div class="muted" style="font-size:11.5px; padding:6px;">Своих вариантов пока нет.</div>';
      } else {
        cvList.innerHTML = "";
        items.forEach(({ preset, variant }) => {
          const row = document.createElement("div");
          row.className = "custom-item-row";
          row.innerHTML = '<span class="custom-item-meta"><b>' + esc(preset.Title) + '</b> → ' + esc(variant.Label) + ' <span class="muted">(' + variant.ItemCount + ')</span></span>';
          const del = document.createElement("button");
          del.className = "btn btn-sm btn-icon btn-icon-danger";
          del.innerHTML = SVG_X;
          del.onclick = () => deleteCustomVariant(preset.Id, variant.Id, variant.Label);
          row.appendChild(del);
          cvList.appendChild(row);
        });
      }
    }

    const cpList = $("cpExistingList");
    if (cpList) {
      const customs = (state.presets || []).filter((p) => p.IsCustom);
      if (customs.length === 0) {
        cpList.innerHTML = '<div class="muted" style="font-size:11.5px; padding:6px;">Своих детекторов пока нет.</div>';
      } else {
        cpList.innerHTML = "";
        customs.forEach((p) => {
          const row = document.createElement("div");
          row.className = "custom-item-row";
          const cnt = (p.Variants || []).reduce((acc, v) => acc + (v.ItemCount || 0), 0);
          row.innerHTML = '<span class="custom-item-meta"><b>' + esc(p.Title) + '</b> <span class="pill pill-code">' + esc(p.Code) + '</span> <span class="muted">(' + cnt + ' шт.)</span></span>';
          const del = document.createElement("button");
          del.className = "btn btn-sm btn-icon btn-icon-danger";
          del.innerHTML = SVG_X;
          del.onclick = () => deleteCustomPreset(p.Id, p.Title);
          row.appendChild(del);
          cpList.appendChild(row);
        });
      }
    }
  }

  async function deleteCustomVariant(presetId, variantId, label) {
    if (!confirm("Удалить вариант «" + (label || variantId) + "»?")) return;
    try {
      const res = await api("/api/presets/custom-variant/" + encodeURIComponent(presetId) + "/" + encodeURIComponent(variantId), { method: "DELETE" });
      state.presets = res.presets || [];
      renderPresetsGrid();
      renderActivePresetConsole(state.standState);
      renderCustomExistingLists();
      toast("Вариант удалён", "ok");
    } catch (e) {
      toast("Ошибка удаления: " + e.message, "err");
    }
  }

  async function deleteCustomPreset(presetId, title) {
    if (!confirm("Удалить детектор «" + (title || presetId) + "»?")) return;
    try {
      const res = await api("/api/presets/custom/" + encodeURIComponent(presetId), { method: "DELETE" });
      state.presets = res.presets || [];
      renderPresetsGrid();
      renderActivePresetConsole(state.standState);
      renderCustomPresetSelect();
      renderCustomExistingLists();
      toast("Детектор удалён", "ok");
    } catch (e) {
      toast("Ошибка удаления: " + e.message, "err");
    }
  }

  const MEDIA_FILTER = "Медиафайлы (*.mp4;*.webm;*.mov;*.mkv;*.avi;*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.wav;*.mp3;*.ogg)|*.mp4;*.webm;*.mov;*.mkv;*.avi;*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.wav;*.mp3;*.ogg|Все файлы (*.*)|*.*";

  async function pickCustomFiles(target) {
    const pick = await api("/api/dialog/files", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ title: "Выберите медиафайлы", filter: MEDIA_FILTER })
    });
    if (pick.cancelled || !pick.paths || pick.paths.length === 0) return;
    if (target === "cv") {
      customDraft.cvFiles = pick.paths;
      customDraft.cvFolder = "";
      $("cvPickedSummary").textContent = formatPickedSummary(customDraft.cvFiles, "");
    } else {
      customDraft.cpFiles = pick.paths;
      customDraft.cpFolder = "";
      $("cpPickedSummary").textContent = formatPickedSummary(customDraft.cpFiles, "");
    }
  }

  async function pickCustomFolder(target) {
    const pick = await api("/api/dialog/folder", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ title: "Выберите папку с медиафайлами" })
    });
    if (pick.cancelled || !pick.path) return;
    if (target === "cv") {
      customDraft.cvFolder = pick.path;
      customDraft.cvFiles = [];
      $("cvPickedSummary").textContent = formatPickedSummary([], customDraft.cvFolder);
    } else {
      customDraft.cpFolder = pick.path;
      customDraft.cpFiles = [];
      $("cpPickedSummary").textContent = formatPickedSummary([], customDraft.cpFolder);
    }
  }

  if ($("btnCvPickFiles")) $("btnCvPickFiles").onclick = () => pickCustomFiles("cv");
  if ($("btnCvPickFolder")) $("btnCvPickFolder").onclick = () => pickCustomFolder("cv");
  if ($("btnCpPickFiles")) $("btnCpPickFiles").onclick = () => pickCustomFiles("cp");
  if ($("btnCpPickFolder")) $("btnCpPickFolder").onclick = () => pickCustomFolder("cp");

  if ($("btnCvAdd")) {
    $("btnCvAdd").onclick = async () => {
      const presetId = $("cvPresetSelect").value;
      if (!presetId) { toast("Выберите детектор", "err"); return; }
      if (customDraft.cvFiles.length === 0 && !customDraft.cvFolder) {
        toast("Выберите файлы или папку", "err");
        return;
      }
      const preset = (state.presets || []).find((p) => p.Id === presetId);
      const kind = (preset && preset.Kind) || "video";
      try {
        const res = await api("/api/presets/custom-variant", {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({
            presetId: presetId,
            label: $("cvLabelInput").value.trim(),
            kind: kind === "lpr_animator" ? "slideshow" : kind,
            filePaths: customDraft.cvFiles,
            folderPath: customDraft.cvFolder
          })
        });
        state.presets = res.presets || [];
        customDraft.cvFiles = [];
        customDraft.cvFolder = "";
        $("cvLabelInput").value = "";
        $("cvPickedSummary").textContent = "Ничего не выбрано";
        renderPresetsGrid();
        renderActivePresetConsole(state.standState);
        renderCustomExistingLists();
        toast("Вариант добавлен к детектору", "ok");
      } catch (e) {
        toast("Ошибка: " + e.message, "err");
      }
    };
  }

  if ($("btnCpCreate")) {
    $("btnCpCreate").onclick = async () => {
      const title = $("cpTitleInput").value.trim();
      if (!title) { toast("Введите название детектора", "err"); return; }
      if (customDraft.cpFiles.length === 0 && !customDraft.cpFolder) {
        toast("Выберите файлы или папку", "err");
        return;
      }
      const kind = $("cpKindSelect").value || "video";
      try {
        const res = await api("/api/presets/custom", {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({
            title: title,
            code: $("cpCodeInput").value.trim() || "CUSTOM",
            category: $("cpCategorySelect").value || "detectors",
            kind: kind,
            playAudio: kind === "audio" ? true : !!$("cpPlayAudio").checked,
            filePaths: customDraft.cpFiles,
            folderPath: customDraft.cpFolder
          })
        });
        state.presets = res.presets || [];
        customDraft.cpFiles = [];
        customDraft.cpFolder = "";
        $("cpTitleInput").value = "";
        $("cpCodeInput").value = "";
        $("cpPlayAudio").checked = false;
        $("cpPickedSummary").textContent = "Ничего не выбрано";
        renderPresetsGrid();
        renderCustomPresetSelect();
        renderCustomExistingLists();
        toast("Детектор создан", "ok");
      } catch (e) {
        toast("Ошибка: " + e.message, "err");
      }
    };
  }

  function renderMediaRoots() {
    const wrap = $("rootsList");
    wrap.innerHTML = "";
    if (!state.mediaRoots || state.mediaRoots.length === 0) {
      wrap.innerHTML = '<div class="muted" style="font-size:11.5px;">Пользовательские папки не подключены.</div>';
      return;
    }
    state.mediaRoots.forEach((r) => {
      const row = document.createElement("div");
      row.className = "root-item";
      row.innerHTML = '<span class="root-path" title="' + esc(r) + '">' + esc(r) + '</span>';
      const del = document.createElement("button");
      del.className = "btn btn-sm btn-icon btn-icon-danger";
      del.innerHTML = SVG_X;
      del.title = "Убрать папку из списка";
      del.onclick = async () => {
        const res = await api("/api/media/roots/remove", {
          method: "POST",
          headers: { "Content-Type": "application/json" },
          body: JSON.stringify({ path: r })
        });
        state.mediaRoots = res.roots || [];
        state.mediaTree = res.tree || [];
        renderMediaRoots();
        renderFolderTree();
      };
      row.appendChild(del);
      wrap.appendChild(row);
    });
  }

  function renderFolderTree() {
    const wrap = $("folderTree");
    if (!state.mediaTree || state.mediaTree.length === 0) {
      wrap.innerHTML = '<div class="empty-box" style="margin:6px;">Пользовательские папки ещё не добавлены.</div>';
      return;
    }
    wrap.innerHTML = "";
    state.mediaTree.forEach((rootNode) => {
      wrap.appendChild(buildTreeNodeEl(rootNode, true));
    });
  }

  function buildTreeNodeEl(node, isRoot) {
    const container = document.createElement("div");
    if (!isRoot) container.className = "tree-node";

    const hasChildren = node.Children && node.Children.length > 0;
    const isExpanded = isRoot || !!state.expandedFolders[node.Id];

    const row = document.createElement("div");
    row.className = "tree-row" + (state.standState.ActiveFolderId === node.Id ? " active" : "");

    const left = document.createElement("span");
    left.style.overflow = "hidden";
    left.style.textOverflow = "ellipsis";
    left.style.whiteSpace = "nowrap";
    const arrow = hasChildren ? (isExpanded ? "▾ " : "▸ ") : "• ";
    left.textContent = arrow + node.Name;

    const count = document.createElement("span");
    count.className = "tree-count";
    count.textContent = node.ItemCount;

    row.appendChild(left);
    row.appendChild(count);
    row.onclick = async () => {
      if (hasChildren) state.expandedFolders[node.Id] = !isExpanded;
      if ($("chkAutoOpenStand").checked && (!state.standWin || state.standWin.closed)) {
        openStandWindow();
      }
      await sendStandCommand({ action: "select_folder", folderId: node.Id });
      renderFolderTree();
      closeModal("modalCustomFiles");
    };

    container.appendChild(row);
    if (hasChildren && isExpanded) {
      node.Children.forEach((ch) => {
        container.appendChild(buildTreeNodeEl(ch, false));
      });
    }
    return container;
  }

  $("btnAddMediaRoot").addEventListener("click", async () => {
    try {
      const pick = await api("/api/dialog/folder", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ title: "Выберите папку с тестовыми фото, видео или звуками" })
      });
      if (pick.cancelled || !pick.path) return;
      const res = await api("/api/media/roots/add", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ path: pick.path })
      });
      state.mediaRoots = res.roots || [];
      state.mediaTree = res.tree || [];
      renderMediaRoots();
      renderFolderTree();
      toast("Папка добавлена: " + pick.path, "ok");
    } catch (e) {
      toast("Ошибка добавления папки: " + e.message, "err");
    }
  });

  $("btnRescanMedia").addEventListener("click", async () => {
    const res = await api("/api/media/rescan", { method: "POST" });
    state.mediaRoots = res.roots || [];
    state.mediaTree = res.tree || [];
    renderMediaRoots();
    renderFolderTree();
    toast("Дерево файлов обновлено", "ok");
  });

  async function sendStandCommand(payload) {
    const res = await api("/api/stand/command", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(payload)
    });
    if (res.items) state.standItems = res.items;
    if (res.state) {
      applyStandState(res.state);
      if (standChannel) {
        try { standChannel.postMessage(res.state); } catch (_) {}
      }
    }
  }

  function applyStandState(st) {
    const prevPreset = state.standState.ActivePresetId;
    const prevFolder = state.standState.ActiveFolderId;
    state.standState = st || {};

    const isIdle = !st.Mode || st.Mode === "idle";
    const isPaused = !isIdle && !!st.Paused;
    const isAutoRunning = !isIdle && !isPaused && (!!st.AutoPlay || st.ActiveKind === "video" || st.ActiveKind === "audio");

    const badge = $("standPhaseBadge");
    const topPill = $("liveStandPill");
    if (isPaused) {
      badge.className = "hero-pill hero-pill-yellow";
      badge.textContent = "Пауза";
      if (topPill) { topPill.className = "pill pill-yellow"; topPill.textContent = "Стенд: пауза"; }
    } else if (st.Mode === "show" && st.AutoPlay) {
      badge.className = "hero-pill hero-pill-green";
      badge.textContent = st.ActiveKind === "lpr_animator" ? "Анимация" : "Авто-показ";
      if (topPill) { topPill.className = "pill pill-green"; topPill.textContent = "Стенд: " + (st.ActivePresetTitle || (st.CurrentItem && st.CurrentItem.FileName) || "показ"); }
    } else if (st.Mode === "show") {
      badge.className = "hero-pill hero-pill-blue";
      badge.textContent = st.ActiveKind === "video" ? "Видео ∞" : "Показ";
      if (topPill) { topPill.className = "pill pill-blue"; topPill.textContent = "Стенд: " + (st.ActivePresetTitle || (st.CurrentItem && st.CurrentItem.FileName) || "показ"); }
    } else if (st.Mode === "black") {
      badge.className = "hero-pill hero-pill-yellow";
      badge.textContent = "Пауза экрана";
      if (topPill) { topPill.className = "pill pill-yellow"; topPill.textContent = "Стенд: переход"; }
    } else {
      badge.className = "hero-pill";
      badge.textContent = "Ожидание";
      if (topPill) { topPill.className = "pill"; topPill.textContent = "Стенд: ожидание"; }
    }

    const btnPlay = $("btnStandPlay");
    const btnStop = $("btnStandStop");
    const btnPausePlay = $("btnStandPausePlay");
    if (btnPlay) btnPlay.className = "btn btn-sm transport-auto" + (isAutoRunning ? " btn-primary" : "");
    if (btnStop) btnStop.className = "icon-btn transport-ico" + (isIdle ? " btn-stop-active" : "");
    if (btnPausePlay) {
      btnPausePlay.disabled = isIdle;
      if (isPaused) {
        btnPausePlay.innerHTML = SVG_PLAY_LG;
        btnPausePlay.title = "Продолжить";
        btnPausePlay.setAttribute("aria-label", "Продолжить");
        btnPausePlay.className = "transport-circle is-paused";
      } else {
        btnPausePlay.innerHTML = SVG_PAUSE_LG;
        btnPausePlay.title = "Пауза";
        btnPausePlay.setAttribute("aria-label", "Пауза");
        btnPausePlay.className = "transport-circle";
      }
    }

    let idxText = "0 / 0";
    if (st.TotalItems > 1 && st.CurrentIndex >= 0) {
      idxText = (st.CurrentIndex + 1) + " / " + st.TotalItems;
    } else if (st.ActivePresetId) {
      const activeP = (state.presets || []).find((p) => p.Id === st.ActivePresetId);
      const availVars = activeP && activeP.Variants ? activeP.Variants.filter((v) => v.Available) : [];
      if (availVars.length > 1) {
        const vi = Math.max(0, availVars.findIndex((v) => v.Id === st.ActiveVariantId));
        idxText = (vi + 1) + " / " + availVars.length;
      } else if (st.TotalItems > 0 && st.CurrentIndex >= 0) {
        idxText = (st.CurrentIndex + 1) + " / " + st.TotalItems;
      }
    } else if (st.TotalItems > 0 && st.CurrentIndex >= 0) {
      idxText = (st.CurrentIndex + 1) + " / " + st.TotalItems;
    }
    $("standCurIndex").textContent = idxText;

    const cur = st.CurrentItem;
    $("standCurFile").textContent = cur ? cur.FileName : "—";

    if (document.activeElement !== $("inpSlideSec")) $("inpSlideSec").value = st.SlideDurationSec || 5;
    if (document.activeElement !== $("inpBlackSec")) $("inpBlackSec").value = st.BlackGapSec != null ? st.BlackGapSec : 2;
    $("chkLoopVideo").checked = st.LoopVideo !== false;
    $("chkShowLabel").checked = !!st.ShowOverlayLabel;

    // Show only timing controls relevant to active preset kind
    const kind = st.ActiveKind || "";
    const showSlide = isIdle ? false : (kind === "slideshow" || kind === "lpr_animator");
    const showLoop = isIdle ? true : (kind === "video" || kind === "audio");
    if ($("wrapSlideSec")) $("wrapSlideSec").style.display = showSlide ? "inline-flex" : "none";
    if ($("wrapBlackSec")) $("wrapBlackSec").style.display = showSlide ? "inline-flex" : "none";
    if ($("wrapLoopVideo")) $("wrapLoopVideo").style.display = showLoop ? "inline-flex" : "none";
    if ($("metaFileRow")) $("metaFileRow").style.display = isIdle && !cur ? "none" : "flex";

    const thumb = $("standThumb");
    const previewKey = isIdle ? "idle" : st.Mode === "black" ? "black" : !cur ? "empty" : (cur.Kind + ":" + cur.Id);
    if (thumb.dataset.mediaKey !== previewKey) {
      thumb.dataset.mediaKey = previewKey;
      if (isIdle) {
        thumb.className = "stand-thumb thumb-is-stopped";
        const idleMsg = (st.ActivePresetId || st.ActiveFolderId) ? "Остановлено" : "Выберите детектор";
        thumb.innerHTML =
          '<div class="thumb-idle">' +
            '<svg viewBox="0 0 24 24" width="24" height="24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">' +
              '<path d="M23 7l-7 5 7 5V7z"></path>' +
              '<rect x="1" y="5" width="15" height="14" rx="2.5"></rect>' +
            '</svg>' +
            '<span>' + idleMsg + '</span>' +
          '</div>';
      } else if (st.Mode === "black") {
        thumb.className = "stand-thumb thumb-is-stopped";
        thumb.innerHTML = '<div class="thumb-idle"><span>Пауза между кадрами</span></div>';
      } else if (!cur) {
        thumb.className = "stand-thumb thumb-is-stopped";
        thumb.innerHTML =
          '<div class="thumb-idle">' +
            '<svg viewBox="0 0 24 24" width="24" height="24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">' +
              '<path d="M23 7l-7 5 7 5V7z"></path>' +
              '<rect x="1" y="5" width="15" height="14" rx="2.5"></rect>' +
            '</svg>' +
            '<span>Выберите детектор</span>' +
          '</div>';
      } else if (cur.Kind === "image") {
        thumb.className = "stand-thumb";
        thumb.innerHTML = '<img src="/api/media/file/' + esc(cur.Id) + '" />';
      } else if (cur.Kind === "video") {
        thumb.className = "stand-thumb";
        thumb.innerHTML = '<video src="/api/media/file/' + esc(cur.Id) + '" muted loop playsinline preload="auto"></video>';
      } else {
        thumb.className = "stand-thumb";
        thumb.innerHTML = '<div class="thumb-idle">' + SVG_AUDIO + '<span>Аудио · <span class="mono">' + esc(cur.FileName) + '</span></span></div>';
      }
    }
    const thumbVid = thumb.querySelector("video");
    if (thumbVid) {
      if (isPaused) { thumbVid.pause(); }
      else { thumbVid.muted = true; thumbVid.play().catch(() => {}); }
    }

    if (prevPreset !== st.ActivePresetId) {
      renderPresetsGrid();
    }
    if (prevFolder !== st.ActiveFolderId) {
      renderFolderTree();
    }
    renderActivePresetConsole(st);
  }

  function readTimingPayload(action) {
    const sd = parseFloat($("inpSlideSec").value);
    const bg = parseFloat($("inpBlackSec").value);
    return {
      action: action,
      slideDurationSec: isNaN(sd) ? 5 : sd,
      blackGapSec: isNaN(bg) ? 2 : Math.max(0, bg),
      loopVideo: $("chkLoopVideo").checked,
      showOverlayLabel: $("chkShowLabel").checked
    };
  }

  $("btnStandPlay").onclick = () => sendStandCommand(readTimingPayload("play"));
  $("btnStandStop").onclick = () => sendStandCommand({ action: "stop" });
  $("btnStandPausePlay").onclick = () => sendStandCommand({ action: "toggle_pause" });
  $("btnStandPrev").onclick = () => sendStandCommand({ action: "prev" });
  $("btnStandNext").onclick = () => sendStandCommand({ action: "next" });

  document.addEventListener("click", (e) => {
    const el = e.target.closest(".btn, .variant-btn, .chip, .preset-card");
    if (!el || el.disabled) return;
    el.classList.remove("btn-pulse");
    void el.offsetWidth;
    el.classList.add("btn-pulse");
    clearTimeout(el._pulseTimer);
    el._pulseTimer = setTimeout(() => el.classList.remove("btn-pulse"), 200);
  });

  ["inpSlideSec", "inpBlackSec", "chkLoopVideo", "chkShowLabel"].forEach((id) => {
    $(id).addEventListener("change", () => sendStandCommand(readTimingPayload("settings")));
  });

  function openStandWindow() {
    const url = getStandUrl();
    state.standWin = window.open(url, "ARTSpotStand", "width=1280,height=720,menubar=no,toolbar=no,location=no,status=no");
  }
  if ($("btnOpenStand")) $("btnOpenStand").onclick = openStandWindow;
  if ($("btnOpenStand2")) $("btnOpenStand2").onclick = openStandWindow;
  if ($("btnCopyStandUrl")) {
    $("btnCopyStandUrl").onclick = () => {
      copyText(getStandUrl());
      toast("Ссылка /stand скопирована", "ok");
    };
  }

  // ==================== SETTINGS & CAMERA IMPORT/EXPORT ====================
  function openSettingsModal() {
    if (state.config) {
      $("setProofsDir").value = state.config.ProofsDir || "";
      $("setPollMs").value = state.config.PollIntervalMs || 1000;
      $("setSubMode").value = state.config.SubscribeMode || "extended";
    }
    $("cfgPathLabel").textContent = state.configPath || "";
    settingsDraftTheme = document.documentElement.getAttribute("data-theme") === "light" ? "light" : "dark";
    syncThemeOptButtons(settingsDraftTheme);
    const allowed = isWinterSeason();
    if ($("winterToggleRow")) $("winterToggleRow").style.display = allowed ? "" : "none";
    if ($("chkNewYearMode")) $("chkNewYearMode").checked = allowed && document.documentElement.getAttribute("data-newyear") === "1";
    openModal("modalSettings");
  }
  $("btnSettings").onclick = openSettingsModal;
  if ($("btnThemeSettings")) $("btnThemeSettings").onclick = openSettingsModal;

  $("btnPickProofs").onclick = async () => {
    const pick = await api("/api/dialog/folder", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ title: "Выберите папку для сохранения пруфов", initialPath: $("setProofsDir").value })
    });
    if (!pick.cancelled && pick.path) $("setProofsDir").value = pick.path;
  };

  $("btnOpenProofsDir").onclick = () => openFolder($("setProofsDir").value);

  $("btnSaveSettings").onclick = async () => {
    try {
      const nextTheme = settingsDraftTheme === "light" ? "light" : "dark";
      const nextNY = isWinterSeason() && !!($("chkNewYearMode") && $("chkNewYearMode").checked);
      const res = await api("/api/config", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          proofsDir: $("setProofsDir").value.trim(),
          pollIntervalMs: parseInt($("setPollMs").value, 10) || 1000,
          subscribeMode: $("setSubMode").value,
          theme: nextTheme,
          newYearMode: nextNY
        })
      });
      state.config = res.config;
      if (nextNY) markWinterHintSeen(true);
      applyTheme(nextTheme);
      applyNewYearMode(nextNY);
      closeModal("modalSettings");
      toast("Настройки сохранены", "ok");
    } catch (e) {
      toast("Ошибка сохранения: " + e.message, "err");
    }
  };

  async function downloadCameras(withPw) {
    const res = await api("/api/cameras/export?passwords=" + (withPw ? "1" : "0"));
    const blob = new Blob([JSON.stringify(res, null, 2)], { type: "application/json" });
    const a = document.createElement("a");
    a.href = URL.createObjectURL(blob);
    a.download = withPw ? "cameras_with_passwords.json" : "cameras_profiles.json";
    a.click();
  }
  $("btnExportCamsNoPw").onclick = () => downloadCameras(false);
  $("btnExportCamsWithPw").onclick = () => downloadCameras(true);

  $("btnImportCams").onclick = () => $("fileImportCams").click();
  $("fileImportCams").onchange = async (e) => {
    const file = e.target.files[0];
    if (!file) return;
    const text = await file.text();
    try {
      const res = await api("/api/cameras/import", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: text
      });
      state.config.Cameras = res.cameras || [];
      renderCameraProfiles();
      toast("Импортировано камер: " + (res.added || 0), "ok");
    } catch (err) {
      toast("Ошибка импорта: " + err.message, "err");
    }
    e.target.value = "";
  };

  async function openFolder(path) {
    try {
      await api("/api/shell/open-folder", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ path: path })
      });
    } catch (e) {
      toast("Папка ещё не создана или недоступна", "err");
    }
  }

  function copyText(txt) {
    if (navigator.clipboard && navigator.clipboard.writeText) {
      navigator.clipboard.writeText(txt).catch(() => fallbackCopy(txt));
    } else {
      fallbackCopy(txt);
    }
  }

  function fallbackCopy(txt) {
    const ta = document.createElement("textarea");
    ta.value = txt;
    document.body.appendChild(ta);
    ta.select();
    document.execCommand("copy");
    document.body.removeChild(ta);
  }

  // ==================== SSE & FALLBACK SYNC ====================
  let lastEventSseMs = 0;

  function connectSse() {
    const es = new EventSource("/api/stream");
    es.addEventListener("status", (e) => {
      try { applyStatus(JSON.parse(e.data)); } catch (_) {}
    });
    es.addEventListener("detector_event", (e) => {
      try {
        lastEventSseMs = Date.now();
        const ev = JSON.parse(e.data);
        if (upsertEventInMemory(ev)) renderEventList();
      } catch (_) {}
    });
    es.addEventListener("stand_state", (e) => {
      try {
        const st = JSON.parse(e.data);
        if (standChannel) {
          try { standChannel.postMessage(st); } catch (_) {}
        }
        if (st && st.TotalItems !== (state.standItems || []).length) {
          api("/api/stand/state").then((d) => {
            state.standItems = d.items || [];
            applyStandState(d.state || st);
          }).catch(() => applyStandState(st));
        } else {
          applyStandState(st);
        }
      } catch (_) {}
    });
    es.addEventListener("diagnostic", (e) => {
      try {
        const d = JSON.parse(e.data);
        state.diagnostics.unshift(d);
        if (state.diagnostics.length > 200) state.diagnostics.length = 200;
      } catch (_) {}
    });
    es.onerror = () => {
      es.close();
      setTimeout(connectSse, 2000);
    };
  }

  // Safety fallback poll every 1.5s when connected/polling so UI never misses live camera events
  setInterval(async () => {
    if (!state.status || (!state.status.Connected && !state.status.Polling)) return;
    if (Date.now() - lastEventSseMs < 1200) return;
    try {
      const [evRes, stRes] = await Promise.all([
        api("/api/events?hideNoise=0"),
        api("/api/status")
      ]);
      applyStatus(stRes);
      let changed = false;
      (evRes.events || []).slice().reverse().forEach((ev) => {
        if (upsertEventInMemory(ev)) changed = true;
      });
      if (changed) renderEventList();
    } catch (_) {}
  }, 1500);

  // ==================== LPR BBOX & RULE CHECK ====================
  const suiteState = {
    caps: {}, // key -> { Supported: "yes"|"no"|"unknown", Enabled, ActiveRules: [] }
    selectedLprId: null,
    selectedLprDetail: null,
    lprFilledOnly: false,
    ruleFilledOnly: false,
    lprAbsent: false,
    lprShowBox: true,
    selectedRuleKey: "LCD",
    selectedRuleEvId: null,
    selectedRuleDetail: null
  };

  function getLprEvents() {
    return (state.events || []).filter((e) => e.Detector === "LPR" && !e.IsNoise);
  }

  function getRuleEvents(key) {
    return (state.events || []).filter((e) => {
      if (e.Detector !== key || e.IsNoise) return false;
      if (e.SourceKey && e.SourceKey !== "int_alarm" && e.SourceKey !== "int_alarm_ex") return false;
      return true;
    });
  }

  function getEnvLabel(inputId) {
    const inp = $(inputId);
    if (inp && inp.value.trim()) return inp.value.trim();
    const st = state.status || {};
    return [st.DeviceModel || st.DeviceType || "", st.FirmwareVersion || ""].filter(Boolean).join(" ").trim() || st.SiteVersion || st.CameraIp || "Устройство не указано";
  }

  async function probeCamera(silent) {
    if (!state.status || !state.status.Connected) {
      if (!silent) toast("Сначала подключитесь к камере", "err");
      return;
    }
    try {
      const res = await api("/api/checks/probe", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ channel: "CH1" })
      });
      if (!res.Ok) {
        if (!silent) toast(res.Error || "Не удалось опросить камеру", "err");
        return;
      }
      const envLbl = [res.DeviceModel || "", res.FirmwareVersion || ""].filter(Boolean).join(" ").trim() || res.SiteVersion || "";
      if (envLbl) {
        if ($("lprEnvInput") && !$("lprEnvInput").value.trim()) $("lprEnvInput").value = envLbl;
        if ($("ruleEnvInput") && !$("ruleEnvInput").value.trim()) $("ruleEnvInput").value = envLbl;
      }
      (res.Detectors || []).forEach((d) => {
        suiteState.caps[d.Key] = d;
        if (d.Key === "LPR" && d.Supported === "no") {
          suiteState.lprAbsent = true;
          if ($("chkLprAbsent")) $("chkLprAbsent").checked = true;
        } else if (d.Key === "LPR" && d.Supported === "yes") {
          suiteState.lprAbsent = false;
          if ($("chkLprAbsent")) $("chkLprAbsent").checked = false;
        }
      });
      renderCheckSuites();
      if (!silent) toast("Возможности камеры и активные зоны обновлены", "ok");
    } catch (e) {
      if (!silent) toast("Ошибка опроса камеры: " + e.message, "err");
    }
  }

  let remotePcapInput = null;
  function pickRemotePcapFiles(targetTab) {
    if (!remotePcapInput) {
      remotePcapInput = document.createElement("input");
      remotePcapInput.type = "file";
      remotePcapInput.accept = ".pcapng,.pcap";
      remotePcapInput.multiple = true;
      remotePcapInput.style.display = "none";
      document.body.appendChild(remotePcapInput);
    }
    remotePcapInput.value = "";
    remotePcapInput.onchange = async () => {
      const files = Array.from(remotePcapInput.files || []);
      if (files.length === 0) return;
      toast("Загружаю и разбираю .pcapng (" + files.length + ")...", "ok");
      let totalFiles = 0;
      let totalPayloads = 0;
      let totalEvents = 0;
      let usedTshark = false;
      const errors = [];
      for (const file of files) {
        try {
          const resp = await fetch("/api/pcap/upload?name=" + encodeURIComponent(file.name), {
            method: "POST",
            headers: { "Content-Type": "application/octet-stream" },
            body: file
          });
          const text = await resp.text();
          let res = {};
          try { res = text ? JSON.parse(text) : {}; } catch (_) { res = {}; }
          if (!resp.ok) {
            throw new Error(res.error || ("HTTP " + resp.status));
          }
          totalFiles += (res.filesProcessed || 1);
          totalPayloads += (res.payloadsFound || 0);
          totalEvents += (res.eventsAdded || 0);
          if (res.tsharkUsed) usedTshark = true;
          if (res.events && res.events.length > 0) {
            res.events.forEach(upsertEventInMemory);
          }
          if (res.errors && res.errors.length > 0) {
            res.errors.forEach((er) => errors.push(er));
          }
        } catch (err) {
          errors.push(file.name + ": " + err.message);
        }
      }
      autoSelectLatestEvents(targetTab);
      renderCheckSuites();
      const mode = usedTshark ? "tshark" : "scan";
      toast("Файлов: " + totalFiles + ", HTTP-ответов: " + totalPayloads + ", событий: " + totalEvents + " (" + mode + ")", totalEvents > 0 ? "ok" : "err");
      if (errors.length > 0) toast(errors[0], "err");
    };
    remotePcapInput.click();
  }

  async function downloadProofZip(url, payload, fallbackName) {
    const resp = await fetch(url, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(payload || {})
    });
    if (!resp.ok) {
      let msg = "HTTP " + resp.status;
      try {
        const d = await resp.json();
        if (d && d.error) msg = d.error;
      } catch (_) {}
      throw new Error(msg);
    }
    const fileName = resp.headers.get("X-Proof-Filename") || fallbackName || "ART_Spot_Proof.zip";
    const blob = await resp.blob();
    const objUrl = URL.createObjectURL(blob);
    const a = document.createElement("a");
    a.href = objUrl;
    a.download = fileName;
    document.body.appendChild(a);
    a.click();
    document.body.removeChild(a);
    setTimeout(() => URL.revokeObjectURL(objUrl), 2000);
    toast("Архив пруфов скачан: " + fileName, "ok");
  }

  async function importPcapDialog(targetTab) {
    if (state.isRemoteClient) {
      pickRemotePcapFiles(targetTab);
      return;
    }
    try {
      const pick = await api("/api/dialog/files", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({
          title: "Выберите файлы Wireshark (.pcapng / .pcap)",
          filter: "Wireshark (*.pcapng;*.pcap)|*.pcapng;*.pcap|Все файлы (*.*)|*.*"
        })
      });
      if (pick.cancelled || !pick.paths || pick.paths.length === 0) return;
      toast("Разбираю .pcapng...", "ok");
      const res = await api("/api/pcap/import", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ paths: pick.paths })
      });
      if (res.events && res.events.length > 0) {
        res.events.forEach(upsertEventInMemory);
      }
      autoSelectLatestEvents(targetTab);
      renderCheckSuites();
      const mode = res.tsharkUsed ? "tshark" : "scan";
      toast("Файлов: " + res.filesProcessed + ", HTTP-ответов: " + res.payloadsFound + ", событий: " + res.eventsAdded + " (" + mode + ")", res.eventsAdded > 0 ? "ok" : "err");
      if (res.errors && res.errors.length > 0) {
        toast(res.errors[0], "err");
      }
    } catch (e) {
      toast("Ошибка разбора .pcapng: " + e.message, "err");
    }
  }

  async function runDemoForSuites(targetTab) {
    try {
      const res = await api("/api/monitor/demo", { method: "POST" });
      if (res.events && res.events.length) {
        res.events.forEach(upsertEventInMemory);
        autoSelectLatestEvents(targetTab);
        renderCheckSuites();
        toast("Загружены демо-сработки LPR и Rule", "ok");
      }
    } catch (e) {
      toast("Ошибка демо: " + e.message, "err");
    }
  }

  async function clearSuiteEvents(scope) {
    const sc = scope || "all";
    await api("/api/monitor/clear", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ scope: sc })
    });
    if (sc === "lpr") {
      state.events = (state.events || []).filter((e) => e.Detector !== "LPR");
      suiteState.selectedLprId = null;
      suiteState.selectedLprDetail = null;
      toast("События LPR очищены", "ok");
    } else if (sc === "rules") {
      const ruleSet = { PID: 1, LCD: 1, SOD: 1, INTRUSION: 1, ENTER_REGION: 1, EXIT_REGION: 1, PD_VD: 1 };
      state.events = (state.events || []).filter((e) => !ruleSet[e.Detector]);
      suiteState.selectedRuleEvId = null;
      suiteState.selectedRuleDetail = null;
      toast("События Rule очищены", "ok");
    } else {
      state.events = [];
      suiteState.selectedLprId = null;
      suiteState.selectedLprDetail = null;
      suiteState.selectedRuleEvId = null;
      suiteState.selectedRuleDetail = null;
      toast("Список событий очищен", "ok");
    }
    renderCheckSuites();
  }

  function autoSelectLatestEvents(preferredTab) {
    const lprEvs = getLprEvents();
    if (lprEvs.length > 0 && (!suiteState.selectedLprId || !lprEvs.some((x) => x.Id === suiteState.selectedLprId))) {
      selectLprEvent(lprEvs[0].Id);
    } else if (preferredTab === "lpr_bbox" && lprEvs.length > 0) {
      selectLprEvent(lprEvs[0].Id);
    }

    const rEvs = getRuleEvents(suiteState.selectedRuleKey);
    if (rEvs.length > 0 && (!suiteState.selectedRuleEvId || !rEvs.some((x) => x.Id === suiteState.selectedRuleEvId))) {
      selectRuleEvent(rEvs[0].Id);
    } else if (rEvs.length === 0) {
      const firstWithEv = RULE_TARGETS.find((t) => getRuleEvents(t.key).length > 0);
      if (firstWithEv) {
        suiteState.selectedRuleKey = firstWithEv.key;
        selectRuleEvent(getRuleEvents(firstWithEv.key)[0].Id);
      }
    }
  }

  function renderCheckSuites() {
    renderLprSuite();
    renderRuleSuite();
    updateNavBadges();
  }

  function updateNavBadges() {
    const lprEvs = getLprEvents();
    const nbLpr = $("navLprBadge");
    if (nbLpr) {
      nbLpr.textContent = String(lprEvs.length);
      nbLpr.style.display = lprEvs.length > 0 ? "inline-flex" : "none";
    }
    let okCount = 0;
    let totalAvail = 0;
    RULE_TARGETS.forEach((t) => {
      const cap = suiteState.caps[t.key];
      if (cap && cap.Supported === "no") return;
      totalAvail++;
      const evs = getRuleEvents(t.key);
      if (evs.some((e) => e.Rules && e.Rules.length > 0)) okCount++;
    });
    const nbRule = $("navRuleBadge");
    if (nbRule) {
      nbRule.textContent = okCount + "/" + (totalAvail || RULE_TARGETS.length);
      nbRule.style.display = (okCount > 0 || RULE_TARGETS.some((t) => getRuleEvents(t.key).length > 0)) ? "inline-flex" : "none";
    }
    const evTxt = state.events.length > 0 ? ("Событий: " + state.events.length) : "";
    if ($("readerText") && (!state.status || !state.status.Connected)) {
      $("readerText").textContent = evTxt;
    }
    if ($("standEventStat")) $("standEventStat").textContent = evTxt;
  }

  // ---- LPR BBox ----
  function renderLprSuite() {
    const allEvs = getLprEvents();
    const evs = suiteState.lprFilledOnly
      ? allEvs.filter((e) => e.BBox && e.BBox.HasBox && !e.BBox.HasEmptyCoords)
      : allEvs;
    if ($("lprEvCount")) {
      $("lprEvCount").textContent = (suiteState.lprFilledOnly && allEvs.length !== evs.length)
        ? (evs.length + " / " + allEvs.length)
        : String(evs.length);
    }

    const cap = suiteState.caps["LPR"];
    const capBadge = $("lprCapBadge");
    if (capBadge) {
      if (suiteState.lprAbsent || (cap && cap.Supported === "no")) {
        capBadge.className = "pill";
        capBadge.textContent = "LPR: нет на камере";
      } else if (cap && cap.Supported === "yes") {
        capBadge.className = cap.Enabled ? "pill pill-green" : "pill pill-yellow";
        capBadge.textContent = cap.Enabled ? "LPR: есть (ON)" : "LPR: есть (OFF)";
      } else {
        capBadge.className = "pill";
        capBadge.textContent = "LPR: —";
      }
    }

    const listEl = $("lprEventList");
    if (listEl) {
      if (evs.length === 0) {
        if (allEvs.length > 0 && suiteState.lprFilledOnly) {
          listEl.innerHTML = '<div class="empty-box" style="padding:14px;">Нет заполненных сработок (всего: ' + allEvs.length + ').</div>';
          suiteState.selectedLprId = null;
          suiteState.selectedLprDetail = null;
        } else {
          listEl.innerHTML = '<div class="empty-box" style="padding:18px;">Запустите стенд с номерами, загрузите <b>.pcapng</b> или нажмите <b>«Демо»</b>.</div>';
        }
      } else {
        listEl.innerHTML = "";
        evs.forEach((ev) => {
          const b = ev.BBox || {};
          const snapId = (ev.Attributes && ev.Attributes.SnapId) || "LPR";
          const stPill = b.HasBox
            ? '<span class="pill pill-green">BBox OK</span>'
            : b.HasEmptyCoords
              ? '<span class="pill pill-red">( , ) пусто</span>'
              : '<span class="pill pill-yellow">нет BR</span>';
          const card = document.createElement("div");
          card.className = "event-card" + (ev.Id === suiteState.selectedLprId ? " active" : "");
          card.onclick = () => selectLprEvent(ev.Id);
          card.innerHTML =
            '<div class="ev-head">' +
              '<div class="ev-badges"><span class="pill pill-blue">' + esc(snapId) + '</span>' + stPill + '</div>' +
              '<span class="ev-time">' + esc(ev.ReceivedAt) + '</span>' +
            '</div>' +
            '<div class="ev-sum">' + (b.HasBox ? ('(' + b.X1 + ',' + b.Y1 + ') → (' + b.X2 + ',' + b.Y2 + ')') : (b.HasEmptyCoords ? 'Пустые координаты в ответе' : 'Нет полного BBox')) +
            (ev.DeclaredWidth ? (' · Bg ' + ev.DeclaredWidth + '×' + ev.DeclaredHeight) : '') + '</div>' +
            (ev.SourceTag ? ('<div class="ev-src">' + esc(ev.SourceTag) + '</div>') : '');
          listEl.appendChild(card);
        });
      }
    }

    if (evs.length > 0 && (!suiteState.selectedLprId || !evs.some((x) => x.Id === suiteState.selectedLprId))) {
      selectLprEvent(evs[0].Id);
      return;
    }
    renderLprDetail();
  }

  async function selectLprEvent(id) {
    suiteState.selectedLprId = id;
    try {
      const detail = await api("/api/events/" + encodeURIComponent(id));
      suiteState.selectedLprDetail = detail;
    } catch (e) {
      suiteState.selectedLprDetail = null;
    }
    renderLprSuite();
  }

  function renderLprChecklist(se) {
    const host = $("lprChecklist");
    const overall = $("lprOverallBadge");
    const btnSave = $("btnLprSaveProof");
    if (!host) return;

    if (suiteState.lprAbsent) {
      host.innerHTML = '<div class="chk-row"><span class="chk-name"><span class="chk-ico">' + SVG_INFO + '</span>На этой камере нет детектора LPR</span><span class="chk-val">N/A</span></div>';
      if (overall) { overall.className = "pill"; overall.textContent = "Нет LPR"; }
      if (btnSave) btnSave.disabled = true;
      return;
    }

    if (!se || !se.Meta) {
      const rows = [
        ["1. Сработка PlateInfo", "ожидание", ""],
        ["2. PicCoordinateTopLeft + BottomRight", "—", ""],
        ["3. Рамка в пределах кадра", "—", ""],
        ["4. BgImg == BgImgWidth × Height", "—", ""],
        ["5. Кроп PlateImg (256×256)", "—", ""]
      ];
      host.innerHTML = rows.map((r) => '<div class="chk-row ' + r[2] + '"><span class="chk-name">' + r[0] + '</span><span class="chk-val">' + r[1] + '</span></div>').join("");
      if (overall) { overall.className = "pill"; overall.textContent = "Ожидание"; }
      if (btnSave) btnSave.disabled = true;
      return;
    }

    const m = se.Meta;
    const b = m.BBox || {};

    const r1 = { cls: "chk-ok", ico: SVG_OK, txt: (m.Attributes && m.Attributes.SnapId) || "OK" };
    const r2 = b.HasBox && b.Format === "TopLeft+BottomRight"
      ? { cls: "chk-ok", ico: SVG_OK, txt: b.RawTopLeft + " → " + b.RawBottomRight }
      : b.HasEmptyCoords
        ? { cls: "chk-fail", ico: SVG_FAIL, txt: "Пусто: " + (b.RawTopLeft || "( , )") }
        : b.Format === "SinglePoint"
          ? { cls: "chk-fail", ico: SVG_FAIL, txt: "Только старый PicCoordinate" }
          : { cls: "chk-fail", ico: SVG_FAIL, txt: "Нет полей TL/BR" };

    const r3 = b.HasBox
      ? (b.InBounds ? { cls: "chk-ok", ico: SVG_OK, txt: b.Width + "×" + b.Height + " px" } : { cls: "chk-fail", ico: SVG_FAIL, txt: "Выход за кадр" })
      : { cls: "chk-wait", ico: "", txt: "—" };

    const hasBothBg = m.DeclaredWidth > 0 && m.ActualWidth > 0;
    const r4 = !m.HasSnapshot
      ? { cls: "chk-warn", ico: SVG_WARN, txt: "Нет BgImg" }
      : hasBothBg && b.ResolutionMatch
        ? { cls: "chk-ok", ico: SVG_OK, txt: m.ActualWidth + "×" + m.ActualHeight }
        : hasBothBg
          ? { cls: "chk-fail", ico: SVG_FAIL, txt: m.DeclaredWidth + "×" + m.DeclaredHeight + " ≠ " + m.ActualWidth + "×" + m.ActualHeight }
          : { cls: "chk-warn", ico: SVG_WARN, txt: (m.DeclaredWidth || "?") + "×" + (m.DeclaredHeight || "?") };

    const r5 = !m.HasCrop
      ? { cls: "chk-warn", ico: SVG_WARN, txt: "Нет PlateImg" }
      : (m.CropWidth === 256 && m.CropHeight === 256)
        ? { cls: "chk-ok", ico: SVG_OK, txt: "256×256" }
        : { cls: "chk-warn", ico: SVG_WARN, txt: (m.CropWidth || "?") + "×" + (m.CropHeight || "?") };

    const items = [
      ["1. Сработка PlateInfo", r1],
      ["2. TopLeft + BottomRight", r2],
      ["3. Рамка в пределах кадра", r3],
      ["4. BgImg == Width × Height", r4],
      ["5. PlateImg (256×256)", r5]
    ];
    host.innerHTML = items.map((it) =>
      '<div class="chk-row ' + it[1].cls + '"><span class="chk-name"><span class="chk-ico">' + it[1].ico + '</span>' + it[0] + '</span><span class="chk-val">' + esc(it[1].txt) + '</span></div>'
    ).join("");

    if (btnSave) btnSave.disabled = false;

    const anyFail = [r2, r3, r4].some((x) => x.cls === "chk-fail");
    const allPass = [r1, r2, r3, r4].every((x) => x.cls === "chk-ok");
    if (overall) {
      if (anyFail) { overall.className = "pill pill-red"; overall.textContent = "Есть проблема"; }
      else if (allPass) { overall.className = "pill pill-green"; overall.textContent = "BBox OK"; }
      else { overall.className = "pill pill-yellow"; overall.textContent = "Частично"; }
    }
  }

  function renderLprDetail() {
    const se = suiteState.selectedLprDetail;
    renderLprChecklist(se);

    const canvas = $("lprSnapCanvas");
    const emptyEl = $("lprSnapEmpty");
    const btnToggle = $("btnLprToggleBox");
    const resBadge = $("lprResBadge");
    const cropImg = $("lprCropImg");
    const cropEmpty = $("lprCropEmpty");
    const cropSize = $("lprCropSize");
    const coordsPre = $("lprCoordsPre");
    const rawPre = $("lprRawJson");

    if (!se || !se.Meta) {
      if (canvas) { canvas.width = 0; canvas.height = 0; canvas.style.display = "none"; }
      if (emptyEl) emptyEl.style.display = "flex";
      if (btnToggle) btnToggle.disabled = true;
      if (resBadge) { resBadge.className = "pill mono"; resBadge.textContent = "—"; }
      if (cropImg) { cropImg.style.display = "none"; cropImg.src = ""; }
      if (cropEmpty) cropEmpty.style.display = "flex";
      if (cropSize) cropSize.textContent = "—";
      if (coordsPre) coordsPre.textContent = "—";
      if (rawPre) rawPre.textContent = "{}";
      return;
    }

    const m = se.Meta;
    const b = m.BBox || {};
    if (btnToggle) {
      btnToggle.disabled = !se.BgImgBase64;
      btnToggle.innerHTML = suiteState.lprShowBox
        ? (SVG_EYE_OFF + "<span>Скрыть рамку</span>")
        : (SVG_EYE + "<span>Показать рамку</span>");
    }
    if (resBadge) {
      if (m.ActualWidth > 0) {
        resBadge.className = b.ResolutionMatch ? "pill pill-green" : "pill pill-red";
        resBadge.textContent = m.ActualWidth + "×" + m.ActualHeight + (b.ResolutionMatch ? "" : (" ≠ " + m.DeclaredWidth + "×" + m.DeclaredHeight));
      } else {
        resBadge.className = "pill";
        resBadge.textContent = "Без BgImg";
      }
    }

    if (se.BgImgBase64 && canvas) {
      if (emptyEl) emptyEl.style.display = "none";
      canvas.style.display = "block";
      const img = new Image();
      img.onload = () => {
        canvas.width = img.width;
        canvas.height = img.height;
        const ctx = canvas.getContext("2d");
        ctx.drawImage(img, 0, 0);
        if (suiteState.lprShowBox && b.HasBox) {
          ctx.strokeStyle = "#ef4444";
          ctx.lineWidth = Math.max(3, Math.round(img.width / 320));
          if (b.Format === "SinglePoint") {
            ctx.beginPath(); ctx.arc(b.X1, b.Y1, 14, 0, Math.PI * 2); ctx.stroke();
          } else {
            ctx.strokeRect(b.X1, b.Y1, Math.max(2, b.Width), Math.max(2, b.Height));
          }
          const lbl = "(" + b.X1 + ", " + b.Y1 + ") - (" + b.X2 + ", " + b.Y2 + ")";
          const fs = Math.max(13, Math.round(img.width / 64));
          ctx.font = "bold " + fs + "px Consolas, monospace";
          const tw = ctx.measureText(lbl).width;
          const ly = Math.max(0, b.Y1 - fs - 8);
          ctx.fillStyle = "rgba(185, 28, 28, 0.90)";
          ctx.fillRect(b.X1, ly, tw + 10, fs + 6);
          ctx.fillStyle = "#ffffff";
          ctx.fillText(lbl, b.X1 + 5, ly + fs);
        }
      };
      img.src = "data:image/jpeg;base64," + se.BgImgBase64;
    } else {
      if (canvas) { canvas.width = 0; canvas.height = 0; canvas.style.display = "none"; }
      if (emptyEl) emptyEl.style.display = "block";
    }

    if (se.CropImgBase64 && cropImg) {
      cropImg.src = "data:image/jpeg;base64," + se.CropImgBase64;
      cropImg.style.display = "block";
      if (cropEmpty) cropEmpty.style.display = "none";
      if (cropSize) cropSize.textContent = (m.CropWidth || "?") + " × " + (m.CropHeight || "?");
    } else {
      if (cropImg) { cropImg.style.display = "none"; cropImg.src = ""; }
      if (cropEmpty) cropEmpty.style.display = "flex";
      if (cropSize) cropSize.textContent = "—";
    }

    if (coordsPre) {
      const okBox = b.HasBox && !b.HasEmptyCoords;
      const clsBox = okBox ? "json-hl-ok" : "json-hl-err";
      const tlVal = b.HasTopLeftField ? esc('"' + b.RawTopLeft + '"') : '<span class="json-hl-err">&lt;отсутствует&gt;</span>';
      const brVal = b.HasBottomRightField ? esc('"' + b.RawBottomRight + '"') : '<span class="json-hl-err">&lt;отсутствует&gt;</span>';
      coordsPre.innerHTML =
        '  "SnapId": "' + esc((m.Attributes && m.Attributes.SnapId) || "") + '",\n' +
        '  "BgImgWidth": ' + esc(m.DeclaredWidth) + ',\n' +
        '  "BgImgHeight": ' + esc(m.DeclaredHeight) + ',\n' +
        '  <span class="' + clsBox + '">"PicCoordinateTopLeft": ' + tlVal + '</span>,\n' +
        '  <span class="' + clsBox + '">"PicCoordinateBottomRight": ' + brVal + '</span>';
    }
    if (rawPre) rawPre.textContent = se.RawJson || "{}";
  }

  // ---- Rule Check ----
  function getRuleRowSummary(t) {
    const cap = suiteState.caps[t.key] || { Supported: "unknown", Enabled: false, ActiveRules: [] };
    const evs = getRuleEvents(t.key);
    const rulesSet = {};
    evs.forEach((e) => (e.Rules || []).forEach((r) => { rulesSet[r] = true; }));
    const rulesArr = Object.keys(rulesSet).sort();

    let status = "wait";
    let statusText = "Ожидание";
    if (cap.Supported === "no") {
      status = "na";
      statusText = "Нет на камере";
    } else if (evs.length > 0 && rulesArr.length > 0) {
      status = "ok";
      statusText = "OK · rule";
    } else if (evs.length > 0 && rulesArr.length === 0) {
      status = "fail";
      statusText = "Нет rule!";
    } else if (cap.Supported === "yes" && cap.Enabled === false) {
      status = "off";
      statusText = "Выкл";
    }
    const sampleEv = evs.find((e) => e.Rules && e.Rules.length > 0) || evs[0] || null;
    const snippet = sampleEv
      ? ('"int_subtype":"' + (sampleEv.RawSubtype || t.subtypeHint) + '"' + (rulesArr.length > 0 ? (',"rule":[' + rulesArr.map((x) => '"' + x + '"').join(",") + ']') : '  (no rule)'))
      : "—";
    return { t, cap, evs, rulesArr, status, statusText, sampleEv, snippet };
  }

  function renderRuleSuite() {
    const body = $("ruleMatrixBody");
    if (!body) return;
    body.innerHTML = "";
    let okCount = 0;
    let availCount = 0;
    let failCount = 0;

    RULE_TARGETS.forEach((t) => {
      const r = getRuleRowSummary(t);
      if (r.status !== "na") availCount++;
      if (r.status === "ok") okCount++;
      if (r.status === "fail") failCount++;

      const tr = document.createElement("tr");
      if (suiteState.selectedRuleKey === t.key) tr.className = "active";
      tr.onclick = () => {
        suiteState.selectedRuleKey = t.key;
        const list = getRuleEvents(t.key);
        if (list.length > 0) selectRuleEvent(list[0].Id);
        else { suiteState.selectedRuleEvId = null; suiteState.selectedRuleDetail = null; renderRuleSuite(); }
      };

      const capCls = r.cap.Supported === "yes" ? (r.cap.Enabled ? "is-yes" : "is-off") : (r.cap.Supported === "no" ? "is-no" : "");
      const capTxt = r.cap.Supported === "yes" ? (r.cap.Enabled ? "ON" : "OFF") : (r.cap.Supported === "no" ? "Нет" : "?");
      const zonesTxt = (r.cap.ActiveRules && r.cap.ActiveRules.length > 0) ? r.cap.ActiveRules.join(", ") : "—";
      const rulesTxt = r.rulesArr.length > 0 ? r.rulesArr.join(", ") : "—";
      const stCls = r.status === "ok" ? "pill-green" : r.status === "fail" ? "pill-red" : r.status === "off" ? "pill-yellow" : r.status === "na" ? "" : "pill-yellow";

      tr.innerHTML =
        '<td><div class="rule-det-name">' + esc(t.label) + '</div><div class="rule-det-sub">' + esc(t.subtypeHint) + '</div></td>' +
        '<td><button type="button" class="cap-toggle ' + capCls + '" data-cap-toggle="' + esc(t.key) + '" title="Переключить наличие детектора на камере">' + capTxt + '</button></td>' +
        '<td class="mono dim nowrap">' + esc(zonesTxt) + '</td>' +
        '<td class="mono nowrap" style="font-weight:700;">' + esc(rulesTxt) + '</td>' +
        '<td><span class="pill ' + stCls + '">' + esc(r.statusText) + '</span></td>' +
        '<td style="text-align:center;"><button type="button" class="btn btn-sm btn-icon" data-launch-preset="' + esc(t.presetId) + '" title="Открыть видео на стенде" aria-label="Запустить на стенде">' + SVG_STAND_PLAY + '</button></td>';

      tr.querySelector("[data-cap-toggle]").onclick = (e) => {
        e.stopPropagation();
        const cur = suiteState.caps[t.key] || { Key: t.key, Supported: "unknown", ActiveRules: [] };
        cur.Supported = cur.Supported === "no" ? "yes" : "no";
        suiteState.caps[t.key] = cur;
        renderRuleSuite();
        updateNavBadges();
      };
      tr.querySelector("[data-launch-preset]").onclick = (e) => {
        e.stopPropagation();
        launchPreset(t.presetId, "");
      };

      body.appendChild(tr);
    });

    const overall = $("ruleOverallBadge");
    if (overall) {
      if (failCount > 0) { overall.className = "pill pill-red"; overall.textContent = "Баг: " + failCount + " без rule"; }
      else if (availCount > 0 && okCount === availCount) { overall.className = "pill pill-green"; overall.textContent = okCount + " / " + availCount + " OK"; }
      else { overall.className = "pill"; overall.textContent = okCount + " / " + availCount; }
    }

    renderRuleDetail();
  }

  async function selectRuleEvent(id) {
    suiteState.selectedRuleEvId = id;
    try {
      suiteState.selectedRuleDetail = await api("/api/events/" + encodeURIComponent(id));
    } catch (_) {
      suiteState.selectedRuleDetail = null;
    }
    renderRuleSuite();
  }

  function highlightRuleJson(raw) {
    let h = esc(raw || "{}");
    const ruleTokens = [];
    h = h.replace(/(&quot;rule&quot;\s*:\s*(?:\[[^\]]*\]|&quot;[^&]*&quot;|\d+))/g, (match) => {
      const id = "@@RULE_" + ruleTokens.length + "@@";
      ruleTokens.push('<span class="json-hl-ok">' + match + '</span>');
      return id;
    });
    h = h.replace(/(&quot;[^&]+&quot;)(\s*:)/g, '<span class="json-k">$1</span>$2');
    h = h.replace(/(:\s*)(&quot;[^&]*&quot;)/g, '$1<span class="json-str">$2</span>');
    h = h.replace(/(:\s*)(true|false|null)\b/g, '$1<span class="json-bool">$2</span>');
    h = h.replace(/(:\s*)(-?\d+(?:\.\d+)?)\b/g, '$1<span class="json-num">$2</span>');
    ruleTokens.forEach((tok, i) => {
      h = h.replace("@@RULE_" + i + "@@", tok);
    });
    return h;
  }

  function renderRuleDetail() {
    const t = RULE_TARGETS.find((x) => x.key === suiteState.selectedRuleKey) || RULE_TARGETS[0];
    const r = getRuleRowSummary(t);
    const titleEl = $("ruleDetailTitle");
    const badgesEl = $("ruleDetailBadges");
    const hintEl = $("ruleDetailHint");
    const listEl = $("ruleEventList");
    const rawPre = $("ruleRawJson");

    if (titleEl) titleEl.textContent = t.label;
    if (badgesEl) {
      const stCls = r.status === "ok" ? "pill-green" : r.status === "fail" ? "pill-red" : r.status === "na" ? "" : "pill-yellow";
      badgesEl.innerHTML =
        '<span class="pill ' + stCls + '">' + esc(r.statusText) + '</span>' +
        '<span class="pill">Событий: ' + r.evs.length + '</span>';
    }
    if (hintEl) {
      hintEl.textContent = r.status === "ok"
        ? ("Найдены значения rule: " + r.rulesArr.join(", "))
        : r.status === "fail"
          ? "В полученных сработках отсутствует поле rule — баг воспроизводится."
          : r.status === "na"
            ? "Отмечено, что детектор отсутствует на данной модели камеры."
            : "Вызовите сработку через стенд или загрузите .pcapng.";
    }

    const allEvs = r.evs;
    const evs = suiteState.ruleFilledOnly
      ? allEvs.filter((e) => e.Rules && e.Rules.length > 0)
      : allEvs;

    if ($("ruleEvCount")) {
      $("ruleEvCount").textContent = (suiteState.ruleFilledOnly && allEvs.length !== evs.length)
        ? (evs.length + " / " + allEvs.length)
        : String(evs.length);
    }

    if (listEl) {
      if (evs.length === 0) {
        if (allEvs.length > 0 && suiteState.ruleFilledOnly) {
          listEl.innerHTML = '<div class="empty-box" style="padding:14px;">Нет заполненных событий с полем <code>rule</code> (всего: ' + allEvs.length + ').</div>';
        } else {
          listEl.innerHTML = '<div class="empty-box" style="padding:14px;">Событий для ' + esc(t.key) + ' пока нет.</div>';
        }
      } else {
        listEl.innerHTML = "";
        evs.slice(0, 60).forEach((ev) => {
          const hasRule = ev.Rules && ev.Rules.length > 0;
          const card = document.createElement("div");
          card.className = "event-card" + (ev.Id === suiteState.selectedRuleEvId ? " active" : "");
          card.onclick = () => selectRuleEvent(ev.Id);
          card.innerHTML =
            '<div class="ev-head">' +
              '<div class="ev-badges">' +
                '<span class="pill ' + (hasRule ? "pill-green" : "pill-red") + '">' + (hasRule ? ("rule: " + esc(ev.Rules.join(", "))) : "нет rule") + '</span>' +
                '<span class="pill">' + esc(ev.SourceKey || "int_alarm") + '</span>' +
              '</div>' +
              '<span class="ev-time">' + esc(ev.ReceivedAt) + '</span>' +
            '</div>' +
            '<div class="ev-foot">' +
              '<div class="ev-sum">' + esc(ev.Summary || ev.DetectorLabel) + '</div>' +
              (ev.SourceTag ? ('<span class="ev-src">' + esc(ev.SourceTag) + '</span>') : '') +
            '</div>';
          listEl.appendChild(card);
        });
      }
    }

    if (rawPre) {
      const se = suiteState.selectedRuleDetail;
      if (se && se.Meta && se.Meta.Detector === t.key && evs.some((x) => x.Id === se.Meta.Id)) {
        const hasRule = se.Meta.Rules && se.Meta.Rules.length > 0;
        rawPre.innerHTML = (hasRule ? "" : '<span class="json-hl-err">// В этом событии отсутствует поле "rule"</span>\n') + highlightRuleJson(se.RawJson || "{}");
      } else if (evs.length > 0) {
        selectRuleEvent(evs[0].Id);
      } else {
        rawPre.textContent = "{}";
      }
    }
  }

  // ---- Wire Unified Modal & Buttons ----
  let pasteTargetTab = "lpr_bbox";
  function openPasteModal(tab) {
    pasteTargetTab = tab || "lpr_bbox";
    $("pasteJsonTextarea").value = "";
    openModal("modalPasteJson");
  }

  function wireCheckSuites() {
    if ($("btnLprProbe")) $("btnLprProbe").onclick = () => probeCamera(false);
    if ($("btnRuleProbe")) $("btnRuleProbe").onclick = () => probeCamera(false);
    if ($("btnLprTogglePoll")) $("btnLprTogglePoll").onclick = togglePolling;
    if ($("btnRuleTogglePoll")) $("btnRuleTogglePoll").onclick = togglePolling;
    if ($("btnLprLaunchStand")) $("btnLprLaunchStand").onclick = () => launchPreset("lpr", "");
    if ($("btnLprImportPcap")) $("btnLprImportPcap").onclick = () => importPcapDialog("lpr_bbox");
    if ($("btnRuleImportPcap")) $("btnRuleImportPcap").onclick = () => importPcapDialog("rule_check");
    if ($("btnLprPasteJson")) $("btnLprPasteJson").onclick = () => openPasteModal("lpr_bbox");
    if ($("btnRulePasteJson")) $("btnRulePasteJson").onclick = () => openPasteModal("rule_check");
    if ($("btnLprDemo")) $("btnLprDemo").onclick = () => runDemoForSuites("lpr_bbox");
    if ($("btnRuleDemo")) $("btnRuleDemo").onclick = () => runDemoForSuites("rule_check");
    if ($("btnLprClear")) $("btnLprClear").onclick = () => clearSuiteEvents("lpr");
    if ($("btnRuleClear")) $("btnRuleClear").onclick = () => clearSuiteEvents("rules");

    if ($("btnPasteJsonSubmit")) {
      $("btnPasteJsonSubmit").onclick = async () => {
        const raw = $("pasteJsonTextarea").value.trim();
        if (!raw) return;
        try {
          const res = await api("/api/monitor/inject", {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify({ rawJson: raw })
          });
          if (res.count > 0) {
            res.events.forEach(upsertEventInMemory);
            autoSelectLatestEvents(pasteTargetTab);
            renderCheckSuites();
            closeModal("modalPasteJson");
            toast("Разобрано событий: " + res.count, "ok");
          } else {
            toast("В JSON не найдено распознаваемых событий", "err");
          }
        } catch (e) {
          toast("Ошибка разбора: " + e.message, "err");
        }
      };
    }

    if ($("chkLprAbsent")) {
      $("chkLprAbsent").addEventListener("change", () => {
        suiteState.lprAbsent = $("chkLprAbsent").checked;
        renderLprSuite();
      });
    }
    if ($("btnLprToggleBox")) {
      $("btnLprToggleBox").onclick = () => {
        suiteState.lprShowBox = !suiteState.lprShowBox;
        renderLprDetail();
      };
    }
    if ($("chkLprFilledOnly")) {
      $("chkLprFilledOnly").addEventListener("change", () => {
        suiteState.lprFilledOnly = $("chkLprFilledOnly").checked;
        renderLprSuite();
      });
    }
    if ($("chkRuleFilledOnly")) {
      $("chkRuleFilledOnly").addEventListener("change", () => {
        suiteState.ruleFilledOnly = $("chkRuleFilledOnly").checked;
        renderRuleDetail();
      });
    }
    if ($("btnLprSaveProof")) {
      $("btnLprSaveProof").onclick = async () => {
        if (!suiteState.selectedLprId) return;
        const payload = {
          eventId: suiteState.selectedLprId,
          modelInfo: getEnvLabel("lprEnvInput")
        };
        try {
          if (state.isRemoteClient) {
            await downloadProofZip("/api/checks/lpr/download-proof", payload, "LPR_BBox_Proof.zip");
            return;
          }
          const res = await api("/api/checks/lpr/save-proof", {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify(payload)
          });
          toast("Пруфы LPR сохранены", "ok", "Открыть папку", () => openFolder(res.path));
        } catch (e) {
          toast("Ошибка сохранения пруфов: " + e.message, "err");
        }
      };
    }

    if ($("btnRuleSaveProof")) {
      $("btnRuleSaveProof").onclick = async () => {
        try {
          const rows = [];
          const eventIds = [];
          RULE_TARGETS.forEach((t) => {
            const r = getRuleRowSummary(t);
            rows.push({
              label: t.label,
              status: r.status,
              statusText: r.statusText,
              rules: r.rulesArr.join(", "),
              snippet: r.snippet
            });
            if (r.sampleEv && r.sampleEv.Id) eventIds.push(r.sampleEv.Id);
          });
          const payload = {
            modelInfo: getEnvLabel("ruleEnvInput"),
            rows: rows,
            eventIds: eventIds
          };
          if (state.isRemoteClient) {
            await downloadProofZip("/api/checks/rules/download-proof", payload, "Rule_Check_Proof.zip");
            return;
          }
          const res = await api("/api/checks/rules/save-proof", {
            method: "POST",
            headers: { "Content-Type": "application/json" },
            body: JSON.stringify(payload)
          });
          toast("Пруфы Rule сохранены", "ok", "Открыть папку", () => openFolder(res.path));
        } catch (e) {
          toast("Ошибка сохранения пруфов: " + e.message, "err");
        }
      };
    }
  }

  async function bootstrap() {
    let srvInfo = null;
    try { srvInfo = await api("/api/server/info"); } catch (_) {}
    if (srvInfo) {
      state.sessionId = srvInfo.sessionId || "default";
      state.isRemoteClient = !!srvInfo.isRemoteClient;
      if (srvInfo.setupAvailable) {
        const sizeTxt = srvInfo.setupSizeMb ? (" (~" + srvInfo.setupSizeMb + " МБ)") : "";
        const btnHdr = $("btnDownloadSetup");
        if (btnHdr) {
          btnHdr.style.display = "inline-flex";
          btnHdr.setAttribute("data-tip", "Скачать Setup" + sizeTxt);
          btnHdr.onclick = () => { window.location.href = "/api/setup/download"; };
        }
        const rowSet = $("settingsSetupRow");
        const btnSet = $("btnSettingsDownloadSetup");
        const txtSet = $("settingsSetupBtnText");
        if (rowSet && btnSet) {
          rowSet.style.display = "flex";
          if (txtSet) txtSet.textContent = "Скачать ART_Spot_Setup.exe" + sizeTxt;
          btnSet.onclick = () => { window.location.href = "/api/setup/download"; };
        }
      }
    }
    updateStandChannel();
    if ($("standUrlBadge")) $("standUrlBadge").textContent = getStandUrl();

    const [cfgRes, stRes, evRes, diagRes, presetsRes, lprCatRes, mediaRes, standRes] = await Promise.all([
      api("/api/config"),
      api("/api/status"),
      api("/api/events?hideNoise=0"),
      api("/api/diagnostics"),
      api("/api/presets"),
      api("/api/lpr/catalog"),
      api("/api/media/tree"),
      api("/api/stand/state")
    ]);

    state.config = cfgRes.config;
    state.configPath = cfgRes.configPath;
    if (!state.isRemoteClient && state.config) {
      if (state.config.SnowHintSeenSeason) {
        try { localStorage.setItem("dqalab_snow_hint_season", state.config.SnowHintSeenSeason); } catch (_) {}
      }
      if (typeof state.config.NewYearMode === "boolean") {
        applyNewYearMode(state.config.NewYearMode);
      }
    }
    checkSeasonRollover(true);
    renderCameraProfiles();
    applyStatus(stRes);

    state.events = evRes.events || [];
    state.diagnostics = diagRes.items || [];

    state.lprCatalog = lprCatRes || { Countries: [], PlateTypes: [], Plates: [] };
    state.presets = presetsRes.presets || [];
    renderPresetsGrid();

    state.mediaRoots = mediaRes.roots || [];
    state.mediaTree = mediaRes.tree || [];
    renderMediaRoots();
    renderFolderTree();

    state.standItems = standRes.items || [];
    applyStandState(standRes.state || {});

    wireCheckSuites();
    wireLogsTab();
    autoSelectLatestEvents();
    renderCheckSuites();

    connectSse();
  }

  let _logsTimer = null;
  async function loadLogs() {
    const body = $("logTableBody");
    if (!body) return;
    const lvl = ($("logLevelFilter") && $("logLevelFilter").value) || "ALL";
    const q = ($("logSearchInput") && $("logSearchInput").value.trim()) || "";
    try {
      const qs = new URLSearchParams({ level: lvl, q: q });
      const res = await api("/api/logs?" + qs.toString());
      if ($("logFilePathLabel")) $("logFilePathLabel").textContent = res.logPath || "—";
      if ($("logTotalBadge")) $("logTotalBadge").textContent = String(res.total || 0);
      const list = res.entries || [];
      if (!list.length) {
        body.innerHTML = '<tr><td colspan="4" class="dim" style="padding:16px; text-align:center;">Записей по выбранному фильтру нет.</td></tr>';
        return;
      }
      body.innerHTML = list.map((e) => {
        const lvlSafe = esc(e.Level || "INFO");
        return (
          '<tr>' +
          '<td class="log-time">' + esc(e.Time || "") + '</td>' +
          '<td><span class="log-lvl-badge log-lvl-' + lvlSafe + '">' + lvlSafe + '</span></td>' +
          '<td class="log-src">' + esc(e.Source || "") + '</td>' +
          '<td class="log-msg">' + esc(e.Message || "") + '</td>' +
          '</tr>'
        );
      }).join("");
    } catch (e) {
      body.innerHTML = '<tr><td colspan="4" class="dim" style="padding:16px; text-align:center;">Ошибка загрузки логов: ' + esc(e.message) + '</td></tr>';
    }
  }

  function wireLogsTab() {
    if ($("logLevelFilter")) $("logLevelFilter").onchange = () => loadLogs();
    if ($("logSearchInput")) $("logSearchInput").oninput = () => loadLogs();
    if ($("btnLogsRefresh")) $("btnLogsRefresh").onclick = () => loadLogs();
    if ($("btnLogsDownload")) {
      $("btnLogsDownload").onclick = () => {
        window.location.href = "/api/logs/download";
      };
    }
    if ($("btnLogsClear")) {
      $("btnLogsClear").onclick = async () => {
        try {
          await api("/api/logs/clear", { method: "POST", body: "{}" });
          toast("Журнал логов очищен", "ok");
          loadLogs();
        } catch (e) {
          toast("Ошибка очистки логов: " + e.message, "err");
        }
      };
    }
    if (_logsTimer) clearInterval(_logsTimer);
    _logsTimer = setInterval(() => {
      const pane = $("tab-logs");
      const auto = $("chkLogAutoRefresh");
      if (pane && pane.classList.contains("active") && auto && auto.checked) {
        loadLogs();
      }
    }, 3000);
  }

  bootstrap().catch((e) => toast("Ошибка запуска: " + e.message, "err"));
})();
