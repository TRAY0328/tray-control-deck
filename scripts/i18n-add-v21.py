#!/usr/bin/env python3
"""v2.1.0 catalogue patch: every new surface's strings in four languages (kept in the repo for review)."""
import json, os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
K = {}
def add(key, ko, en, ja, zh):
    K[key] = {'ko': ko, 'en': en, 'ja': ja, 'zh-CN': zh}

add('deck.v21.add', '추가', 'Add', '追加', '添加')
add('deck.v21.refresh', '새로 고침', 'Refresh', '更新', '刷新')
add('deck.v21.loading', '불러오는 중…', 'Loading…', '読み込み中…', '加载中…')
add('deck.v21.failed', '실패했습니다', 'Failed', '失敗しました', '操作失败')
add('deck.v21.needsApp', '이 기능은 앱 v2.1 이상에서 동작합니다', 'This needs app v2.1 or newer', 'この機能はアプリ v2.1 以降で動作します', '此功能需要 v2.1 以上的应用')
add('deck.v21.needsPc', 'PC 엔진을 v2.1로 업데이트해 주세요', 'Update the PC engine to v2.1', 'PC エンジンを v2.1 に更新してください', '请把电脑引擎更新到 v2.1')

# ── voice ──
add('deck.v21.voice.title', '음성 명령', 'Voice commands', '音声コマンド', '语音指令')
add('deck.v21.voice.hint', '등록한 문장을 말하면 연결된 버튼·매크로가 바로 실행됩니다. 마이크는 이 기기에서만 쓰이고 녹음은 저장되지 않습니다.',
    'Say a registered phrase and its button or macro runs. The microphone is used on this device only and no audio is stored.',
    '登録したフレーズを話すと、割り当てたボタンやマクロがすぐ実行されます。マイクはこの端末のみで、録音は保存しません。',
    '说出登记的短语，就会立即执行对应的按钮或宏。麦克风只在本机使用，不保存录音。')
add('deck.v21.voice.tapToTalk', '마이크를 눌러 말하세요', 'Tap the microphone and speak', 'マイクを押して話してください', '按下麦克风后说话')
add('deck.v21.voice.listening', '듣는 중…', 'Listening…', '聞き取り中…', '正在聆听…')
add('deck.v21.voice.hold', '길게 눌러 말하기', 'Hold to talk', '長押しで話す', '按住说话')
add('deck.v21.voice.push', '푸시투톡', 'Push to talk', 'プッシュトゥトーク', '按住说话')
add('deck.v21.voice.continuous', '연속 듣기', 'Continuous', '連続認識', '连续聆听')
add('deck.v21.voice.listenOnce', '한 번 듣기', 'Listen once', '1回だけ聞く', '只听一次')
add('deck.v21.voice.test', '테스트', 'Test', 'テスト', '测试')
add('deck.v21.voice.sample', '음소거', 'Mute', 'ミュート', '静音')
add('deck.v21.voice.phrasePh', '예: 녹화 시작', 'e.g. start recording', '例: 録画開始', '例：开始录制')
add('deck.v21.voice.targetPh', '실행할 버튼·동작 ID', 'Button or action id', '実行するボタン・動作 ID', '要执行的按钮或动作 ID')
add('deck.v21.voice.needPhrase', '문장을 입력해 주세요', 'Enter a phrase', 'フレーズを入力してください', '请输入短语')
add('deck.v21.voice.added', '문장을 추가했습니다', 'Phrase added', 'フレーズを追加しました', '已添加短语')
add('deck.v21.voice.empty', '등록된 문장이 없습니다', 'No phrases yet', '登録されたフレーズがありません', '还没有登记的短语')
add('deck.v21.voice.notLinked', '연결 없음', 'Not linked', '未割り当て', '未绑定')
add('deck.v21.voice.local', '이 기기', 'This device', 'この端末', '本机')
add('deck.v21.voice.synced', '동기화됨', 'Synced', '同期済み', '已同步')
add('deck.v21.voice.native', '기기 음성 인식', 'On-device recognition', '端末の音声認識', '本机语音识别')
add('deck.v21.voice.web', '웹 음성 인식', 'Browser recognition', 'ブラウザ音声認識', '浏览器语音识别')
add('deck.v21.voice.noEngine', '이 기기에서 음성 인식을 쓸 수 없습니다', 'Speech recognition is not available here', 'この端末では音声認識を使えません', '本机无法使用语音识别')
add('deck.v21.voice.perm', '마이크 권한이 필요합니다', 'Microphone permission is required', 'マイクの権限が必要です', '需要麦克风权限')
add('deck.v21.voice.noMatch', '일치하는 명령이 없습니다', 'No matching command', '一致するコマンドがありません', '没有匹配的指令')
add('deck.v21.voice.ran', '{label} 실행했습니다', 'Ran {label}', '{label} を実行しました', '已执行 {label}')

# ── air mouse ──
add('deck.v21.air.title', '에어마우스 · 레이저', 'Air mouse & laser', 'エアマウス・レーザー', '空中鼠标与激光')
add('deck.v21.air.off', '꺼짐', 'Off', 'オフ', '关闭')
add('deck.v21.air.padTip', '끌어서 이동 · 탭하면 클릭', 'Drag to move, tap to click', 'ドラッグで移動、タップでクリック', '拖动移动，轻点单击')
add('deck.v21.air.sens', '감도', 'Sensitivity', '感度', '灵敏度')
add('deck.v21.air.dead', '손떨림 무시', 'Dead zone', '手ぶれ無視', '防抖')
add('deck.v21.air.gyro', '자이로 켜기', 'Start gyro', 'ジャイロ開始', '开启陀螺仪')
add('deck.v21.air.gyroStop', '자이로 끄기', 'Stop gyro', 'ジャイロ停止', '关闭陀螺仪')
add('deck.v21.air.gyroOn', '자이로로 마우스를 옮깁니다', 'Moving the pointer with the gyroscope', 'ジャイロでポインタを動かします', '用陀螺仪移动指针')
add('deck.v21.air.center', '영점 리셋', 'Centre', '中心に戻す', '归零')
add('deck.v21.air.centered', '영점을 맞췄습니다', 'Centred', '中心に戻しました', '已归零')
add('deck.v21.air.laser', '레이저', 'Laser', 'レーザー', '激光')
add('deck.v21.air.laserOn', '레이저 포인터를 켰습니다', 'Laser pointer on', 'レーザーポインターをオン', '激光笔已开启')
add('deck.v21.air.laserOff', '레이저 포인터를 껐습니다', 'Laser pointer off', 'レーザーポインターをオフ', '激光笔已关闭')
add('deck.v21.air.left', '왼쪽 클릭', 'Left click', '左クリック', '左键')
add('deck.v21.air.right', '오른쪽 클릭', 'Right click', '右クリック', '右键')
add('deck.v21.air.moving', '이동 중 · {n}회', 'Moving · {n}', '移動中 · {n}回', '移动中 · {n} 次')
add('deck.v21.air.nativeHint', '기기 센서로 PC 포인터를 움직입니다. 레이저는 PC 화면 위에 표시됩니다.',
    'The device sensors move the PC pointer; the laser appears on the PC screen.',
    '端末センサーで PC のポインタを動かします。レーザーは PC 画面に表示されます。',
    '用设备传感器移动电脑指针，激光显示在电脑屏幕上。')
add('deck.v21.air.webHint', '이 앱 버전에서는 기기 센서를 읽지 못해 패드 드래그로 조작합니다. 앱을 업데이트하면 자이로를 쓸 수 있습니다.',
    'This app version cannot read the sensors, so the pad is used. Update the app to use the gyroscope.',
    'このアプリ版ではセンサーを読めないためパッド操作になります。更新するとジャイロが使えます。',
    '此应用版本无法读取传感器，只能用触摸板操作。更新后可用陀螺仪。')

# ── files ──
add('deck.v21.files.title', '파일 탐색기 · PC 제어', 'Files & PC control', 'ファイル・PC 制御', '文件与电脑控制')
add('deck.v21.files.up', '위로', 'Up', '上へ', '上一级')
add('deck.v21.files.empty', '빈 폴더입니다', 'This folder is empty', '空のフォルダーです', '文件夹为空')
add('deck.v21.files.count', '항목 {n}개', '{n} items', '{n} 件', '共 {n} 项')
add('deck.v21.files.lock', 'PC 잠금', 'Lock PC', 'PC ロック', '锁定电脑')
add('deck.v21.files.lockTitle', 'PC를 잠글까요?', 'Lock the PC?', 'PC をロックしますか？', '要锁定电脑吗？')
add('deck.v21.files.lockBody', 'PC 화면이 즉시 잠기고 이 태블릿은 계속 연결된 상태로 남습니다.',
    'The PC locks immediately; this tablet stays connected.',
    'PC 画面がすぐロックされ、このタブレットは接続したままです。', '电脑会立即锁定，平板保持连接。')
add('deck.v21.files.locked', 'PC를 잠갔습니다', 'The PC is locked', 'PC をロックしました', '已锁定电脑')
add('deck.v21.files.open', 'PC에서 열기', 'Open on PC', 'PC で開く', '在电脑上打开')
add('deck.v21.files.save', '폰으로 저장', 'Save to phone', '端末に保存', '保存到手机')
add('deck.v21.files.openBody', '{size} · 이 파일을 PC에서 열까요? "폰으로 저장"을 누르면 이 기기 다운로드 폴더에 저장합니다.',
    '{size} · Open this file on the PC? Choose "Save to phone" to copy it into this device\'s Downloads.',
    '{size} · このファイルを PC で開きますか？「端末に保存」でこの端末のダウンロードに保存します。',
    '{size} · 要在电脑上打开此文件吗？选择“保存到手机”可保存到本机下载目录。')
add('deck.v21.files.opened', '{name}을(를) PC에서 열었습니다', 'Opened {name} on the PC', '{name} を PC で開きました', '已在电脑上打开 {name}')
add('deck.v21.files.saved', '{name}을(를) 저장했습니다', 'Saved {name}', '{name} を保存しました', '已保存 {name}')
add('deck.v21.files.saving', '저장 중 {percent}%', 'Saving {percent}%', '保存中 {percent}%', '保存中 {percent}%')
add('deck.v21.files.tooBig', '파일이 너무 큽니다 (24MB까지 폰으로 저장)', 'The file is too large (24 MB limit)', 'ファイルが大きすぎます（24MBまで）', '文件过大（上限 24MB）')
add('deck.v21.files.unavailable', '이 PC에서는 파일 탐색을 쓸 수 없습니다. PC 엔진을 업데이트해 주세요.',
    'File browsing is not available on this PC. Update the PC engine.',
    'この PC ではファイル閲覧を使えません。PC エンジンを更新してください。', '这台电脑无法浏览文件，请更新电脑引擎。')

# ── marketplace ──
add('deck.v21.mk.title', '덱 프리셋 마켓', 'Deck marketplace', 'デッキマーケット', '面板市场')
add('deck.v21.mk.searchPh', '프리셋 검색', 'Search presets', 'プリセット検索', '搜索预设')
add('deck.v21.mk.share', '내 덱 공유', 'Share my deck', 'マイデッキを共有', '分享我的面板')
add('deck.v21.mk.merge', '내 덱에 병합', 'Merge into my deck', '自分のデッキに統合', '合并到我的面板')
add('deck.v21.mk.overwrite', '덮어쓰기', 'Overwrite', '上書き', '覆盖')
add('deck.v21.mk.export', '공유 코드 만들기', 'Create share code', '共有コードを作成', '生成分享码')
add('deck.v21.mk.codePh', '공유 코드를 붙여 넣으세요', 'Paste a share code', '共有コードを貼り付け', '粘贴分享码')
add('deck.v21.mk.importCode', '코드로 가져오기', 'Import from code', 'コードから取り込む', '从代码导入')
add('deck.v21.mk.scan', 'QR을 스캔해 다른 기기에서 불러올 수 있습니다', 'Scan the QR on another device', '別の端末で QR をスキャンして読み込めます', '在另一台设备扫码导入')
add('deck.v21.mk.copied', '공유 코드를 복사했습니다 ({n}자)', 'Share code copied ({n} chars)', '共有コードをコピーしました（{n}文字）', '已复制分享码（{n} 字）')
add('deck.v21.mk.apply', '적용', 'Apply', '適用', '应用')
add('deck.v21.mk.applyBody', '{pages}페이지 · 버튼 {tiles}개를 {mode}합니다.', 'Apply {pages} pages and {tiles} buttons ({mode}).', '{pages}ページ・ボタン {tiles}個を{mode}します。', '将 {pages} 页、{tiles} 个按钮{mode}。')
add('deck.v21.mk.applied', '{name} 적용 완료 — {pages}페이지', '{name} applied — {pages} pages', '{name} を適用しました — {pages}ページ', '已应用 {name} — {pages} 页')
add('deck.v21.mk.importBody', '{pages}페이지 · 버튼 {tiles}개를 이 덱에 추가합니다.', 'Adds {pages} pages and {tiles} buttons to this deck.', '{pages}ページ・ボタン {tiles}個をこのデッキに追加します。', '将 {pages} 页、{tiles} 个按钮加入此面板。')
add('deck.v21.mk.empty', '결과가 없습니다', 'No results', '結果がありません', '没有结果')
add('deck.v21.mk.pages', '페이지', 'pages', 'ページ', '页')
add('deck.v21.mk.tiles', '버튼', 'buttons', 'ボタン', '按钮')
add('deck.v21.mk.cat.all', '전체', 'All', 'すべて', '全部')
add('deck.v21.mk.cat.game', '게임', 'Game', 'ゲーム', '游戏')
add('deck.v21.mk.cat.stream', '방송', 'Stream', '配信', '直播')
add('deck.v21.mk.cat.video', '영상 편집', 'Video', '動画編集', '视频剪辑')
add('deck.v21.mk.cat.coding', '코딩', 'Coding', 'コーディング', '编程')
add('deck.v21.mk.cat.present', '발표', 'Present', 'プレゼン', '演示')
add('deck.v21.mk.cat.study', '공부', 'Study', '勉強', '学习')
add('deck.v21.mk.cat.music', '음악', 'Music', '音楽', '音乐')
add('deck.v21.mk.cat.home', '스마트홈', 'Home', 'スマートホーム', '智能家居')

# ── standby ──
add('deck.v21.sb.title', '스탠바이 대시보드', 'Standby dashboard', 'スタンバイ', '待机仪表盘')
add('deck.v21.sb.start', '시작', 'Start', '開始', '开始')
add('deck.v21.sb.pause', '일시정지', 'Pause', '一時停止', '暂停')
add('deck.v21.sb.reset', '초기화', 'Reset', 'リセット', '重置')
add('deck.v21.sb.skip', '건너뛰기', 'Skip', 'スキップ', '跳过')
add('deck.v21.sb.focus', '집중', 'Focus', '集中', '专注')
add('deck.v21.sb.break', '휴식', 'Break', '休憩', '休息')
add('deck.v21.sb.round', '{n}/{total} 라운드', 'Round {n}/{total}', '{n}/{total} ラウンド', '第 {n}/{total} 轮')
add('deck.v21.sb.focusDone', '집중 시간이 끝났습니다 — 잠깐 쉬세요', 'Focus finished — take a break', '集中時間が終わりました — 休憩しましょう', '专注结束 — 休息一下')
add('deck.v21.sb.breakDone', '휴식이 끝났습니다 — 다시 집중!', 'Break over — back to focus!', '休憩終わり — 集中に戻ります！', '休息结束 — 继续专注！')
add('deck.v21.sb.pc', 'PC 상태', 'PC status', 'PC 状態', '电脑状态')
add('deck.v21.sb.style', '시계 스타일', 'Clock style', '時計スタイル', '时钟样式')
add('deck.v21.sb.flip', '플립', 'Flip', 'フリップ', '翻页')
add('deck.v21.sb.modern', '모던', 'Modern', 'モダン', '现代')
add('deck.v21.sb.minimal', '미니멀', 'Minimal', 'ミニマル', '极简')
add('deck.v21.sb.focusMin', '집중(분)', 'Focus (min)', '集中(分)', '专注（分钟）')
add('deck.v21.sb.breakMin', '휴식(분)', 'Break (min)', '休憩(分)', '休息（分钟）')
add('deck.v21.sb.shift', '번인 방지 이동(px)', 'Pixel shift (px)', '焼き付き防止(px)', '防烧屏位移（px）')
add('deck.v21.sb.dim', '어둡게', 'Dim', '暗さ', '变暗')
add('deck.v21.sb.settings', '스탠바이 설정', 'Standby settings', 'スタンバイ設定', '待机设置')

# ── cooldowns ──
add('deck.v21.cd.title', '스킬 쿨다운', 'Skill cooldowns', 'スキルクールダウン', '技能冷却')
add('deck.v21.cd.hint', '버튼을 누르면 바로 카운트다운이 시작됩니다. 다시 누르면 취소합니다. 끝나기 5초 전에 진동과 소리로 알려 줍니다.',
    'Tap a button to start its countdown, tap again to cancel. It pulses and beeps five seconds before the end.',
    'ボタンを押すとカウントダウンが始まります。もう一度押すと取り消します。終了5秒前に振動と音で知らせます。',
    '点按按钮即开始倒计时，再按即取消。结束前 5 秒会振动并提示。')
add('deck.v21.cd.local', 'PC 없이 이 기기에서만 도는 타이머입니다.', 'These timers run on this device without the PC.', 'PC なしでこの端末だけで動くタイマーです。', '这些计时器只在本机运行，不需要电脑。')
add('deck.v21.cd.namePh', '쿨타임 이름', 'Cooldown name', 'クールダウン名', '冷却名称')
add('deck.v21.cd.secPh', '초', 'sec', '秒', '秒')
add('deck.v21.cd.custom', '내 쿨타임', 'My cooldown', 'マイクールダウン', '我的冷却')
add('deck.v21.cd.done', '{name} 준비 완료', '{name} ready', '{name} 準備完了', '{name} 已就绪')
add('deck.v21.cd.clear', '모두 초기화', 'Reset all', 'すべてリセット', '全部重置')
add('deck.v21.cd.builtin.flash', '점멸', 'Flash', 'フラッシュ', '闪现')
add('deck.v21.cd.builtin.teleport', '순간이동', 'Teleport', 'テレポート', '传送')
add('deck.v21.cd.builtin.ignite', '점화', 'Ignite', 'イグナイト', '引燃')
add('deck.v21.cd.builtin.heal', '회복', 'Heal', 'ヒール', '治疗')
add('deck.v21.cd.builtin.ult', '궁극기', 'Ultimate', 'アルティメット', '终极技能')
add('deck.v21.cd.builtin.grenade', '수류탄', 'Grenade', 'グレネード', '手雷')

# ── OBS ──
add('deck.v21.obs.title', 'OBS 컨트롤 센터', 'OBS control centre', 'OBS コントロール', 'OBS 控制中心')
add('deck.v21.obs.connecting', '연결 확인 중', 'Checking connection', '接続確認中', '正在检查连接')
add('deck.v21.obs.live', '방송 중', 'Live', '配信中', '直播中')
add('deck.v21.obs.ready', '연결됨', 'Connected', '接続済み', '已连接')
add('deck.v21.obs.off', '연결 안 됨', 'Not connected', '未接続', '未连接')
add('deck.v21.obs.stream', '방송', 'Stream', '配信', '直播')
add('deck.v21.obs.record', '녹화', 'Record', '録画', '录制')
add('deck.v21.obs.pauseRec', '녹화 일시정지', 'Pause recording', '録画一時停止', '暂停录制')
add('deck.v21.obs.drop', '드롭 {p}%', 'Drop {p}%', 'ドロップ {p}%', '丢帧 {p}%')
add('deck.v21.obs.kbps', '{k} kbps', '{k} Kbps', '{k} kbps 転送', '{k} kbps 码率')
add('deck.v21.obs.config', 'OBS 설정', 'OBS settings', 'OBS 設定', 'OBS 设置')
add('deck.v21.obs.host', '주소', 'Host', 'ホスト', '地址')
add('deck.v21.obs.port', '포트', 'Port', 'ポート', '端口')
add('deck.v21.obs.pass', '비밀번호', 'Password', 'パスワード', '密码')
add('deck.v21.obs.cfgHint', 'OBS 28 이상의 도구 → WebSocket 서버 설정에서 서버를 켜고, 같은 PC에서 127.0.0.1:4455로 연결합니다.',
    'In OBS 28+ open Tools › WebSocket Server Settings, enable the server, and connect to 127.0.0.1:4455 on the same PC.',
    'OBS 28 以上のツール → WebSocket サーバー設定で有効にし、同じ PC から 127.0.0.1:4455 に接続します。',
    '在 OBS 28+ 的“工具 › WebSocket 服务器设置”中启用，并在同一台电脑连接 127.0.0.1:4455。')
add('deck.v21.obs.saved', 'OBS 설정을 저장했습니다', 'OBS settings saved', 'OBS 設定を保存しました', '已保存 OBS 设置')
add('deck.v21.obs.offline', 'OBS에 연결되어 있지 않습니다. 아래 화면은 동작을 확인하는 데모이고, 실제 제어는 OBS WebSocket을 켜야 합니다.',
    'OBS is not connected. This is a demo view; enable OBS WebSocket for real control.',
    'OBS に接続されていません。以下は動作確認用のデモです。実際の制御には OBS WebSocket を有効にしてください。',
    '未连接 OBS。以下为演示界面，实际控制需启用 OBS WebSocket。')
add('deck.v21.obs.demo', '데모 데이터입니다', 'Demo data', 'デモデータです', '演示数据')
add('deck.v21.obs.mute', '음소거', 'Mute', 'ミュート', '静音')
add('deck.v21.obs.unmute', '해제', 'Unmute', '解除', '取消静音')
add('deck.v21.obs.show', '표시', 'Show', '表示', '显示')
add('deck.v21.obs.hide', '숨기기', 'Hide', '非表示', '隐藏')

# ── grid editor ──
add('deck.v21.grid.title', '버튼 크기·배치 편집', 'Button size & layout', 'ボタンサイズ・配置', '按钮大小与布局')
add('deck.v21.grid.needEdit', '편집 모드에서만 배치를 바꿀 수 있습니다. 편집 모드로 들어갈까요?',
    'Layout can only change in edit mode. Enter edit mode?',
    '配置は編集モードでのみ変更できます。編集モードに入りますか？', '只能在编辑模式调整布局。进入编辑模式吗？')
add('deck.v21.grid.size', '크기', 'Size', 'サイズ', '大小')
add('deck.v21.grid.none', '선택 없음', 'Nothing selected', '未選択', '未选择')
add('deck.v21.grid.pickFirst', '먼저 버튼을 선택하세요', 'Select a button first', '先にボタンを選んでください', '请先选择按钮')
add('deck.v21.grid.blocked', '그 자리에는 들어가지 않습니다', 'It does not fit there', 'その場所には入りません', '该位置放不下')
add('deck.v21.grid.resized', '{c}×{r}로 바꿨습니다', 'Resized to {c}×{r}', '{c}×{r} に変更しました', '已改为 {c}×{r}')
add('deck.v21.grid.hint', '버튼을 끌어 옮기고, 아래 크기 버튼으로 1×1·2×1·1×2·2×2를 고르세요. 겹치면 가까운 빈 칸으로 자동 이동합니다.',
    'Drag a button to move it, then pick 1×1, 2×1, 1×2 or 2×2 below. A collision moves it to the nearest free cell.',
    'ボタンをドラッグして移動し、下のサイズで 1×1・2×1・1×2・2×2 を選びます。重なると近い空きマスへ移動します。',
    '拖动按钮移动，用下方尺寸选择 1×1、2×1、1×2、2×2。重叠时会自动移到最近的空位。')

# ── triggers ──
add('deck.v21.trig.title', '충전·배터리 자동 규칙', 'Power & device rules', '充電・バッテリー自動化', '充电与设备自动化')
add('deck.v21.trig.hint', '충전기를 꽂으면 스탠바이 시계를 켜는 식으로 이 기기의 상태에 반응합니다. PC가 꺼져 있어도 동작합니다.',
    "React to this device's state — for example open the standby clock when the charger is connected. Works while the PC is off.",
    '充電器を挿すとスタンバイ時計を開くなど、この端末の状態に反応します。PC の電源が切れていても動きます。',
    '根据本机状态自动执行，例如插上充电器就打开待机时钟。电脑关机时也能工作。')
add('deck.v21.trig.empty', '규칙이 없습니다', 'No rules', 'ルールがありません', '还没有规则')
add('deck.v21.trig.defaultName', '충전 시 스탠바이', 'Standby on charge', '充電でスタンバイ', '充电时待机')
add('deck.v21.trig.fired', '{name} 규칙을 실행했습니다', 'Ran rule {name}', 'ルール {name} を実行しました', '已执行规则 {name}')
add('deck.v21.trig.ev.charge.connected', '충전기 연결', 'Charger connected', '充電器接続', '连接充电器')
add('deck.v21.trig.ev.charge.disconnected', '충전기 분리', 'Charger removed', '充電器を取り外し', '拔下充电器')
add('deck.v21.trig.ev.battery.below', '배터리 이하', 'Battery below', 'バッテリー以下', '电量低于')
add('deck.v21.trig.ev.battery.above', '배터리 이상', 'Battery above', 'バッテリー以上', '电量高于')
add('deck.v21.trig.ev.screen.on', '화면 켜짐', 'Screen on', '画面オン', '屏幕点亮')
add('deck.v21.trig.ev.screen.off', '화면 꺼짐', 'Screen off', '画面オフ', '屏幕熄灭')
add('deck.v21.trig.act.standby.enter', '스탠바이 켜기', 'Enter standby', 'スタンバイ開始', '开启待机')
add('deck.v21.trig.act.standby.exit', '스탠바이 끄기', 'Leave standby', 'スタンバイ終了', '关闭待机')
add('deck.v21.trig.act.page.open', '페이지 열기', 'Open page', 'ページを開く', '打开页面')
add('deck.v21.trig.act.lowpower.on', '저전력 모드', 'Low-power mode', '低電力モード', '低功耗模式')
add('deck.v21.trig.act.lowpower.off', '저전력 해제', 'Leave low-power', '低電力解除', '关闭低功耗')
add('deck.v21.trig.act.cooldown.start', '쿨다운 시작', 'Start cooldown', 'クールダウン開始', '开始冷却')
add('deck.v21.trig.act.voice.toggle', '음성 명령 토글', 'Toggle voice', '音声コマンド切替', '切换语音')

langs = ['ko', 'en', 'ja', 'zh-CN']
cat = {l: json.load(open(os.path.join(ROOT, 'i18n', l + '.json'), encoding='utf-8')) for l in langs}
for key, row in K.items():
    if key in cat['ko']:
        continue  # never reword an existing key silently
    for l in langs:
        cat[l][key] = row[l]
for l in langs:
    with open(os.path.join(ROOT, 'i18n', l + '.json'), 'w', encoding='utf-8') as f:
        json.dump(dict(sorted(cat[l].items())), f, ensure_ascii=False, indent=2)
        f.write('\n')
print('added', len(K), 'keys; catalogue now', len(cat['ko']))
