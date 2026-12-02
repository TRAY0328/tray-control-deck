namespace TrayDeck.Core.Protocol;

public sealed record ErrorInfo(string Code, string MessageKo, string HintKo, bool Retryable)
{
    /// <summary>Message in the session language (ko is the source; en/ja/zh-CN fall back to en, then ko).</summary>
    public string Message(string lang) => ErrorCodes.Localized(Code, lang, MessageKo, hint: false);
    public string Hint(string lang) => ErrorCodes.Localized(Code, lang, HintKo, hint: true);
}

/// <summary>Spec §18.2 error codes with Korean user text, remedy and retry policy.</summary>
public static class ErrorCodes
{
    public const string AuthRequired = "AUTH_REQUIRED", PairingExpired = "PAIRING_EXPIRED", PairingReused = "PAIRING_REUSED",
        PairingInvalid = "PAIRING_INVALID", PairingDenied = "PAIRING_DENIED",
        DeviceRevoked = "DEVICE_REVOKED", HostKeyChanged = "HOST_KEY_CHANGED", NetworkUnreachable = "NETWORK_UNREACHABLE",
        DiscoveryBlocked = "DISCOVERY_BLOCKED", VersionMismatch = "VERSION_MISMATCH", InvalidMessage = "INVALID_MESSAGE",
        PayloadTooLarge = "PAYLOAD_TOO_LARGE", RateLimited = "RATE_LIMITED", RevisionStale = "REVISION_STALE",
        TileNotFound = "TILE_NOT_FOUND", ActionDisabled = "ACTION_DISABLED", CapabilityUnsupported = "CAPABILITY_UNSUPPORTED",
        PermissionRequired = "PERMISSION_REQUIRED", PermissionDenied = "PERMISSION_DENIED", SessionLocked = "SESSION_LOCKED", TargetNotFound = "TARGET_NOT_FOUND",
        FocusRejected = "FOCUS_REJECTED", UserCancelled = "USER_CANCELLED", ActionTimeout = "ACTION_TIMEOUT",
        UnknownOutcome = "UNKNOWN_OUTCOME", SensorUnavailable = "SENSOR_UNAVAILABLE", AssetHashMismatch = "ASSET_HASH_MISMATCH",
        DiskFull = "DISK_FULL", SyncFailed = "SYNC_FAILED", MediaDecoderUnsupported = "MEDIA_DECODER_UNSUPPORTED",
        WolUnconfirmed = "WOL_UNCONFIRMED", InstallPrerequisiteMissing = "INSTALL_PREREQUISITE_MISSING",
        RequestConflict = "REQUEST_CONFLICT", ConfirmationRequired = "CONFIRMATION_REQUIRED", RemotePaused = "REMOTE_PAUSED",
        ActionFailed = "ACTION_FAILED", Internal = "INTERNAL_ERROR",
        E2eeRequired = "E2EE_REQUIRED", E2eeFailed = "E2EE_FAILED", E2eeState = "E2EE_STATE", RemoteDisabled = "REMOTE_DISABLED";

    private static readonly Dictionary<string, ErrorInfo> Map = new()
    {
        [AuthRequired] = new(AuthRequired, "인증이 필요합니다.", "앱을 다시 연결하거나 QR로 다시 페어링해 주세요.", true),
        [PairingExpired] = new(PairingExpired, "QR 코드가 만료되었습니다.", "PC Studio에서 새 QR 코드를 만들어 다시 스캔해 주세요.", false),
        [PairingReused] = new(PairingReused, "이미 사용된 QR 코드입니다.", "PC Studio에서 새 QR 코드를 만들어 주세요.", false),
        [PairingInvalid] = new(PairingInvalid, "올바르지 않은 페어링 정보입니다.", "PC에 표시된 최신 QR 코드를 스캔해 주세요.", false),
        [PairingDenied] = new(PairingDenied, "PC에서 연결을 거절했습니다.", "PC에서 승인 버튼을 눌러 주세요.", false),
        [DeviceRevoked] = new(DeviceRevoked, "PC에서 이 기기의 연결이 해제되었습니다.", "다시 사용하려면 QR로 새로 페어링해 주세요.", false),
        [HostKeyChanged] = new(HostKeyChanged, "PC 보안 키가 저장된 값과 다릅니다.", "의도한 변경이 아니라면 연결하지 마세요. 재페어링이 필요합니다.", false),
        [NetworkUnreachable] = new(NetworkUnreachable, "PC에 연결할 수 없습니다.", "같은 Wi-Fi/LAN인지, PC 엔진이 실행 중인지, 방화벽이 개인 네트워크를 허용하는지 확인해 주세요.", true),
        [DiscoveryBlocked] = new(DiscoveryBlocked, "네트워크에서 PC를 찾지 못했습니다.", "공유기 AP 격리/게스트 Wi-Fi 여부를 확인하거나 수동 주소를 사용해 주세요.", true),
        [VersionMismatch] = new(VersionMismatch, "PC와 태블릿 앱의 버전이 호환되지 않습니다.", "두 프로그램을 최신 버전으로 업데이트해 주세요.", false),
        [InvalidMessage] = new(InvalidMessage, "잘못된 요청입니다.", "앱을 업데이트하거나 다시 연결해 주세요.", false),
        [PayloadTooLarge] = new(PayloadTooLarge, "요청 크기가 너무 큽니다.", "", false),
        [RateLimited] = new(RateLimited, "요청이 너무 많습니다.", "잠시 후 다시 시도해 주세요.", true),
        [RevisionStale] = new(RevisionStale, "PC에서 조작대가 변경되었습니다.", "최신 화면을 동기화한 뒤 다시 눌러 주세요.", false),
        [TileNotFound] = new(TileNotFound, "버튼을 찾을 수 없습니다.", "조작대를 다시 동기화해 주세요.", false),
        [ActionDisabled] = new(ActionDisabled, "비활성화된 동작입니다.", "PC Studio에서 동작을 검토하고 활성화해 주세요.", false),
        [CapabilityUnsupported] = new(CapabilityUnsupported, "이 PC/장치에서 지원하지 않는 기능입니다.", "진단 화면에서 지원 범위를 확인해 주세요.", false),
        [PermissionRequired] = new(PermissionRequired, "권한이 필요합니다.", "PC에서 필요한 권한을 허용해 주세요.", false),
        [PermissionDenied] = new(PermissionDenied, "공유 범위 밖이거나 접근 권한이 없는 경로입니다.", "PC Studio에서 공유 폴더를 확인하거나 그 폴더의 접근 권한을 허용해 주세요.", false),
        [SessionLocked] = new(SessionLocked, "PC가 잠겨 있어 입력 명령을 실행할 수 없습니다.", "PC 잠금을 해제한 뒤 다시 시도해 주세요.", false),
        [TargetNotFound] = new(TargetNotFound, "대상 프로그램/파일을 찾을 수 없습니다.", "PC Studio에서 경로를 다시 설정해 주세요.", false),
        [FocusRejected] = new(FocusRejected, "Windows가 창 활성화를 거부했습니다.", "작업 표시줄에서 대상 창을 직접 선택해 주세요.", true),
        [UserCancelled] = new(UserCancelled, "사용자가 취소했습니다.", "", false),
        [ActionTimeout] = new(ActionTimeout, "작업 시간이 초과되었습니다.", "대상 프로그램 상태를 확인해 주세요.", false),
        [UnknownOutcome] = new(UnknownOutcome, "실행 결과를 확인할 수 없습니다.", "PC에서 실제 상태를 확인해 주세요. 자동으로 다시 실행하지 않습니다.", false),
        [SensorUnavailable] = new(SensorUnavailable, "센서를 읽을 수 없습니다.", "센서 진단 화면을 확인해 주세요.", false),
        [AssetHashMismatch] = new(AssetHashMismatch, "전송된 파일이 손상되었습니다.", "동기화를 다시 시도합니다.", true),
        [DiskFull] = new(DiskFull, "저장 공간이 부족합니다.", "기기 저장 공간을 확보한 뒤 다시 동기화해 주세요.", true),
        [SyncFailed] = new(SyncFailed, "동기화에 실패했습니다.", "이전 조작대를 유지합니다. 다시 시도해 주세요.", true),
        [MediaDecoderUnsupported] = new(MediaDecoderUnsupported, "이 기기에서 재생할 수 없는 영상 형식입니다.", "H.264/AAC MP4로 변환해 주세요.", false),
        [WolUnconfirmed] = new(WolUnconfirmed, "PC 켜짐을 확인하지 못했습니다.", "BIOS/NIC의 Wake-on-LAN 설정과 같은 LAN 여부를 확인해 주세요.", false),
        [InstallPrerequisiteMissing] = new(InstallPrerequisiteMissing, "필수 구성요소가 없습니다.", "설치 프로그램을 다시 실행해 주세요.", false),
        [RequestConflict] = new(RequestConflict, "동일한 요청 ID가 다른 내용으로 재사용되었습니다.", "", false),
        [ConfirmationRequired] = new(ConfirmationRequired, "확인이 필요한 동작입니다.", "확인 대화상자에서 실행을 승인해 주세요.", false),
        [RemotePaused] = new(RemotePaused, "PC에서 원격 조작이 일시 중지되었습니다.", "PC 트레이 메뉴에서 원격 조작을 다시 켜 주세요.", false),
        [ActionFailed] = new(ActionFailed, "동작 실행에 실패했습니다.", "자세한 내용은 PC 로그를 확인해 주세요.", false),
        [Internal] = new(Internal, "내부 오류가 발생했습니다.", "PC 진단 로그를 확인해 주세요.", false),
        [E2eeRequired] = new(E2eeRequired, "원격 연결에는 종단간 암호화가 필요합니다.", "앱을 2.2.0 이상으로 업데이트한 뒤 다시 연결해 주세요.", false),
        [E2eeFailed] = new(E2eeFailed, "종단간 암호화 협상에 실패했습니다.", "PC와 기기의 페어링을 다시 하고, 두 화면의 확인 코드가 같은지 확인해 주세요.", true),
        [E2eeState] = new(E2eeState, "암호화되지 않은 명령은 이 연결에서 허용되지 않습니다.", "연결을 다시 맺어 주세요.", false),
        [RemoteDisabled] = new(RemoteDisabled, "PC에서 외부 원격 접속이 꺼져 있습니다.", "PC Studio의 원격 접속 카드에서 켜 주세요.", false),
    };

    /// <summary>en/ja/zh-CN text per code: (message, hint) for each language.</summary>
    private static readonly Dictionary<string, (string MEn, string HEn, string MJa, string HJa, string MZh, string HZh)> Tr = new()
    {
        [AuthRequired] = ("Authentication required.", "Reconnect the app or pair again with a QR code.", "認証が必要です。", "アプリを再接続するか、QR で再ペアリングしてください。", "需要认证。", "请重新连接应用，或用 QR 码重新配对。"),
        [PairingExpired] = ("The QR code expired.", "Create a new QR code in PC Studio and scan it again.", "QR コードの有効期限が切れました。", "PC Studio で新しい QR コードを作成し、もう一度スキャンしてください。", "QR 码已过期。", "请在 PC Studio 中重新创建 QR 码并再次扫描。"),
        [PairingReused] = ("That QR code was already used.", "Create a new QR code in PC Studio.", "すでに使用された QR コードです。", "PC Studio で新しい QR コードを作成してください。", "该 QR 码已被使用。", "请在 PC Studio 中创建新的 QR 码。"),
        [PairingInvalid] = ("The pairing details are not valid.", "Scan the latest QR code shown on the PC.", "ペアリング情報が正しくありません。", "PC に表示されている最新の QR コードをスキャンしてください。", "配对信息无效。", "请扫描电脑上显示的最新 QR 码。"),
        [PairingDenied] = ("The PC rejected the connection.", "Press Approve on the PC.", "PC が接続を拒否しました。", "PC で承認ボタンを押してください。", "电脑拒绝了连接。", "请在电脑上按批准。"),
        [DeviceRevoked] = ("The PC removed this device.", "Pair again with a QR code to keep using it.", "PC 側でこの端末の接続が解除されました。", "引き続き使うには QR で再ペアリングしてください。", "电脑已移除此设备。", "要继续使用请用 QR 码重新配对。"),
        [HostKeyChanged] = ("The PC security key differs from the saved one.", "Do not connect unless you expected this change; pair again.", "PC のセキュリティキーが保存された値と異なります。", "意図した変更でなければ接続しないでください。再ペアリングが必要です。", "电脑安全密钥与保存的不一致。", "若非您本人更改，请勿连接。需要重新配对。"),
        [NetworkUnreachable] = ("Cannot reach the PC.", "Check the same Wi-Fi/LAN, that the engine is running, and that the firewall allows private networks.", "PC に接続できません。", "同じ Wi-Fi/LAN か、PC のエンジンが起動しているか、ファイアウォールがプライベートネットワークを許可しているか確認してください。", "无法连接电脑。", "请检查是否在同一 Wi-Fi/局域网、引擎是否运行、防火墙是否允许专用网络。"),
        [DiscoveryBlocked] = ("The PC was not found on the network.", "Check for AP isolation or guest Wi-Fi, or use the manual address.", "ネットワークで PC が見つかりませんでした。", "ルーターの AP アイソレーション/ゲスト Wi-Fi を確認するか、手動のアドレスを使ってください。", "网络中未找到电脑。", "请检查路由器 AP 隔离或访客 Wi-Fi，或使用手动地址。"),
        [VersionMismatch] = ("The PC and tablet app versions are not compatible.", "Update both programs to the latest version.", "PC とタブレットアプリのバージョンが互換ではありません。", "両方を最新版に更新してください。", "电脑与平板应用版本不兼容。", "请将两者更新到最新版本。"),
        [InvalidMessage] = ("Invalid request.", "Update the app or reconnect.", "不正なリクエストです。", "アプリを更新するか、再接続してください。", "请求无效。", "请更新应用或重新连接。"),
        [PayloadTooLarge] = ("The request is too large.", "", "リクエストが大きすぎます。", "", "请求过大。", ""),
        [RateLimited] = ("Too many requests.", "Try again in a moment.", "リクエストが多すぎます。", "しばらくしてから再度お試しください。", "请求过多。", "请稍后重试。"),
        [RevisionStale] = ("The deck changed on the PC.", "Wait for the latest screen to sync, then tap again.", "PC でデッキが変更されました。", "最新の画面が同期されてから再度押してください。", "电脑上的面板已更改。", "请等最新画面同步后再点击。"),
        [TileNotFound] = ("The button was not found.", "Sync the deck again.", "ボタンが見つかりません。", "デッキを再同期してください。", "未找到按钮。", "请重新同步面板。"),
        [ActionDisabled] = ("This action is disabled.", "Review and enable it in PC Studio.", "無効な動作です。", "PC Studio で動作を確認して有効にしてください。", "该动作已停用。", "请在 PC Studio 中检查并启用。"),
        [CapabilityUnsupported] = ("This PC or device does not support it.", "See the supported range in diagnostics.", "この PC/端末では対応していません。", "診断画面で対応範囲を確認してください。", "此电脑或设备不支持。", "请在诊断页面查看支持范围。"),
        [PermissionRequired] = ("Permission required.", "Allow the required permission on the PC.", "権限が必要です。", "PC で必要な権限を許可してください。", "需要权限。", "请在电脑上允许所需权限。"),
        [PermissionDenied] = ("That path is outside the shared folders or cannot be accessed.", "Check the shared folders in PC Studio, or allow access to that folder.", "共有範囲外か、アクセス権のないパスです。", "PC Studio の共有フォルダーを確認するか、そのフォルダーのアクセス権を許可してください。", "该路径在共享范围之外或没有访问权限。", "请在 PC Studio 中确认共享文件夹，或允许访问该文件夹。"),
        [SessionLocked] = ("The PC is locked, so input commands cannot run.", "Unlock the PC and try again.", "PC がロックされているため、入力コマンドを実行できません。", "PC のロックを解除して再度お試しください。", "电脑已锁定，无法执行输入命令。", "请解锁电脑后重试。"),
        [TargetNotFound] = ("The target program or file was not found.", "Set the path again in PC Studio.", "対象のプログラム/ファイルが見つかりません。", "PC Studio でパスを再設定してください。", "未找到目标程序或文件。", "请在 PC Studio 中重新设置路径。"),
        [FocusRejected] = ("Windows refused to activate the window.", "Select the target window yourself from the taskbar.", "Windows がウィンドウのアクティブ化を拒否しました。", "タスクバーから対象のウィンドウを直接選んでください。", "Windows 拒绝激活窗口。", "请从任务栏手动选择目标窗口。"),
        [UserCancelled] = ("Cancelled by the user.", "", "ユーザーがキャンセルしました。", "", "用户已取消。", ""),
        [ActionTimeout] = ("The action timed out.", "Check the state of the target program.", "操作がタイムアウトしました。", "対象プログラムの状態を確認してください。", "操作超时。", "请检查目标程序的状态。"),
        [UnknownOutcome] = ("The result could not be confirmed.", "Check the real state on the PC. It is not retried automatically.", "実行結果を確認できません。", "PC で実際の状態を確認してください。自動では再実行しません。", "无法确认执行结果。", "请在电脑上确认实际状态。不会自动重试。"),
        [SensorUnavailable] = ("The sensor cannot be read.", "Open the sensor diagnostics screen.", "センサーを読み取れません。", "センサー診断画面を確認してください。", "无法读取传感器。", "请查看传感器诊断页面。"),
        [AssetHashMismatch] = ("A transferred file is damaged.", "Syncing is retried.", "転送されたファイルが破損しています。", "同期を再試行します。", "传输的文件已损坏。", "将重新同步。"),
        [DiskFull] = ("Not enough storage.", "Free up space on the device and sync again.", "保存領域が不足しています。", "端末の空き容量を確保してから再同期してください。", "存储空间不足。", "请清理设备空间后重新同步。"),
        [SyncFailed] = ("Sync failed.", "The previous deck is kept. Try again.", "同期に失敗しました。", "以前のデッキを維持します。もう一度お試しください。", "同步失败。", "继续使用之前的面板。请重试。"),
        [MediaDecoderUnsupported] = ("This device cannot play this video format.", "Convert it to H.264/AAC MP4.", "この端末では再生できない動画形式です。", "H.264/AAC の MP4 に変換してください。", "此设备无法播放该视频格式。", "请转换为 H.264/AAC MP4。"),
        [WolUnconfirmed] = ("Could not confirm the PC woke.", "Check the BIOS/NIC Wake-on-LAN settings and that both are on the same LAN.", "PC の起動を確認できませんでした。", "BIOS/NIC の Wake-on-LAN 設定と同じ LAN かどうかを確認してください。", "未能确认电脑已开机。", "请检查 BIOS/网卡 Wake-on-LAN 设置以及是否在同一局域网。"),
        [InstallPrerequisiteMissing] = ("A required component is missing.", "Run the installer again.", "必須コンポーネントがありません。", "インストーラーをもう一度実行してください。", "缺少必需的组件。", "请重新运行安装程序。"),
        [RequestConflict] = ("The same request id was reused with different content.", "", "同じリクエスト ID が別の内容で再利用されました。", "", "同一请求 ID 被用于不同内容。", ""),
        [ConfirmationRequired] = ("This action needs confirmation.", "Approve it in the confirmation dialog.", "確認が必要な動作です。", "確認ダイアログで実行を承認してください。", "此操作需要确认。", "请在确认对话框中批准执行。"),
        [RemotePaused] = ("Remote control is paused on the PC.", "Turn remote control back on from the PC tray menu.", "PC でリモート操作が一時停止されています。", "PC のトレイメニューでリモート操作を再度オンにしてください。", "电脑上的远程控制已暂停。", "请在电脑托盘菜单中重新开启远程控制。"),
        [ActionFailed] = ("The action failed.", "See the PC log for details.", "動作の実行に失敗しました。", "詳細は PC のログを確認してください。", "动作执行失败。", "详情请查看电脑日志。"),
        [Internal] = ("An internal error occurred.", "Check the PC diagnostics log.", "内部エラーが発生しました。", "PC の診断ログを確認してください。", "发生内部错误。", "请查看电脑诊断日志。"),
        [E2eeRequired] = ("Remote connections require end-to-end encryption.", "Update the app to 2.2.0 or later and connect again.", "リモート接続にはエンドツーエンド暗号化が必要です。", "アプリを 2.2.0 以降に更新して再接続してください。", "远程连接需要端到端加密。", "请将应用更新到 2.2.0 以上并重新连接。"),
        [E2eeFailed] = ("End-to-end encryption could not be negotiated.", "Pair again, then check that both screens show the same confirmation code.", "エンドツーエンド暗号化のネゴシエーションに失敗しました。", "再ペアリングし、両方の画面の確認コードが同じか確認してください。", "端到端加密协商失败。", "请重新配对，并确认两个屏幕的确认代码相同。"),
        [E2eeState] = ("Unencrypted commands are not allowed on this link.", "Reconnect.", "暗号化されていないコマンドはこの接続では許可されません。", "再接続してください。", "此连接不允许未加密的命令。", "请重新连接。"),
        [RemoteDisabled] = ("Remote access is turned off on the PC.", "Turn it on in the remote card in PC Studio.", "PC で外部リモート接続がオフです。", "PC Studio のリモートカードでオンにしてください。", "电脑上已关闭远程访问。", "请在 PC Studio 的远程卡片中开启。"),
    };

    /// <summary>Language codes accepted from a client (hello.locale). Anything else means Korean, the original.</summary>
    public static string NormalizeLang(string? tag)
    {
        var t = (tag ?? "").ToLowerInvariant();
        if (t.StartsWith("ko")) return "ko";
        if (t.StartsWith("ja")) return "ja";
        if (t.StartsWith("zh")) return "zh-CN";
        if (t.Length == 0) return "ko";
        return "en";
    }

    public static string Localized(string code, string? lang, string ko, bool hint)
    {
        var l = NormalizeLang(lang);
        if (l == "ko") return ko;
        if (Tr.TryGetValue(code, out var x))
        {
            var en = hint ? x.HEn : x.MEn;
            var ja = hint ? x.HJa : x.MJa;
            var zh = hint ? x.HZh : x.MZh;
            var v = l switch { "ja" => ja, "zh-CN" => zh, _ => en };
            if (!string.IsNullOrEmpty(v)) return v;
            if (!string.IsNullOrEmpty(en)) return en;
        }
        return ko;
    }

    public static ErrorInfo Get(string code) => Map.TryGetValue(code, out var e) ? e : new ErrorInfo(code, code, "", false);
    public static IReadOnlyCollection<ErrorInfo> All => Map.Values;
}
