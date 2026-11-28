// PREVIEW-ONLY mock of the native bridge (TrayNative). Not packaged in the APK. Values below are fake preview data.
(function () {
  const params = new URLSearchParams(location.search);
  const scenario = params.get('s') || 'deck';
  const profile = window.__PROFILE__;
  // Sample data follows the preview language so the render check measures UI strings, not fixtures.
  const PL = window.__PREVIEW_LANG__ || 'ko';
  const tr = (ko, en) => PL === 'ko' ? ko : en;
  const LBL = {"브라우저": "Browser", "파일 탐색기": "File Explorer", "작업 관리자": "Task Manager", "Windows 설정": "Windows Settings", "터미널": "Terminal", "음소거": "Mute", "볼륨 +": "Volume +", "볼륨 -": "Volume −", "마이크": "Microphone", "재생/정지": "Play/pause", "다음": "Next", "이전": "Previous", "설정": "Settings", "볼륨": "Volume", "복사": "Copy", "붙여넣기": "Paste", "+10초": "+10s", "-10초": "−10s", "CPU": "CPU", "CPU 사용률": "CPU usage", "CPU 온도": "CPU temperature", "FPS": "FPS", "GPU": "GPU", "GPU 부하": "GPU load", "GPU 온도": "GPU temperature", "GPU 전력": "GPU power", "OBS 녹화": "OBS record", "OBS 장면": "OBS scene", "OBS 장면 (설정 필요)": "OBS scene (needs setup)", "PC 오디오": "PC audio", "PC 잠금": "Lock PC", "PC 켜기": "Turn PC on", "PC 켜기 (WOL)": "Turn PC on (WOL)", "RAM": "RAM", "RAM 사용량": "RAM usage", "Top 프로세스": "Top processes", "VRAM": "VRAM", "네트워크": "Network", "대기 화면": "Ambient screen", "디스크 IO": "Disk I/O", "모니터 끄기": "Monitors off", "미디어": "Media", "밝기 +": "Brightness +", "밝기 -": "Brightness −", "방향키": "Arrow keys", "빌드": "Build", "빌드 (설정 필요)": "Build (needs setup)", "시계": "Clock", "시스템": "System", "업타임": "Uptime", "재부팅": "Restart", "재생 위치": "Seek", "절전": "Sleep", "종료": "Shut down", "종료 취소": "Cancel shutdown", "터치패드": "Touchpad", "테스트": "Test", "테스트 (설정 필요)": "Test (needs setup)", "프레임타임": "Frametime", "프로젝트 폴더": "Project folder", "프로젝트 폴더 (설정 필요)": "Project folder (needs setup)", "현재 재생": "Now playing", "홈": "Home", "화면 캡처": "Screenshot"};
  const loc = v => (typeof v === 'string' ? (LBL[v] || v) : v);
  // preview-only sample weather (the real app shows Open-Meteo data relayed by the PC, or "날씨 꺼짐")
  const WX = { 'weather.temp': { v: 4.2, s: 'OK', t: tr('서울', 'Seoul') }, 'weather.code': { v: 61, s: 'OK', t: tr('약한 비', 'Light rain') }, 'weather.isDay': { v: 1, s: 'OK' }, 'weather.max': { v: 7, s: 'OK' },
    'weather.min': { v: -1, s: 'OK' }, 'weather.feels': { v: 1, s: 'OK' }, 'weather.humidity': { v: 78, s: 'OK' }, 'weather.wind': { v: 11, s: 'OK' } };
  if (PL !== 'ko' && profile) {
    for (const a of profile.actions || []) a.name = loc(a.name);
    for (const pg of profile.pages || []) for (const tl of pg.tiles || []) tl.label = loc(tl.label);
  }
  if (profile && !profile.pages.some(p => p.pageId === 'widgets')) profile.pages.push({ pageId: 'widgets', name: 'WIDGETS', order: 6, themeId: 'aurora', grid: { columns: 5, rows: 3 }, tiles: [
    { tileId: 'w-timer', kind: 'timer', row: 0, col: 0, rowSpan: 2, colSpan: 1, label: tr('포모도로', 'Pomodoro'), style: {}, bindings: {}, widget: { timerMode: 'pomodoro', workMin: 25, breakMin: 5, rounds: 4 } },
    { tileId: 'w-wx', kind: 'weather', row: 0, col: 1, rowSpan: 1, colSpan: 2, label: tr('날씨', 'Weather'), style: {}, bindings: {}, widget: { weatherStyle: 'detail' } },
    { tileId: 'w-cal', kind: 'calendar', row: 0, col: 3, rowSpan: 2, colSpan: 2, label: '', style: {}, bindings: {}, widget: { firstDay: 0 } },
    { tileId: 'w-note', kind: 'note', row: 1, col: 1, rowSpan: 2, colSpan: 2, label: tr('오늘 할 일', "Today's jobs"), style: {}, bindings: {}, widget: { text: tr('# 방송 준비\n- [x] 마이크 테스트\n- [ ] OBS 장면 정리\n- [ ] 썸네일 **업로드**', '# Stream prep\n- [x] Mic test\n- [ ] Sort OBS scenes\n- [ ] Upload **thumbnail**') } },
    { tileId: 'w-sw', kind: 'timer', row: 2, col: 0, rowSpan: 1, colSpan: 1, label: tr('스톱워치', 'Stopwatch'), style: {}, bindings: {}, widget: { timerMode: 'stopwatch' } },
    { tileId: 'w-cd', kind: 'timer', row: 2, col: 3, rowSpan: 1, colSpan: 2, label: tr('라면', 'Noodles'), style: {}, bindings: {}, widget: { timerMode: 'countdown', durationSec: 180 } },
  ] });
  // v1.6.0 preview page: a live dashboard tile and a PIN-locked shutdown button (hash of "1234", same format as the app).
  if (profile && !profile.pages.some(p => p.pageId === 'gauges')) profile.pages.push({ pageId: 'gauges', name: 'GAUGES', order: 7, themeId: 'aurora', grid: { columns: 5, rows: 3 }, tiles: [
    { tileId: 'g-dash', kind: 'dashboard', row: 0, col: 0, rowSpan: 2, colSpan: 3, label: tr('PC 계기판', 'PC dashboard'), iconRef: 'activity', style: {}, bindings: {}, dashboard: { windowSec: 60, countUp: true, items: [
      { sensorId: 'cpu.usage.total', label: 'CPU', unit: '%', style: 'line', min: 0, max: 100 },
      { sensorId: 'gpu.nv.0.load', label: 'GPU', unit: '%', style: 'line', min: 0, max: 100 },
      { sensorId: 'gpu.nv.0.temp', label: 'GPU TEMP', unit: '°C', style: 'gauge' },
      { sensorId: 'mem.load', label: 'RAM', unit: '%', style: 'bar', min: 0, max: 100 },
      { sensorId: 'net.total.rx', label: 'NET', unit: 'B/s', style: 'line' },
      { sensorId: 'game.fps', label: 'FPS', unit: '', style: 'line' } ] } },
    { tileId: 'g-lock', kind: 'action', row: 0, col: 3, rowSpan: 2, colSpan: 2, label: tr('종료 (잠금)', 'Shut down (locked)'), iconRef: 'power', style: { accent: '#ff5a64' }, bindings: { tap: { actionId: 'pc-shutdown' } }, haptic: { pattern: 'warning', intensity: 1 } },
    { tileId: 'g-slider', kind: 'slider', row: 2, col: 0, rowSpan: 1, colSpan: 2, label: tr('볼륨', 'Volume'), iconRef: 'volume', style: {}, bindings: {}, control: { target: 'audio.master', min: 0, max: 100, step: 1 } },
    { tileId: 'g-dial', kind: 'dial', row: 2, col: 2, rowSpan: 1, colSpan: 1, label: tr('OBS 페이더', 'OBS fader'), style: {}, bindings: {}, control: { target: 'audio.app', targetArg: 'obs64', min: 0, max: 100, step: 1 } },
    { tileId: 'g-edit', kind: 'action', row: 2, col: 3, rowSpan: 1, colSpan: 2, label: tr('편집 모드', 'Edit mode'), iconRef: 'settings', style: {}, bindings: { tap: { actionId: 'pc-lock' }, swipeLeft: { actionId: 'pc-restart' } }, haptic: { pattern: 'double', intensity: 0.7 } },
  ] });
  if (profile) {
    const lockTile = profile.pages.flatMap(p => p.tiles).find(t => t.tileId === 'g-lock');
    if (lockTile) lockTile.lock = { mode: 'pin', pinHash: 'pbkdf2-sha256$120000$o8o3iRCAzYBj4GDesJmppQ==$uO5qs3cX6e02zCxY73GBU/kFhj1hjlS3Sa3pDIRjW4E=', lockoutSec: 60, hint: tr('방송 중에는 잠겨 있습니다', 'Locked while streaming') };
  }
  const now = () => Date.now();
  const ids = ['cpu.usage.total','gpu.nv.0.load','gpu.nv.0.temp','mem.load','mem.used','gpu.nv.0.memUsed','gpu.nv.0.memTotal','gpu.nv.0.power','net.total.rx','net.total.tx','disk.total.read','disk.total.write','game.fps','game.low1','game.frametime','sys.uptime','cpu.temp.package','proc.top'];
  const units = {'cpu.usage.total':'%','gpu.nv.0.load':'%','gpu.nv.0.temp':'°C','mem.load':'%','mem.used':'B','gpu.nv.0.memUsed':'B','gpu.nv.0.memTotal':'B','gpu.nv.0.power':'W','net.total.rx':'B/s','net.total.tx':'B/s','disk.total.read':'B/s','disk.total.write':'B/s','game.fps':'','game.low1':'','game.frametime':'ms','sys.uptime':'s','cpu.temp.package':'°C','proc.top':''};
  const catalog = Object.fromEntries(ids.map(i => [i, { name: i, unit: units[i], group: '', status: 'OK' }]));
  const base = {'cpu.usage.total':[23,9],'gpu.nv.0.load':[61,15],'gpu.nv.0.temp':[64,2],'mem.load':[47,1],'mem.used':[15.2e9,1e8],'gpu.nv.0.memUsed':[3.1e9,1e7],'gpu.nv.0.memTotal':[8e9,0],'gpu.nv.0.power':[96,12],'net.total.rx':[2.4e6,1.2e6],'net.total.tx':[3.1e5,1e5],'disk.total.read':[5.5e6,3e6],'disk.total.write':[1.2e6,8e5],'game.fps':[144,10],'game.low1':[97,3],'game.frametime':[6.9,.6],'sys.uptime':[93000,0]};
  const val = (id, k) => { const b = base[id]; return b ? b[0] + b[1] * Math.sin(k / 7 + id.length) : null; };
  window.TrayNative = {
    call(method, argsJson) {
      const args = JSON.parse(argsJson || '[]');
      // call recorder for the render check (e.g. "did the slider really send control calls?")
      (window.__calls ||= []).push([method, ...args]);
      if (method === 'ready') return JSON.stringify({
        link: scenario === 'pair' ? { state: 'UNPAIRED', ko: '', canControl: false, paired: false, host: null } : { state: scenario === 'offline' ? 'OFFLINE' : 'ONLINE', ko: '', canControl: scenario !== 'offline', paired: true, host: 'TRAY-PC', error: scenario === 'offline' ? { message: tr('PC에 연결할 수 없습니다.', 'Cannot reach the PC.') } : null },
        profile: scenario === 'pair' ? null : profile, catalog, appState: { audio: { volume: 42, muted: false }, mic: { muted: true } },
        media: { title: 'Midnight City', artist: 'M83', status: 'Playing', positionSec: 83, durationSec: 243, positionAt: new Date().toISOString(), rate: 1 },
        device: { battery: 78, charging: true, thermal: 0 }, prefs: { lastPage: params.get('page') || null } });
      if (method === 'subscribe') {
        const sub = args[0];
        setTimeout(() => { const hist = {}; for (const id of sub) if (base[id]) hist[id] = Array.from({ length: 120 }, (_, k) => [now() - (120 - k) * 1000, val(id, k)]); window.deck.emit('teleHist', hist);
          const t = {}; for (const id of sub) { if (base[id]) t[id] = { v: val(id, 120), ts: now() }; else if (id === 'cpu.temp.package') t[id] = { v: null, s: 'PERMISSION_REQUIRED', ts: now() }; else if (WX[id]) t[id] = WX[id]; else if (id === 'proc.top') t[id] = { v: 3, ts: now(), t: 'chrome              4.2%   1520 MiB\nCode                2.9%    980 MiB\nobs64               1.8%    410 MiB' }; } window.deck.emit('tele', t); }, 50);
        if (args[1]) setInterval(() => window.deck.emit('spectrum', Array.from({ length: 32 }, (_, i) => Math.max(0, .75 - i / 50 + .2 * Math.sin(now() / 180 + i)))), 60);
        return '{}';
      }
      if (method === 'info') return JSON.stringify({ hostName: 'TRAY-PC', addresses: '192.168.0.10 : 43728', fingerprint: 'WERC8GMRZGE196QVYK49JVXS4G', wol: 'D8:BB:C1:12:34:56', app: '1.1.0 (2)', device: 'Preview', display: '', cache: '' });
      // ── v1.6.0 preview-only mocks (same shapes the native bridge returns) ──
      if (method === 'bundleCheck') return JSON.stringify({ ok: true, native: '1.6.0', version: '1.6.0', minNativeVersion: '1.6.0',
        available: true, requiresNativeUpdate: false, fileName: 'tray-deck-web-bundle-1.6.0.zip', size: 649120,
        sha256: '9fca940e291578594fbe62fe882eeec9e866b11590fff5da67bfe510782146ab', fileCount: 78,
        downloadUrl: 'https://example.invalid/b.zip', state: { nativeVersion: '1.6.0', activeVersion: '1.5.0', healthy: true } });
      if (method === 'bundleApply') {
        const id = 'ba' + now();
        const steps = [12, 34, 58, 76, 91, 100];
        steps.forEach((pct, i) => setTimeout(() => window.deck.emit('bundleProgress', { percent: pct, version: '1.6.0' }), 120 + i * 180));
        setTimeout(() => window.deck.resolve(id, { ok: true, version: '1.6.0', files: 78, bytes: 649120,
          sha256: '9fca940e291578594fbe62fe882eeec9e866b11590fff5da67bfe510782146ab', activated: true,
          state: { nativeVersion: '1.6.0', activeVersion: '1.6.0', healthy: true, installed: [{ version: '1.5.0' }, { version: '1.6.0', active: true }] } }), 1500);
        return JSON.stringify({ pending: id });
      }
      if (method === 'bundleState') return JSON.stringify({ nativeVersion: '1.6.0', activeVersion: '1.5.0', healthy: true });
      if (method === 'bundleHealthy') return JSON.stringify({ ok: true });
      if (method === 'bioStatus') return JSON.stringify({ available: true, deviceSecure: true, biometrics: true });
      if (method === 'bioPrompt') { const id = 'bio' + now(); setTimeout(() => window.deck.resolve(id, { ok: true, method: 'biometric' }), 350); return JSON.stringify({ pending: id }); }
      if (method === 'presetsList') { const id = 'pl' + now(); setTimeout(() => window.deck.resolve(id, { ok: true, cached: true, presets: [
        { id: 'game-night', name: 'GAME NIGHT', names: { ko: '게임 나이트' }, author: 'TRAY', description: 'FPS, CPU/GPU dashboard and Discord mute in one page.', tags: ['fps', 'dashboard'], category: 'game', pages: 2, downloads: 0 },
        { id: 'stream-deck', name: 'STREAM DECK', names: { ko: '방송 덱' }, author: 'TRAY', description: 'OBS scenes, record and mic mute for a stream.', tags: ['obs'], category: 'stream', pages: 1, downloads: 0 },
        { id: 'code-mode', name: 'CODE MODE', names: { ko: '코드 모드' }, author: 'TRAY', description: 'Terminal, editor, TODO page and live gauges.', tags: ['coding'], category: 'coding', pages: 2, downloads: 0 } ] }), 300); return JSON.stringify({ pending: id }); }
      if (method === 'presetImport') { const id = 'pi' + now(); setTimeout(() => window.deck.resolve(id, { ok: true, profileId: 'p-preview', name: 'GAME NIGHT', pages: 2, tiles: 13, warnings: ['removed 1 privileged action'], blocked: ['script.run'] }), 350); return JSON.stringify({ pending: id }); }
      if (method === 'profileEdit') { const id = 'pe' + now(); setTimeout(() => window.deck.resolve(id, { ok: true, revision: 7, issues: [] }), 300); return JSON.stringify({ pending: id }); }
      if (method === 'deckRestore') { const id = 'dr' + now(); setTimeout(() => window.deck.resolve(id, { ok: true, profileId: 'p-restored', issues: [] }), 350); return JSON.stringify({ pending: id }); }
      if (method === 'backupSave') return JSON.stringify({ ok: true, name: args[1] || 'tray-deck-backup.json', bytes: 4096, path: '/preview/backup.json' });
      if (method === 'backupOpen') { const id = 'bk' + now(); setTimeout(() => window.deck.resolve(id, { ok: true, name: 'backup.json', text: JSON.stringify({ kind: 'traydeck.deck', schemaVersion: 1, profile: profile }) }), 200); return JSON.stringify({ pending: id }); }
      if (method === 'fxMic') return JSON.stringify({ ok: true, on: !!args[0] });
      if (method === 'micPermission') return JSON.stringify({ ok: true });
      if (method === 'micStatus') return JSON.stringify({ on: true, permission: true });
      if (method === 'invoke') { const id = args[0]; window.deck.emit('runs', { [id]: { state: 'PENDING' } }); setTimeout(() => window.deck.emit('runs', { [id]: { state: id === 't-mute' ? 'FAILED' : 'SUCCESS', message: tr('이 PC에서 지원하지 않습니다', 'Not supported on this PC') } }), 400); return '{}'; }
      return '{}';
    }
  };
})();
