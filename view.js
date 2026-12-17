/* KPS Overlay browser source.
 *
 * Loaded by index.html from the same origin. Talks to the native companion over
 * WebSocket "/ws" and draws either:
 *   - the falling-bar key indicator ("keys"), or
 *   - the KPS / peak / total stat card ("stats").
 * Both can be shown together ("all").
 *
 * URL parameters:
 *   mode  = 4k | 7k | taiko | catch | std | 2k | 3k | auto   (default: auto)
 *   view  = keys | stats | all                              (default: all)
 *   align = left | center | right                           (default: config mode align)
 *   debug = 1                                               (shows transport/snapshot debug + status hints)
 *
 * Snapshot schema (server -> client, JSON on /ws):
 *   { mode, configVersion, online, playing, epoch, seq, now, kps, peak, total,
 *     counts[], down[], events[[seq, column, pressed(1|0), monotonicMs]] }
 * (The server also sends `offlineCount`; it is ignored here.)
 * Mount-time semantics (see onSnapshot/rebuildView):
 *   - Every snapshot replaces authoritative scalar state (kps/peak/total/...).
 *   - Events are a *recent history* window (bounded on the server). We merge
 *     them by seq so a re-sent backlog is idempotent; bars therefore only ever
 *     reflect the recent tail and never grow without bound.
 *   - A changed epoch, a lower seq (server restarted/rebuilt), or a WS
 *     reconnect clears all drawn bars and replays the recent event window.
 *
 * Fixed mode (?mode=4k etc): if the backend's mode differs, the canvas is
 * hidden entirely (handled by applyMode()). Unknown modes (not in config) are
 * hidden. Without a mode parameter (bare URL) or with ?mode=auto the source
 * always follows the backend's currently active mode, centered by default.
 * Per-mode width/gap/scale are applied by computeLayout() so switching modes
 * never needs a manual relayout.
 *
 * Per-mode config (config.json -> modes[name]):
 *   keys[]            labels, left to right (required)
 *   width             column width at scale 1 (default 35)
 *   gap               gap between columns at scale 1 (default 4)
 *   scale             mode multiplier (default 1)
 *   height            bar region height before scale (default 300)
 *   speed             px/s the bar edges travel (default 450)
 *   fade              trail length in px at scale 1 (default 600)
 *   align             left | center | right (default center)
 *   counter           show per-key press counts (default true)
 *   visible           draw this mode at all (default true)
 *   showKeys/showLabels/showBars   independent key box, label and trail switches
 *   keyBoxMode/labelMode           'always' | 'pressed' | 'none' display modes
 *   barDirection/barRadius/barWidthRatio/barFade   trail geometry and leading-tip fade
 *   keyRadius/keyHeight/fontFamily/fontSize   key box and text styling
 *   keyStyles[]       sparse per-column width, label and color overrides
 *   color             bar/trail color, also the fallback accent (default #61D8F3)
 *   borderColor       key-box outline color (default: white when up, color when down)
 *   keyColor          key-box fill when up (default: none)
 *   pressedColor      key-box fill when down (default: color @ 30%)
 *   fontColor         key label color when up (default: white / accent for specials)
 *   pressedFontColor  key label color when down (default: #fff)
 *   outline           key-box outline width in px at scale 1 (default: adaptive);
 *                     0 or false hides the outline
 *   obsKeysWidth/Height, obsStatsWidth/Height: individual source viewport
 *   obsScene: merged viewport, layout preset, gap and absolute manual positions
 *   x, y, canvasWidth, canvasHeight: legacy scenes only
 *
 * Stats card config (config.json -> stats):
 *   width, height     base canvas size (default 280 x 36, multiplied by fontScale)
 *   fontScale         text multiplier (default 1)
 *   visible           enable this stats panel independently (default true)
 *   items             ordered {type,label,enabled,color} entries; types:
 *                     kps, peak, total, session, avg, mode, elapsed, hold, lastHold or text
 *   showGraph/showKeyBoxes  optional graph and compact key row (both default off)
 *   showPeak/showTotal  legacy defaults used only without items
 *   itemGap, align    horizontal gap (18), row alignment (center)
 *   fontFamily, fontWeight  optional family and normal/bold weight
 *   strokeWidth, strokeColor  text outline (2.5, rgba(0,0,0,.85)); 0 disables
 *   bg                draw the rounded panel (default false)
 *   bgColor           panel fill (default: built-in dark gradient)
 *   color             single-line stat text (default: white)
 *   accent            optional KPS text / panel rim color
 *   x, y              legacy offsets, superseded by mode.obsScene
 *
 * Live config reload: the snapshot carries a numeric `configVersion` the backend
 * bumps whenever config.json is reloaded. When it changes we re-fetch
 * config.json asynchronously. Each request gets a token; responses that no
 * longer match the latest token are discarded, so a slow stale reload can never
 * overwrite a newer one. Reloading re-skins and re-lays-out in place and keeps
 * the event sequence and active bars (columns are dropped only if the key count
 * shrinks), so presses are not dropped just because config changed.
 */

(function () {
  'use strict';

  var DEFAULTS = {
    mode: null,
    view: 'all',
    align: null,
    debug: false
  };

  // ---- DOM ---------------------------------------------------------------
  var stage = document.getElementById('stage');
  var keysCanvas = document.getElementById('keys');
  var statsCanvas = document.getElementById('stats');
  var hintEl = document.getElementById('hint');
  var dbgEl = document.getElementById('dbg');
  var errEl = document.getElementById('err');

  var keysCtx = keysCanvas ? keysCanvas.getContext('2d') : null;
  var statsCtx = statsCanvas ? statsCanvas.getContext('2d') : null;

  // ---- config / url ------------------------------------------------------
  var cfg = null;          // parsed config.json
  var params = parseQuery();
  var opt = {
    mode: (params.mode || '').trim() || DEFAULTS.mode,
    view: normalizeView(params.view),
    align: normalizeAlign(params.align),
    debug: params.debug === '1' || params.debug === 'true'
  };
  var explicitMode = opt.mode && opt.mode.toLowerCase() !== 'auto' ? opt.mode : null; // 仅显式指定具体模式名时固定

  // Live state
  var state = {
    connected: false,
    snap: null,            // latest snapshot
    epoch: null,           // epoch we have synced drawings to
    lastSeq: 0,            // highest event seq applied
    shownMode: null,       // effective backend mode we draw ('' if unknown)
    layout: null,          // computed geometry for shownMode
    bars: [],              // active bars: {col, start, end}
    keyFlash: [],          // per-column last press time (ms, server clock)
    counters: [],          // per-column counts, seeded from snap.counts
    sized: null,           // last sized cache {kw,kh,sw,sh,dpr}
    resized: true,         // force a resize on next frame
    dirtyKeys: true,       // need keys canvas redraw
    dirtyStats: true,      // need stats canvas redraw
    lastGoodMsg: 0,
    err: ''
  };

  // Config fetch bookkeeping. `token` makes async reloads last-writer-wins.
  var configState = {
    token: 0,
    version: null,         // configVersion we have applied (adopted on first snapshot)
    pending: null          // configVersion currently being fetched
  };

  var MAX_BARS = 600;
  var BASE_SPEED = 450;    // px/s, matches the old KeyOverlay barSpeed
  var FONT = '"Segoe UI Variable Text","Segoe UI","Microsoft YaHei UI",system-ui,sans-serif';

  // ---- small helpers -----------------------------------------------------
  function parseQuery() {
    var q = {};
    var s = (location && location.search) || '';
    if (!s) return q;
    s = s.replace(/^\?/, '');
    var parts = s.split('&');
    for (var i = 0; i < parts.length; i++) {
      if (!parts[i]) continue;
      var kv = parts[i].split('=');
      var k = decodeURIComponent(kv[0] || '');
      var v = kv.length > 1 ? decodeURIComponent(kv.slice(1).join('=')) : '';
      if (k) q[k.toLowerCase()] = v;
    }
    return q;
  }

  function normalizeView(v) {
    v = (v || '').toLowerCase();
    if (v === 'kps') v = 'stats'; // accept the older osu-kps naming
    if (v === 'keys' || v === 'stats' || v === 'all') return v;
    return DEFAULTS.view;
  }

  function normalizeAlign(v) {
    v = (v || '').toLowerCase();
    if (v === 'left' || v === 'center' || v === 'right') return v;
    return null;
  }

  function resolveModeName(name) {
    if (!name || !cfg || !cfg.modes) return null;
    if (Object.prototype.hasOwnProperty.call(cfg.modes, name)) return name;
    var lower = name.toLowerCase();
    var keys = Object.keys(cfg.modes);
    for (var i = 0; i < keys.length; i++) {
      if (keys[i].toLowerCase() === lower) return keys[i];
    }
    return null;
  }

  function modeConfig(name) {
    var resolved = resolveModeName(name);
    if (!resolved) return null;
    var route = cfg.gameBindings && state.snap && cfg.gameBindings[state.snap.gameMode];
    var template = cfg.modes[resolved];
    return route && route.template === resolved ? Object.assign({}, template, {keys:route.keys}) : template;
  }

  function statsConfig() {
    return (cfg && cfg.stats && typeof cfg.stats === 'object') ? cfg.stats : {};
  }

  function statsDims() {
    var sc = statsConfig();
    var boxes = sc.showKeyBoxes === true ? 40 : 0;
    var graph = sc.showGraph === true ? clamp(num(sc.graphHeight,56),28,200) : 0;
    return { boxes: boxes, graph: graph,
      w: Math.max(120, num(sc.width, 280)) * clamp(num(sc.fontScale, 1), 0.5, 3),
      h: (Math.max(24, num(sc.height, 36)) + boxes + graph) * clamp(num(sc.fontScale, 1), 0.5, 3)
    };
  }

  function num(v, d) {
    return (typeof v === 'number' && isFinite(v)) ? v : d;
  }

  function isColor(v) {
    return typeof v === 'string' && v.length > 0;
  }

  function setHint(text, online) {
    if (!hintEl) return;
    // Status hints are diagnostic only; keep the live OBS source clean unless
    // the source was opened with &debug=1.
    if (!text || !opt.debug) { hintEl.classList.remove('show'); hintEl.textContent = ''; return; }
    hintEl.textContent = text;
    hintEl.classList.toggle('online', !!online);
    hintEl.classList.add('show');
  }

  function fail(msg) {
    state.err = msg;
    if (errEl) { errEl.textContent = msg; errEl.classList.add('show'); }
    console.error('[KPS Overlay]', msg);
  }

  function dbg() {
    if (!opt.debug || !dbgEl) return;
    var s = state.snap;
    var mc = modeConfig(state.shownMode);
    var lines = [
      'ws: ' + (state.connected ? 'connected' : 'offline'),
      'mode: ' + (state.shownMode || '-') + '  (backend: ' + (s ? s.mode : '-') + ')',
      'view: ' + opt.view + '  align: ' + (currentAlign() || '?'),
      'cfg: v' + (configState.version == null ? '-' : configState.version) +
        (configState.pending == null ? '' : ' (loading v' + configState.pending + ')'),
      'kps: ' + (s ? s.kps : '-') + '  peak: ' + (s ? s.peak : '-') + '  total: ' + (s ? s.total : '-'),
      'seq: ' + state.lastSeq + '  epoch: ' + state.epoch,
      'bars: ' + state.bars.length
    ];
    var cw = mc && typeof mc.canvasWidth === 'number' ? mc.canvasWidth : (cfg && typeof cfg.canvasWidth === 'number' ? cfg.canvasWidth : null);
    var ch = mc && typeof mc.canvasHeight === 'number' ? mc.canvasHeight : (cfg && typeof cfg.canvasHeight === 'number' ? cfg.canvasHeight : null);
    if (cw != null || ch != null) {
      lines.push('OBS 建议尺寸: ' + (cw != null ? cw : '?') + 'x' + (ch != null ? ch : '?'));
    }
    if (state.err) lines.push('err: ' + state.err);
    dbgEl.textContent = lines.join('\n');
  }

  function currentAlign() {
    if (opt.align) return opt.align;
    var mc = modeConfig(state.shownMode);
    if (mc && mc.align) return normalizeAlign(mc.align) || 'center';
    return 'center';
  }

  // ---- transport ---------------------------------------------------------
  var ws = null;
  var reconnectTimer = 0, hideTimer = 0;
  var reconnectDelay = 400;
  var STALE_MS = 4000;

  function wsUrl() {
    var proto = (location.protocol === 'https:') ? 'wss:' : 'ws:';
    return proto + '//' + location.host + (opt.view === 'stats' ? '/ws/stats' : '/ws/live');
  }

  function connect() {
    if (ws) { try { ws.close(); } catch (e) {} ws = null; }
    var url;
    try { url = wsUrl(); }
    catch (e) { fail('无法构造 WebSocket 地址：' + e.message); return; }

    try {
      ws = new WebSocket(url);
    } catch (e) {
      fail('无法连接 KPS Overlay 服务（' + url + '）：' + e.message);
      scheduleReconnect();
      return;
    }
    ws.binaryType = 'arraybuffer';

    ws.onopen = function () {
      state.connected = true;
      reconnectDelay = 400;
      // A fresh connection: forget everything we drew; next snapshot rebuilds.
      state.epoch = null;
      state.lastSeq = 0;
      state.bars.length = 0;
    };

    ws.onmessage = function (ev) {
      var socket = this;
      requestAnimationFrame(function () {
        if (socket === ws && socket.readyState === 1) socket.send('ready');
      });
      var data = ev.data;
      if (typeof data !== 'string') {
        // tolerate binary frames of UTF-8 JSON
        try { data = new TextDecoder('utf-8').decode(data); }
        catch (e) { return; }
      }
      var snap;
      try { snap = JSON.parse(data); }
      catch (e) { return; }
      if (!snap || typeof snap !== 'object') return;
      if (hideTimer) { clearTimeout(hideTimer); hideTimer = 0; }
      state.lastGoodMsg = Date.now();
      onSnapshot(snap);
    };

    ws.onclose = function () {
      // A quiet server may suppress snapshots. Only discard input on a real close.
      state.connected = false;
      state.snap = state.layout = state.epoch = state.sized = null;
      state.lastSeq = state.lastGoodMsg = 0;
      state.shownMode = '';
      state.bars.length = state.keyFlash.length = state.counters.length = 0;
      clock.set = false;
      peaks.fill(0);
      historySecond = -1;
      // A restarted process can reuse an earlier configVersion.
      ++configState.token;
      configState.pending = null;
      configState.version = -1;
      // Freeze pixels only. The old input state was discarded above.
      if (!hideTimer) hideTimer = setTimeout(function () {
        hideTimer = 0;
        if (!state.snap) hideCanvases();
      }, 1200);
      scheduleReconnect();
    };

    ws.onerror = function () {
      // onclose fires right after; just make sure UI reflects offline.
      state.connected = false;
    };
  }

  function scheduleReconnect() {
    if (reconnectTimer) return;
    setHint('KPS Overlay 离线，重连中…', false);
    var delay = reconnectDelay;
    reconnectDelay = Math.min(4000, Math.round(reconnectDelay * 1.6));
    reconnectTimer = setTimeout(function () {
      reconnectTimer = 0;
      connect();
    }, delay);
  }

  // ---- config loading / live reload --------------------------------------
  // Fetch config.json. `version` is the snapshot configVersion that requested
  // this reload (null for the initial page load). Only the newest request's
  // response is allowed to apply; superseded responses are dropped silently.
  function requestConfig(version, done) {
    var token = ++configState.token;
    var xhr;
    try {
      xhr = new XMLHttpRequest();
      // Relative so it resolves identically under http://host/ (-> /config.json)
      // and degrades gracefully if the file is opened directly from disk.
      xhr.open('GET', 'config.json?_=' + Date.now(), true);
    } catch (e) {
      configFailed(token, version, '无法加载 config.json：' + e.message, done);
      return;
    }
    xhr.onreadystatechange = function () {
      if (xhr.readyState !== 4) return;
      if (token !== configState.token) return; // a newer reload superseded us
      if (xhr.status >= 200 && xhr.status < 300) {
        var parsed;
        try { parsed = JSON.parse(xhr.responseText); }
        catch (e) {
          configFailed(token, version, 'config.json 解析失败：' + e.message, done);
          return;
        }
        applyConfig(parsed, version != null);
        if (version != null) configState.version = version;
        configState.pending = null;
        if (done) done(true);
      } else {
        configFailed(token, version, '无法加载 config.json（HTTP ' + xhr.status + '）', done);
      }
    };
    xhr.onerror = function () {
      if (token !== configState.token) return;
      configFailed(token, version,
        '无法加载 config.json（网络错误，请确认访问地址为服务地址而非本地文件）', done);
    };
    try { xhr.send(); }
    catch (e) { configFailed(token, version, '无法加载 config.json：' + e.message, done); }
  }

  function configFailed(token, version, message, done) {
    if (token !== configState.token) return;
    fail(message);
    if (version != null) {
      // Mark this version as handled so a bad file cannot cause a retry storm;
      // the next configVersion bump will try again.
      configState.version = version;
    }
    configState.pending = null;
    if (done) done(false);
  }

  // Called for every snapshot: adopt the first version, reload on change.
  function maybeReloadConfig(snap) {
    var v = snap && typeof snap.configVersion === 'number' && isFinite(snap.configVersion)
      ? snap.configVersion : null;
    if (v == null) return;
    if (configState.version == null) { configState.version = v; return; }
    if (v === configState.version) return;
    if (v === configState.pending) return; // already in flight
    configState.pending = v;
    requestConfig(v, null);
  }

  // Apply parsed config. `live` is true for a reload (not the first load).
  // Does not touch event sequence or active bars: a reload only re-skins and
  // re-lays-out what is already drawn.
  function applyConfig(parsed, live) {
    cfg = parsed;
    // 裸地址（未带 mode 参数）或 ?mode=auto：始终保持 auto，跟随本地后端当前模式；
    // 只有 URL 显式写了具体模式名（如 ?mode=4k）时才固定模式。
    if (!explicitMode) opt.mode = 'auto';
    if (state.snap) applyMode(state.snap.mode, true);
    applyOffsets();
    state.resized = true;
    state.dirtyKeys = true;
    state.dirtyStats = true;
    if (live) dbg();
  }

  // Mirror ObsScene.Apply. Stage dimensions are CSS pixels, independent of devicePixelRatio.
  function applyOffsets() {
    var mc = modeConfig(state.shownMode), sc = statsConfig(), l = state.layout;
    if (!mc || !l) return;
    var align = currentAlign(), ax = align === 'center' ? '-50%' : '0%';
    function viewport(w, h) {
      if (!stage) return;
      stage.style.overflow = 'hidden';
      stage.style.width = w > 0 ? clamp(w,1,16384)+'px' : '';
      stage.style.height = h > 0 ? clamp(h,1,16384)+'px' : '';
    }
    if (opt.view !== 'all') {
      var prefix = opt.view === 'keys' ? 'obsKeys' : 'obsStats';
      viewport(num(mc[prefix+'Width'],0), num(mc[prefix+'Height'],0));
      if (keysCanvas) {
        keysCanvas.style.top = 'auto';
        keysCanvas.style.bottom = '0px';
      }
      setAnchorTranslate(keysCanvas, ax, '0%', 0, 0);
      if (statsCanvas) statsCanvas.style.bottom = '0px';
      setAnchorTranslate(statsCanvas, '-50%', '0%', 0, 0);
      return;
    }
    var sd=statsDims(), kw=shouldShowKeys()?l.width:0, kh=shouldShowKeys()?l.height:0;
    var sw=shouldShowStats()?sd.w:0, sh=shouldShowStats()?sd.h:0;
    var scene=mc.obsScene || {}, gap=kw && kh && sh ? clamp(num(scene.gap,12),0,500) : 0;
    var x=0,y=0,sx=0,sy=0,w=num(scene.width,0),h=num(scene.height,0);
    var legacy=!mc.obsScene && (num(mc.x,0)||num(mc.y,0)||num(sc.x,0)||num(sc.y,0));
    if (legacy) {
      w=num(cfg.canvasWidth,num(mc.canvasWidth,640)); h=num(cfg.canvasHeight,num(mc.canvasHeight,480));
      x=Math.round((w-kw)*(align==='left'?0:align==='right'?1:.5)+num(mc.x,0));
      y=Math.round((h-kh)/2+num(mc.y,0));
      sx=Math.round((w-sw)/2+num(sc.x,0)); sy=Math.round(h-sh-24+num(sc.y,0));
    } else {
      switch (scene.layout) {
        case 'manual':
          x=num(scene.keysX,0); y=num(scene.keysY,0); sx=num(scene.statsX,0); sy=num(scene.statsY,0); break;
        case 'right': sx=kw+gap; break;
        case 'left': x=Math.ceil(sw)+gap; break;
        case 'above': y=Math.ceil(sh)+gap; break;
        default: sy=kh+gap;
      }
    }
    // Only presets center on the cross axis. Absolute and migrated coordinates stay intact.
    if (!legacy && scene.layout!=='manual' && kh && sh) {
      if (scene.layout==='left'||scene.layout==='right') {
        var rowH=h||Math.max(kh,Math.ceil(sh));
        y=Math.floor((rowH-kh)/2); sy=Math.floor((rowH-Math.ceil(sh))/2);
      } else {
        var colW=w||Math.max(kw,Math.ceil(sw));
        x=Math.floor((colW-kw)/2); sx=Math.floor((colW-Math.ceil(sw))/2);
      }
    }
    viewport(w||Math.ceil(Math.max(kw?x+kw:0,sw?sx+sw:0)),h||Math.ceil(Math.max(kh?y+kh:0,sh?sy+sh:0)));
    function place(el,left,top) {
      if (!el) return;
      el.style.left=left+'px'; el.style.top=top+'px';
      el.style.right='auto'; el.style.bottom='auto'; el.style.transform='none';
    }
    place(keysCanvas,x,y);
    place(statsCanvas,sx,sy);
  }

  function setAnchorTranslate(el, ax, ay, x, y) {
    if (!el) return;
    el.style.transform = 'translate(' + ax + ',' + ay + ') translate(' + x + 'px,' + y + 'px)';
  }

  // ---- snapshots ---------------------------------------------------------
  function onSnapshot(snap) {
    // Config version first: a reload is async and must not disturb this frame.
    maybeReloadConfig(snap);

    var prevEpoch = state.epoch;
    var prevSeq = state.lastSeq;
    var epoch = typeof snap.epoch === 'number' ? snap.epoch : 0;
    var seq = typeof snap.seq === 'number' ? snap.seq : 0;

    var rebuild = false;
    if (prevEpoch === null) rebuild = true;         // first snapshot after connect
    else if (epoch !== prevEpoch) rebuild = true;   // server reset/new run
    else if (seq < prevSeq) rebuild = true;         // server seq went backwards

    var prevMode = state.shownMode;

    sampleHistory(performance.now(), num(snap.kps,0));
    var prevGame = state.snap && state.snap.gameMode;
    state.snap = snap;
    state.epoch = epoch;
    syncClock(snap);

    applyMode(snap.mode, prevGame !== snap.gameMode);

    // Mode switch inside the same epoch: clear bars (different column set).
    if (state.shownMode !== prevMode) rebuild = true;

    // counts[] and down[] are authoritative in every snapshot; assign directly
    // so we never double-count a press that is also present in `events`.
    syncAuthoritative(snap);

    if (opt.view === 'stats') {
      state.bars.length = 0;
    } else if (rebuild) {
      rebuildView(snap, seq);
    } else {
      applyRecentEvents(snap, seq);
    }

    state.lastSeq = seq;
    state.dirtyKeys = true;
    state.dirtyStats = true;
    dbg();
  }

  function syncAuthoritative(snap) {
    var counts = Array.isArray(snap.counts) ? snap.counts : [];
    var down = Array.isArray(snap.down) ? snap.down : [];
    var n = Math.max(counts.length, down.length, state.layout ? state.layout.slots.length : 0);
    for (var i = 0; i < n; i++) {
      state.counters[i] = num(counts[i], 0);
    }
  }

  // Rebuild everything authoritative from one snapshot.
  function rebuildView(snap, seq) {
    state.bars.length = 0;
    state.lastSeq = 0;
    // Replay the recent window so bars appear on a fresh load/reconnect.
    applyRecentEvents(snap, seq);
    dbg();
  }

  // Merge the snapshot's recent event backlog into active bars. Events carry a
  // monotonic seq, so re-sent backlog is idempotent: only seq > lastSeq is
  // applied. On rebuild the bars are cleared and lastSeq reset, replaying the
  // whole recent window.
  function applyRecentEvents(snap, seq) {
    var events = Array.isArray(snap.events) ? snap.events : [];
    var nowMs = typeof snap.now === 'number' ? snap.now : 0;
    var layout = state.layout;

    for (var i = 0; i < events.length; i++) {
      var e = events[i];
      if (!Array.isArray(e) || e.length < 4) continue;
      var eseq = Number(e[0]);
      if (!isFinite(eseq) || eseq <= state.lastSeq) continue; // already applied (idempotent)
      var col = e[1] | 0;
      var pressed = e[2] ? 1 : 0;
      var ms = typeof e[3] === 'number' ? e[3] : nowMs;

      if (layout && (col < 0 || col >= layout.slots.length)) continue;

      if (layout) {
        var open = null;
        for (var b = state.bars.length - 1; b >= 0; b--) {
          if (state.bars[b].col === col && state.bars[b].end == null) { open = state.bars[b]; break; }
        }
        if (pressed && !open) state.bars.push({ col: col, start: ms, end: null });
        if (!pressed && open) open.end = Math.max(open.start, ms);
      }
      if (eseq > state.lastSeq) state.lastSeq = eseq;
    }

    if (layout) {
      // The backlog can lose a break while a source is suspended. Reconcile
      // both directions, including a later press in the same lane.
      if (Array.isArray(snap.down)) {
        var down = snap.down, seen = [];
        for (var k = 0; k < state.bars.length; k++) {
          var bar = state.bars[k];
          if (bar.end != null) continue;
          var start = down[bar.col];
          if (start === bar.start && start > 0 && !seen[bar.col]) {
            seen[bar.col] = true;
          } else {
            bar.end = Math.max(bar.start, start > 0 ? start : nowMs);
          }
        }
        for (var c = 0; c < down.length && c < layout.slots.length; c++) {
          if (!seen[c] && typeof down[c] === 'number' && down[c] > 0)
            state.bars.push({ col: c, start: down[c], end: null });
        }
      }
      pruneBars(nowMs);
    }
  }

  function pruneBars(now) {
    var out = [];
    var layout = state.layout;
    if (!layout) { state.bars.length = 0; return; }
    var maxAge = ((layout.barH + layout.trail) / layout.speed) * 1000 + 60;
    for (var i = 0; i < state.bars.length; i++) {
      var b = state.bars[i];
      if (b.end == null || now - b.end < maxAge) out.push(b);
    }
    if (out.length > MAX_BARS) out.splice(0, out.length - MAX_BARS);
    state.bars = out;
  }

  // ---- mode / layout -----------------------------------------------------
  // force = recompute geometry even if the mode name is unchanged (config reload).
  function applyMode(backendMode, force) {
    var want = opt.mode;
    var isAuto = !want || want.toLowerCase() === 'auto';
    var effective;
    if (isAuto) {
      effective = backendMode
        ? (resolveModeName(backendMode) || '')
        : (resolveModeName(cfg && cfg.defaultMode) || '');
    } else {
      effective = resolveModeName(want) || want; // fixed mode
    }

    if (state.snap && state.snap.gameMode && !backendMode) effective = '';
    var mc = modeConfig(effective);
    var prevLayout = state.layout;

    if (!mc) {
      // Unknown mode -> hidden.
      state.shownMode = '';
      state.layout = null;
      hideCanvases();
      setHint('此模式还没有绑定模板：' + ((state.snap && state.snap.gameMode) || backendMode || want || '?'), false);
      applyOffsets();
      return;
    }

    // Fixed mode: hide when backend is in a different mode.
    if (!isAuto) {
      if (backendMode && backendMode !== effective) {
        state.shownMode = '';
        state.layout = null;
        hideCanvases();
        setHint('当前模板为 ' + backendMode + '，这个源只显示 ' + effective, false);
        applyOffsets();
        return;
      }
    }

    if (mc.visible === false) {
      state.shownMode = '';
      state.layout = null;
      hideCanvases();
      setHint('已关闭此模板的显示：' + effective, false);
      applyOffsets();
      return;
    }

    if (state.shownMode !== effective || force || !state.layout) {
      state.shownMode = effective;
      state.layout = computeLayout(effective, mc);
      // Keep bars across a reload unless the column count actually shrank.
      if (prevLayout && prevLayout.n !== state.layout.n) {
        var n = state.layout.n;
        state.bars = state.bars.filter(function (bar) { return bar.col < n; });
      }
      state.resized = true;   // force canvas display + size refresh
    }
    setHint('', false);
    applyAlign();
    applyOffsets();
  }

  function hideCanvases() {
    if (keysCanvas) keysCanvas.style.display = 'none';
    if (statsCanvas) statsCanvas.style.display = 'none';
  }

  function showCanvases(showKeys, showStats) {
    if (keysCanvas) keysCanvas.style.display = showKeys ? 'block' : 'none';
    if (statsCanvas) statsCanvas.style.display = showStats ? 'block' : 'none';
  }

  function applyAlign() {
    if (!stage) return;
    stage.setAttribute('data-align', currentAlign());
  }

  function outlineWidth(v, scale) {
    if (v === false) return 0;
    if (v === true) return Math.max(1, 1.2 * scale);
    if (typeof v === 'number' && isFinite(v) && v >= 0) return v * scale;
    return null; // legacy adaptive width (1.2 up / 2 down)
  }

  function computeLayout(modeName, mc) {
    var keys = Array.isArray(mc.keys) ? mc.keys.slice() : [];
    var n = keys.length;
    var width = Math.max(8, num(mc.width, 35));
    var gap = Math.max(0, num(mc.gap, 4));
    var scale = Math.max(0.25, num(mc.scale, 1));
    var height = Math.max(40, num(mc.height, 300));
    var speed = Math.max(40, num(mc.speed, BASE_SPEED));
    var counter = mc.counter !== false;

    var colW = width * scale, gapS = gap * scale, pad = 6 * scale;
    var boxMode = mc.keyBoxMode === 'pressed' ? 'pressed' : (mc.keyBoxMode === 'none' || mc.keyBoxMode === 'off' || mc.showKeys === false ? 'off' : 'always');
    var labelMode = mc.labelMode === 'pressed' ? 'pressed' : (mc.labelMode === 'none' || mc.labelMode === 'off' || mc.showLabels === false ? 'off' : 'always');
    var boxes = boxMode !== 'off', labels = labelMode !== 'off', bars = mc.showBars !== false;
    var down = mc.barDirection === 'down', slots = [], x = pad, keyH = 0, counterH = 0;
    var styles = Array.isArray(mc.keyStyles) ? mc.keyStyles : [];
    for (var i = 0; i < n; i++) {
      var s = styles[i] || {}, w = Math.max(8, num(s.width, width)) * scale;
      var h = num(mc.keyHeight, 0) > 0 ? mc.keyHeight * scale : w;
      var fs = num(mc.fontSize, 0) > 0 ? mc.fontSize * scale : clamp(w * .46, 9, 22);
      var sl = { x:x, w:w, h:h, fs:fs, label:typeof s.label === 'string' ? s.label : displayKey(keys[i]) };
      ['color','borderColor','keyColor','pressedColor','fontColor','pressedFontColor'].forEach(function(k) {
        sl[k] = isColor(s[k]) ? s[k] : isColor(mc[k]) ? mc[k] : null;
      });
      sl.color = sl.color || '#61D8F3'; slots.push(sl); x += w + gapS;
      if (boxes || labels) keyH = Math.max(keyH, h);
      if (counter) counterH = Math.max(counterH, Math.ceil(Math.max(8, Math.round(fs*.6)) + 10*scale));
    }
    var gapUp = bars && (boxes || labels || counter) ? Math.ceil(3*scale) : 0;
    var canvasH = Math.ceil(bars ? Math.max(keyH+gapUp+40+counterH,height*scale) : keyH+counterH);
    var barH = bars ? canvasH-keyH-gapUp-counterH : 0;
    var canvasW = Math.ceil(x-(n ? gapS : 0)+pad);
    var trail = Math.max(0,num(mc.fade,70)*scale);
    slots.forEach(function(sl) { sl.y = down ? counterH+keyH-sl.h : barH+gapUp; });

    return {
      mode: modeName, boxes:boxes, boxMode:boxMode, labels:labels, labelMode:labelMode, bars:bars, down:down,
      barRadius:Math.max(0,num(mc.barRadius,2))*scale, keyRadius:Math.max(0,num(mc.keyRadius,4))*scale,
      ratio:clamp(num(mc.barWidthRatio,.8),.2,1), barFade:mc.barFade === true,
      family:typeof mc.fontFamily === 'string' && mc.fontFamily.trim() ? JSON.stringify(mc.fontFamily.trim())+','+FONT : FONT,
      n: n,
      colW: colW,
      gap: gapS,
      pad: pad,
      width: canvasW,
      height: canvasH,
      barH: barH,
      keyH: keyH,
      gapUp: gapUp,
      counterH: counterH,
      labelH: keyH,
      trail: trail,
      speed: speed * scale,
      scaleR: colW / 35,
      counter: counter,
      color: isColor(mc.color) ? mc.color : '#61D8F3',
      borderColor: isColor(mc.borderColor) ? mc.borderColor : null,
      keyColor: isColor(mc.keyColor) ? mc.keyColor : null,
      pressedColor: isColor(mc.pressedColor) ? mc.pressedColor : null,
      fontColor: isColor(mc.fontColor) ? mc.fontColor : null,
      pressedFontColor: isColor(mc.pressedFontColor) ? mc.pressedFontColor : null,
      outline: outlineWidth(mc.outline, scale),
      ox: num(mc.x, 0),
      oy: num(mc.y, 0),
      keys: keys,
      slots: slots
    };
  }

  function displayKey(k) {
    if (k === 'Space' || k === ' ' || k === 'SPACE') return '␣';
    if (k === ',') return ',';
    if (k === '.') return '.';
    if (k === ';') return ';';
    return String(k).toUpperCase();
  }

  // ---- drawing -----------------------------------------------------------
  var dpr = 1;
  function resizeCanvases() {
    dpr = Math.min(2, window.devicePixelRatio || 1);
    var layout = state.layout;
    if (!layout) return;

    if (shouldShowKeys()) {
      sizeCanvas(keysCanvas, layout.width, layout.height);
    } else if (keysCanvas) {
      keysCanvas.style.display = 'none';
    }
    if (shouldShowStats()) {
      var sd = statsDims();
      sizeCanvas(statsCanvas, sd.w, sd.h);
    } else if (statsCanvas) {
      statsCanvas.style.display = 'none';
    }
  }

  function sizeCanvas(canvas, cssW, cssH) {
    if (!canvas) return;
    canvas.style.display = 'block';
    canvas.style.width = cssW + 'px';
    canvas.style.height = cssH + 'px';
    canvas.width = Math.round(cssW * dpr);
    canvas.height = Math.round(cssH * dpr);
  }

  function shouldShowKeys() { var l=state.layout; return !!(l && l.n && (l.boxes || l.labels || l.counter || l.bars) && opt.view !== 'stats'); }
  function shouldShowStats() { return opt.view !== 'keys' && statsConfig().visible !== false; }

  function hasActiveKeysAnimation() {
    if (state.bars.length > 0) return true;
    var snap = state.snap;
    var down = snap && Array.isArray(snap.down) ? snap.down : [];
    for (var i = 0; i < down.length; i++) {
      if (down[i]) return true;
    }
    return false;
  }

  function drawFrame(ts) {
    if (!dpr) dpr = Math.min(2, window.devicePixelRatio || 1);

    if (state.layout && cfg) {
      var sd = statsDims();
      var need = state.resized || !state.sized ||
        state.sized.kw !== state.layout.width || state.sized.kh !== state.layout.height ||
        state.sized.sw !== sd.w || state.sized.sh !== sd.h ||
        state.sized.dpr !== dpr;
      if (need) {
        resizeCanvases();
        showCanvases(shouldShowKeys(), shouldShowStats());
        state.sized = {
          kw: state.layout.width, kh: state.layout.height,
          sw: sd.w, sh: sd.h, dpr: dpr
        };
        state.resized = false;
        state.dirtyKeys = true;
        state.dirtyStats = true;
      }
      if (sampleHistory(performance.now(), 0) && sd.graph) state.dirtyStats = true;
      var now = serverNow();
      if (state.bars.length > 0) pruneBars(now);
      if (shouldShowKeys() && (state.dirtyKeys || hasActiveKeysAnimation(now))) {
        drawKeys(ts);
        state.dirtyKeys = false;
      }
      if (shouldShowStats() && state.dirtyStats) {
        drawStats();
        state.dirtyStats = false;
      }
    }

    if (opt.debug) dbg();
    requestAnimationFrame(drawFrame);
  }

  function drawKeys(ts) {
    var layout = state.layout;
    var ctx = keysCtx;
    if (!ctx || !layout) return;
    var W = layout.width;
    var root = layout.scaleR;               // visual scale factor vs 35px baseline
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.clearRect(0, 0, W, layout.height);

    var snap = state.snap;
    // Server-clock "now" for bar aging, advanced by rAF so bars scroll smoothly
    // between snapshots.
    var now = serverNow();

    var barTop = layout.down ? layout.height-layout.barH : 0;
    var barBottom = barTop + layout.barH;
    var down = snap && Array.isArray(snap.down) ? snap.down : [];

    // The leading edge follows key-down; the trailing edge follows key-up.
    // A held key (end == null) keeps extending, preserving full hold length.
    ctx.save();
    ctx.beginPath();
    ctx.rect(0, barTop, W, layout.barH);
    ctx.clip();
    for (var bi = 0; layout.bars && bi < state.bars.length; bi++) {
      var bar = state.bars[bi];
      var slot = layout.slots[bar.col];
      if (!slot) continue;
      var near = bar.end == null ? 0 : Math.max(0, now-bar.end)*layout.speed/1000;
      var far = Math.max(near+1, Math.max(0, now-bar.start)*layout.speed/1000);
      if (near >= layout.barH) continue;
      var y = layout.down ? barTop+near : barBottom-Math.min(far,layout.barH+layout.barRadius);
      var len = Math.min(far,layout.barH+layout.barRadius)-near;
      var seamless = layout.gap <= 0.001;
      var w = seamless ? slot.w : slot.w*layout.ratio;
      var bx = seamless ? slot.x - 0.35 : slot.x+(slot.w-w)/2;
      var bw = seamless ? slot.w + 0.7 : w;
      ctx.fillStyle = '#61D8F3'; ctx.fillStyle = slot.color;
      var resolvedColor = ctx.fillStyle;
      var edge = layout.down ? barTop+far : barBottom-far, fade = Math.min(far-near,layout.trail);
      if (layout.barFade && fade > 0 && far-fade < layout.barH) {
        var gradient=ctx.createLinearGradient(0,edge,0,edge+(layout.down?-fade:fade));
        // Transparent endpoint with the same hue (also supports named CSS colors).
        gradient.addColorStop(0,'transparent'); gradient.addColorStop(1,resolvedColor); ctx.fillStyle=gradient;
      }
      if (seamless) ctx.fillRect(bx, y, bw, len);
      else { roundRect(ctx, bx, y, bw, len, layout.barRadius); ctx.fill(); }
    }
    ctx.restore();

    // Key boxes at the bottom (KeyOverlay style): outlined square, label inside,
    // optional per-key count underneath.
    var seamlessKeys = layout.gap <= 0.001;
    for (var j = 0; j < layout.slots.length; j++) {
      var sl = layout.slots[j];
      var pressed = !!down[j];
      var bx = sl.x, by = sl.y, bw = sl.w, bh = sl.h;
      var r = seamlessKeys ? 0 : layout.keyRadius; root=bw/35;

      // Fill: keyColor when up (only in 'always' mode), pressedColor when down.
      var showIdleBox = layout.boxMode === 'always';
      var showNowBox = showIdleBox || (layout.boxMode === 'pressed' && pressed);
      if (showIdleBox && sl.keyColor) {
        ctx.fillStyle = sl.keyColor;
        roundRect(ctx, bx, by, bw, bh, r);
        ctx.fill();
      }
      if (showNowBox && pressed) {
        ctx.fillStyle = sl.pressedColor || sl.color;
        roundRect(ctx, bx, by, bw, bh, r);
        ctx.fill();
      }

      // Outline: explicit borderColor/outline win; otherwise the original
      // white-while-up / accent-while-down look is preserved.
      var ow = layout.outline != null
        ? layout.outline
        : (pressed ? Math.max(1.5, 2 * root) : Math.max(1, 1.2 * root));
      if (showNowBox && ow > 0 && ow < Math.min(bw,bh)) {
        ctx.strokeStyle = sl.borderColor || (pressed
          ? withAlpha(sl.color, 0.95)
          : 'rgba(255,255,255,0.42)');
        ctx.lineWidth = ow;
        roundRect(ctx, bx + ow / 2, by + ow / 2, bw - ow, bh - ow, Math.max(0, r - ow / 2));
        ctx.stroke();
      }

      var fs = sl.fs;
      ctx.fillStyle = pressed ? sl.pressedFontColor || '#fff' : sl.fontColor || (pcd(sl.label) ? withAlpha(sl.color,.95) : 'rgba(255,255,255,.82)');
      ctx.font = '700 ' + fs + 'px ' + layout.family;
      ctx.textAlign = 'center'; ctx.textBaseline = 'middle';
      var showNowLabel = layout.labelMode === 'always' || (layout.labelMode === 'pressed' && pressed);
      if (showNowLabel) ctx.fillText(sl.label,bx+bw/2,by+bh/2+.5,bw);

      if (layout.counter) {
        var cnt = state.counters[j] || 0;
        ctx.fillStyle = pressed ? withAlpha(sl.color, 0.95) : 'rgba(255,255,255,0.5)';
        ctx.font = '500 ' + Math.max(8, Math.round(fs * 0.6)) + 'px ' + layout.family;
        ctx.fillText(formatCount(cnt), bx+bw/2, (layout.down ? 0 : layout.height-layout.counterH)+layout.counterH/2,bw);
      }
    }
  }

  // Local monotonic seconds: map/epoch resets must not erase the time window.
  var peaks = new Float64Array(600), historySecond = -1;
  function sampleHistory(ms, kps) {
    var second = Math.floor(ms / 1000), moved = second > historySecond;
    if (moved) {
      if (second-historySecond >= peaks.length) peaks.fill(0);
      else for (var t=historySecond+1; t<=second; t++) peaks[t % peaks.length]=0;
      historySecond=second;
    }
    var i=second % peaks.length;
    peaks[i]=Math.max(peaks[i],kps);
    return moved;
  }

  function drawTrend(ctx,w,h,seconds,accent) {
    var left=35, right=w-5, top=4, bottom=h-5, max=1;
    function value(i) { return peaks[(historySecond+1-seconds+i+600)%600]; }
    for (var i=0;i<seconds;i++) max=Math.max(max,value(i));
    ctx.fillStyle='rgba(14,18,36,.82)'; ctx.fillRect(0,0,w,h);
    ctx.strokeStyle='rgba(255,255,255,.18)'; ctx.lineWidth=1;
    ctx.beginPath();
    for (var j=0;j<3;j++) { var y=top+(bottom-top)*j/2; ctx.moveTo(left,y); ctx.lineTo(right,y); }
    ctx.stroke(); ctx.beginPath();
    for (var k=0;k<seconds;k++) {
      var x=left+(right-left)*k/(seconds-1), y=bottom-(bottom-top)*value(k)/max;
      if (!k) ctx.moveTo(x,y); else ctx.lineTo(x,y);
    }
    ctx.lineWidth=2; ctx.lineJoin='round'; ctx.strokeStyle=accent; ctx.stroke();
    ctx.lineTo(right,bottom); ctx.lineTo(left,bottom); ctx.closePath();
    var wash=ctx.createLinearGradient(0,top,0,bottom);
    wash.addColorStop(0,withAlpha(accent,.40)); wash.addColorStop(1,withAlpha(accent,.04));
    ctx.fillStyle=wash; ctx.fill();
    ctx.fillStyle='#fff'; ctx.font='10px '+FONT; ctx.textAlign='left'; ctx.textBaseline='top';
    ctx.fillText(String(max),4,top); ctx.textBaseline='bottom';
    ctx.fillText(seconds>=120 && seconds%60===0 ? seconds/60+'m' : seconds+'s',4,bottom);
  }

  function drawCompactKeys(ctx,w,h,snap) {
    var layout=state.layout, step=Math.min(44,(w-8)/Math.max(1,layout.n));
    ctx.textAlign='center'; ctx.textBaseline='middle';
    layout.slots.forEach(function(slot,i) {
      var x=(w-step*layout.n)/2+step*(i+.5), pressed=(snap.down||[])[i];
      ctx.fillStyle=pressed ? slot.pressedColor || slot.color : slot.keyColor || 'rgba(32,38,55,.9)';
      roundRect(ctx,x-step*.46,3,step*.92,h-6,4); ctx.fill();
      ctx.fillStyle=pressed ? slot.pressedFontColor || '#fff' : slot.fontColor || '#fff';
      ctx.font='bold 13px '+FONT; ctx.fillText(slot.label,x,layout.counter?14:h/2,step*.85);
      if (layout.counter) { ctx.font='10px '+FONT; ctx.fillText(formatCount(state.counters[i]||0),x,28,step*.85); }
    });
  }

  function elapsedText(ms) {
    var sec=Math.floor(Math.max(0,ms)/1000), min=Math.floor(sec/60);
    function two(n) { return (n<10?'0':'')+n; }
    return (min>=60 ? Math.floor(min/60)+':' : '')+two(min%60)+':'+two(sec%60);
  }

  function drawStats() {
    var ctx = statsCtx;
    if (!ctx) return;
    var sc = statsConfig();
    var dims = statsDims();
    var scale = clamp(num(sc.fontScale, 1), 0.5, 3);
    var W = dims.w;
    var H = dims.h;
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.clearRect(0, 0, W, H);

    var accent = sc.accent || '#ffffff';
    if (sc.bg === true) {
      if (isColor(sc.bgColor)) {
        ctx.fillStyle = sc.bgColor;
      } else {
        var bg = ctx.createLinearGradient(0, 0, W, H);
        bg.addColorStop(0, 'rgba(18,22,44,0.72)');
        bg.addColorStop(1, 'rgba(10,13,28,0.72)');
        ctx.fillStyle = bg;
      }
      roundRect(ctx, 0, 0, W, H, 10 * scale);
      ctx.fill();
      ctx.strokeStyle = withAlpha(accent, 0.35);
      ctx.lineWidth = 1;
      roundRect(ctx, 0.5, 0.5, W - 1, H - 1, 10 * scale);
      ctx.stroke();
    }

    var snap = state.snap || {};
    if (dims.boxes || dims.graph) {
      ctx.save(); ctx.scale(scale,scale);
      if (dims.boxes) drawCompactKeys(ctx,W/scale,dims.boxes,snap);
      if (dims.graph) {
        ctx.translate(0,H/scale-dims.graph);
        drawTrend(ctx,W/scale,dims.graph,Math.round(clamp(num(sc.graphSeconds,300),15,600)), sc.accent || state.layout.color);
      }
      ctx.restore();
      H -= (dims.boxes+dims.graph)*scale;
    }
    var items = Array.isArray(sc.items) ? sc.items : [
      {type:'kps', label:'KPS'}, {type:'peak', label:'MAX', enabled:sc.showPeak},
      {type:'total', enabled:sc.showTotal}
    ];
    var parts = [];
    items.forEach(function (it) {
      if (!it || it.enabled === false || ['kps','peak','total','session','avg','mode','text','elapsed','hold','lastHold'].indexOf(it.type) < 0) return;
      var label = typeof it.label === 'string' ? it.label : ({elapsed:'TIME', hold:'HOLD', lastHold:'TAP'}[it.type] || '');
      var val = '';
      if (it.type === 'avg') val = num(snap.avg, 0).toFixed(1);
      else if (it.type === 'elapsed') val = elapsedText(num(snap.elapsedMs,0));
      else if (it.type === 'hold' || it.type === 'lastHold') val = num(snap[it.type === 'hold' ? 'avgHoldMs' : 'lastHoldMs'],0)+'ms';
      else if (it.type === 'mode') val = String(snap.gameMode || state.shownMode || snap.mode || '').toUpperCase();
      else if (it.type !== 'text') {
        val = String(snap[it.type] == null ? 0 : snap[it.type]);
        if (it.thousands === true) val = formatThousands(val);
      }
      var text;
      if (it.type === 'text') text = label;
      else if (!label) text = val;
      else if (!val) text = label;
      else text = it.labelPos === 'suffix' ? (val + ' ' + label) : (label + ' ' + val);
      var kpsTierColor = it.type === 'kps' && sc.kpsColorEnabled !== false ? resolveKpsColor(sc.kpsColors, num(snap.kps, 0)) : null;
      if (text) parts.push({value:val, prefix:label && val && it.labelPos !== "suffix" ? label + " " : "", suffix:label && val && it.labelPos === "suffix" ? " " + label : (!val ? label : ""), type:it.type, color:kpsTierColor || it.color || (it.type === 'kps' && sc.accent) || sc.color || '#fff'});
    });
    if (!parts.length) return;
    ctx.save();
    if (dims.boxes) ctx.translate(0,dims.boxes*scale);
    var family = typeof sc.fontFamily === 'string' && sc.fontFamily.trim();
    var fontPx = 18 * scale;
    ctx.font = (sc.fontWeight === 'normal' ? '400 ' : '700 ') + fontPx + 'px ' + (family ? JSON.stringify(family) + ', ' : '') + FONT;
    ctx.textBaseline = 'middle'; ctx.lineJoin = 'round';
    var gap = Math.max(0,num(sc.itemGap,18)) * scale, pad = 6 * scale;
    var stroke = clamp(num(sc.strokeWidth,2.5),0,6) * scale;
    ctx.strokeStyle = sc.strokeColor || 'rgba(0,0,0,.85)'; if (stroke) ctx.lineWidth = stroke;
    var align = sc.align === 'left' ? 0 : sc.align === 'right' ? 1 : .5;
    var dw = 0;
    function measure(s) { return ctx.measureText(s).width; }
    for (var d = 0; d < 10; d++) dw = Math.max(dw, measure(String(d)));
    parts.forEach(function(p) {
      p.runs = []; var x = 0;
      function append(text) {
        (text.match(/[0-9]|[^0-9]+/g) || []).forEach(function(s) {
          var w = measure(s), cell = /^[0-9]$/.test(s) ? dw : w;
          p.runs.push({text:s, x:x + (cell-w)/2}); x += cell;
        });
      }
      append(p.prefix); var start = x, first = p.runs.length;
      append(p.value);
      var min = /^(hold|lastHold)$/.test(p.type) ? 3*dw + measure('ms') : p.type === 'avg' ? 3*dw + measure('.') : /^(kps|peak)$/.test(p.type) ? 2*dw : 0;
      var extra = Math.max(0, min - (x-start));
      for (var j = first; j < p.runs.length; j++) p.runs[j].x += extra;
      x += extra; append(p.suffix); p.width = x;
    });
    function paint(p,x) {
      ctx.fillStyle = p.color;
      p.runs.forEach(function(run) {
        if (stroke) ctx.strokeText(run.text,x+run.x,0);
        ctx.fillText(run.text,x+run.x,0);
      });
    }
    if (sc.layout === 'column') {
      var lineH = fontPx * 1.15;
      var rowGap = Math.max(0, num(sc.itemGap, 8)) * scale;
      var totalH = parts.length * lineH + Math.max(0, parts.length - 1) * rowGap;
      var maxW = 1;
      parts.forEach(function (p) { if (p.width > maxW) maxW = p.width; });
      var fitX = Math.min(1, (W - 2 * pad) / maxW);
      var fitY = Math.min(1, (H - 2 * pad) / Math.max(1, totalH));
      var fitC = Math.min(fitX, fitY);
      var startY = (H - totalH * fitC) / 2;
      ctx.textAlign = 'left';
      for (var ri = 0; ri < parts.length; ri++) {
        var rp = parts[ri];
        var rx = pad + align * (W - 2 * pad - rp.width * fitC);
        var ry = startY + (ri * (lineH + rowGap) + lineH / 2) * fitC;
        ctx.save();
        ctx.translate(rx, ry);
        ctx.scale(fitC, fitC);
        paint(rp,0);
        ctx.restore();
      }
    } else {
      ctx.textAlign = 'left';
      var need = parts.reduce(function (sum, p) { return sum + p.width; }, gap * (parts.length - 1));
      var fit = Math.min(1,(W - 2 * pad) / Math.max(1,need));
      ctx.translate(pad + align * (W - 2 * pad - need * fit), H / 2); ctx.scale(fit, 1);
      var x = 0;
      parts.forEach(function (p) {
        paint(p,x);
        x += p.width + gap;
      });
    }
    ctx.restore();
  }

  // ---- clock helpers -----------------------------------------------------
  // Map server monotonic ms -> local ms, advancing with performance.now()
  // between snapshots so scrolling is smooth.
  var clock = { local: 0, server: 0, offset: 0, set: false };
  function advanceClock(local) {
    var elapsed = Math.max(0, local - clock.local);
    var projected = clock.server + elapsed;
    var correction = clamp(local + clock.offset - projected, 0, elapsed * 0.05);
    clock.local = local;
    clock.server = projected + correction;
    return clock.server;
  }

  function serverNow() {
    return clock.set ? advanceClock(performance.now()) : 0;
  }

  function syncClock(snap) {
    if (!snap || typeof snap.now !== 'number' || !isFinite(snap.now)) return;
    var local = performance.now(), offset = snap.now - local;
    if (!clock.set) {
      clock.local = local;
      clock.server = snap.now;
      clock.offset = offset;
      clock.set = true;
      return;
    }
    // A cached or delayed snapshot can only lower the observed offset. Prefer
    // the freshest observation and approach it without jumping a drawn bar.
    advanceClock(local);
    clock.offset = Math.max(clock.offset, offset);
  }

  // ---- drawing utils -----------------------------------------------------
  function withAlpha(color, a) {
    var rgb = hexToRgb(color);
    if (rgb) return 'rgba(' + rgb[0] + ',' + rgb[1] + ',' + rgb[2] + ',' + a + ')';
    if (typeof color === 'string') {
      var m = color.match(/^rgba?\(\s*([\d.]+)\s*,\s*([\d.]+)\s*,\s*([\d.]+)/i);
      if (m) return 'rgba(' + m[1] + ',' + m[2] + ',' + m[3] + ',' + a + ')';
    }
    return 'rgba(255,255,255,' + a + ')';
  }

  function hexToRgb(hex) {
    if (typeof hex !== 'string') return null;
    hex = hex.trim();
    if (hex[0] !== '#') return null;
    if (hex.length === 4) {
      return [parseInt(hex[1] + hex[1], 16), parseInt(hex[2] + hex[2], 16), parseInt(hex[3] + hex[3], 16)];
    }
    if (hex.length === 7) {
      return [parseInt(hex.slice(1, 3), 16), parseInt(hex.slice(3, 5), 16), parseInt(hex.slice(5, 7), 16)];
    }
    return null;
  }

  function roundRect(ctx, x, y, w, h, r) {
    r = Math.min(r, w / 2, h / 2);
    ctx.beginPath();
    ctx.moveTo(x + r, y);
    ctx.arcTo(x + w, y, x + w, y + h, r);
    ctx.arcTo(x + w, y + h, x, y + h, r);
    ctx.arcTo(x, y + h, x, y, r);
    ctx.arcTo(x, y, x + w, y, r);
    ctx.closePath();
  }

  function clamp(v, lo, hi) { return v < lo ? lo : (v > hi ? hi : v); }

  function formatCount(n) {
    if (n >= 1e9) return (n / 1e9).toFixed(n >= 1e10 ? 0 : 2) + 'B';
    if (n >= 1e6) return (n / 1e6).toFixed(n >= 1e7 ? 0 : 2) + 'M';
    if (n >= 1e4) return (n / 1e3).toFixed(n >= 1e5 ? 0 : 1) + 'k';
    return String(n);
  }

  function formatThousands(s) {
    return /^\d+$/.test(s) ? s.replace(/\B(?=(\d{3})+(?!\d))/g, ',') : s;
  }

  var defaultKpsColors = [{min:0,max:14,color:'#FFFFFF'}, {min:15,max:22,color:'#61D8F3'},
    {min:23,max:29,color:'#FBBF24'}, {min:30,max:999,color:'#F87171'}];
  function resolveKpsColor(tiers, kps) {
    if (tiers === undefined) tiers = defaultKpsColors;
    if (!Array.isArray(tiers) || !tiers.length) return null;
    var bestMin = -Infinity, bestColor = null;
    for (var i = 0; i < tiers.length; i++) {
      var t = tiers[i];
      if (!t || !isColor(t.color)) continue;
      var m = num(t.min, 0);
      if (kps >= m && m >= bestMin && (t.max == null || kps <= num(t.max, Infinity))) {
        bestMin = m; bestColor = t.color;
      }
    }
    return bestColor;
  }

  // Whether a label is a "special" key (rendered in accent color by default).
  function pcd(label) { return label === '␣' || label === ',' || label === '.' || label === ';'; }

  // ---- boot --------------------------------------------------------------
  function setupHooks() {
    if (opt.debug && dbgEl) dbgEl.classList.add('show');

    // Recompute layout dims if DPR changes (e.g. OBS resize).
    window.addEventListener('resize', function () {
      state.resized = true;
    });

    // Expose a tiny hook so the page can be driven by a mock in tests.
    window.__KPSOverlay = {
      onSnapshot: function (snap) {
        state.lastGoodMsg = Date.now();
        if (!state.connected) { state.connected = true; }
        onSnapshot(snap);
        state.resized = true;
      },
      state: state,
      opt: opt,
      getConfig: function () { return cfg; },
      getConfigVersion: function () { return configState.version; }
    };
  }

  function tickClockAndStale() {
    // Backend intentionally suppresses WS broadcasts while idle (with 30s pings),
    // so only flag offline when the WebSocket itself is disconnected.
    if (!state.connected) {
      setHint('KPS Overlay 离线，重连中…', false);
    }
  }

  function start() {
    if (!keysCtx || !statsCtx) { fail('缺少 canvas 元素'); return; }
    setupHooks();
    state.resized = true;
    requestAnimationFrame(drawFrame);

    if (typeof WebSocket !== 'undefined' && location.protocol !== 'file:') {
      connect();
      // periodic clock sync + stale check
      setInterval(tickClockAndStale, 250);
    } else if (location.protocol === 'file:') {
      setHint('本地文件模式：无 WebSocket（请用服务地址打开）', false);
    }
  }

  // The initial page load already fetches config; the first snapshot only
  // adopts its configVersion (no redundant fetch).
  requestConfig(null, function (ok) {
    if (ok && cfg && !explicitMode) opt.mode = 'auto';
    start();
  });
})();
