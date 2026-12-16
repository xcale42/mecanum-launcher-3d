/**
 * Team14 Mecanum Simulator — Main Application Engine
 *
 * Coordinates the 3-mode wireless access controller (OPEN / CLOSED / HOST),
 * PeerJS WebRTC & BroadcastChannel pairing, live Arduino sketch IDE with
 * auto-split execution tracing, 50 Hz Core 1 kinematics loop, 2D arena renderer,
 * and embedded minimalist web controller.
 */
(() => {
  'use strict';

  const { DEFAULT_FULL_SKETCH, escapeHtml, highlightArduinoLine } = window.MecanumFirmware;
  const ArduinoSim = window.ArduinoSim;


  // ==================== BACKEND SIMULATOR & FIRMWARE CONFIG ====================
  const PKT_CONTROL        = 0xCC; // [0xCC, x, y, r, flags]
  const WEB_LOOP_MS        = 33;   // ~30Hz controller loop
  const HEARTBEAT_MS       = 150;  // Keep-alive interval
  const CORE1_PERIOD_MS    = 20;   // 50Hz deterministic control loop
  const FAILSAFE_MS        = 400;  // 400ms heartbeat timeout
  const FIRE_INTERVAL_MS   = 1000;  // fire interval (ms)

  const SLIDER_MAX         = 100.0;
  const MAX_PWM            = 150;
  const MIN_PWM            = 20;

  const STORAGE_HOSTED_URL = 'team14_hosted_url_v3';
  const STORAGE_FULL_INO   = 'team14_full_sketch_v6';

  // Encapsulated private closure for the 4-digit Host PIN (never logged, stored, or rendered)
  const hostPinVault = (() => {
    let _secretPin = null;
    return {
      hasPin() {
        return typeof _secretPin === 'string' && /^\d{4}$/.test(_secretPin);
      },
      setPin(candidate) {
        const clean = String(candidate || '').trim();
        if (!/^\d{4}$/.test(clean)) return false;
        _secretPin = clean;
        return true;
      },
      verify(candidate) {
        if (!this.hasPin()) return false;
        return String(candidate || '').trim() === _secretPin;
      }
    };
  })();

  const clamp = (v, lo, hi) => Math.max(lo, Math.min(hi, v));

  // Non-blocking toast banner
  let toastTimer = null;
  function showToast(msg, duration = 2600) {
    const el = document.getElementById('toastBox');
    if (!el) return;
    el.textContent = msg;
    el.classList.remove('hidden');
    if (toastTimer) clearTimeout(toastTimer);
    toastTimer = setTimeout(() => el.classList.add('hidden'), duration);
  }

  function copyTextSafe(text) {
    if (navigator.clipboard && window.isSecureContext) {
      navigator.clipboard.writeText(text).then(
        () => showToast('Controller URL copied to clipboard.'),
        () => copyTextFallback(text)
      );
      return;
    }
    copyTextFallback(text);
  }

  function copyTextFallback(text) {
    try {
      const ta = document.createElement('textarea');
      ta.value = text;
      ta.style.position = 'fixed';
      ta.style.opacity = '0';
      document.body.appendChild(ta);
      ta.select();
      document.execCommand('copy');
      document.body.removeChild(ta);
      showToast('Controller URL copied to clipboard.');
    } catch {
      showToast('Copy failed. Please copy the URL manually.');
    }
  }

  // ==================== SAFE HOSTED URL DETECTION (ZERO 404) ====================
  function detectShareableBaseUrl() {
    try {
      const loc = window.location;
      const proto = loc.protocol;
      const host = loc.hostname || '';
      const path = loc.pathname || '';
      if (proto !== 'http:' && proto !== 'https:') return '';
      if (!host) return '';

      const isEphemeralHost =
        host.includes('googleusercontent.com') ||
        host.includes('usercontent.goog') ||
        host.includes('webcontainer') ||
        host.includes('stackblitz') ||
        host.includes('codesandbox');

      const isUuidPath = /^\/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/i.test(path);
      if (isEphemeralHost || isUuidPath) return '';

      return `${loc.origin}${path}`;
    } catch {
      return '';
    }
  }

  function normalizeHttpBaseUrl(raw) {
    const trimmed = String(raw || '').trim();
    if (!trimmed) return '';
    try {
      const u = new URL(trimmed);
      if (u.protocol !== 'http:' && u.protocol !== 'https:') return '';
      return `${u.origin}${u.pathname}`;
    } catch {
      return '';
    }
  }

  // ==================== ROOM CODE, CLIENT ID & VIEW SWITCHER ====================
  const urlParams = new URLSearchParams(window.location.search);
  const isOpenedAsPhoneController = (urlParams.get('mode') === 'controller');

  const simRoomDigits = (urlParams.get('room') && /^\d{4}$/.test(urlParams.get('room')))
    ? urlParams.get('room')
    : String(Math.floor(1000 + Math.random() * 9000));

  const myClientId = 'CLIENT-' + Math.floor(0x1000 + Math.random() * 0xF000).toString(16).toUpperCase();

  let currentView = isOpenedAsPhoneController ? 'ctrl' : 'sim';

  const simHeader     = document.getElementById('simHeader');
  const ctrlDockPanel = document.getElementById('ctrlDockPanel');
  const splitPhoneHdr = document.getElementById('splitPhoneHeader');
  const simMainGrid   = document.getElementById('simMainGrid');
  const btnViewSim    = document.getElementById('btnViewSim');
  const btnViewSplit  = document.getElementById('btnViewSplit');
  const btnViewCtrl   = document.getElementById('btnViewCtrl');

  function updateViewSwitcherButtons(view) {
    const activeCls = 'px-2.5 py-1 rounded-md text-[11px] font-bold bg-white text-black transition cursor-pointer';
    const idleCls   = 'px-2.5 py-1 rounded-md text-[11px] font-bold text-[#a3a3a3] hover:text-white transition cursor-pointer';
    btnViewSim.className   = (view === 'sim')   ? activeCls : idleCls;
    btnViewSplit.className = (view === 'split') ? activeCls : idleCls;
    btnViewCtrl.className  = (view === 'ctrl')  ? activeCls : idleCls;
  }

  function setViewMode(view) {
    currentView = view;
    document.body.classList.remove('view-sim', 'view-split', 'view-ctrl');
    document.body.classList.add('view-' + view);
    updateViewSwitcherButtons(view);

    if (view === 'sim') {
      simHeader.classList.remove('hidden');
      simMainGrid.classList.remove('hidden');
      simMainGrid.className = 'flex-1 min-h-0 min-w-0 grid grid-cols-1 lg:grid-cols-[43%_1fr] gap-2.5';
      ctrlDockPanel.classList.add('hidden');
      ctrlDockPanel.classList.remove('flex', 'split-docked');
      splitPhoneHdr.classList.add('hidden');
      splitPhoneHdr.classList.remove('flex');
      setTimeout(resizeArenaCanvas, 30);
    } else if (view === 'split') {
      simHeader.classList.remove('hidden');
      simMainGrid.classList.remove('hidden');
      simMainGrid.className = 'flex-1 min-h-0 min-w-0 grid grid-cols-1 xl:grid-cols-[41%_1fr] gap-2.5';

      ctrlDockPanel.classList.remove('hidden', 'fixed', 'inset-0', 'z-40');
      ctrlDockPanel.className = 'flex flex-col w-full lg:w-[365px] xl:w-[390px] shrink-0 rounded-xl border border-[#262626] bg-black overflow-hidden split-docked min-h-[420px] lg:min-h-0';
      splitPhoneHdr.classList.remove('hidden');
      splitPhoneHdr.classList.add('flex');

      if (accessMode === 'OPEN' && !ctrlConnected) {
        connectControllerToRoom(simRoomDigits, cEl.pinInput.value);
      }
      setTimeout(resizeArenaCanvas, 30);
    } else if (view === 'ctrl') {
      simHeader.classList.add('hidden');
      simMainGrid.classList.add('hidden');
      splitPhoneHdr.classList.add('hidden');
      splitPhoneHdr.classList.remove('flex');

      ctrlDockPanel.classList.remove('hidden', 'split-docked');
      ctrlDockPanel.className = 'fixed inset-0 z-40 flex flex-col w-full h-[100dvh] bg-black';
    }
  }

  btnViewSim.addEventListener('click', () => setViewMode('sim'));
  btnViewSplit.addEventListener('click', () => setViewMode('split'));
  btnViewCtrl.addEventListener('click', () => setViewMode('ctrl'));
  document.getElementById('ctrlBackToSimBtn').addEventListener('click', () => {
    setViewMode(currentView === 'ctrl' ? 'split' : 'sim');
  });

  // ==================== JOYSTICK SHAPING HELPERS ====================
  function shapeAxis(v, dz = 0.08) {
    const a = Math.abs(v);
    if (a < dz) return 0;
    const n = (a - dz) / (1 - dz);
    return Math.round(Math.sign(v) * (0.7 * n * n + 0.3 * n) * 100);
  }

  function shapeJoy(nx, ny, dz = 0.08) {
    const mag = Math.hypot(nx, ny);
    if (mag < dz) return { x: 0, y: 0 };
    const n = clamp((mag - dz) / (1 - dz), 0, 1);
    const curved = 0.7 * n * n + 0.3 * n;
    return {
      x: Math.round((nx / mag) * curved * 100),
      y: Math.round((ny / mag) * curved * 100)
    };
  }


  // =========================================================================
  // PART A: SKETCH PERSISTENCE, LAYOUT STATE & SECTION EXTRACTOR
  // =========================================================================
  function loadFullSketchFromStorage() {
    try {
      const raw = localStorage.getItem(STORAGE_FULL_INO);
      if (raw && typeof raw === 'string' && raw.trim().length > 20) return raw;
    } catch {}
    return DEFAULT_FULL_SKETCH;
  }

  let fullSketchCode = loadFullSketchFromStorage();

  // Sketch Display State:
  // layoutMode: 'AUTO' (Standby -> Full Sketch, Moving -> Split Active Blocks) | 'FULL' | 'SPLIT'
  let sketchLayoutMode  = 'AUTO';
  let isEditingFullIno  = false;
  let isSplitActiveView = false;
  let lastMotionTickMs  = 0;
  const SPLIT_HOLD_MS   = 450; // Debounce before returning to Full Sketch after stopping

  function saveArduinoCodeToStorage() {
    try {
      localStorage.setItem(STORAGE_FULL_INO, fullSketchCode);
    } catch {}
  }

  // ==================== FULL-SKETCH C++ SECTION EXTRACTOR ====================
  function getActiveSplitSections(sketchSource) {
    const lines = sketchSource.split('\n');
    // Only valid while the displayed source is the one that was compiled
    if (!compiledProgram || compiledSource !== sketchSource) return [];
    return compiledProgram.sections
      .filter((s) => s.name !== 'setup' && !(s.name === 'loop' && s.endLine - s.startLine < 3))
      .sort((a, b) => (a.kind === 'struct') - (b.kind === 'struct'))
      .map((s, i) => {
        const label = s.kind === 'struct' ? `struct ${s.name}` : `${s.name}()`;
        return {
          id: `split_${i}`,
          title: `${label}  [L${s.startLine}–L${s.endLine}]`,
          subtitle: s.kind === 'struct' ? 'Type & Methods' : 'Function',
          startLine: s.startLine,
          lines: lines.slice(s.startLine - 1, s.endLine)
        };
      });
  }

  // ==================== HOST BINDING ====================
  let compiledProgram = null;
  let compiledSource = '';
  let firmware = null;          // running instance (null = halted)
  const serialLines = [];
  let serialDirty = false;

  const firmwareIo = {
    log: (line) => { serialLines.push(line); if (serialLines.length > 120) serialLines.shift(); serialDirty = true; },
    connected: () => Boolean(core1.hasSource)
  };

  function setCompileStatus(kind, label, message) {
    const statusPill = document.getElementById('compileStatusPill');
    const errBanner  = document.getElementById('compileErrorBanner');
    const tone = {
      ok:    'bg-[#052e16] border-[#22c55e] text-[#4ade80]',
      warn:  'bg-[#1c1503] border-[#eab308] text-[#facc15]',
      error: 'bg-[#1f0909] border-[#ef4444] text-[#f87171]'
    };
    statusPill.textContent = label;
    statusPill.className = `mono text-[10px] font-bold px-2 py-0.5 rounded border ${tone[kind]}`;
    errBanner.textContent = message || '';
    errBanner.className = `${message ? '' : 'hidden '}px-2.5 py-1.5 rounded border mono text-[10.5px] break-words ${tone[kind]}`;
  }

  function compileAllArduinoCode(silentToast = false) {
    try {
      const program = ArduinoSim.compile(fullSketchCode, firmwareIo);
      serialLines.length = 0;
      serialDirty = true;
      const next = program.create(firmwareIo);
      next.start(performance.now());
      compiledProgram = program;
      compiledSource = fullSketchCode;
      firmware = next;

      const warnings = program.warnings;
      setCompileStatus(warnings.length ? 'warn' : 'ok', warnings.length ? `OK · ${warnings.length} STUBBED` : 'COMPILED OK', '');
      document.getElementById('compileStatusPill').title = warnings.length ? `Stubbed: ${warnings.join(', ')}` : '';
    } catch (err) {
      const errMsg = err && err.message ? err.message : String(err);
      setCompileStatus('error', 'COMPILE ERROR', errMsg);
    }
  }

  function flushSerialMonitor() {
    if (!serialDirty) return;
    serialDirty = false;
    const el = document.getElementById('serialOutput');
    el.textContent = serialLines.join('\n');
    el.scrollTop = el.scrollHeight;
  }

  document.getElementById('serialInput').addEventListener('keydown', (e) => {
    if (e.key !== 'Enter' || !firmware) return;
    firmware.rt.serialInput(e.target.value + '\n');
    e.target.value = '';
  });

  // ==================== RENDER STANDBY FULL / MOVING SPLIT CARDS ====================
  const inoCardsContainer   = document.getElementById('inoCardsContainer');
  const sketchLayoutBadge   = document.getElementById('sketchLayoutBadge');
  const sketchLayoutModeBtn = document.getElementById('sketchLayoutModeBtn');
  const editFullSketchBtn   = document.getElementById('editFullSketchBtn');
  const applyFullSketchBtn  = document.getElementById('applyFullSketchBtn');
  const cancelFullSketchBtn = document.getElementById('cancelFullSketchBtn');
  const resetAllCodeBtn     = document.getElementById('resetAllCodeBtn');

  function attachTabIndentation(textareaEl, onSaveShortcut) {
    textareaEl.addEventListener('keydown', (e) => {
      if (e.key === 'Tab') {
        e.preventDefault();
        const start = textareaEl.selectionStart;
        const end = textareaEl.selectionEnd;
        textareaEl.value = textareaEl.value.substring(0, start) + '  ' + textareaEl.value.substring(end);
        textareaEl.selectionStart = textareaEl.selectionEnd = start + 2;
      } else if ((e.ctrlKey || e.metaKey) && (e.key.toLowerCase() === 's' || e.key === 'Enter')) {
        e.preventDefault();
        onSaveShortcut();
      }
    });
  }

  function renderTraceRowsWithOffset(lines, startLineNo) {
    const rowsHtml = lines.map((lineText, idx) => {
      const lineNo = startLineNo + idx;
      const highlighted = highlightArduinoLine(lineText);
      return `<div data-ino-line="${lineNo}" class="ard-row"><span class="ard-gutter">${lineNo}</span><span class="ard-code">${highlighted || ' '}</span><span class="ard-val" data-ino-val="${lineNo}">-</span></div>`;
    }).join('');
    return `<div class="ard-lines-wrap">${rowsHtml}</div>`;
  }

  function updateSketchHeaderToolbar() {
    sketchLayoutModeBtn.textContent = `LAYOUT: ${sketchLayoutMode}`;

    if (isEditingFullIno) {
      sketchLayoutBadge.textContent = 'EDITING FULL SKETCH';
      sketchLayoutBadge.className = 'ard-mode-pill is-edit mono';
      editFullSketchBtn.classList.add('hidden');
      applyFullSketchBtn.classList.remove('hidden');
      cancelFullSketchBtn.classList.remove('hidden');
    } else {
      editFullSketchBtn.classList.remove('hidden');
      applyFullSketchBtn.classList.add('hidden');
      cancelFullSketchBtn.classList.add('hidden');

      if (isSplitActiveView) {
        sketchLayoutBadge.textContent = 'MOVING · AUTO-SPLIT ACTIVE';
        sketchLayoutBadge.className = 'ard-mode-pill is-split mono';
      } else {
        sketchLayoutBadge.textContent = 'STANDBY · FULL SKETCH';
        sketchLayoutBadge.className = 'ard-mode-pill mono';
      }
    }
  }

  function renderInoSketchCards() {
    updateSketchHeaderToolbar();
    inoCardsContainer.innerHTML = '';

    // 1. FULL-SKETCH EDIT MODE
    if (isEditingFullIno) {
      const card = document.createElement('div');
      card.className = 'arduino-card shrink-0';

      const totalLines = fullSketchCode.split('\n').length;
      const tabBar = document.createElement('div');
      tabBar.className = 'arduino-tabbar';
      tabBar.innerHTML = `
        <div class="arduino-tab mono"><span>mecanum_ble_robot.ino</span></div>
        <span class="text-[10px] font-semibold text-[#6b7280] mono">CTRL+S</span>
      `;
      card.appendChild(tabBar);

      const ta = document.createElement('textarea');
      ta.id = 'fullSketchTextarea';
      ta.className = 'arduino-textarea';
      ta.rows = Math.min(34, Math.max(18, totalLines + 2));
      ta.value = fullSketchCode;
      attachTabIndentation(ta, commitFullSketchEdit);
      card.appendChild(ta);

      inoCardsContainer.appendChild(card);
      setTimeout(() => ta.focus(), 10);
      return;
    }

    // 2. MOVING MODE -> AUTO-SPLIT INTO SEPARATE EXECUTING FUNCTION CARDS
    if (isSplitActiveView) {
      const sections = getActiveSplitSections(fullSketchCode);
      if (sections.length > 0) {
        sections.forEach((sec) => {
          const card = document.createElement('div');
          card.className = 'arduino-card shrink-0';

          const tabBar = document.createElement('div');
          tabBar.className = 'arduino-tabbar';
          tabBar.innerHTML = `
            <div class="arduino-tab mono"><span>${escapeHtml(sec.title)}</span></div>
            
          `;
          card.appendChild(tabBar);

          const editorDiv = document.createElement('div');
          editorDiv.className = 'arduino-editor mono py-1';
          editorDiv.innerHTML = renderTraceRowsWithOffset(sec.lines, sec.startLine);
          card.appendChild(editorDiv);

          inoCardsContainer.appendChild(card);
        });
        return;
      }
    }

    // 3. STANDBY MODE -> DISPLAY COMPLETE FULL SKETCH (mecanum_ble_robot.ino)
    const lines = fullSketchCode.split('\n');
    const card = document.createElement('div');
    card.className = 'arduino-card shrink-0';

    const tabBar = document.createElement('div');
    tabBar.className = 'arduino-tabbar';
    tabBar.innerHTML = `
      <div class="arduino-tab mono"><span>mecanum_ble_robot.ino</span></div>
      
    `;
    card.appendChild(tabBar);

    const editorDiv = document.createElement('div');
    editorDiv.className = 'arduino-editor mono py-1';
    editorDiv.innerHTML = renderTraceRowsWithOffset(lines, 1);
    card.appendChild(editorDiv);

    inoCardsContainer.appendChild(card);
  }

  function enterFullSketchEditMode() {
    isEditingFullIno = true;
    renderInoSketchCards();
  }

  function commitFullSketchEdit() {
    const ta = document.getElementById('fullSketchTextarea');
    if (ta) fullSketchCode = ta.value;
    isEditingFullIno = false;
    saveArduinoCodeToStorage();
    compileAllArduinoCode(false);
    renderInoSketchCards();
  }

  function cancelFullSketchEdit() {
    isEditingFullIno = false;
    renderInoSketchCards();
  }

  editFullSketchBtn.addEventListener('click', enterFullSketchEditMode);
  applyFullSketchBtn.addEventListener('click', commitFullSketchEdit);
  cancelFullSketchBtn.addEventListener('click', cancelFullSketchEdit);

  sketchLayoutModeBtn.addEventListener('click', () => {
    const modes = ['AUTO', 'FULL', 'SPLIT'];
    sketchLayoutMode = modes[(modes.indexOf(sketchLayoutMode) + 1) % modes.length];
    if (!isEditingFullIno) {
      const nextSplit = (sketchLayoutMode === 'SPLIT') ? true : false;
      if (nextSplit !== isSplitActiveView) {
        isSplitActiveView = nextSplit;
        renderInoSketchCards();
      } else {
        updateSketchHeaderToolbar();
      }
    } else {
      updateSketchHeaderToolbar();
    }
  });

  resetAllCodeBtn.addEventListener('click', () => {
    fullSketchCode = DEFAULT_FULL_SKETCH;
    isEditingFullIno = false;
    saveArduinoCodeToStorage();
    compileAllArduinoCode(true);
    renderInoSketchCards();
    showToast('Restored full .ino sketch to default firmware.');
  });

  // =========================================================================
  // PART B: 3-MODE CONNECTION ACCESS CONTROL (OPEN / CLOSED / HOST)
  // =========================================================================
  const simEl = {
    roomBadge: document.getElementById('roomBadge'),
    btnAccessOpen: document.getElementById('btnAccessOpen'),
    btnAccessClosed: document.getElementById('btnAccessClosed'),
    btnAccessHost: document.getElementById('btnAccessHost'),
    setHostPinBtn: document.getElementById('setHostPinBtn'),
    blockedCountBadge: document.getElementById('blockedCountBadge'),
    activeClientBox: document.getElementById('activeClientBox'),
    activeClientLabel: document.getElementById('activeClientLabel'),
    kickClientBtn: document.getElementById('kickClientBtn'),
    standbyStatusPill: document.getElementById('standbyStatusPill'),
    standbyText: document.getElementById('standbyText'),
    hostPinModal: document.getElementById('hostPinModal'),
    hostPinModalInput: document.getElementById('hostPinModalInput'),
    hostPinErrorText: document.getElementById('hostPinErrorText'),
    closeHostPinModalBtn: document.getElementById('closeHostPinModalBtn'),
    cancelHostPinBtn: document.getElementById('cancelHostPinBtn'),
    confirmHostPinBtn: document.getElementById('confirmHostPinBtn'),
    openPairModalBtn: document.getElementById('openPairModalBtn'),
    closePairModalBtn: document.getElementById('closePairModalBtn'),
    pairModal: document.getElementById('pairModal'),
    modalRoomCode: document.getElementById('modalRoomCode'),
    modalAccessHint: document.getElementById('modalAccessHint'),
    hostedUrlInput: document.getElementById('hostedUrlInput'),
    urlEnvHint: document.getElementById('urlEnvHint'),
    qrActiveBox: document.getElementById('qrActiveBox'),
    qrContainer: document.getElementById('qrContainer'),
    qrTargetUrlLabel: document.getElementById('qrTargetUrlLabel'),
    peerStatusLine: document.getElementById('peerStatusLine'),
    copyCtrlUrlBtn: document.getElementById('copyCtrlUrlBtn'),
    modalSwitchSplitBtn: document.getElementById('modalSwitchSplitBtn'),
    simResetBtn: document.getElementById('simResetBtn'),
    arenaContainer: document.getElementById('arenaContainer'),
    arenaCanvas: document.getElementById('arenaCanvas'),
    hudVx: document.getElementById('hudVx'),
    hudVy: document.getElementById('hudVy'),
    hudOmega: document.getElementById('hudOmega'),
    hudMotorState: document.getElementById('hudMotorState'),
    wheelCardFL: document.getElementById('wheelCardFL'),
    wheelCardFR: document.getElementById('wheelCardFR'),
    wheelCardRL: document.getElementById('wheelCardRL'),
    wheelCardRR: document.getElementById('wheelCardRR'),
    pwmValFL: document.getElementById('pwmValFL'),
    pwmValFR: document.getElementById('pwmValFR'),
    pwmValRL: document.getElementById('pwmValRL'),
    pwmValRR: document.getElementById('pwmValRR'),
    pwmBarFL: document.getElementById('pwmBarFL'),
    pwmBarFR: document.getElementById('pwmBarFR'),
    pwmBarRL: document.getElementById('pwmBarRL'),
    pwmBarRR: document.getElementById('pwmBarRR')
  };

  // 3-Mode Access State: 'OPEN' | 'CLOSED' | 'HOST'
  let accessMode = 'OPEN';
  let blockedCount = 0;

  // approvedClient: { clientId, transport: 'WEBRTC'|'LOCAL', peerConn: DataConnection|null }
  let approvedClient = null;

  const localBusChannel = ('BroadcastChannel' in window)
    ? new BroadcastChannel(`team14-room-${simRoomDigits}`)
    : null;

  function sendControlSignalToClient(clientObj, payload) {
    if (!clientObj) return;
    if (clientObj.transport === 'WEBRTC' && clientObj.peerConn) {
      try {
        if (clientObj.peerConn.open) clientObj.peerConn.send(payload);
      } catch {}
    } else if (clientObj.transport === 'LOCAL' && localBusChannel) {
      localBusChannel.postMessage(payload);
    }
  }

  function renderAccessControlUI() {
    const idleCls   = 'px-2 py-0.5 rounded text-[10.5px] font-extrabold mono text-[#a3a3a3] hover:text-white transition cursor-pointer';
    const openCls   = 'px-2 py-0.5 rounded text-[10.5px] font-extrabold mono bg-white text-black transition cursor-pointer';
    const closedCls = 'px-2 py-0.5 rounded text-[10.5px] font-extrabold mono bg-[#ef4444] text-white transition cursor-pointer';
    const hostCls   = 'px-2 py-0.5 rounded text-[10.5px] font-extrabold mono bg-[#22c55e] text-black transition cursor-pointer';

    simEl.btnAccessOpen.className   = (accessMode === 'OPEN')   ? openCls   : idleCls;
    simEl.btnAccessClosed.className = (accessMode === 'CLOSED') ? closedCls : idleCls;
    simEl.btnAccessHost.className   = (accessMode === 'HOST')   ? hostCls   : idleCls;

    simEl.setHostPinBtn.classList.toggle('hidden', accessMode !== 'HOST');
    simEl.modalAccessHint.textContent = `ACCESS: ${accessMode}`;

    if (blockedCount > 0) {
      simEl.blockedCountBadge.classList.remove('hidden');
      simEl.blockedCountBadge.textContent = `BLOCKED: ${blockedCount}`;
    } else {
      simEl.blockedCountBadge.classList.add('hidden');
    }

    if (approvedClient) {
      simEl.activeClientBox.classList.remove('hidden');
      simEl.activeClientBox.classList.add('flex');
      simEl.activeClientLabel.textContent = (accessMode === 'HOST')
        ? `HOST: ${approvedClient.clientId}`
        : `CONNECTED: ${approvedClient.clientId}`;
      simEl.standbyStatusPill.classList.add('hidden');
    } else {
      simEl.activeClientBox.classList.add('hidden');
      simEl.activeClientBox.classList.remove('flex');
      simEl.standbyStatusPill.classList.remove('hidden');
      if (accessMode === 'HOST') {
        simEl.standbyText.textContent = 'HOST LOCKED · PIN REQUIRED';
      } else if (accessMode === 'CLOSED') {
        simEl.standbyText.textContent = 'CLOSED · KEYBOARD ONLY';
      } else {
        simEl.standbyText.textContent = 'OPEN · NO CLIENT (KEYBOARD READY)';
      }
    }
  }

  function kickCurrentApprovedClient(reason = 'KICKED BY HOST') {
    if (!approvedClient) return;
    const old = approvedClient;
    approvedClient = null;
    cmdQueueSlot = { x: 0, y: 0, r: 0, flags: 0, timestamp: 0 };
    sendControlSignalToClient(old, { type: 'KICKED', clientId: old.clientId, reason });
    if (old.transport === 'WEBRTC' && old.peerConn) {
      setTimeout(() => { try { old.peerConn.close(); } catch {} }, 80);
    }
    renderAccessControlUI();
  }

  function setAccessMode(nextMode) {
    if (nextMode === 'OPEN') {
      accessMode = 'OPEN';
      renderAccessControlUI();
      showToast('Access mode: OPEN (any client with Room Code can connect).');
    } else if (nextMode === 'CLOSED') {
      accessMode = 'CLOSED';
      kickCurrentApprovedClient('ACCESS CLOSED');
      renderAccessControlUI();
      showToast('Access mode: CLOSED (all remote connections blocked).');
    } else if (nextMode === 'HOST') {
      openHostPinModal();
    }
  }

  // Masked 4-Digit Host PIN Modal Handlers
  function openHostPinModal() {
    simEl.hostPinModalInput.value = '';
    simEl.hostPinErrorText.classList.add('hidden');
    simEl.hostPinModal.classList.remove('hidden');
    simEl.hostPinModal.classList.add('flex');
    setTimeout(() => simEl.hostPinModalInput.focus(), 15);
  }

  function closeHostPinModal() {
    simEl.hostPinModalInput.value = '';
    simEl.hostPinErrorText.classList.add('hidden');
    simEl.hostPinModal.classList.add('hidden');
    simEl.hostPinModal.classList.remove('flex');
  }

  function submitHostPinModal() {
    const raw = simEl.hostPinModalInput.value.replace(/\D/g, '').slice(0, 4);
    if (!hostPinVault.setPin(raw)) {
      simEl.hostPinErrorText.classList.remove('hidden');
      simEl.hostPinModalInput.focus();
      return;
    }
    simEl.hostPinModalInput.value = '';
    closeHostPinModal();

    accessMode = 'HOST';
    kickCurrentApprovedClient('HOST PIN REQUIRED');
    renderAccessControlUI();
    showToast('Access mode: HOST (4-digit PIN lock active).');
  }

  simEl.hostPinModalInput.addEventListener('input', () => {
    simEl.hostPinModalInput.value = simEl.hostPinModalInput.value.replace(/\D/g, '').slice(0, 4);
    simEl.hostPinErrorText.classList.add('hidden');
  });
  simEl.hostPinModalInput.addEventListener('keydown', (e) => {
    if (e.key === 'Enter') submitHostPinModal();
    if (e.key === 'Escape') closeHostPinModal();
  });

  simEl.btnAccessOpen.addEventListener('click', () => setAccessMode('OPEN'));
  simEl.btnAccessClosed.addEventListener('click', () => setAccessMode('CLOSED'));
  simEl.btnAccessHost.addEventListener('click', () => setAccessMode('HOST'));
  simEl.setHostPinBtn.addEventListener('click', openHostPinModal);
  simEl.closeHostPinModalBtn.addEventListener('click', closeHostPinModal);
  simEl.cancelHostPinBtn.addEventListener('click', closeHostPinModal);
  simEl.confirmHostPinBtn.addEventListener('click', submitHostPinModal);
  simEl.hostPinModal.addEventListener('click', (e) => {
    if (e.target === simEl.hostPinModal) closeHostPinModal();
  });

  simEl.blockedCountBadge.addEventListener('click', () => {
    blockedCount = 0;
    renderAccessControlUI();
  });

  function handleIncomingHandshake(msg, transport, peerConn = null) {
    const clientId = msg && msg.clientId;
    if (!clientId || typeof clientId !== 'string') return;
    const clientObj = { clientId, transport, peerConn };

    // 1. CLOSED MODE: Immediately reject all incoming connections
    if (accessMode === 'CLOSED') {
      blockedCount++;
      sendControlSignalToClient(clientObj, {
        type: 'REJECTED',
        clientId,
        reason: 'ACCESS CLOSED'
      });
      if (transport === 'WEBRTC' && peerConn) {
        setTimeout(() => { try { peerConn.close(); } catch {} }, 80);
      }
      renderAccessControlUI();
      return;
    }

    // 2. HOST MODE: Verify private 4-digit PIN silently without any popup interruption
    if (accessMode === 'HOST') {
      const isValidPin = hostPinVault.verify(msg.pin);
      if (!isValidPin) {
        blockedCount++;
        sendControlSignalToClient(clientObj, {
          type: 'REJECTED',
          clientId,
          reason: 'INVALID HOST PIN'
        });
        if (transport === 'WEBRTC' && peerConn) {
          setTimeout(() => { try { peerConn.close(); } catch {} }, 80);
        }
        renderAccessControlUI();
        return;
      }

      if (approvedClient && approvedClient.clientId !== clientId) {
        kickCurrentApprovedClient('REPLACED BY HOST');
      }
      approvedClient = clientObj;
      sendControlSignalToClient(clientObj, { type: 'APPROVED', clientId });
      renderAccessControlUI();
      showToast(`Host authenticated: ${clientId}`);
      return;
    }

    // 3. OPEN MODE: Immediately approve any client with matching Room Code
    if (approvedClient && approvedClient.clientId !== clientId) {
      kickCurrentApprovedClient('REPLACED BY NEW CLIENT');
    }
    approvedClient = clientObj;
    sendControlSignalToClient(clientObj, { type: 'APPROVED', clientId });
    renderAccessControlUI();
    showToast(`Connected: ${clientId}`);
  }

  function handleClientDisconnect(clientId) {
    if (approvedClient && approvedClient.clientId === clientId) {
      approvedClient = null;
      cmdQueueSlot = { x: 0, y: 0, r: 0, flags: 0, timestamp: 0 };
      showToast(`${clientId} disconnected`);
    }
    renderAccessControlUI();
  }

  simEl.kickClientBtn.addEventListener('click', () => {
    kickCurrentApprovedClient('KICKED BY HOST');
    showToast('Client disconnected.');
  });

  // BroadcastChannel listener for Split View & same-browser tabs
  if (localBusChannel) {
    localBusChannel.onmessage = (ev) => {
      const msg = ev.data;
      if (!msg || typeof msg !== 'object') return;
      if (msg.type === 'HELLO') {
        handleIncomingHandshake(msg, 'LOCAL', null);
      } else if (msg.type === 'BYE') {
        handleClientDisconnect(msg.clientId);
      } else if (msg.type === 'CMD') {
        if (!approvedClient || approvedClient.clientId !== msg.clientId) return;
        ingestBinaryControlPacket(new Uint8Array(msg.pkt));
      }
    };
  }

  // ==================== FREE-RTOS QUEUE & CORE 1 MOVEMENT STATE ====================
  let cmdQueueSlot = null;

  const core1 = {
    activeCmd: { x: 0, y: 0, r: 0, flags: 0, timestamp: 0 },
    isAlive: false,
    firePin: false,
    defendPin: false,
    tgt: { fl: 0, fr: 0, rl: 0, rr: 0 },
    cur: { fl: 0, fr: 0, rl: 0, rr: 0 },
    braking: { fl: false, fr: false, rl: false, rr: false }
  };

  const robot = {
    x: 0, y: 0,
    theta: 0,
    vxLocal: 0, vyLocal: 0, omega: 0,
    vxWorld: 0, vyWorld: 0,
    wheelPhase: { fl: 0, fr: 0, rl: 0, rr: 0 },
    projectiles: [],
    lastFireMs: 0
  };

  function ingestBinaryControlPacket(bytes) {
    if (!bytes || bytes.length !== 5 || bytes[0] !== PKT_CONTROL) return;
    const dv = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
    cmdQueueSlot = {
      x: dv.getInt8(1),
      y: dv.getInt8(2),
      r: dv.getInt8(3),
      flags: bytes[4],
      timestamp: performance.now()
    };
  }

  // ==================== HOST PEERJS & QR MODAL SETUP ====================
  let simPeer = null;
  let activeShareableControllerUrl = '';

  function updateHostedUrlQrUI(rawInput) {
    const cleanBase = normalizeHttpBaseUrl(rawInput);
    if (cleanBase) {
      try { localStorage.setItem(STORAGE_HOSTED_URL, cleanBase); } catch {}
      activeShareableControllerUrl = `${cleanBase}?mode=controller&room=${simRoomDigits}`;
      simEl.copyCtrlUrlBtn.disabled = false;
      simEl.qrTargetUrlLabel.textContent = activeShareableControllerUrl;
      simEl.qrActiveBox.classList.remove('hidden');
      simEl.qrActiveBox.classList.add('flex');

      try {
        simEl.qrContainer.innerHTML = '';
        if (typeof QRCode !== 'undefined') {
          new QRCode(simEl.qrContainer, {
            text: activeShareableControllerUrl,
            width: 156,
            height: 156,
            colorDark: '#000000',
            colorLight: '#ffffff',
            correctLevel: QRCode.CorrectLevel.M
          });
        }
      } catch {}
    } else {
      activeShareableControllerUrl = '';
      simEl.copyCtrlUrlBtn.disabled = true;
      simEl.qrActiveBox.classList.add('hidden');
      simEl.qrActiveBox.classList.remove('flex');
    }
  }

  function initHostPairing() {
    simEl.roomBadge.textContent = `ROOM: ${simRoomDigits}`;
    simEl.modalRoomCode.textContent = simRoomDigits;

    const detectedBase = detectShareableBaseUrl();
    let savedBase = '';
    try { savedBase = normalizeHttpBaseUrl(localStorage.getItem(STORAGE_HOSTED_URL) || ''); } catch {}

    if (detectedBase) {
      simEl.hostedUrlInput.value = detectedBase;
      simEl.urlEnvHint.textContent = 'Public URL detected. QR code embeds Room Code only.';
      updateHostedUrlQrUI(detectedBase);
    } else if (savedBase) {
      simEl.hostedUrlInput.value = savedBase;
      simEl.urlEnvHint.textContent = 'Loaded saved public URL (embeds Room Code only).';
      updateHostedUrlQrUI(savedBase);
    } else {
      simEl.hostedUrlInput.value = '';
      simEl.urlEnvHint.textContent = 'Running in local/sandbox preview. Enter your hosted URL above to generate a phone QR code, or use Split View.';
      updateHostedUrlQrUI('');
    }

    simEl.hostedUrlInput.addEventListener('input', (e) => updateHostedUrlQrUI(e.target.value));
    simEl.copyCtrlUrlBtn.addEventListener('click', () => {
      if (activeShareableControllerUrl) copyTextSafe(activeShareableControllerUrl);
    });
    simEl.modalSwitchSplitBtn.addEventListener('click', () => {
      simEl.pairModal.classList.add('hidden');
      simEl.pairModal.classList.remove('flex');
      setViewMode('split');
    });

    try {
      if (typeof Peer === 'undefined') {
        simEl.peerStatusLine.textContent = 'WebRTC offline (Split View & Keyboard active)';
        return;
      }
      if (simPeer) { try { simPeer.destroy(); } catch {} }
      simPeer = new Peer(`team14-sim-${simRoomDigits}`);

      simPeer.on('open', () => {
        simEl.peerStatusLine.textContent = `WebRTC Host Ready (Room: ${simRoomDigits})`;
        simEl.peerStatusLine.style.color = '#4ade80';
      });

      simPeer.on('connection', (conn) => {
        let boundClientId = null;

        conn.on('data', (data) => {
          if (data && typeof data === 'object' && !(data instanceof Uint8Array) && !(data instanceof ArrayBuffer) && !Array.isArray(data)) {
            if (data.type === 'HELLO' && data.clientId) {
              boundClientId = data.clientId;
              handleIncomingHandshake(data, 'WEBRTC', conn);
            } else if (data.type === 'BYE' && boundClientId) {
              handleClientDisconnect(boundClientId);
            }
            return;
          }

          if (!approvedClient || approvedClient.peerConn !== conn) return;
          if (data instanceof ArrayBuffer) ingestBinaryControlPacket(new Uint8Array(data));
          else if (data instanceof Uint8Array) ingestBinaryControlPacket(data);
          else if (Array.isArray(data)) ingestBinaryControlPacket(new Uint8Array(data));
        });

        conn.on('close', () => {
          if (boundClientId) handleClientDisconnect(boundClientId);
        });
      });

      simPeer.on('error', (err) => {
        simEl.peerStatusLine.textContent = `WebRTC Status: ${err.type}`;
      });
    } catch {
      simEl.peerStatusLine.textContent = 'WebRTC unavailable (Use Split View or Keyboard)';
    }
  }

  simEl.openPairModalBtn.addEventListener('click', () => {
    simEl.pairModal.classList.remove('hidden');
    simEl.pairModal.classList.add('flex');
  });
  simEl.closePairModalBtn.addEventListener('click', () => {
    simEl.pairModal.classList.add('hidden');
    simEl.pairModal.classList.remove('flex');
  });
  simEl.pairModal.addEventListener('click', (e) => {
    if (e.target === simEl.pairModal) {
      simEl.pairModal.classList.add('hidden');
      simEl.pairModal.classList.remove('flex');
    }
  });

  function resetCarPosition() {
    const rect = simEl.arenaContainer.getBoundingClientRect();
    robot.x = rect.width / 2;
    robot.y = rect.height / 2;
    robot.theta = 0;
    robot.vxLocal = robot.vyLocal = robot.omega = 0;
    robot.vxWorld = robot.vyWorld = 0;
    robot.projectiles = [];
    core1.cur = { fl: 0, fr: 0, rl: 0, rr: 0 };
    core1.tgt = { fl: 0, fr: 0, rl: 0, rr: 0 };
  }
  simEl.simResetBtn.addEventListener('click', resetCarPosition);

  // ==================== KEYBOARD FALLBACK (WHEN NO REMOTE CLIENT CONNECTED) ====================
  const localKeys = { w: false, a: false, s: false, d: false, q: false, e: false, space: false, shift: false };
  let keyboardActive = false;
  let lastKbKey = '';
  let lastKbSentMs = 0;

  window.addEventListener('keydown', (e) => {
    if (currentView === 'ctrl') return;
    const tag = document.activeElement ? document.activeElement.tagName : '';
    if (tag === 'INPUT' || tag === 'TEXTAREA') return;

    const k = e.key.toLowerCase();
    if (e.code === 'Space') { e.preventDefault(); localKeys.space = true; keyboardActive = true; return; }
    if (e.key === 'Shift')  { localKeys.shift = true; keyboardActive = true; return; }
    if (k in localKeys) {
      localKeys[k] = true;
      keyboardActive = true;
    }
  });
  window.addEventListener('keyup', (e) => {
    const k = e.key.toLowerCase();
    if (e.code === 'Space') { localKeys.space = false; return; }
    if (e.key === 'Shift')  { localKeys.shift = false; return; }
    if (k in localKeys) localKeys[k] = false;
  });
  window.addEventListener('blur', () => {
    Object.keys(localKeys).forEach((k) => { localKeys[k] = false; });
  });

  function runKeyboardFallbackLoop() {
    if (approvedClient !== null || !keyboardActive) return;

    const kx = (localKeys.d ? 1 : 0) - (localKeys.a ? 1 : 0);
    const ky = (localKeys.w ? 1 : 0) - (localKeys.s ? 1 : 0);
    const kr = (localKeys.e ? 1 : 0) - (localKeys.q ? 1 : 0);

    let x = 0, y = 0;
    if (kx !== 0 || ky !== 0) {
      const mag = Math.hypot(kx, ky);
      x = Math.round((kx / mag) * 100);
      y = Math.round((ky / mag) * 100);
    }
    const r = kr * 100;
    const flags = (localKeys.space ? 1 : 0) | (localKeys.shift ? 2 : 0);

    const now = performance.now();
    const buf = new Uint8Array(5);
    const dv = new DataView(buf.buffer);
    buf[0] = PKT_CONTROL;
    dv.setInt8(1, x);
    dv.setInt8(2, y);
    dv.setInt8(3, r);
    buf[4] = flags;

    const key = buf.join(',');
    if (key !== lastKbKey || now - lastKbSentMs >= HEARTBEAT_MS) {
      lastKbKey = key;
      lastKbSentMs = now;
      ingestBinaryControlPacket(buf);
    }
  }

  // ==================== CORE 1: 50Hz MOVEMENT & LIVE TRACE STEP ====================
  function formatTraceValue(v) {
    if (typeof v === 'number') {
      return Number.isInteger(v) ? String(v) : v.toFixed(2);
    }
    return String(v);
  }

  function applyLineTracesToDOM(traceMap) {
    if (isEditingFullIno) return;
    const inoRows = inoCardsContainer.querySelectorAll('[data-ino-line]');
    for (let i = 0; i < inoRows.length; i++) {
      const rowEl = inoRows[i];
      const ln = Number(rowEl.getAttribute('data-ino-line'));
      const valEl = rowEl.querySelector('[data-ino-val]');
      if (!valEl) continue;
      let entry = traceMap.get(`ino_full:${ln}`);
      const nowMs = performance.now();
      if (entry && entry.color === 'amber') { rowEl._holdUntil = nowMs + 300; rowEl._held = entry; }
      else if (rowEl._holdUntil > nowMs) entry = rowEl._held;
      if (entry) {
        rowEl.className = `ard-row exec-${entry.color}`;
        valEl.textContent = entry.text;
        valEl.title = entry.title || entry.text;
      } else {
        rowEl.className = 'ard-row';
        valEl.textContent = '-';
        valEl.title = '';
      }
    }
  }

  function runCore1MovementLoop() {
    const now = performance.now();

    const isNewPacket = cmdQueueSlot !== null;
    if (isNewPacket) {
      core1.activeCmd = cmdQueueSlot;
      cmdQueueSlot = null;
    }

    const hasSource = (approvedClient !== null) || (approvedClient === null && keyboardActive);
    const pktAge = core1.activeCmd.timestamp === 0 ? 999 : (now - core1.activeCmd.timestamp);
    const isAlive = hasSource && (pktAge <= FAILSAFE_MS);
    core1.hasSource = hasSource;
    core1.isAlive = isAlive;

    let traceMap = new Map();
    if (firmware) {
      try {
        firmware.feed(core1.activeCmd.timestamp ? core1.activeCmd : null, hasSource, isNewPacket);
        firmware.step(now);
        for (const [line, entry] of firmware.traces()) traceMap.set(`ino_full:${line}`, entry);

        const wiring = compiledProgram.wiring;
        for (const [key, id] of [['fl', 'FL'], ['fr', 'FR'], ['rl', 'RL'], ['rr', 'RR']]) {
          const wheel = ArduinoSim.readWheel(firmware.rt.pins, wiring[id]);
          core1.cur[key] = clamp(Math.round(wheel.pwm || 0), -255, 255);
          core1.braking[key] = wheel.brake;
        }
        core1.firePin   = Boolean(firmware.rt.pins.get(wiring.FIRE[0])?.level);
        core1.defendPin = Boolean(firmware.rt.pins.get(wiring.DEFEND[0])?.level);
      } catch (err) {
        firmware = null; // halt until the sketch is applied again
        setCompileStatus('error', 'RUNTIME ERROR', String(err && err.message ? err.message : err));
      }
    }
    if (!firmware) {
      core1.cur = { fl: 0, fr: 0, rl: 0, rr: 0 };
      core1.braking = { fl: true, fr: true, rl: true, rr: true };
      core1.firePin = false;
      core1.defendPin = false;
    }
    flushSerialMonitor();

    // --- Auto-Split State Machine: Standby -> Full Sketch | Moving -> Auto-Split Blocks ---
    const inputActive = isAlive && (core1.activeCmd.x !== 0 || core1.activeCmd.y !== 0 || core1.activeCmd.r !== 0);
    const anyDrive = (core1.cur.fl !== 0 || core1.cur.fr !== 0 || core1.cur.rl !== 0 || core1.cur.rr !== 0);
    const allBrake = core1.braking.fl && core1.braking.fr && core1.braking.rl && core1.braking.rr;

    if (inputActive || anyDrive) {
      lastMotionTickMs = now;
    }

    if (!isEditingFullIno && currentView !== 'ctrl') {
      let desiredSplit = false;
      if (sketchLayoutMode === 'SPLIT') {
        desiredSplit = true;
      } else if (sketchLayoutMode === 'FULL') {
        desiredSplit = false;
      } else {
        desiredSplit = (inputActive || anyDrive || (lastMotionTickMs > 0 && (now - lastMotionTickMs) < SPLIT_HOLD_MS));
      }

      if (desiredSplit !== isSplitActiveView) {
        isSplitActiveView = desiredSplit;
        renderInoSketchCards();
      }
    }

    // --- Mecanum Forward Kinematics & Arena Wall Clamping (WALL_PAD = 48) ---
    const dt = 0.02;
    const nFL = core1.cur.fl / MAX_PWM;
    const nFR = core1.cur.fr / MAX_PWM;
    const nRL = core1.cur.rl / MAX_PWM;
    const nRR = core1.cur.rr / MAX_PWM;

    const targetVxLocal = ((nFL - nFR - nRL + nRR) / 4.0) * 240;
    const targetVyLocal = ((nFL + nFR + nRL + nRR) / 4.0) * 240;
    const targetOmega   = ((nFL - nFR + nRL - nRR) / 4.0) * 2.55;

    const alpha = allBrake ? 0.45 : (anyDrive ? 0.24 : 0.14);

    robot.vxLocal += (targetVxLocal - robot.vxLocal) * alpha;
    robot.vyLocal += (targetVyLocal - robot.vyLocal) * alpha;
    robot.omega   += (targetOmega   - robot.omega)   * alpha;

    if (Math.abs(robot.vxLocal) < 0.5) robot.vxLocal = 0;
    if (Math.abs(robot.vyLocal) < 0.5) robot.vyLocal = 0;
    if (Math.abs(robot.omega)   < 0.005) robot.omega = 0;

    const cosT = Math.cos(robot.theta);
    const sinT = Math.sin(robot.theta);
    robot.vxWorld = robot.vxLocal * cosT + robot.vyLocal * sinT;
    robot.vyWorld = robot.vxLocal * sinT - robot.vyLocal * cosT;

    robot.x += robot.vxWorld * dt;
    robot.y += robot.vyWorld * dt;
    robot.theta += robot.omega * dt;

    // Clamp center with WALL_PAD = 48 so rotated robot & wheels NEVER touch canvas edges
    const WALL_PAD = 48;
    const aW = simEl.arenaContainer.clientWidth;
    const aH = simEl.arenaContainer.clientHeight;
    if (aW > WALL_PAD * 2 && aH > WALL_PAD * 2) {
      if (robot.x <= WALL_PAD) { robot.x = WALL_PAD; if (robot.vxWorld < 0) robot.vxWorld = 0; }
      if (robot.x >= aW - WALL_PAD) { robot.x = aW - WALL_PAD; if (robot.vxWorld > 0) robot.vxWorld = 0; }
      if (robot.y <= WALL_PAD) { robot.y = WALL_PAD; if (robot.vyWorld < 0) robot.vyWorld = 0; }
      if (robot.y >= aH - WALL_PAD) { robot.y = aH - WALL_PAD; if (robot.vyWorld > 0) robot.vyWorld = 0; }
    }

    const spinScale = 18.0;
    robot.wheelPhase.fl += nFL * spinScale * dt;
    robot.wheelPhase.fr += nFR * spinScale * dt;
    robot.wheelPhase.rl += nRL * spinScale * dt;
    robot.wheelPhase.rr += nRR * spinScale * dt;

    // Fire pulse projectiles (uses backend-configured FIRE_INTERVAL_MS)
    if (core1.firePin && now - robot.lastFireMs >= FIRE_INTERVAL_MS) {
      robot.lastFireMs = now;
      robot.projectiles.push({
        x: robot.x + sinT * 32,
        y: robot.y - cosT * 32,
        vx: sinT * 460,
        vy: -cosT * 460,
        life: 1.0
      });
    }
    for (let i = robot.projectiles.length - 1; i >= 0; i--) {
      const p = robot.projectiles[i];
      p.x += p.vx * dt;
      p.y += p.vy * dt;
      p.life -= dt * 1.6;
      if (p.life <= 0 || p.x < 4 || p.y < 4 || p.x > aW - 4 || p.y > aH - 4) {
        robot.projectiles.splice(i, 1);
      }
    }

    if (currentView !== 'ctrl') {
      updateWheelBarsAndHud(anyDrive, allBrake);
      applyLineTracesToDOM(traceMap);
    }
  }

  function updateWheelBarsAndHud(anyDrive, allBrake) {
    simEl.hudVx.textContent = (robot.vxLocal / 200).toFixed(2);
    simEl.hudVy.textContent = (robot.vyLocal / 200).toFixed(2);
    simEl.hudOmega.textContent = robot.omega.toFixed(2);

    if (anyDrive) {
      simEl.hudMotorState.textContent = 'DRIVING (50Hz)';
      simEl.hudMotorState.style.color = '#ffffff';
      simEl.hudMotorState.style.borderColor = '#ffffff';
    } else if (allBrake) {
      simEl.hudMotorState.textContent = 'IDLE / BRAKE';
      simEl.hudMotorState.style.color = '#8a8a8a';
      simEl.hudMotorState.style.borderColor = '#262626';
    } else {
      simEl.hudMotorState.textContent = 'COASTING';
      simEl.hudMotorState.style.color = '#a3a3a3';
      simEl.hudMotorState.style.borderColor = '#262626';
    }

    const wheels = [
      { card: simEl.wheelCardFL, valEl: simEl.pwmValFL, barEl: simEl.pwmBarFL, pwm: core1.cur.fl, brk: core1.braking.fl },
      { card: simEl.wheelCardFR, valEl: simEl.pwmValFR, barEl: simEl.pwmBarFR, pwm: core1.cur.fr, brk: core1.braking.fr },
      { card: simEl.wheelCardRL, valEl: simEl.pwmValRL, barEl: simEl.pwmBarRL, pwm: core1.cur.rl, brk: core1.braking.rl },
      { card: simEl.wheelCardRR, valEl: simEl.pwmValRR, barEl: simEl.pwmBarRR, pwm: core1.cur.rr, brk: core1.braking.rr }
    ];

    for (const w of wheels) {
      if (!w.card || !w.valEl || !w.barEl) continue;
      if (w.brk && anyDrive) {
        w.card.style.borderColor = '#ef4444';
        w.valEl.textContent = 'BRK';
        w.valEl.style.color = '#ef4444';
        w.barEl.style.left = '50%';
        w.barEl.style.width = '0%';
        w.barEl.style.backgroundColor = '#ef4444';
      } else {
        w.card.style.borderColor = w.pwm !== 0 ? '#525252' : '#262626';
        w.valEl.textContent = w.pwm > 0 ? `+${w.pwm}` : `${w.pwm}`;
        w.valEl.style.color = '#ffffff';
        const pct = clamp((Math.abs(w.pwm) / MAX_PWM) * 50, 0, 50);
        if (w.pwm >= 0) {
          w.barEl.style.left = '50%';
          w.barEl.style.width = `${pct}%`;
          w.barEl.style.backgroundColor = '#ffffff';
        } else {
          w.barEl.style.left = `${50 - pct}%`;
          w.barEl.style.width = `${pct}%`;
          w.barEl.style.backgroundColor = '#a3a3a3';
        }
      }
    }
  }

  // ==================== 2D ARENA RENDERER (STRICT ZERO WALL-BLEED) ====================
  const arenaCtx = simEl.arenaCanvas.getContext('2d');

  function resizeArenaCanvas() {
    const dpr = window.devicePixelRatio || 1;
    const rect = simEl.arenaContainer.getBoundingClientRect();
    if (rect.width <= 0 || rect.height <= 0) return;

    simEl.arenaCanvas.width = Math.floor(rect.width * dpr);
    simEl.arenaCanvas.height = Math.floor(rect.height * dpr);

    const WALL_PAD = 48;
    if (robot.x === 0 && robot.y === 0) {
      robot.x = rect.width / 2;
      robot.y = rect.height / 2;
    } else if (rect.width > WALL_PAD * 2 && rect.height > WALL_PAD * 2) {
      robot.x = clamp(robot.x, WALL_PAD, rect.width - WALL_PAD);
      robot.y = clamp(robot.y, WALL_PAD, rect.height - WALL_PAD);
    }
  }

  function drawMecanumWheel(ctx, wx, wy, label, angleSign, phase, curPwm, isBraking) {
    const w = 12, h = 26;
    ctx.save();
    ctx.translate(wx, wy);

    ctx.fillStyle = isBraking ? '#2a0808' : '#121212';
    ctx.strokeStyle = isBraking ? '#ef4444' : (curPwm !== 0 ? '#ffffff' : '#404040');
    ctx.lineWidth = isBraking ? 1.8 : 1.2;
    ctx.beginPath();
    ctx.roundRect(-w / 2, -h / 2, w, h, 2.5);
    ctx.fill();
    ctx.stroke();

    ctx.save();
    ctx.beginPath();
    ctx.roundRect(-w / 2 + 1, -h / 2 + 1, w - 2, h - 2, 1.5);
    ctx.clip();
    const spacing = 6.5;
    const offset = ((phase % spacing) + spacing) % spacing;
    ctx.strokeStyle = isBraking ? '#ef4444' : (curPwm !== 0 ? '#ffffff' : '#333333');
    ctx.lineWidth = 1.4;
    for (let y = -h; y <= h; y += spacing) {
      const yy = y - offset;
      ctx.beginPath();
      ctx.moveTo(-w / 2 - 2, yy - angleSign * 4);
      ctx.lineTo(w / 2 + 2, yy + angleSign * 4);
      ctx.stroke();
    }
    ctx.restore();

    const side = wx < 0 ? -1 : 1;
    ctx.fillStyle = isBraking ? '#ef4444' : '#8a8a8a';
    ctx.font = '700 8px "JetBrains Mono", monospace';
    ctx.textAlign = side < 0 ? 'right' : 'left';
    ctx.textBaseline = 'middle';
    ctx.fillText(label, side * (w / 2 + 5), 0);

    ctx.restore();
  }

  function renderArena(now) {
    const dpr = window.devicePixelRatio || 1;
    const w = simEl.arenaContainer.clientWidth;
    const h = simEl.arenaContainer.clientHeight;
    if (w <= 0 || h <= 0) return;

    arenaCtx.setTransform(1, 0, 0, 1, 0, 0);
    arenaCtx.clearRect(0, 0, simEl.arenaCanvas.width, simEl.arenaCanvas.height);

    arenaCtx.setTransform(dpr, 0, 0, dpr, 0, 0);
    arenaCtx.fillStyle = '#000000';
    arenaCtx.fillRect(0, 0, w, h);

    arenaCtx.save();
    arenaCtx.beginPath();
    arenaCtx.rect(1, 1, Math.max(0, w - 2), Math.max(0, h - 2));
    arenaCtx.clip();

    const cx = w / 2, cy = h / 2;
    arenaCtx.strokeStyle = '#121212';
    arenaCtx.lineWidth = 1;
    arenaCtx.beginPath();
    for (let x = cx % 40; x < w; x += 40) { arenaCtx.moveTo(x, 0); arenaCtx.lineTo(x, h); }
    for (let y = cy % 40; y < h; y += 40) { arenaCtx.moveTo(0, y); arenaCtx.lineTo(w, y); }
    arenaCtx.stroke();

    arenaCtx.strokeStyle = '#1f1f1f';
    arenaCtx.beginPath();
    arenaCtx.moveTo(cx, 0); arenaCtx.lineTo(cx, h);
    arenaCtx.moveTo(0, cy); arenaCtx.lineTo(w, cy);
    arenaCtx.stroke();

    for (const p of robot.projectiles) {
      arenaCtx.fillStyle = `rgba(255, 255, 255, ${p.life.toFixed(2)})`;
      arenaCtx.beginPath();
      arenaCtx.arc(p.x, p.y, 3.2, 0, Math.PI * 2);
      arenaCtx.fill();
    }

    const speed = Math.hypot(robot.vxWorld, robot.vyWorld);
    if (speed > 6) {
      const ex = robot.x + robot.vxWorld * 0.28;
      const ey = robot.y + robot.vyWorld * 0.28;
      const ang = Math.atan2(ey - robot.y, ex - robot.x);
      arenaCtx.strokeStyle = '#ffffff';
      arenaCtx.fillStyle = '#ffffff';
      arenaCtx.lineWidth = 2;
      arenaCtx.beginPath();
      arenaCtx.moveTo(robot.x, robot.y);
      arenaCtx.lineTo(ex, ey);
      arenaCtx.stroke();
      arenaCtx.beginPath();
      arenaCtx.moveTo(ex, ey);
      arenaCtx.lineTo(ex - 7 * Math.cos(ang - 0.45), ey - 7 * Math.sin(ang - 0.45));
      arenaCtx.lineTo(ex - 7 * Math.cos(ang + 0.45), ey - 7 * Math.sin(ang + 0.45));
      arenaCtx.closePath();
      arenaCtx.fill();
    }

    arenaCtx.save();
    arenaCtx.translate(robot.x, robot.y);
    arenaCtx.rotate(robot.theta);

    if (core1.defendPin) {
      const pulse = 0.65 + 0.35 * Math.sin(now * 0.015);
      arenaCtx.strokeStyle = `rgba(255, 255, 255, ${pulse.toFixed(2)})`;
      arenaCtx.lineWidth = 2.2;
      arenaCtx.beginPath();
      arenaCtx.arc(0, 0, 44, -Math.PI * 0.85, -Math.PI * 0.15);
      arenaCtx.stroke();
    }

    drawMecanumWheel(arenaCtx, -26, -19, 'FL', +1, robot.wheelPhase.fl, core1.cur.fl, core1.braking.fl);
    drawMecanumWheel(arenaCtx, +26, -19, 'FR', -1, robot.wheelPhase.fr, core1.cur.fr, core1.braking.fr);
    drawMecanumWheel(arenaCtx, -26, +19, 'RL', -1, robot.wheelPhase.rl, core1.cur.rl, core1.braking.rl);
    drawMecanumWheel(arenaCtx, +26, +19, 'RR', +1, robot.wheelPhase.rr, core1.cur.rr, core1.braking.rr);

    arenaCtx.fillStyle = '#0e0e0e';
    arenaCtx.strokeStyle = !core1.isAlive ? '#ef4444' : '#ffffff';
    arenaCtx.lineWidth = 1.8;
    arenaCtx.beginPath();
    arenaCtx.roundRect(-18, -28, 36, 56, 6);
    arenaCtx.fill();
    arenaCtx.stroke();

    arenaCtx.fillStyle = '#ffffff';
    arenaCtx.beginPath();
    arenaCtx.moveTo(0, -23);
    arenaCtx.lineTo(-7, -12);
    arenaCtx.lineTo(7, -12);
    arenaCtx.closePath();
    arenaCtx.fill();

    arenaCtx.fillStyle = '#ffffff';
    arenaCtx.font = '800 8.5px "JetBrains Mono", monospace';
    arenaCtx.textAlign = 'center';
    arenaCtx.textBaseline = 'middle';
    arenaCtx.fillText('T14', 0, 6);

    arenaCtx.restore();
    arenaCtx.restore();

    arenaCtx.strokeStyle = '#262626';
    arenaCtx.lineWidth = 1;
    arenaCtx.strokeRect(0.5, 0.5, w - 1, h - 1);
  }

  // =========================================================================
  // PART C: MINIMALIST WEB CONTROLLER (WITH ROOM CODE & OWNER KEY PIN)
  // =========================================================================
  const ctrlState = { x: 0, y: 0, r: 0, fire: false, defend: false };
  let ctrlJoyMode = false;
  let ctrlGyroEnabled = false;
  let ctrlPeer = null;
  let ctrlConn = null;
  let ctrlBusChannel = null;
  let ctrlConnected = false;
  let ctrlConnecting = false;
  let ctrlLastPktKey = '';
  let ctrlLastSentMs = 0;
  let ctrlWakeLock = null;

  const cEl = {
    roomInput: document.getElementById('ctrlRoomInput'),
    pinInput: document.getElementById('ctrlPinInput'),
    connectBtn: document.getElementById('ctrlConnectBtn'),
    selfIdBadge: document.getElementById('ctrlSelfIdBadge'),
    dockClientIdTag: document.getElementById('dockClientIdTag'),
    modeBtn: document.getElementById('ctrlModeBtn'),
    gyroBtn: document.getElementById('ctrlGyroBtn'),
    rezeroBtn: document.getElementById('ctrlRezeroBtn'),
    fsBtn: document.getElementById('ctrlFsBtn'),
    statusBadge: document.getElementById('ctrlStatusBadge'),
    statusText: document.getElementById('ctrlStatusText'),
    leftSliderWrap: document.getElementById('ctrlLeftSliderWrap'),
    strafeWrap: document.getElementById('ctrlStrafeWrap'),
    joyWrap: document.getElementById('ctrlJoyWrap'),
    trackY: document.getElementById('ctrlTrackY'), thumbY: document.getElementById('ctrlThumbY'),
    trackX: document.getElementById('ctrlTrackX'), thumbX: document.getElementById('ctrlThumbX'),
    trackR: document.getElementById('ctrlTrackR'), thumbR: document.getElementById('ctrlThumbR'),
    joyPad: document.getElementById('ctrlJoyPad'), joyThumb: document.getElementById('ctrlJoyThumb'),
    fireBtn: document.getElementById('ctrlFireBtn'),
    defendBtn: document.getElementById('ctrlDefendBtn')
  };

  function setCtrlStatus(text, cls = '') {
    cEl.statusText.textContent = text;
    cEl.statusBadge.className = 'ctrl-conn-pill mono' + (cls ? ' ' + cls : '');
  }

  function encodeCtrlPacket(s) {
    const buf = new Uint8Array(5);
    const dv = new DataView(buf.buffer);
    buf[0] = PKT_CONTROL;
    dv.setInt8(1, clamp(s.x, -100, 100));
    dv.setInt8(2, clamp(s.y, -100, 100));
    dv.setInt8(3, clamp(s.r, -100, 100));
    buf[4] = (s.fire ? 1 : 0) | (s.defend ? 2 : 0);
    return buf;
  }

  function sendCtrlPacket(pkt) {
    if (!ctrlConnected) return;
    if (ctrlBusChannel) {
      ctrlBusChannel.postMessage({ type: 'CMD', clientId: myClientId, pkt: Array.from(pkt) });
    }
    try {
      if (ctrlConn && ctrlConn.open) ctrlConn.send(pkt);
    } catch {}
  }

  function handleHostControlSignal(msg) {
    if (!msg || msg.clientId !== myClientId) return;
    if (msg.type === 'APPROVED') {
      ctrlConnecting = false;
      ctrlConnected = true;
      ctrlLastPktKey = '';
      setCtrlStatus('CONNECTED', 'connected');
      cEl.connectBtn.textContent = 'DISCONNECT';
      cEl.connectBtn.classList.remove('active');
      if ('wakeLock' in navigator) {
        navigator.wakeLock.request('screen').then(wl => ctrlWakeLock = wl).catch(() => {});
      }
    } else if (msg.type === 'REJECTED' || msg.type === 'KICKED') {
      const label = msg.reason ? `REJECTED: ${msg.reason}` : 'DISCONNECTED';
      disconnectController(label, 'rejected');
    }
  }

  function disconnectController(statusLabel = 'DISCONNECTED', statusCls = '') {
    if (ctrlBusChannel) {
      try { ctrlBusChannel.postMessage({ type: 'BYE', clientId: myClientId }); } catch {}
      try { ctrlBusChannel.close(); } catch {}
      ctrlBusChannel = null;
    }
    if (ctrlConn) {
      try { if (ctrlConn.open) ctrlConn.send({ type: 'BYE', clientId: myClientId }); } catch {}
      try { ctrlConn.close(); } catch {}
      ctrlConn = null;
    }
    if (ctrlPeer) {
      try { ctrlPeer.destroy(); } catch {}
      ctrlPeer = null;
    }
    ctrlConnected = false;
    ctrlConnecting = false;
    ctrlState.fire = ctrlState.defend = false;
    syncCtrlFireBtn();
    cEl.defendBtn.classList.remove('pressed');
    if (ctrlWakeLock) { ctrlWakeLock.release().catch(() => {}); ctrlWakeLock = null; }
    setCtrlStatus(statusLabel, statusCls);
    cEl.connectBtn.textContent = 'CONNECT';
    cEl.connectBtn.classList.add('active');
  }

  function connectControllerToRoom(rawRoom, rawPin = '') {
    const cleanDigits = String(rawRoom || '').replace(/\D/g, '').slice(-4);
    const cleanPin = String(rawPin || '').replace(/\D/g, '').slice(0, 4);
    if (cleanDigits.length !== 4) {
      showToast('Enter a 4-digit room code.');
      return;
    }
    cEl.roomInput.value = cleanDigits;

    ctrlConnecting = true;
    setCtrlStatus('CONNECTING...', 'pending');
    cEl.connectBtn.textContent = 'CANCEL';
    cEl.connectBtn.classList.remove('active');

    const helloPayload = {
      type: 'HELLO',
      clientId: myClientId,
      room: cleanDigits,
      pin: cleanPin
    };

    // 1. Same-browser BroadcastChannel handshake (Split View & local tabs)
    if ('BroadcastChannel' in window) {
      try {
        if (ctrlBusChannel) ctrlBusChannel.close();
        ctrlBusChannel = new BroadcastChannel(`team14-room-${cleanDigits}`);
        ctrlBusChannel.onmessage = (ev) => handleHostControlSignal(ev.data);
        ctrlBusChannel.postMessage(helloPayload);
      } catch {}
    }

    // 2. Remote PeerJS WebRTC handshake (external mobile phone)
    const isSamePageHost = (!isOpenedAsPhoneController && cleanDigits === simRoomDigits);
    if (!isSamePageHost && typeof Peer !== 'undefined') {
      try {
        if (ctrlPeer) { try { ctrlPeer.destroy(); } catch {} }
        ctrlPeer = new Peer();
        ctrlPeer.on('open', () => {
          ctrlConn = ctrlPeer.connect(`team14-sim-${cleanDigits}`, { reliable: true });
          ctrlConn.on('open', () => {
            ctrlConn.send(helloPayload);
          });
          ctrlConn.on('data', (data) => {
            if (data && typeof data === 'object') handleHostControlSignal(data);
          });
          ctrlConn.on('close', () => {
            if (ctrlConnected || ctrlConnecting) disconnectController('DISCONNECTED');
          });
        });
        ctrlPeer.on('error', () => {
          if (!ctrlConnected && ctrlConnecting) {
            disconnectController('ROOM NOT FOUND', 'rejected');
          }
        });
      } catch {}
    }
  }

  cEl.roomInput.addEventListener('input', () => {
    cEl.roomInput.value = cEl.roomInput.value.replace(/\D/g, '').slice(0, 4);
  });
  cEl.pinInput.addEventListener('input', () => {
    cEl.pinInput.value = cEl.pinInput.value.replace(/\D/g, '').slice(0, 4);
  });
  cEl.pinInput.addEventListener('keydown', (e) => {
    if (e.key === 'Enter' && !ctrlConnected && !ctrlConnecting) {
      connectControllerToRoom(cEl.roomInput.value, cEl.pinInput.value);
    }
  });

  cEl.connectBtn.addEventListener('click', () => {
    if (ctrlConnected || ctrlConnecting) {
      disconnectController();
    } else {
      connectControllerToRoom(cEl.roomInput.value, cEl.pinInput.value);
    }
  });

  function runCtrlTxLoop() {
    if (!ctrlConnected) return;
    const now = performance.now();
    const pkt = encodeCtrlPacket(ctrlState);
    const key = pkt.join(',');
    if (key !== ctrlLastPktKey || now - ctrlLastSentMs >= HEARTBEAT_MS) {
      ctrlLastPktKey = key;
      ctrlLastSentMs = now;
      sendCtrlPacket(pkt);
    }
  }

  // Unified Pointer-Capture Touch Controls
  function getCtrlMaxTravel(el, thumb, lockX, lockY) {
    const rect = el.getBoundingClientRect();
    const thumbSize = thumb.offsetWidth || 42;
    if (lockX && !lockY) return { maxRx: 1, maxRy: Math.max(1, (rect.height - rect.width) / 2) };
    if (lockY && !lockX) return { maxRx: Math.max(1, (rect.width - rect.height) / 2), maxRy: 1 };
    const refGap = Math.max(6, (cEl.trackY.offsetWidth - thumbSize) / 2 || 8);
    const maxR = Math.max(1, rect.width / 2 - thumbSize / 2 - refGap);
    return { maxRx: maxR, maxRy: maxR };
  }

  function setupCtrlPad(el, thumb, { lockX = false, lockY = false, onChange }) {
    let activeId = null;
    let rect = null;
    let maxRx = 1, maxRy = 1;

    const update = (e) => {
      let dx = lockX ? 0 : e.clientX - (rect.left + rect.width / 2);
      let dy = lockY ? 0 : e.clientY - (rect.top + rect.height / 2);
      if (!lockX && !lockY) {
        const d = Math.hypot(dx, dy);
        if (d > maxRx) { dx *= maxRx / d; dy *= maxRx / d; }
      } else {
        dx = clamp(dx, -maxRx, maxRx);
        dy = clamp(dy, -maxRy, maxRy);
      }
      thumb.style.transform = `translate(calc(-50% + ${dx}px), calc(-50% + ${dy}px))`;
      onChange(lockX ? 0 : dx / maxRx, lockY ? 0 : -dy / maxRy);
    };

    el.addEventListener('pointerdown', (e) => {
      if (activeId !== null) return;
      activeId = e.pointerId;
      el.setPointerCapture(activeId);
      rect = el.getBoundingClientRect();
      const lim = getCtrlMaxTravel(el, thumb, lockX, lockY);
      maxRx = lim.maxRx; maxRy = lim.maxRy;
      update(e);
    });
    el.addEventListener('pointermove', (e) => { if (e.pointerId === activeId) update(e); });
    const end = (e) => {
      if (e.pointerId !== activeId) return;
      activeId = null;
      thumb.style.transform = 'translate(-50%, -50%)';
      onChange(0, 0);
    };
    el.addEventListener('pointerup', end);
    el.addEventListener('pointercancel', end);
    el.addEventListener('lostpointercapture', end);
  }

  setupCtrlPad(cEl.trackY, cEl.thumbY, { lockX: true, onChange: (_, ny) => { if (!ctrlGyroEnabled) ctrlState.y = shapeAxis(ny); } });
  setupCtrlPad(cEl.trackX, cEl.thumbX, { lockY: true, onChange: (nx, _) => { ctrlState.x = shapeAxis(nx); } });
  setupCtrlPad(cEl.trackR, cEl.thumbR, { lockY: true, onChange: (nx, _) => { if (!ctrlGyroEnabled) ctrlState.r = shapeAxis(nx); } });
  setupCtrlPad(cEl.joyPad, cEl.joyThumb, {
    onChange: (nx, ny) => {
      if (!ctrlGyroEnabled) {
        const out = shapeJoy(nx, ny);
        ctrlState.x = out.x; ctrlState.y = out.y;
      }
    }
  });

  function syncCtrlFireBtn() {
    cEl.fireBtn.classList.toggle('pressed', ctrlState.fire);
    cEl.fireBtn.textContent = ctrlState.fire ? 'FIRE: ON' : 'FIRE';
  }

  cEl.fireBtn.addEventListener('pointerdown', (e) => {
    e.preventDefault();
    ctrlState.fire = !ctrlState.fire;
    syncCtrlFireBtn();
  });

  (() => {
    let activeId = null;
    cEl.defendBtn.addEventListener('pointerdown', (e) => {
      e.preventDefault();
      if (activeId !== null) return;
      activeId = e.pointerId;
      cEl.defendBtn.setPointerCapture(activeId);
      ctrlState.defend = true;
      cEl.defendBtn.classList.add('pressed');
    });
    const rel = (e) => {
      if (e.pointerId !== activeId) return;
      activeId = null;
      ctrlState.defend = false;
      cEl.defendBtn.classList.remove('pressed');
    };
    cEl.defendBtn.addEventListener('pointerup', rel);
    cEl.defendBtn.addEventListener('pointercancel', rel);
    cEl.defendBtn.addEventListener('lostpointercapture', rel);
  })();

  cEl.modeBtn.addEventListener('click', () => {
    ctrlJoyMode = !ctrlJoyMode;
    cEl.modeBtn.textContent = ctrlJoyMode ? 'MODE: 360 JOY' : 'MODE: SLIDER';
    cEl.leftSliderWrap.classList.toggle('hidden', ctrlJoyMode);
    cEl.strafeWrap.classList.toggle('hidden', ctrlJoyMode);
    cEl.joyWrap.classList.toggle('hidden', !ctrlJoyMode);
    if (!ctrlGyroEnabled) { ctrlState.x = 0; ctrlState.y = 0; }
  });

  cEl.fsBtn.addEventListener('click', async () => {
    try {
      if (!document.fullscreenElement) await document.documentElement.requestFullscreen();
      else await document.exitFullscreen();
    } catch {}
  });

  // Gyroscope Support
  let baseTiltX = null, baseTiltY = null, smoothTiltX = 0, smoothTiltY = 0, lastMotionMs = 0;
  const GYRO_TAU_MS = 160;
  const accelToDeg = (a) => Math.asin(clamp(a / 9.81, -1, 1)) * (180 / Math.PI);
  function shapeGyroDeg(deltaDeg, dzDeg = 8, maxDeg = 32) {
    const a = Math.abs(deltaDeg);
    if (a <= dzDeg) return 0;
    const n = clamp((a - dzDeg) / (maxDeg - dzDeg), 0, 1);
    return Math.round(Math.sign(deltaDeg) * (0.75 * n * n + 0.25 * n) * 100);
  }

  function handleCtrlMotion(e) {
    if (!ctrlGyroEnabled) return;
    const ag = e.accelerationIncludingGravity;
    if (!ag || ag.x === null || ag.y === null || ag.z === null) return;

    const angle = (screen.orientation && screen.orientation.angle !== undefined)
      ? screen.orientation.angle : (window.orientation || 0);
    let rawAx = ag.x, rawAy = ag.z;
    if (angle === 90) { rawAx = -ag.y; rawAy = ag.z; }
    else if (angle === 270 || angle === -90) { rawAx = ag.y; rawAy = ag.z; }

    const degX = accelToDeg(rawAx);
    const degY = accelToDeg(rawAy);
    const now = performance.now();

    if (baseTiltX === null || baseTiltY === null) {
      baseTiltX = smoothTiltX = degX;
      baseTiltY = smoothTiltY = degY;
      lastMotionMs = now;
      return;
    }
    const dt = clamp(now - lastMotionMs, 1, 200);
    lastMotionMs = now;
    const alpha = 1 - Math.exp(-dt / GYRO_TAU_MS);
    smoothTiltX += alpha * (degX - smoothTiltX);
    smoothTiltY += alpha * (degY - smoothTiltY);

    ctrlState.r = -shapeGyroDeg(smoothTiltX - baseTiltX);
    ctrlState.y = shapeGyroDeg(smoothTiltY - baseTiltY);

    const limR = getCtrlMaxTravel(cEl.trackR, cEl.thumbR, false, true);
    const limY = getCtrlMaxTravel(cEl.trackY, cEl.thumbY, true, false);
    cEl.thumbR.style.transform = `translate(calc(-50% + ${(ctrlState.r / 100) * limR.maxRx}px), -50%)`;
    cEl.thumbY.style.transform = `translate(-50%, calc(-50% + ${(-ctrlState.y / 100) * limY.maxRy}px))`;
  }

  cEl.rezeroBtn.addEventListener('click', () => { baseTiltX = null; baseTiltY = null; });

  cEl.gyroBtn.addEventListener('click', async () => {
    if (ctrlGyroEnabled) {
      ctrlGyroEnabled = false;
      baseTiltX = baseTiltY = null;
      window.removeEventListener('devicemotion', handleCtrlMotion);
      cEl.gyroBtn.textContent = 'GYRO: OFF';
      cEl.gyroBtn.classList.remove('active');
      cEl.rezeroBtn.classList.add('hidden');
      [cEl.trackY, cEl.trackR, cEl.joyPad].forEach(x => x.classList.remove('ctrl-disabled'));
      ctrlState.r = 0; ctrlState.y = 0;
      cEl.thumbR.style.transform = 'translate(-50%, -50%)';
      cEl.thumbY.style.transform = 'translate(-50%, -50%)';
      return;
    }
    if (typeof DeviceMotionEvent !== 'undefined' && typeof DeviceMotionEvent.requestPermission === 'function') {
      try {
        const res = await DeviceMotionEvent.requestPermission();
        if (res !== 'granted') { showToast('Motion sensor permission denied.'); return; }
      } catch { showToast('Gyroscope not supported on this device.'); return; }
    }
    if (ctrlJoyMode) {
      ctrlJoyMode = false;
      cEl.modeBtn.textContent = 'MODE: SLIDER';
      cEl.leftSliderWrap.classList.remove('hidden');
      cEl.strafeWrap.classList.remove('hidden');
      cEl.joyWrap.classList.add('hidden');
      ctrlState.x = 0;
    }
    baseTiltX = baseTiltY = null;
    ctrlGyroEnabled = true;
    window.addEventListener('devicemotion', handleCtrlMotion);
    cEl.gyroBtn.textContent = 'GYRO: ON';
    cEl.gyroBtn.classList.add('active');
    cEl.rezeroBtn.classList.remove('hidden');
    [cEl.trackY, cEl.trackR, cEl.joyPad].forEach(x => x.classList.add('ctrl-disabled'));
  });

  document.addEventListener('visibilitychange', () => {
    if (document.hidden && ctrlConnected) {
      ctrlState.x = ctrlState.y = ctrlState.r = 0;
      ctrlState.fire = ctrlState.defend = false;
      syncCtrlFireBtn();
      cEl.defendBtn.classList.remove('pressed');
      sendCtrlPacket(encodeCtrlPacket(ctrlState));
    }
  });

  window.addEventListener('beforeunload', () => {
    if (ctrlConnected || ctrlConnecting) disconnectController();
  });

  // ==================== RENDER LOOP & STARTUP ====================
  function animationFrame(now) {
    if (currentView !== 'ctrl') {
      renderArena(now);
    }
    requestAnimationFrame(animationFrame);
  }

  window.addEventListener('resize', resizeArenaCanvas);

  window.onload = function () {
    cEl.roomInput.value = simRoomDigits;
    cEl.pinInput.value = '';
    cEl.selfIdBadge.textContent = myClientId;
    cEl.dockClientIdTag.textContent = myClientId;

    renderInoSketchCards();
    compileAllArduinoCode(true);

    renderAccessControlUI();
    setViewMode(currentView);
    resizeArenaCanvas();
    resetCarPosition();
    initHostPairing();

    if (isOpenedAsPhoneController && urlParams.get('room')) {
      connectControllerToRoom(urlParams.get('room'), '');
    }

    setInterval(runKeyboardFallbackLoop, WEB_LOOP_MS);
    setInterval(runCtrlTxLoop, WEB_LOOP_MS);
    setInterval(runCore1MovementLoop, CORE1_PERIOD_MS);

    requestAnimationFrame(animationFrame);
  };
})();
