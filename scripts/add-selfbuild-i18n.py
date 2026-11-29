#!/usr/bin/env python3
"""Adds the v2.1.1 self-build / APK-update strings to the four language files (idempotent).

Run from the repo root:  python3 /tmp/add_selfbuild_i18n.py
"""
import json
import os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
I18N = os.path.join(ROOT, 'i18n')

KEYS = {
    'studio.selfbuild.title': {
        'ko': 'PC 소스 자동 빌드',
        'en': 'Build this PC from source',
        'ja': 'ソースからこのPCをビルド',
        'zh-CN': '用源码构建本机应用',
    },
    'studio.selfbuild.sub': {
        'ko': '이 PC가 자기 소스 ZIP을 받아 .NET으로 직접 컴파일하고, 지금 실행 중인 앱을 새 빌드로 교체한 뒤 다시 시작합니다. 화면·테마만 바뀔 때는 위의 OTA 번들이 더 빠릅니다.',
        'en': 'This PC downloads its own source ZIP, compiles it with the local .NET SDK, swaps the running app for the new build and restarts. When only the UI or themes change, the OTA bundle above is faster.',
        'ja': 'このPCが自分のソースZIPを取得し、ローカルの .NET SDK でコンパイルして、実行中のアプリを新しいビルドに差し替えて再起動します。画面やテーマだけの変更なら上のOTAバンドルの方が速いです。',
        'zh-CN': '本机会下载自己的源码 ZIP，用本机 .NET SDK 编译，然后替换正在运行的应用并重新启动。只改界面或主题时，上面的 OTA 包更快。',
    },
    'studio.selfbuild.stageLabel': {
        'ko': '진행 상태', 'en': 'Stage', 'ja': '進行状況', 'zh-CN': '进度',
    },
    'studio.selfbuild.source': {
        'ko': '소스 위치', 'en': 'Source', 'ja': 'ソースの場所', 'zh-CN': '源码位置',
    },
    'studio.selfbuild.artifacts': {
        'ko': '빌드 결과', 'en': 'Artifacts', 'ja': 'ビルド結果', 'zh-CN': '构建产物',
    },
    'studio.selfbuild.probe': {
        'ko': '도구 확인', 'en': 'Check tools', 'ja': 'ツールを確認', 'zh-CN': '检查工具',
    },
    'studio.selfbuild.probed': {
        'ko': '도구 상태를 확인했습니다', 'en': 'Tool check finished', 'ja': 'ツールの状態を確認しました', 'zh-CN': '已检查工具状态',
    },
    'studio.selfbuild.installTools': {
        'ko': '빠진 도구 자동 설치', 'en': 'Install missing tools', 'ja': '不足ツールを自動インストール', 'zh-CN': '自动安装缺少的工具',
    },
    'studio.selfbuild.installToolsTitle': {
        'ko': '빌드 도구 설치', 'en': 'Install build tools', 'ja': 'ビルドツールのインストール', 'zh-CN': '安装构建工具',
    },
    'studio.selfbuild.installHint': {
        'ko': '.NET SDK는 winget으로, Android SDK는 command-line tools와 필수 패키지(platform-tools, platforms;android-35, build-tools;35.0.0)로 설치합니다. 관리자 권한(UAC) 확인 창이 한 번 뜰 수 있고, 라이선스는 sdkmanager에서 자동으로 동의합니다.',
        'en': 'The .NET SDK is installed with winget and the Android SDK with the command-line tools plus the required packages (platform-tools, platforms;android-35, build-tools;35.0.0). Windows may ask for administrator approval (UAC) once, and sdkmanager accepts the licences for you.',
        'ja': '.NET SDK は winget、Android SDK は command-line tools と必須パッケージ（platform-tools、platforms;android-35、build-tools;35.0.0）で導入します。管理者権限（UAC）の確認が一度表示される場合があり、ライセンスは sdkmanager が自動で同意します。',
        'zh-CN': '.NET SDK 使用 winget 安装，Android SDK 使用 command-line tools 及必需组件（platform-tools、platforms;android-35、build-tools;35.0.0）。Windows 可能会弹出一次管理员(UAC)确认，许可证由 sdkmanager 自动接受。',
    },
    'studio.selfbuild.installing': {
        'ko': '도구를 설치하는 중입니다…', 'en': 'Installing the tools…', 'ja': 'ツールをインストールしています…', 'zh-CN': '正在安装工具…',
    },
    'studio.selfbuild.toolsInstalled': {
        'ko': '빌드 도구 준비가 끝났습니다', 'en': 'Build tools are ready', 'ja': 'ビルドツールの準備ができました', 'zh-CN': '构建工具已就绪',
    },
    'studio.selfbuild.tool.dotnet': {
        'ko': '.NET SDK', 'en': '.NET SDK', 'ja': '.NET SDK', 'zh-CN': '.NET SDK',
    },
    'studio.selfbuild.tool.java': {
        'ko': 'JDK 17', 'en': 'JDK 17', 'ja': 'JDK 17', 'zh-CN': 'JDK 17',
    },
    'studio.selfbuild.tool.androidSdk': {
        'ko': 'Android SDK', 'en': 'Android SDK', 'ja': 'Android SDK', 'zh-CN': 'Android SDK',
    },
    'studio.selfbuild.present': {
        'ko': '있음', 'en': 'ready', 'ja': 'あり', 'zh-CN': '已安装',
    },
    'studio.selfbuild.missing': {
        'ko': '없음', 'en': 'missing', 'ja': 'なし', 'zh-CN': '缺少',
    },
    'studio.selfbuild.gradleAfterSource': {
        'ko': 'gradle 래퍼는 소스를 받은 뒤에 확인합니다.', 'en': 'The gradle wrapper is checked after the source is downloaded.',
        'ja': 'gradle ラッパーはソース取得後に確認します。', 'zh-CN': 'gradle wrapper 会在下载源码后检查。',
    },
    'studio.selfbuild.withApk': {
        'ko': 'Android APK도 함께 빌드', 'en': 'Build the Android APKs too', 'ja': 'Android APK も一緒にビルド', 'zh-CN': '同时构建 Android APK',
    },
    'studio.selfbuild.start': {
        'ko': '소스 받아 자동 빌드·재시작', 'en': 'Download source, build and restart', 'ja': 'ソース取得・ビルド・再起動', 'zh-CN': '下载源码并构建、重启',
    },
    'studio.selfbuild.startTitle': {
        'ko': 'PC에서 직접 빌드', 'en': 'Build on this PC', 'ja': 'このPCでビルド', 'zh-CN': '在本机构建',
    },
    'studio.selfbuild.startBody': {
        'ko': 'GitHub의 최신 소스를 받아 이 PC에서 컴파일합니다. 몇 분 걸릴 수 있고, 끝나면 앱을 교체하고 다시 시작할지 묻습니다. 빌드 도구가 없으면 먼저 설치가 필요합니다.',
        'en': 'Downloads the latest source from GitHub and compiles it here. It can take a few minutes; at the end you are asked whether to swap the app and restart. Missing build tools have to be installed first.',
        'ja': 'GitHub の最新ソースを取得してこのPCでコンパイルします。数分かかることがあり、終了後にアプリを差し替えて再起動するか確認します。ビルドツールがない場合は先にインストールが必要です。',
        'zh-CN': '从 GitHub 获取最新源码并在本机编译。可能需要几分钟，完成后会询问是否替换应用并重启。缺少构建工具时需先安装。',
    },
    'studio.selfbuild.cancel': {
        'ko': '빌드 취소', 'en': 'Cancel the build', 'ja': 'ビルドを中止', 'zh-CN': '取消构建',
    },
    'studio.selfbuild.cancelling': {
        'ko': '취소하는 중입니다…', 'en': 'Cancelling…', 'ja': '中止しています…', 'zh-CN': '正在取消…',
    },
    'studio.selfbuild.done': {
        'ko': '빌드가 끝났습니다 ({seconds}초)', 'en': 'Build finished ({seconds}s)', 'ja': 'ビルドが完了しました（{seconds}秒）', 'zh-CN': '构建完成（{seconds}秒）',
    },
    'studio.selfbuild.failed': {
        'ko': '실패: {error}', 'en': 'Failed: {error}', 'ja': '失敗: {error}', 'zh-CN': '失败：{error}',
    },
    'studio.selfbuild.apkOnly': {
        'ko': 'APK만 빌드', 'en': 'Build the APKs only', 'ja': 'APK だけビルド', 'zh-CN': '仅构建 APK',
    },
    'studio.selfbuild.apkDone': {
        'ko': 'APK를 빌드했고 연결된 기기 {devices}대에 업데이트를 알렸습니다', 'en': 'APKs built and {devices} connected device(s) notified',
        'ja': 'APK をビルドし、接続中の端末 {devices} 台に通知しました', 'zh-CN': '已构建 APK 并通知 {devices} 台已连接设备',
    },
    'studio.selfbuild.restartNow': {
        'ko': '지금 교체하고 재시작', 'en': 'Swap and restart now', 'ja': '今すぐ差し替えて再起動', 'zh-CN': '立即替换并重启',
    },
    'studio.selfbuild.restartTitle': {
        'ko': '새 빌드로 다시 시작', 'en': 'Restart with the new build', 'ja': '新しいビルドで再起動', 'zh-CN': '用新构建重启',
    },
    'studio.selfbuild.restartBody': {
        'ko': 'Studio가 닫히고 새 빌드로 다시 열립니다. 저장하지 않은 편집은 조작대 초안으로 이미 저장되어 있습니다. 지금 다시 시작할까요?',
        'en': 'Studio closes and reopens with the new build. Unsaved edits are already kept as the deck draft. Restart now?',
        'ja': 'Studio を閉じて新しいビルドで開き直します。未保存の編集はデッキの下書きとして保存済みです。今すぐ再起動しますか？',
        'zh-CN': 'Studio 会关闭并以新构建重新打开。未保存的编辑已经存为面板草稿。现在重启吗？',
    },
    'studio.selfbuild.signatureNote': {
        'ko': 'APK 설치는 안드로이드가 한 번 확인 창을 띄웁니다(OS 정책이며 앱이 없앨 수 없습니다). 기존 앱과 같은 서명 키로 서명된 APK여야 덮어 설치됩니다.',
        'en': 'Android always shows one confirmation dialog for an APK install — that is OS policy and no app can skip it. The APK must be signed with the same key as the installed app to replace it.',
        'ja': 'APK のインストール時には Android が必ず確認ダイアログを一度表示します（OS の仕様で、アプリ側では省略できません）。既存アプリと同じ署名キーで署名された APK のみ上書きインストールできます。',
        'zh-CN': '安装 APK 时 Android 必定会显示一次确认对话框（这是系统策略，应用无法跳过）。只有与已安装应用使用相同签名密钥的 APK 才能覆盖安装。',
    },
    'studio.selfbuild.logTitle': {
        'ko': '빌드 로그', 'en': 'Build log', 'ja': 'ビルドログ', 'zh-CN': '构建日志',
    },
    'studio.selfbuild.stage.idle': {
        'ko': '대기', 'en': 'Idle', 'ja': '待機', 'zh-CN': '空闲',
    },
    'studio.selfbuild.stage.source': {
        'ko': '소스 내려받는 중', 'en': 'Downloading the source', 'ja': 'ソースを取得中', 'zh-CN': '正在下载源码',
    },
    'studio.selfbuild.stage.extract': {
        'ko': '압축 푸는 중', 'en': 'Unpacking', 'ja': '展開中', 'zh-CN': '正在解压',
    },
    'studio.selfbuild.stage.probe': {
        'ko': '도구 확인 중', 'en': 'Checking the tools', 'ja': 'ツールを確認中', 'zh-CN': '正在检查工具',
    },
    'studio.selfbuild.stage.publish': {
        'ko': '컴파일하는 중', 'en': 'Compiling', 'ja': 'コンパイル中', 'zh-CN': '正在编译',
    },
    'studio.selfbuild.stage.apk': {
        'ko': 'APK 빌드 중', 'en': 'Building the APKs', 'ja': 'APK をビルド中', 'zh-CN': '正在构建 APK',
    },
    'studio.selfbuild.stage.script': {
        'ko': '교체 스크립트 준비', 'en': 'Preparing the swap script', 'ja': '差し替えスクリプトを準備', 'zh-CN': '正在准备替换脚本',
    },
    'studio.selfbuild.stage.ready': {
        'ko': '빌드 완료', 'en': 'Build ready', 'ja': 'ビルド完了', 'zh-CN': '构建完成',
    },
    'studio.selfbuild.stage.failed': {
        'ko': '실패', 'en': 'Failed', 'ja': '失敗', 'zh-CN': '失败',
    },
    'studio.selfbuild.stage.cancelled': {
        'ko': '취소됨', 'en': 'Cancelled', 'ja': '中止', 'zh-CN': '已取消',
    },
    'studio.selfbuild.stage.tool-missing': {
        'ko': '도구가 없습니다', 'en': 'A tool is missing', 'ja': 'ツールがありません', 'zh-CN': '缺少工具',
    },
    'studio.selfbuild.log.start': {
        'ko': '빌드를 시작합니다 ({mode})', 'en': 'Build started ({mode})', 'ja': 'ビルドを開始します（{mode}）', 'zh-CN': '开始构建（{mode}）',
    },
    'studio.selfbuild.log.source-url': {
        'ko': '소스 주소: {url}', 'en': 'Source: {url}', 'ja': 'ソース: {url}', 'zh-CN': '源码地址：{url}',
    },
    'studio.selfbuild.log.source-done': {
        'ko': '소스를 받았습니다: {path}', 'en': 'Source downloaded: {path}', 'ja': 'ソースを取得しました: {path}', 'zh-CN': '已下载源码：{path}',
    },
    'studio.selfbuild.log.extracted': {
        'ko': '{files}개 파일({bytes} B)의 압축을 풀었습니다', 'en': 'Unpacked {files} files ({bytes} B)', 'ja': '{files} 個のファイル（{bytes} B）を展開しました', 'zh-CN': '已解压 {files} 个文件（{bytes} B）',
    },
    'studio.selfbuild.log.probe': {
        'ko': '도구 확인: {message}', 'en': 'Tools: {message}', 'ja': 'ツール: {message}', 'zh-CN': '工具：{message}',
    },
    'studio.selfbuild.log.tool-install': {
        'ko': '{message}', 'en': '{message}', 'ja': '{message}', 'zh-CN': '{message}',
    },
    'studio.selfbuild.log.tool-failed': {
        'ko': '도구 설치 실패: {message}', 'en': 'Tool install failed: {message}', 'ja': 'ツールのインストール失敗: {message}', 'zh-CN': '工具安装失败：{message}',
    },
    'studio.selfbuild.log.tool-missing': {
        'ko': '필요한 도구가 없습니다: {message}', 'en': 'Missing tools: {message}', 'ja': '必要なツールがありません: {message}', 'zh-CN': '缺少工具：{message}',
    },
    'studio.selfbuild.log.publish-start': {
        'ko': '{project} 컴파일을 시작합니다', 'en': 'Compiling {project}', 'ja': '{project} をコンパイルします', 'zh-CN': '正在编译 {project}',
    },
    'studio.selfbuild.log.publish-done': {
        'ko': '{project} 컴파일 완료', 'en': '{project} compiled', 'ja': '{project} のコンパイル完了', 'zh-CN': '{project} 编译完成',
    },
    'studio.selfbuild.log.apk-start': {
        'ko': '{variant} APK를 빌드합니다', 'en': 'Building the {variant} APK', 'ja': '{variant} APK をビルドします', 'zh-CN': '正在构建 {variant} APK',
    },
    'studio.selfbuild.log.apk-done': {
        'ko': 'APK 완성: {path}', 'en': 'APK ready: {path}', 'ja': 'APK 完成: {path}', 'zh-CN': 'APK 完成：{path}',
    },
    'studio.selfbuild.log.apk-failed': {
        'ko': 'APK 빌드 실패: {message}', 'en': 'APK build failed: {message}', 'ja': 'APK ビルド失敗: {message}', 'zh-CN': 'APK 构建失败：{message}',
    },
    'studio.selfbuild.log.script': {
        'ko': '교체 스크립트를 만들었습니다: {path}', 'en': 'Swap script written: {path}', 'ja': '差し替えスクリプトを作成しました: {path}', 'zh-CN': '已生成替换脚本：{path}',
    },
    'studio.selfbuild.log.done': {
        'ko': '빌드가 끝났습니다', 'en': 'Build finished', 'ja': 'ビルドが完了しました', 'zh-CN': '构建完成',
    },
    'studio.selfbuild.log.error': {
        'ko': '오류: {message}', 'en': 'Error: {message}', 'ja': 'エラー: {message}', 'zh-CN': '错误：{message}',
    },
    'studio.selfbuild.log.cancelled': {
        'ko': '빌드를 취소했습니다', 'en': 'Build cancelled', 'ja': 'ビルドを中止しました', 'zh-CN': '已取消构建',
    },
    # Android: the in-app APK install that restarts the app
    'deck.update.needPermission': {
        'ko': '설치 권한이 필요합니다', 'en': 'Install permission needed', 'ja': 'インストール権限が必要です', 'zh-CN': '需要安装权限',
    },
    'deck.update.needPermissionBody': {
        'ko': '이 앱이 APK를 직접 설치하려면 안드로이드 설정에서 "출처를 알 수 없는 앱 설치"를 이 앱에 허용해야 합니다. 설정을 열어 허용한 뒤 다시 눌러 주세요.',
        'en': 'To install an APK itself, Android needs "Install unknown apps" allowed for this app. Open the setting, allow it, then try again.',
        'ja': 'このアプリが APK を直接インストールするには、Android の設定で「提供元不明のアプリをインストール」をこのアプリに許可する必要があります。設定を開いて許可してからもう一度押してください。',
        'zh-CN': '要让此应用直接安装 APK，需要在 Android 设置中允许本应用「安装未知应用」。打开设置并允许后重试。',
    },
    'deck.update.openSettings': {
        'ko': '설정 열기', 'en': 'Open the setting', 'ja': '設定を開く', 'zh-CN': '打开设置',
    },
    'deck.update.installing': {
        'ko': '설치하는 중…', 'en': 'Installing…', 'ja': 'インストール中…', 'zh-CN': '正在安装…',
    },
    'deck.update.installBody': {
        'ko': '확인 창에서 "설치"를 누르면 앱이 새 버전으로 다시 시작됩니다.',
        'en': 'Press "Install" in the dialog and the app reopens in the new version.',
        'ja': '確認ダイアログで「インストール」を押すと、アプリが新しいバージョンで再起動します。',
        'zh-CN': '在确认对话框中选择「安装」后，应用会以新版本重新启动。',
    },
}


def main():
    for lang in ('ko', 'en', 'ja', 'zh-CN'):
        path = os.path.join(I18N, lang + '.json')
        with open(path, encoding='utf-8') as f:
            data = json.load(f)
        added = 0
        for key, tr in KEYS.items():
            value = tr[lang]
            if data.get(key) != value:
                data[key] = value
                added += 1
        data = dict(sorted(data.items()))   # the catalogue is kept sorted by key
        with open(path, 'w', encoding='utf-8') as f:
            json.dump(data, f, ensure_ascii=False, indent=2)
            f.write('\n')
        print(f'{lang}: {len(data)} keys ({added} written)')


if __name__ == '__main__':
    main()
