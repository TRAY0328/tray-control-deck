using System.Globalization;

namespace TrayDeck.Core;

/// <summary>
/// Korean/English strings for the parts of the product that live outside the HTML Studio UI:
/// the engine's tray menu and dialogs, the WPF shell, and the profile validator's messages.
/// The Korean text is the key (the same convention as the Studio's i18n.js), so a string that
/// has no English entry stays readable instead of turning into an id. The language comes from the
/// <c>ui.lang</c> setting the Studio writes, falling back to the Windows UI language.
/// </summary>
public static class L10n
{
    public const string SettingKey = "ui.lang";
    public static string Language { get; private set; } = Detect();
    public static bool IsEnglish => Language == "en";

    /// <summary>Applies a saved choice ("ko"/"en"); anything else follows the OS again.</summary>
    public static void SetLanguage(string? lang) => Language = lang is "ko" or "en" ? lang : Detect();

    private static string Detect() =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ko", StringComparison.OrdinalIgnoreCase) ? "ko" : "en";

    /// <summary>Translates a Korean source string.</summary>
    public static string T(string ko) => IsEnglish && En.TryGetValue(ko, out var en) ? en : ko;

    /// <summary>Translates and fills {0}, {1}… placeholders.</summary>
    public static string T(string ko, params object?[] args)
    {
        var f = T(ko);
        try { return string.Format(CultureInfo.CurrentCulture, f, args); }
        catch (FormatException) { return f; }
    }

    /// <summary>Display name of a language for menus ("한국어", "English").</summary>
    public static string LanguageName(string lang) => lang == "ko" ? "한국어" : "English";

    private static readonly Dictionary<string, string> En = new()
    {
        // ── tray menu (TrayContext) ──
        ["Studio 열기"] = "Open Studio",
        ["새 태블릿 연결 (QR)…"] = "Connect a new tablet (QR)…",
        ["연결된 기기"] = "Paired devices",
        ["원격 조작 일시정지"] = "Pause remote control",
        ["자동화 일시정지"] = "Pause automation",
        ["로그 폴더 열기"] = "Open log folder",
        ["엔진 종료"] = "Exit engine",
        ["엔진을 종료하면 태블릿에서 PC를 조작할 수 없습니다.\n실행 중인 매크로는 취소됩니다. 종료할까요?"] =
            "With the engine closed the tablet cannot control this PC.\nRunning macros are cancelled. Exit?",
        ["엔진이 실행 중입니다 (포트 {0})."] = "The engine is running (port {0}).",
        ["TRAY Control Deck · 포트 {0} · {1}"] = "TRAY Control Deck · port {0} · {1}",
        ["{0}대 연결"] = "{0} connected",
        ["연결 대기"] = "waiting to connect",
        ["연결 해제 (인증 철회)"] = "Disconnect (revoke certificate)",
        ["'{0}'의 연결을 해제할까요?\n다시 쓰려면 QR로 새로 페어링해야 합니다."] =
            "Disconnect '{0}'?\nIt needs QR pairing again to come back.",
        ["기기 연결 해제"] = "Disconnect device",
        ["등록된 기기 없음"] = "No devices paired",
        ["새 태블릿 연결 요청"] = "New tablet connection request",
        ["{0} — Studio에서 승인해 주세요"] = "{0} — approve it in Studio",
        ["태블릿 연결 요청\n\n이름: {0}\n모델: {1}\n주소: {2}\n\n이 기기를 승인할까요? 직접 QR을 스캔한 기기가 맞는지 확인해 주세요."] =
            "Tablet connection request\n\nName: {0}\nModel: {1}\nAddress: {2}\n\nApprove this device? Check that it is the one you just scanned the QR code with.",
        ["TRAY Control Deck — 기기 승인"] = "TRAY Control Deck — approve device",
        ["TRAY Control Deck · {0} 연결됨"] = "TRAY Control Deck · {0} connected",
        ["TRAY Control Deck · 연결 대기"] = "TRAY Control Deck · waiting to connect",
        ["센서 경고"] = "Sensor alert",
        ["Studio 실행 파일을 찾을 수 없습니다: {0}"] = "Studio executable not found: {0}",
        ["TRAY Control Deck 엔진을 시작하지 못했습니다.\n\n{0}"] = "The TRAY Control Deck engine could not start.\n\n{0}",

        // ── WPF shell (Studio host) ──
        ["폴더 선택"] = "Choose a folder",
        ["파일 선택"] = "Choose a file",
        ["모든 파일|*.*"] = "All files|*.*",
        ["알 수 없는 요청: {0}"] = "Unknown request: {0}",
        ["적용 실패"] = "Apply failed",
        ["매크로 확인 요청"] = "Macro confirmation request",
        ["새 태블릿이 연결을 요청했습니다.\n\n이름: {0}\n모델: {1}\n주소: {2}\n\n방금 직접 QR을 스캔한 기기가 맞으면 \'예\'를 눌러 승인하세요."] =
            "A new tablet asked to connect.\n\nName: {0}\nModel: {1}\nAddress: {2}\n\nPress Yes only if this is the device you just scanned the QR code with.",
        ["기기 승인 — TRAY Control Deck"] = "Approve device — TRAY Control Deck",
        ["기기를 승인했습니다 — 태블릿이 자동으로 연결됩니다"] = "Device approved — the tablet connects automatically",
        ["연결을 거절했습니다"] = "Connection rejected",
        ["요청이 만료되었거나 이미 처리되었습니다"] = "The request expired or was already handled",
        ["태블릿이 r{0} 적용을 확인했습니다"] = "The tablet confirmed r{0}",
        ["태블릿 적용 실패 r{0}: {1} {2} — 태블릿은 이전 화면을 유지합니다"] = "Tablet apply failed r{0}: {1} {2} — the tablet keeps its previous screen",
        ["태블릿 연결됨: {0} ({1})"] = "Tablet connected: {0} ({1})",
        ["태블릿 연결 끊김: {0}"] = "Tablet disconnected: {0}",
        ["오류"] = "Error",
        ["예기치 않은 오류: {0}"] = "Unexpected error: {0}",

        // ── profile validator (EngineHost / ProfileValidator) ──
        ["지원하지 않는 스키마 버전"] = "Unsupported schema version",
        ["잘못된 ID"] = "Invalid ID",
        ["페이지가 최소 1개 필요합니다"] = "At least one page is required",
        ["페이지 수 상한 {0} 초과"] = "More than the {0} page limit",
        ["전체 타일 상한 {0} 초과"] = "More than the {0} tile limit overall",
        ["액션 수 상한 초과"] = "Too many actions",
        ["잘못된 액션 ID"] = "Invalid action ID",
        ["중복 액션 ID"] = "Duplicate action ID",
        ["알 수 없는 액션 종류 {0}"] = "Unknown action type {0}",
        ["잘못된 페이지 ID"] = "Invalid page ID",
        ["중복 페이지 ID"] = "Duplicate page ID",
        ["격자는 1~{0}"] = "The grid must be 1–{0}",
        ["페이지 타일 상한 초과"] = "Too many tiles on the page",
        ["존재하지 않는 테마"] = "No such theme",
        ["잘못된 타일 ID"] = "Invalid tile ID",
        ["중복 타일 ID (프로필 전체에서 고유해야 함)"] = "Duplicate tile ID (must be unique across the profile)",
        ["알 수 없는 타일 종류 {0}"] = "Unknown tile kind {0}",
        ["라벨이 너무 깁니다"] = "Label is too long",
        ["격자 범위를 벗어났습니다"] = "Outside the grid",
        ["타일 겹침: {0}"] = "Overlaps tile {0}",
        ["지원하지 않는 제스처 {0}"] = "Unsupported gesture {0}",
        ["존재하지 않는 액션 {0}"] = "No such action {0}",
        ["컨트롤 설정이 필요합니다"] = "This tile needs control settings",
        ["범위가 잘못되었습니다"] = "Invalid range",
        ["센서를 선택해 주세요"] = "Select a sensor",
        ["영상 파일이 필요합니다"] = "A video file is required",
        ["잘못된 색상 {0}"] = "Invalid colour {0}",
        ["홈 페이지가 존재하지 않습니다"] = "The home page does not exist",
        ["이동할 페이지 {0} 없음"] = "No page {0} to switch to",
        ["존재하지 않는 매크로 {0}"] = "No such macro {0}",
        ["매크로 순환 참조: {0}"] = "Macro calls itself in a loop: {0}",
        ["규칙의 페이지가 없습니다"] = "The rule points at no page",
        ["규칙의 액션이 없습니다"] = "The rule points at no action",
        ["규칙의 매크로가 없습니다"] = "The rule points at no macro",
        ["잘못된 자산 해시"] = "Invalid asset hash",
        ["자산 파일이 저장소에 없습니다"] = "The asset file is not in the store",
    };
}
