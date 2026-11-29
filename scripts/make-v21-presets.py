#!/usr/bin/env python3
"""Builds the five new v2.1.0 official deck presets and folds them into presets/catalog.json.

Each preset is a complete, validator-clean deck (5×3 grid, no overlapping tiles, every binding points at an action in
the same profile). Names/descriptions are carried in four languages, like the v1.6.0 presets.
"""
import json, os, copy

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
PRESETS = os.path.join(ROOT, 'presets')

def A(aid, typ, name, args=None, risk='low', confirm=False, countdown=0):
    return {"actionId": aid, "type": typ, "name": name, "args": args or {}, "enabled": True,
            "riskClass": risk, "confirm": confirm, "countdownSec": countdown}

def T(tid, kind, r, c, label, act=None, rs=1, cs=1, icon=None, accent=None, haptic=None, extra=None, gesture='tap'):
    t = {"tileId": tid, "kind": kind, "row": r, "col": c, "rowSpan": rs, "colSpan": cs,
         "label": label, "iconRef": icon, "style": ({"accent": accent} if accent else {}),
         "bindings": ({gesture: {"actionId": act}} if act else {}), "debounceMs": 250}
    if haptic: t["haptic"] = haptic
    if extra: t.update(extra)
    return t

def page(pid, name, order, theme, tiles, cols=5, rows=3):
    return {"pageId": pid, "name": name, "order": order, "themeId": theme,
            "grid": {"columns": cols, "rows": rows}, "tiles": tiles}

def profile(pid, name, settings, ambient, pages, actions, macros=None):
    return {"schemaVersion": 1, "profileId": pid, "revision": 0, "name": name, "homePageId": pages[0]["pageId"],
            "loopPages": False, "settings": settings, "ambient": ambient, "pages": pages, "actions": actions,
            "macros": macros or [], "rules": [], "alerts": [], "themes": []}

def st(anim='standard', perf='auto', motion=False):
    return {"animationLevel": anim, "showStatusBar": True, "autoHideStatusBar": False, "showRtt": True,
            "longPressMs": 500, "doubleTapMs": 280, "haptics": True, "reduceMotion": motion,
            "performance": perf, "audioReactive": "pc", "mpRiskThreshold": 2}

def amb(enabled=True, mode='clock', theme='futuristic', timeout=600):
    return {"enabled": enabled, "timeoutSec": timeout, "mode": mode, "themeId": theme}

def dash(r, c, rs, cs, items, label=''):
    return T('zz-dash', 'dashboard', r, c, label, rs=rs, cs=cs, icon='activity',
             extra={"dashboard": {"windowSec": 60, "countUp": True, "items": items}})

def cooldown_tile(tid, r, c, label, cd_id, rs=1, cs=1, icon='bolt', accent='#ffd166'):
    return T(tid, 'cooldown', r, c, label, rs=rs, cs=cs, icon=icon, accent=accent,
             extra={"cooldown": {"id": cd_id, "name": label, "seconds": 300, "icon": icon, "accent": accent,
                                 "group": "custom", "warnSec": 5, "sound": True}})

PRESETS_NEW = {}

# ── 1. 영상 편집 ────────────────────────────────────────────────────────────────────────────────────────────────
ve_pages = [page('main', 'EDIT', 0, 'midnight-glass', [
    T('ve-prev', 'action', 0, 0, '재생', 've-play', rs=2, cs=2, icon='play', accent='#5b8cff', haptic={"pattern": "light", "intensity": 0.8}),
    T('ve-cut', 'action', 0, 2, '컷', 've-cut', icon='scissors', accent='#ff7a45'),
    T('ve-undo', 'action', 0, 3, '실행 취소', 've-undo', icon='undo'),
    T('ve-redo', 'action', 0, 4, '다시 실행', 've-redo', icon='redo'),
    T('ve-mark', 'action', 1, 2, '마커', 've-mark', icon='flag', accent='#f5b23c'),
    T('ve-split', 'action', 1, 3, '분할', 've-split', icon='cut'),
    T('ve-save', 'action', 1, 4, '저장', 've-save', icon='save', accent='#37d58a'),
    T('ve-scrub', 'slider', 2, 0, '타임라인', rs=1, cs=3, icon='clock',
      extra={"control": {"target": "audio.master", "min": 0, "max": 100, "step": 1}}),
    T('ve-shot', 'action', 2, 3, '캡처', 've-shot', icon='camera'),
    T('ve-folder', 'action', 2, 4, '프로젝트', 've-folder', icon='folder'),
])]
ve_actions = [
    A('ve-play', 'media.toggle', 'Play / pause'),
    A('ve-cut', 'keyboard.hotkey', 'Cut (Ctrl+X)', {"keys": ["CTRL", "X"]}),
    A('ve-undo', 'keyboard.hotkey', 'Undo', {"keys": ["CTRL", "Z"]}),
    A('ve-redo', 'keyboard.hotkey', 'Redo', {"keys": ["CTRL", "SHIFT", "Z"]}),
    A('ve-mark', 'keyboard.hotkey', 'Marker (M)', {"keys": ["M"]}),
    A('ve-split', 'keyboard.hotkey', 'Split (Ctrl+K)', {"keys": ["CTRL", "K"]}),
    A('ve-save', 'keyboard.hotkey', 'Save', {"keys": ["CTRL", "S"]}),
    A('ve-shot', 'system.screenshot', 'Screenshot'),
    A('ve-folder', 'folder.open', 'Project folder', {"path": ""}),
]
PRESETS_NEW['video-edit'] = {
    "id": "video-edit", "name": "VIDEO EDIT", "author": "TRAY", "category": "video",
    "names": {"ko": "영상 편집", "en": "VIDEO EDIT", "ja": "動画編集", "zh-CN": "视频剪辑"},
    "description": "Scrub, cut, split, markers, undo and export keys for a Premiere/DaVinci/Final Cut session.",
    "descriptions": {"ko": "프리미어·다빈치·파이널컷 편집 단축키와 타임라인, 캡처, 프로젝트 폴더를 한 화면에 모았습니다.",
                     "ja": "Premiere・DaVinci・Final Cut の編集ショートカットとタイムライン、キャプチャ、プロジェクトフォルダを1画面に。",
                     "zh-CN": "把 Premiere、达芬奇、Final Cut 的剪辑快捷键、时间线、截图与项目文件夹集中在一屏。"},
    "tags": ["editing", "premiere", "davinci", "shortcut"], "downloads": 0,
    "profile": profile('preset-video', 'VIDEO EDIT', st('light', 'eco'), amb(True, 'clock', 'midnight-glass', 900), ve_pages, ve_actions),
}

# ── 2. 발표 ────────────────────────────────────────────────────────────────────────────────────────────────────
pr_pages = [
    page('main', 'PRESENT', 0, 'mono-minimal', [
        T('pr-prev', 'action', 0, 0, '이전', 'pr-prev', rs=2, cs=2, icon='arrow-left', accent='#5b8cff', haptic={"pattern": "light", "intensity": 0.7}),
        T('pr-next', 'action', 0, 2, '다음', 'pr-next', rs=2, cs=2, icon='arrow-right', accent='#37d58a', haptic={"pattern": "light", "intensity": 0.7}),
        T('pr-start', 'action', 0, 4, '시작', 'pr-start', icon='play'),
        T('pr-laser', 'action', 1, 4, '레이저', 'pr-laser', icon='target', accent='#ff5a64'),
        T('pr-black', 'action', 2, 0, '검은 화면', 'pr-black', icon='monitor'),
        T('pr-white', 'action', 2, 1, '흰 화면', 'pr-white', icon='monitor'),
        T('pr-end', 'action', 2, 4, '발표 끝', 'pr-end', icon='stop', accent='#ff7a45'),
        T('pr-note', 'note', 2, 2, '메모', rs=1, cs=2, icon='note',
          extra={"widget": {"text": "# 이번 슬라이드\n- 핵심 한 문장\n- 다음: 데모", "align": "left"}}),
    ]),
    page('timer', 'TIMER', 1, 'zen-garden', [
        T('pr-timer', 'timer', 0, 0, '발표 타이머', rs=3, cs=3, icon='clock',
          extra={"widget": {"timerMode": "countdown", "durationSec": 600}}),
        T('pr-prev2', 'action', 0, 3, '이전', 'pr-prev', rs=1, cs=2, icon='arrow-left'),
        T('pr-next2', 'action', 1, 3, '다음', 'pr-next', rs=1, cs=2, icon='arrow-right', accent='#37d58a'),
        T('pr-home', 'action', 2, 3, '홈', 'pr-home', rs=1, cs=2, icon='home'),
    ]),
]
pr_actions = [
    A('pr-prev', 'keyboard.hotkey', 'Previous slide', {"keys": ["LEFT"]}),
    A('pr-next', 'keyboard.hotkey', 'Next slide', {"keys": ["RIGHT"]}),
    A('pr-start', 'keyboard.hotkey', 'Start slideshow', {"keys": ["F5"]}),
    A('pr-end', 'keyboard.hotkey', 'End slideshow', {"keys": ["ESC"]}),
    A('pr-black', 'keyboard.hotkey', 'Black screen', {"keys": ["B"]}),
    A('pr-white', 'keyboard.hotkey', 'White screen', {"keys": ["W"]}),
    A('pr-laser', 'mouse.click', 'Laser click', {"button": "left"}),
    A('pr-home', 'deck.page', 'Home', {"pageId": "main"}),
]
PRESETS_NEW['presentation'] = {
    "id": "presentation", "name": "PRESENTATION", "author": "TRAY", "category": "present",
    "names": {"ko": "발표 리모트", "en": "PRESENTATION", "ja": "プレゼンリモート", "zh-CN": "演示遥控"},
    "description": "Slide keys, black/white screens, laser click and a 10-minute talk timer.",
    "descriptions": {"ko": "슬라이드 이동·검은/흰 화면·레이저 클릭과 10분 발표 타이머. 에어마우스의 레이저 포인터와 함께 쓰세요.",
                     "ja": "スライド移動・黒/白画面・レーザークリックと10分タイマー。エアマウスのレーザーポインターと併用できます。",
                     "zh-CN": "翻页、黑屏/白屏、激光点击与10分钟计时器，配合空中鼠标的激光笔使用。"},
    "tags": ["presentation", "slides", "timer", "laser"], "downloads": 0,
    "profile": profile('preset-present', 'PRESENTATION', st('standard', 'auto'), amb(True, 'clock', 'mono-minimal', 300), pr_pages, pr_actions),
}

# ── 3. 공부·집중 ──────────────────────────────────────────────────────────────────────────────────────────────
sf_pages = [page('main', 'FOCUS', 0, 'zen-garden', [
    T('sf-pomo', 'timer', 0, 0, '포모도로', rs=2, cs=3, icon='clock',
      extra={"widget": {"timerMode": "pomodoro", "workMin": 25, "breakMin": 5, "longBreakMin": 20, "rounds": 4}}),
    T('sf-standby', 'action', 0, 3, '스탠바이', 'sf-standby', rs=2, cs=2, icon='moon', accent='#b26bff'),
    T('sf-mute', 'action', 2, 0, '음소거', 'sf-mute', icon='mute', accent='#ff5a64'),
    T('sf-quiet', 'action', 2, 1, '집중 모드', 'sf-quiet', icon='moon'),
    T('sf-note', 'note', 2, 2, '오늘 목표', rs=1, cs=3, icon='note',
      extra={"widget": {"text": "# 오늘\n- 수학 2단원\n- 영어 단어 30\n- 파이썬 1챕터", "align": "left"}}),
])]
sf_actions = [
    A('sf-standby', 'deck.ambient', 'Standby clock'),
    A('sf-mute', 'audio.master.mute', 'Mute', {"mode": "toggle"}),
    A('sf-quiet', 'audio.master.set', 'Focus volume', {"value": 25}),
]
PRESETS_NEW['study-focus'] = {
    "id": "study-focus", "name": "STUDY FOCUS", "author": "TRAY", "category": "study",
    "names": {"ko": "공부 집중", "en": "STUDY FOCUS", "ja": "勉強フォーカス", "zh-CN": "学习专注"},
    "description": "Pomodoro, desk standby clock, quiet volume and a daily goal note.",
    "descriptions": {"ko": "포모도로 타이머, 스탠바이 시계, 조용한 볼륨과 오늘의 목표 메모로 책상 공부를 관리합니다.",
                     "ja": "ポモドーロタイマー、スタンバイ時計、静かな音量、今日の目標メモで机の勉強を管理します。",
                     "zh-CN": "番茄钟、桌面待机时钟、安静音量与今日目标便签，管理书桌学习。"},
    "tags": ["study", "pomodoro", "focus", "timer"], "downloads": 0,
    "profile": profile('preset-study', 'STUDY FOCUS', st('light', 'eco'), amb(True, 'clock', 'zen-garden', 300), sf_pages, sf_actions),
}

# ── 4. 음악 제작 ──────────────────────────────────────────────────────────────────────────────────────────────
mu_pages = [page('main', 'STUDIO', 0, 'vapor-waves', [
    T('mu-rec', 'action', 0, 0, '녹음', 'mu-rec', rs=2, cs=2, icon='record', accent='#ff5a64', haptic={"pattern": "warning", "intensity": 1}),
    T('mu-play', 'action', 0, 2, '재생', 'mu-play', icon='play', accent='#37d58a'),
    T('mu-stop', 'action', 0, 3, '정지', 'mu-stop', icon='stop'),
    T('mu-metro', 'action', 0, 4, '메트로놈', 'mu-metro', icon='clock'),
    T('mu-undo', 'action', 1, 2, '실행 취소', 'mu-undo', icon='undo'),
    T('mu-save', 'action', 1, 3, '저장', 'mu-save', icon='save'),
    T('mu-count', 'action', 1, 4, '카운트인', 'mu-count', icon='timer'),
    T('mu-vol', 'slider', 2, 0, '마스터', rs=1, cs=3, icon='volume',
      extra={"control": {"target": "audio.master", "min": 0, "max": 100, "step": 1}}),
    T('mu-mute', 'action', 2, 3, '음소거', 'mu-mute', icon='mute', accent='#ff5a64'),
    T('mu-note', 'note', 2, 4, '아이디어', icon='note',
      extra={"widget": {"text": "# hook\n- 4마디\n- 92 BPM", "align": "left"}}),
])]
mu_actions = [
    A('mu-rec', 'keyboard.hotkey', 'Record (R)', {"keys": ["R"]}),
    A('mu-play', 'keyboard.hotkey', 'Play (Space)', {"keys": ["SPACE"]}),
    A('mu-stop', 'keyboard.hotkey', 'Stop', {"keys": ["SPACE"]}),
    A('mu-metro', 'keyboard.hotkey', 'Metronome (C)', {"keys": ["C"]}),
    A('mu-undo', 'keyboard.hotkey', 'Undo', {"keys": ["CTRL", "Z"]}),
    A('mu-save', 'keyboard.hotkey', 'Save', {"keys": ["CTRL", "S"]}),
    A('mu-count', 'keyboard.hotkey', 'Count-in', {"keys": ["SHIFT", "R"]}),
    A('mu-mute', 'audio.master.mute', 'Mute', {"mode": "toggle"}),
]
PRESETS_NEW['music-studio'] = {
    "id": "music-studio", "name": "MUSIC STUDIO", "author": "TRAY", "category": "music",
    "names": {"ko": "음악 제작", "en": "MUSIC STUDIO", "ja": "音楽制作", "zh-CN": "音乐制作"},
    "description": "Record, play, metronome, count-in and master fader for a DAW session.",
    "descriptions": {"ko": "DAW 녹음·재생·메트로놈·카운트인과 마스터 페이더를 태블릿에 배치합니다.",
                     "ja": "DAW の録音・再生・メトロノーム・カウントインとマスターフェーダーをタブレットに配置します。",
                     "zh-CN": "把 DAW 的录音、播放、节拍器、预备拍与主推子放到平板上。"},
    "tags": ["music", "daw", "record", "studio"], "downloads": 0,
    "profile": profile('preset-music', 'MUSIC STUDIO', st('standard', 'auto'), amb(True, 'media', 'vapor-waves', 600), mu_pages, mu_actions),
}

# ── 5. 스마트홈 ──────────────────────────────────────────────────────────────────────────────────────────────
sh_pages = [page('main', 'HOME', 0, 'aurora', [
    T('sh-living', 'action', 0, 0, '거실', 'sh-living', rs=1, cs=2, icon='home', accent='#5b8cff'),
    T('sh-room', 'action', 0, 2, '방', 'sh-room', rs=1, cs=2, icon='moon'),
    T('sh-alloff', 'action', 0, 4, '전체 끄기', 'sh-alloff', icon='power', accent='#ff5a64', haptic={"pattern": "warning", "intensity": 1}),
    T('sh-temp', 'sensor', 1, 0, '실내 온도', rs=1, cs=2, icon='thermometer',
      extra={"sensor": {"sensorIds": ["cpu.temp.package"], "display": "gauge", "min": 0, "max": 100}}),
    T('sh-pc', 'action', 1, 2, 'PC 켜기', 'sh-pc', rs=1, cs=2, icon='power', accent='#37d58a'),
    T('sh-gn', 'action', 1, 4, '굿나잇', 'sh-gn', icon='moon'),
    T('sh-dash', 'dashboard', 2, 0, '', rs=1, cs=3, icon='activity',
      extra={"dashboard": {"windowSec": 60, "countUp": True, "items": [
          {"sensorId": "cpu.usage.total", "label": "CPU", "unit": "%", "style": "line", "min": 0, "max": 100},
          {"sensorId": "mem.load", "label": "RAM", "unit": "%", "style": "bar", "min": 0, "max": 100}]}}),
    T('sh-music', 'action', 2, 3, '음악', 'sh-music', rs=1, cs=2, icon='music'),
])]
sh_actions = [
    A('sh-living', 'smarthome.ha', 'Living room lights', {"service": "light.turn_on", "entity": "light.living_room"}),
    A('sh-room', 'smarthome.ha', 'Bedroom lights', {"service": "light.turn_on", "entity": "light.bedroom"}),
    A('sh-alloff', 'smarthome.ha', 'All lights off', {"service": "light.turn_off", "entity": "all"}),
    A('sh-pc', 'pc.wake', 'Wake PC'),
    A('sh-gn', 'system.goodnight', 'Goodnight', {"shutdownMin": 0}),
    A('sh-music', 'media.play', 'Play music'),
]
PRESETS_NEW['smart-home'] = {
    "id": "smart-home", "name": "SMART HOME", "author": "TRAY", "category": "home",
    "names": {"ko": "스마트홈", "en": "SMART HOME", "ja": "スマートホーム", "zh-CN": "智能家居"},
    "description": "Room lights, all-off, PC wake, goodnight and a live PC gauge.",
    "descriptions": {"ko": "거실·방 조명, 전체 끄기, PC 켜기, 굿나잇과 PC 계기판. Home Assistant 서비스는 Studio에서 주소를 지정합니다.",
                     "ja": "リビング・寝室の照明、全消灯、PC 起動、おやすみと PC 計器。Home Assistant は Studio でアドレスを設定します。",
                     "zh-CN": "客厅/卧室灯、全关、唤醒电脑、晚安与电脑仪表。Home Assistant 地址在 Studio 中设置。"},
    "tags": ["smarthome", "lights", "goodnight"], "downloads": 0,
    "profile": profile('preset-home', 'SMART HOME', st('standard', 'auto'), amb(True, 'clock', 'aurora', 600), sh_pages, sh_actions),
}

# Each file keeps the same envelope shape the v1.6.0 presets use: {"presets": [ … ]}.
for pid, preset in PRESETS_NEW.items():
    with open(os.path.join(PRESETS, pid + '.json'), 'w', encoding='utf-8') as f:
        json.dump({"presets": [preset]}, f, ensure_ascii=False, indent=2)
        f.write('\n')

catalog_path = os.path.join(PRESETS, 'catalog.json')
catalog = json.load(open(catalog_path, encoding='utf-8'))
have = {p['id'] for p in catalog['presets']}
for pid, preset in PRESETS_NEW.items():
    if pid not in have:
        catalog['presets'].append(preset)
catalog['updatedAt'] = '2026-11-29'
with open(catalog_path, 'w', encoding='utf-8') as f:
    json.dump(catalog, f, ensure_ascii=False, indent=2)
    f.write('\n')
print('presets:', [p['id'] for p in catalog['presets']])
