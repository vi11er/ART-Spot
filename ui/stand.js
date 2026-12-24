(function () {
  "use strict";

  const stageRoot = document.getElementById("stageRoot");
  const imgEl = document.getElementById("stageImg");
  const vidEl = document.getElementById("stageVideo");
  const lprStage = document.getElementById("lprStage");
  const lprWrap = document.getElementById("lprPlateWrap");
  const lprImg = document.getElementById("lprPlateImg");
  const audCard = document.getElementById("audioCard");
  const audEl = document.getElementById("stageAudio");
  const audTitle = document.getElementById("audioTitle");
  const idleHint = document.getElementById("idleHint");
  const overlayEl = document.getElementById("overlayLabel");
  const btnFs = document.getElementById("btnFs");
  const btnUnlock = document.getElementById("btnUnlockAudio");

  let currentRenderKey = "";
  let currentAllowAudio = false;
  let lastPaused = false;
  let hudTimer = null;
  let isAutoPlay = false;
  let lastSseUpdateMs = 0;

  function showHudTemporarily() {
    document.body.classList.add("show-hud");
    document.body.classList.remove("hide-cursor");
    if (hudTimer) clearTimeout(hudTimer);
    hudTimer = setTimeout(() => {
      document.body.classList.remove("show-hud");
      if (document.fullscreenElement) {
        document.body.classList.add("hide-cursor");
      }
    }, 2000);
  }

  document.addEventListener("mousemove", showHudTemporarily);
  document.addEventListener("mousedown", showHudTemporarily);

  vidEl.addEventListener("loadedmetadata", () => {
    if (lastPaused) {
      try {
        if (vidEl.currentTime === 0) vidEl.currentTime = 0.001;
      } catch (_) {}
      vidEl.pause();
    }
  });
  vidEl.addEventListener("loadeddata", () => {
    if (lastPaused) vidEl.pause();
  });

  function toggleFullscreen() {
    if (!document.fullscreenElement) {
      document.documentElement.requestFullscreen().catch(() => {});
    } else {
      document.exitFullscreen().catch(() => {});
    }
  }
  btnFs.onclick = toggleFullscreen;

  btnUnlock.onclick = () => {
    audEl.muted = false;
    audEl.play().catch(() => {});
    if (currentAllowAudio) {
      vidEl.muted = false;
      vidEl.volume = 1.0;
      vidEl.play().catch(() => {});
    }
    btnUnlock.style.display = "none";
  };

  const sidParam = (typeof URLSearchParams !== "undefined")
    ? (new URLSearchParams(window.location.search).get("sid") || "")
    : "";

  function withSid(path) {
    if (!sidParam) return path;
    return path + (path.indexOf("?") >= 0 ? "&" : "?") + "sid=" + encodeURIComponent(sidParam);
  }

  async function sendCmd(action) {
    await fetch(withSid("/api/stand/command"), {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ action: action })
    });
  }

  document.addEventListener("keydown", (e) => {
    if (e.key === "f" || e.key === "F" || e.key === "а" || e.key === "А") {
      toggleFullscreen();
    } else if (e.key === "ArrowRight") {
      sendCmd("next");
    } else if (e.key === "ArrowLeft") {
      sendCmd("prev");
    } else if (e.key === " ") {
      e.preventDefault();
      sendCmd("toggle_pause");
    } else if (e.key === "b" || e.key === "B" || e.key === "и" || e.key === "И") {
      sendCmd("black");
    }
  });

  function hideAllMedia() {
    imgEl.style.display = "none";
    imgEl.removeAttribute("src");
    vidEl.style.display = "none";
    vidEl.pause();
    lprStage.style.display = "none";
    lprStage.classList.remove("night-mode");
    lprImg.style.display = "none";
    lprWrap.className = "lpr-plate-wrap";
    lprWrap.style.animationPlayState = "running";
    audCard.style.display = "none";
    audEl.pause();
    btnUnlock.style.display = "none";
    idleHint.style.display = "none";
    overlayEl.style.display = "none";
    stageRoot.className = "stage";
    stageRoot.style.background = "";
  }

  function applyStageBackdrop(st) {
    if (st.ActiveKind === "lpr_animator" && st.Mode === "show") {
      if (st.LprAnimMode === "night_glow") {
        stageRoot.className = "stage";
        stageRoot.style.background = "#000000";
        return;
      }
      const bg = st.LprBgColor || "#ffffff";
      if (bg === "road") {
        stageRoot.className = "stage bg-road";
        stageRoot.style.background = "";
      } else {
        stageRoot.className = "stage";
        stageRoot.style.background = bg;
      }
    } else {
      stageRoot.className = "stage";
      stageRoot.style.background = "#000000";
    }
  }

  function applyPauseState(st) {
    const paused = !!(st && st.Paused);
    lastPaused = paused;
    if (st && st.Mode === "show" && st.CurrentItem) {
      if (st.ActiveKind === "lpr_animator") {
        lprWrap.style.animationPlayState = paused ? "paused" : "running";
      } else if (st.CurrentItem.Kind === "video") {
        if (paused) {
          vidEl.pause();
        } else {
          vidEl.muted = !currentAllowAudio;
          vidEl.volume = currentAllowAudio ? 1.0 : 0.0;
          vidEl.play().catch(() => {
            if (currentAllowAudio) {
              vidEl.muted = true;
              btnUnlock.style.display = "block";
            }
            vidEl.play().catch(() => {});
          });
        }
      } else if (st.CurrentItem.Kind === "audio") {
        if (paused) {
          audEl.pause();
        } else {
          audEl.play().catch(() => {});
        }
      }
    }
  }

  function renderState(st) {
    if (!st) return;
    isAutoPlay = !!st.AutoPlay;

    const item = st.CurrentItem;
    const mediaKey = [
      st.Mode,
      item ? item.Id : "",
      st.CurrentIndex,
      st.ActiveKind,
      st.LoopVideo,
      st.AllowAudio,
      st.ShowOverlayLabel,
      st.LprAnimMode,
      st.LprAnimDurationSec,
      st.LprPlateScale,
      st.LprBackdrop,
      st.LprBgColor,
      st.AnimSeq
    ].join("|");

    if (mediaKey === currentRenderKey) {
      if (!!st.Paused !== lastPaused) {
        applyPauseState(st);
      }
      return;
    }
    currentRenderKey = mediaKey;
    lastPaused = !!st.Paused;

    hideAllMedia();

    if (st.Mode === "black") {
      if (st.ActiveKind === "lpr_animator") applyStageBackdrop(st);
      return;
    }

    if (st.Mode !== "show" || !item) {
      currentAllowAudio = false;
      vidEl.removeAttribute("src");
      vidEl.removeAttribute("data-src");
      try { vidEl.load(); } catch (_) {}
      idleHint.style.display = "block";
      return;
    }

    applyStageBackdrop(st);
    const mediaUrl = "/api/media/file/" + encodeURIComponent(item.Id);

    if (st.ActiveKind === "lpr_animator" && item.Kind === "image") {
      const dur = st.LprAnimDurationSec || 5;
      const sc = st.LprPlateScale || 1;
      const animMode = st.LprAnimMode || "approach";

      document.documentElement.style.setProperty("--anim-dur", dur + "s");
      document.documentElement.style.setProperty("--plate-scale", String(sc));

      if (animMode === "night_glow") {
        lprStage.classList.add("night-mode");
      }

      lprImg.src = mediaUrl;
      lprImg.style.display = "block";

      lprStage.style.display = "flex";
      lprWrap.className = "lpr-plate-wrap";
      void lprWrap.offsetWidth;
      lprWrap.classList.add("anim-" + animMode);
      lprWrap.style.animationPlayState = st.Paused ? "paused" : "running";
    } else if (item.Kind === "image") {
      imgEl.src = mediaUrl;
      imgEl.style.display = "block";
    } else if (item.Kind === "video") {
      currentAllowAudio = !!st.AllowAudio;
      if (vidEl.getAttribute("data-src") !== mediaUrl) {
        vidEl.preload = "auto";
        vidEl.src = mediaUrl;
        vidEl.setAttribute("data-src", mediaUrl);
        try { vidEl.load(); } catch (_) {}
      }
      vidEl.loop = st.LoopVideo !== false;
      vidEl.muted = !currentAllowAudio;
      vidEl.volume = currentAllowAudio ? 1.0 : 0.0;
      vidEl.style.display = "block";
      if (st.Paused) {
        vidEl.pause();
      } else {
        vidEl.play().catch(() => {
          if (currentAllowAudio) {
            vidEl.muted = true;
            btnUnlock.style.display = "block";
          }
          vidEl.play().catch(() => {});
        });
      }
    } else if (item.Kind === "audio") {
      currentAllowAudio = true;
      audTitle.textContent = item.ExpectedLabel || item.FileName;
      audCard.style.display = "flex";
      audEl.muted = false;
      audEl.src = mediaUrl;
      audEl.loop = (st.TotalItems <= 1 && st.LoopVideo !== false);
      if (st.Paused) {
        audEl.pause();
      } else {
        audEl.play().catch(() => {
          btnUnlock.style.display = "block";
        });
      }
    }

    if (st.ShowOverlayLabel) {
      overlayEl.textContent = (item.ExpectedLabel || item.FileName);
      overlayEl.style.display = "block";
    }
  }

  // Sync Layer 1: SSE
  function connectSse() {
    const es = new EventSource(withSid("/api/stream"));
    es.addEventListener("stand_state", (e) => {
      lastSseUpdateMs = Date.now();
      try { renderState(JSON.parse(e.data)); } catch (_) {}
    });
    es.onerror = () => {
      es.close();
      setTimeout(connectSse, 1500);
    };
  }

  // Sync Layer 2: Instant BroadcastChannel across same-origin windows
  if (typeof BroadcastChannel !== "undefined") {
    const bc = new BroadcastChannel(sidParam ? ("detector_qa_lab_stand_" + sidParam) : "detector_qa_lab_stand");
    bc.onmessage = (e) => {
      if (e && e.data) renderState(e.data);
    };
  }

  // Sync Layer 3: Lightweight 600ms fallback poll so Stand NEVER freezes
  setInterval(() => {
    if (Date.now() - lastSseUpdateMs < 500) return;
    fetch(withSid("/api/stand/state"))
      .then((r) => r.json())
      .then((d) => { if (d && d.state) renderState(d.state); })
      .catch(() => {});
  }, 600);

  fetch(withSid("/api/stand/state"))
    .then((r) => r.json())
    .then((d) => renderState(d.state))
    .catch(() => {});
  connectSse();
  showHudTemporarily();
})();
