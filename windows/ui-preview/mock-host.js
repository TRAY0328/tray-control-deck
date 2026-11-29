// PREVIEW ONLY — stands in for the WebView2 host + Engine so the Studio UI can be rendered in plain Chromium for screenshots.
// Values below are sample data for layout checks; the shipped Studio never loads this file.
(() => {
  const profile = window.__PROFILE__, actions = window.__ACTIONS__;
  // Sample data follows the preview language so an English/Japanese/Chinese render check is not polluted by fixture text.
  const PL = window.__PREVIEW_LANG__ || 'ko';
  const tr = (ko, en) => PL === 'ko' ? ko : en;

  // Sample profile labels are Korean in the fixture; translate them for a non-Korean preview so the
  // render check measures UI strings, not fixture data.
  if (PL !== 'ko' && profile) {
    const LBL = {"브라우저": "Browser", "파일 탐색기": "File Explorer", "작업 관리자": "Task Manager", "Windows 설정": "Windows Settings", "터미널": "Terminal", "음소거": "Mute", "볼륨 +": "Volume +", "볼륨 -": "Volume −", "마이크": "Microphone", "재생/정지": "Play/pause", "다음": "Next", "이전": "Previous", "설정": "Settings", "볼륨": "Volume", "복사": "Copy", "붙여넣기": "Paste", "+10초": "+10s", "-10초": "−10s", "CPU": "CPU", "CPU 사용률": "CPU usage", "CPU 온도": "CPU temperature", "FPS": "FPS", "GPU": "GPU", "GPU 부하": "GPU load", "GPU 온도": "GPU temperature", "GPU 전력": "GPU power", "OBS 녹화": "OBS record", "OBS 장면": "OBS scene", "OBS 장면 (설정 필요)": "OBS scene (needs setup)", "PC 오디오": "PC audio", "PC 잠금": "Lock PC", "PC 켜기": "Turn PC on", "PC 켜기 (WOL)": "Turn PC on (WOL)", "RAM": "RAM", "RAM 사용량": "RAM usage", "Top 프로세스": "Top processes", "VRAM": "VRAM", "네트워크": "Network", "대기 화면": "Ambient screen", "디스크 IO": "Disk I/O", "모니터 끄기": "Monitors off", "미디어": "Media", "밝기 +": "Brightness +", "밝기 -": "Brightness −", "방향키": "Arrow keys", "빌드": "Build", "빌드 (설정 필요)": "Build (needs setup)", "시계": "Clock", "시스템": "System", "업타임": "Uptime", "재부팅": "Restart", "재생 위치": "Seek", "절전": "Sleep", "종료": "Shut down", "종료 취소": "Cancel shutdown", "터치패드": "Touchpad", "테스트": "Test", "테스트 (설정 필요)": "Test (needs setup)", "프레임타임": "Frametime", "프로젝트 폴더": "Project folder", "프로젝트 폴더 (설정 필요)": "Project folder (needs setup)", "현재 재생": "Now playing", "홈": "Home", "화면 캡처": "Screenshot"};
    const loc = v => (typeof v === 'string' ? (LBL[v] || v) : v);
    for (const a of profile.actions || []) a.name = loc(a.name);
    for (const pg of profile.pages || []) for (const tl of pg.tiles || []) tl.label = loc(tl.label);
    for (const m of profile.macros || []) { m.name = loc(m.name); const walk = l => (l || []).forEach(st => { if (st.message) st.message = loc(st.message); walk(st.then); walk(st.else); walk(st.body); }); walk(m.steps); }
  }
  if (profile) profile.name = tr(profile.name, 'Default deck');
  // preview-only sample macro (sample-macro) so the flow editor has branches/loops to draw
  if (profile && !(profile.macros || []).length) {
    const a0 = profile.actions[0]?.actionId, a1 = profile.actions[1]?.actionId;
    const st = (o) => ({ kind: 'action', delayMs: 0, count: 1, timeoutMs: 30000, onFailure: 'STOP', retries: 2, ...o });
    profile.macros = [{ macroId: 'sample-macro', name: tr('방송 시작 루틴', 'Stream start routine'), timeoutSec: 300, allowLongRunning: false, steps: [
      st({ stepId: 's1', kind: 'action', actionId: a0 }), st({ stepId: 's2', kind: 'delay', delayMs: 1500 }),
      st({ stepId: 's3', kind: 'condition', condition: { field: 'time.hour', op: 'ge', value: 18 }, then: [st({ stepId: 's4', kind: 'page', pageId: 'media' })], else: [st({ stepId: 's5', kind: 'log', message: tr('낮 방송', 'daytime stream') })] }),
      st({ stepId: 's6', kind: 'loop', count: 3, body: [st({ stepId: 's7', kind: 'action', actionId: a1 }), st({ stepId: 's8', kind: 'delay', delayMs: 500 })] }),
      st({ stepId: 's9', kind: 'confirm', message: tr('녹화를 시작할까요?', 'Start recording?') })] }];
  }
  const tk = (o) => ({ background: '#11151F', surface: '#1A2030', surfaceAlt: '#232B3E', text: '#F2F5FA', textDim: '#9AA6BD', accent: '#4F7EFF', success: '#3CCB7F', warning: '#F5B23C', danger: '#F2545B', radius: 18, spacing: 10, shadow: 2, glow: false, rgb: false, outline: false, fontScale: 1, light: false, ...o });
  const themes = window.__THEMES__ || [
    { themeId: 'classic', name: 'CLASSIC DARK', tokens: tk({ textDim: '#98A3B8' }), motion: { pageTransition: 'slide', durationMs: 220, pressScale: .96 } },
    { themeId: 'white', name: 'PREMIUM WHITE', tokens: tk({ background: '#F4F6FA', surface: '#FFFFFF', surfaceAlt: '#EBEEF5', text: '#141A26', textDim: '#5E6A80', accent: '#4276E5', success: '#1FA463', warning: '#D98A00', danger: '#D93A42', radius: 22, light: true }), motion: { pageTransition: 'spring', durationMs: 240, pressScale: .97 } },
    { themeId: 'rgb', name: 'EXTREME RGB', tokens: tk({ background: '#160F28', surface: '#21173A', surfaceAlt: '#2C1F4D', text: '#F7F2FF', textDim: '#B5A6D6', accent: '#B15CFF', radius: 16, glow: true, rgb: true, outline: true }), motion: { pageTransition: 'parallax', durationMs: 260, pressScale: .95 } },
    { themeId: 'futuristic', name: 'FUTURISTIC', tokens: tk({ background: '#071C28', surface: '#0B2636', surfaceAlt: '#0F3245', text: '#E2FBFF', textDim: '#7FB4C2', accent: '#39CED9', radius: 6, glow: true, outline: true }), motion: { pageTransition: 'fade', durationMs: 200, pressScale: .97 } },
  ];
  const sensors = [['cpu.usage.total', tr('CPU 전체 사용률', 'CPU total usage'), 'CPU', '%'], ['cpu.usage.core.0', tr('CPU 코어 0', 'CPU core 0'), 'CPU', '%'], ['cpu.clock.avg', tr('CPU 평균 클럭', 'CPU average clock'), 'CPU', 'MHz'], ['cpu.temp.package', tr('CPU 패키지 온도', 'CPU package temperature'), 'CPU', '°C', 'PERMISSION_REQUIRED'],
    ['mem.load', tr('메모리 사용률', 'Memory usage'), tr('메모리', 'Memory'), '%'], ['mem.used', tr('사용 중 메모리', 'Memory in use'), tr('메모리', 'Memory'), 'B'], ['gpu.nv.0.load', tr('GPU 사용률 (RTX)', 'GPU usage (RTX)'), 'GPU', '%'], ['gpu.nv.0.temp', tr('GPU 온도', 'GPU temperature'), 'GPU', '°C'], ['gpu.nv.0.power', tr('GPU 전력', 'GPU power'), 'GPU', 'W'],
    ['net.rx', tr('네트워크 수신', 'Network received'), tr('네트워크', 'Network'), 'B/s'], ['net.tx', tr('네트워크 송신', 'Network sent'), tr('네트워크', 'Network'), 'B/s'], ['disk.c.free', tr('C: 여유 공간', 'C: free space'), tr('디스크', 'Disk'), 'B'], ['sys.uptime', tr('가동 시간', 'Uptime'), tr('시스템', 'System'), 's'], ['board.fan.1', tr('시스템 팬 1', 'System fan 1'), tr('보드', 'Board'), 'RPM', 'UNSUPPORTED']]
    .map(([id, name, group, unit, status]) => ({ id, name, group, unit, status: status || 'OK', reason: status === 'PERMISSION_REQUIRED' ? tr('관리자 센서 도우미 필요', 'Elevated sensor helper required') : status ? tr('이 하드웨어에서 지원 안 됨', 'Not supported on this hardware') : undefined }));
  let t = 0;
  const val = id => { t += .07; const base = { 'cpu.usage.total': 34, 'cpu.usage.core.0': 51, 'cpu.clock.avg': 4280, 'mem.load': 61, 'mem.used': 19.6e9, 'gpu.nv.0.load': 72, 'gpu.nv.0.temp': 64, 'gpu.nv.0.power': 211, 'net.rx': 2.4e6, 'net.tx': 3.1e5, 'disk.c.free': 412e9, 'sys.uptime': 93811 }[id] ?? 10; return base * (1 + Math.sin(t + id.length) * .12); };
  const now = Date.now();
  const status = { version: '1.1.0', protocol: 1, hostName: 'TRAY-DESKTOP', port: 43728, addresses: ['192.168.0.24'], remotePaused: false, automationPaused: false, activeName: profile.name, activeProfile: profile.profileId, revision: 7, currentPage: 'main', manualPinned: false, dataRoot: 'C:\\Users\\tray\\AppData\\Local\\TRAY Control Deck',
    sessions: [{ name: 'Galaxy Tab S6 Lite', address: '192.168.0.31', rttMedian: 4.2, rttP95: 9.8, ackRevision: 7, page: 'main', deviceState: { battery: 86, charging: true } }] };
  const engine = {
    'status.get': () => status, 'profile.getDraft': () => structuredClone(profile), 'profile.saveDraft': () => true, 'profile.apply': () => ({ ok: true, revision: ++status.revision }),
    'sensors.catalog': () => ({ sensors }), 'sensors.snapshot': p => ({ sensors: (p.ids || []).map(id => { const s = sensors.find(x => x.id === id); return s ? { id, status: s.status, v: s.status === 'OK' ? val(id) : null } : { id, status: 'UNAVAILABLE' }; }) }),
    'sensors.health': () => [{ provider: 'PerfCounter', ok: true, sensorCount: 64, message: tr('정상', 'OK'), lastReadMs: 3 }, { provider: 'NVML', ok: true, sensorCount: 18, message: tr('NVIDIA 드라이버 566', 'NVIDIA driver 566'), lastReadMs: 2 }, { provider: 'LHM', ok: false, sensorCount: 0, message: tr('관리자 센서 도우미 미설치', 'Elevated sensor helper not installed'), lastReadMs: 0 }, { provider: 'PresentMon', ok: true, sensorCount: 4, message: tr('대기 (게임 없음)', 'Idle (no game)'), lastReadMs: 0 }],
    'sensors.recorded.get': () => ['cpu.usage.total', 'gpu.nv.0.temp'], 'sensors.history': () => Array.from({ length: 240 }, (_, i) => [now - (240 - i) * 15000, i > 120 && i < 132 ? null : 40 + 20 * Math.sin(i / 14) + 8 * Math.sin(i / 3)]),
    'audit.recent': () => [['pairing', 'DEVICE_APPROVED', 'Galaxy Tab S6 Lite'], ['sync', 'PROFILE_ACK', 'r7'], ['profile', 'PROFILE_APPLIED', tr('r7 Studio 적용', 'r7 applied from Studio')], ['network', 'SESSION_OPEN', '192.168.0.31'], ['backup', 'BACKUP_CREATED', 'auto 2.1 MiB'], ['alert', 'GPU_TEMP_HIGH', 'gpu.nv.0.temp 84°C 10s', 'warn']]
      .map(([category, code, details, severity], i) => ({ ts: new Date(now - i * 420000).toISOString(), category, code, details, severity: severity || 'info' })),
    'apps.list': () => [['Visual Studio Code', 'C:\\Program Files\\Microsoft VS Code\\Code.exe'], ['Google Chrome', 'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe'], ['Discord', 'Discord.Discord'], ['Steam', 'C:\\Program Files (x86)\\Steam\\steam.exe'], ['OBS Studio', 'C:\\Program Files\\obs-studio\\bin\\64bit\\obs64.exe'], ['Spotify', 'SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify']]
      .map(([name, launchTarget]) => ({ name, launchTarget, launchType: launchTarget.includes('!') || !launchTarget.includes('\\') ? 'aumid' : 'path', installed: true })),
    'assets.list': () => [], 'assets.usage': () => [], 'helper.status': () => ({ installed: false, running: false }),
    'automation.log': () => [{ utc: new Date(now - 60000).toISOString(), ruleName: tr('게임 실행 시 게이밍 페이지', 'Switch to gaming page on game launch'), event: 'process.started eldenring', decision: 'MATCHED', detail: tr('→ 페이지 gaming', '→ page gaming') }, { utc: new Date(now - 30000).toISOString(), ruleName: tr('게임 실행 시 게이밍 페이지', 'Switch to gaming page on game launch'), event: 'process.started eldenring', decision: 'SKIPPED_COOLDOWN', detail: '' }],
    'pairing.pending': () => [], 'pairing.start': () => ({ qr: 'traydeck://pair?v=1&h=192.168.0.24&p=43728&fp=PREVIEW', expiresAt: new Date(Date.now() + 120000).toISOString(), addresses: ['192.168.0.24'], port: 43728, fingerprint: 'SHA256:9F:2C:…:41 (preview)', shortCode: '482 913' }),
    'devices.list': () => [{ deviceId: 'd1', name: 'Galaxy Tab S6 Lite', model: 'SM-P610', online: true, pairedAt: '2026-11-20T10:00:00Z', lastSeen: new Date().toISOString(), lastAddress: '192.168.0.31' }, { deviceId: 'd2', name: 'Pixel 7', model: 'GVU6C', online: false, pairedAt: '2026-11-21T10:00:00Z', lastSeen: '2026-11-26T21:13:00Z', lastAddress: '192.168.0.40' }],
    'network.diagnostics': () => ({ port: 43728, addresses: ['192.168.0.24'], mdns: tr('광고 중 (_traydeck._tcp)', 'Advertising (_traydeck._tcp)'), sessions: 1 }), 'wol.adapters': () => [{ id: 'eth0', name: 'Realtek PCIe 2.5GbE', mac: 'D8:BB:C1:..', type: 'Ethernet', iPv4: '192.168.0.24' }], 'settings.get': p => ({ 'network.port': 43728, 'automation.manualGraceSec': 30, 'history.rawHours': 24, 'history.aggDays': 30 }[p.key] ?? null),
    'storage.usage': () => ({ dataRoot: status.dataRoot, db: 5.2e6, assets: 182e6, backups: 41e6, logs: 3.3e6, telemetryRows: 86400 }), 'backup.list': () => [{ backupId: 'b1', createdAt: new Date(now - 3600e3).toISOString(), kind: 'auto', bytes: 2.1e6, ok: true }, { backupId: 'b2', createdAt: new Date(now - 86400e3).toISOString(), kind: 'manual', bytes: 2.0e6, ok: true }],
    'logs.tail': () => ['{"t":"2026-11-28T09:00:01Z","level":"Information","msg":"engine started"}', '{"t":"2026-11-28T09:00:02Z","level":"Warning","msg":"LHM provider unavailable"}'], 'ledger.recent': () => [], 'autostart.get': () => true, 'profile.list': () => [{ profileId: 'default', name: profile.name, active: true, activeRevision: 7 }, { profileId: 'gaming', name: tr('게이밍 조작대', 'Gaming deck'), active: false, activeRevision: 3 }],
    // v1.5.0 surfaces (preview values only — the real engine fetches the manifest and verifies hashes)
    'update.check': () => ({ ok: true, current: '1.4.0', latest: '1.5.0', available: true, releaseUrl: 'https://github.com/traydev0328/tray-control-deck/releases', releaseNotesUrl: 'https://github.com/traydev0328/tray-control-deck/releases', manifestUrl: 'https://tray-control-deck.pages.dev/api/version', checkedAt: new Date().toISOString(), currentLabel: '1.4.0',
      target: { id: 'windows', edition: 'ko', appName: 'TRAY Control Deck Engine + Studio', platform: 'Windows', updateMode: 'in_place', version: '1.5.0', fileName: 'TRAY_Control_Deck_Setup.exe', size: 66110000, sha256: 'fa60552bd6366dcabb4a59c4b8c465ba5dacfac6388a4e32f7907ced5bc44708', downloadUrl: 'https://github.com/' },
      otherEdition: { id: 'windows-en', edition: 'en', appName: 'TRAY Control Deck Engine + Studio (EN)', platform: 'Windows', updateMode: 'in_place', version: '1.5.0', fileName: 'TRAY_Control_Deck_Setup_EN.exe', size: 66110000, sha256: 'a1b2c3d4e5f60718293a4b5c6d7e8f90a1b2c3d4e5f60718293a4b5c6d7e8f90', downloadUrl: 'https://github.com/' } }),
    'update.cache': () => [{ platform: 'Windows', edition: 'ko', version: '1.5.0', fileName: 'TRAY_Control_Deck_Setup.exe', size: 66110000, exists: true, at: new Date().toISOString() }, { platform: 'Android', edition: 'ko', version: '1.5.0', fileName: 'TRAY_Control_Deck_Tablet.apk', size: 3340000, exists: true, at: new Date().toISOString() }, { platform: 'Android', edition: 'ko', version: '1.5.0', fileName: 'TRAY_Control_Deck_Phone.apk', size: 3340000, exists: true, at: new Date().toISOString() }],
    'integrations.status': () => ({ obs: { enabled: true, connected: true, streaming: false, recording: true, micMuted: false, scene: tr('게임 화면', 'Game screen'), micInput: 'Mic/Aux', recordSec: 128, error: null }, discord: { enabled: true, connected: true, muted: false, deafened: false, user: 'tray', error: null }, media: { appId: 'Spotify', title: tr('야간 비행', 'Night Flight'), artist: 'TRAY', album: '', status: 'Playing' } }),
    'theme.audioStatus': () => ({ live: true, themeAudio: true, throttleMs: 33 }), 'theme.audioWatch': () => true,
    // v2.1.1 self build (preview values: nothing is compiled or installed by the mock)
    'selfbuild.status': () => ({ stage: 'ready', percent: 100, error: null, running: false, nativeVersion: '2.1.0',
      sourceZip: 'C:\\Users\\tray\\AppData\\Local\\TRAY Control Deck\\downloads\\tray-control-deck-source.zip',
      projectRoot: 'C:\\Users\\tray\\AppData\\Local\\TRAY Control Deck\\selfbuild\\src\\tray-control-deck-main',
      swapScript: 'C:\\Users\\tray\\AppData\\Local\\Temp\\TRAYControlDeck-selfupdate.cmd', restartPending: true,
      artifacts: [{ name: 'TRAY_Control_Deck_Tablet.apk', bytes: 3640000 }, { name: 'TRAY_Control_Deck_Phone.apk', bytes: 3641000 }],
      tools: { dotnet: { present: true, version: '10.0.404', path: 'C:\\Program Files\\dotnet\\dotnet.exe' }, java: { present: true, version: '17.0.11', path: 'C:\\Program Files\\Eclipse Adoptium\\jdk-17\\bin\\java.exe' },
        androidSdk: { present: false, version: null, path: null, detail: 'ANDROID_HOME not set' }, gradleWrapper: true, canBuildWindows: true, canBuildAndroid: false, missing: ['android-sdk'] },
      last: null }),
    'selfbuild.probe': () => ({ ok: true, tools: { dotnet: { present: true, version: '10.0.404' }, java: { present: true, version: '17.0.11' }, androidSdk: { present: false }, gradleWrapper: true, missing: ['android-sdk'] } }),
    'selfbuild.tools': () => ({ ok: true, installed: [], errors: [], tools: { dotnet: { present: true, version: '10.0.404' }, java: { present: true, version: '17.0.11' }, androidSdk: { present: true, version: 'android-35' }, gradleWrapper: true, missing: [] } }),
    'selfbuild.run': () => ({ ok: true, stage: 'ready', seconds: 182.4, restartPending: true, offeredDevices: 1 }),
    'selfbuild.cancel': () => true, 'selfbuild.restart': () => ({ ok: true, script: 'preview.cmd', exiting: true }), 'selfbuild.apkPublish': () => ({ ok: true, published: [] }),
    'bundle.status': () => ({ nativeVersion: '2.1.0', activeVersion: '2.1.0', previousVersion: '2.0.0', attempts: 0, healthy: true, files: 89, minNativeVersion: '2.0.0', root: status.dataRoot, installed: [{ version: '2.1.0', bytes: 862514, active: true }, { version: '2.0.0', bytes: 793384, active: false }] }),
    'bundle.check': () => ({ ok: true, native: '2.1.0', version: '2.1.0', available: false, requiresNativeUpdate: false, fileName: 'tray-deck-web-bundle-2.1.0.zip', size: 862514, state: {} }),
    'bundle.apply': () => ({ ok: true, version: '2.1.0' }), 'bundle.rollback': () => ({ ok: true }), 'settings.set': () => true,
  };
  const handlers = new Set();
  const reply = m => setTimeout(() => handlers.forEach(fn => fn({ data: m })), 5);
  window.chrome = { webview: {
    addEventListener: (_, fn) => handlers.add(fn),
    postMessage: ({ id, op, args }) => {
      try {
        let r;
        if (op === 'init') r = { studioVersion: '1.1.0', protocol: 1, defaultPort: 43728, startPage: window.__START__ || 'home', connected: true, catalog: { actions, themes, themeIds: themes.map(t => t.themeId), tileKinds: [], controls: [] } };
        else if (op === 'engine.connect') r = true;
        else if (op === 'engine') { const f = engine[args.method]; r = f ? f(args.params || {}) : null; }
        else if (op === 'profile.validate') r = [];
        else if (op === 'qr') r = 'data:image/svg+xml,' + encodeURIComponent(qrSvg());
        else r = null;
        reply({ id, ok: true, result: r });
      } catch (e) { reply({ id, ok: false, error: String(e) }); }
    },
  } };
  window.__mockEmit = (event, body) => reply({ event, body });
  // decorative stand-in pattern (not a scannable code) for layout screenshots
  function qrSvg() { let s = '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 29 29" shape-rendering="crispEdges"><rect width="29" height="29" fill="#fff"/>'; let x = 7; for (let i = 0; i < 29; i++) for (let j = 0; j < 29; j++) { x = (x * 1103515245 + 12345) & 0x7fffffff; const f = (i < 8 && j < 8) || (i < 8 && j > 20) || (i > 20 && j < 8); const fin = f && !((i % 21 > 0 && i % 21 < 6 && j % 21 > 0 && j % 21 < 6) && !(i % 21 > 1 && i % 21 < 5 && j % 21 > 1 && j % 21 < 5)); if ((f ? fin : (x >> 8) & 1)) s += `<rect x="${j}" y="${i}" width="1" height="1" fill="#0a0e1a"/>`; } return s + '</svg>'; }
})();
