package com.tray.controldeck.protocol

import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.booleanOrNull
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.contentOrNull
import kotlinx.serialization.json.doubleOrNull
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.longOrNull
import kotlinx.serialization.json.put
import java.security.MessageDigest
import java.time.Instant
import java.util.UUID
import kotlin.random.Random

const val PROTOCOL_VERSION = 1
const val MAX_MESSAGE_BYTES = 64 * 1024

data class Envelope(val type: String, val body: JsonObject, val messageId: String, val seq: Long, val sessionId: String?)

object EnvelopeCodec {
    fun encode(type: String, body: JsonObject, seq: Long, sessionId: String?): String = buildJsonObject {
        put("protocolVersion", PROTOCOL_VERSION)
        put("type", type)
        put("messageId", UUID.randomUUID().toString())
        if (sessionId != null) put("sessionId", sessionId)
        put("seq", seq)
        put("sentAt", Instant.now().toString())
        put("body", body)
    }.toString()

    /** Strict parse; returns null for anything malformed, oversized or of an unsupported version. */
    fun parse(text: String): Envelope? {
        if (text.length > MAX_MESSAGE_BYTES * 4) return null
        return try {
            val o = DeckJson.parseToJsonElement(text).jsonObject
            val v = (o["protocolVersion"] as? JsonPrimitive)?.longOrNull ?: return null
            if (v != PROTOCOL_VERSION.toLong()) return null
            val type = (o["type"] as? JsonPrimitive)?.contentOrNull ?: return null
            Envelope(type, (o["body"] as? JsonObject) ?: JsonObject(emptyMap()), o.str("messageId") ?: "", (o["seq"] as? JsonPrimitive)?.longOrNull ?: 0, o.str("sessionId"))
        } catch (_: Exception) { null }
    }
}

fun JsonObject.str(k: String): String? = (this[k] as? JsonPrimitive)?.takeIf { it !is JsonNull }?.contentOrNull
fun JsonObject.num(k: String): Double? = (this[k] as? JsonPrimitive)?.takeIf { it !is JsonNull }?.doubleOrNull
fun JsonObject.long(k: String): Long? = (this[k] as? JsonPrimitive)?.takeIf { it !is JsonNull }?.let { it.longOrNull ?: it.doubleOrNull?.toLong() }
fun JsonObject.bool(k: String): Boolean? = (this[k] as? JsonPrimitive)?.takeIf { it !is JsonNull }?.booleanOrNull
fun JsonObject.obj(k: String): JsonObject? = this[k] as? JsonObject
fun JsonElement?.asObj(): JsonObject? = this as? JsonObject

/**
 * User text for error codes in the app's four languages (mirrors ErrorCodes.cs; the server also sends
 * message/hint in the session language). Chosen from the system locale, so a tablet set to Japanese sees
 * Japanese pairing errors even before the WebView exists.
 */
object ErrorText {
    fun lang(tag: String = java.util.Locale.getDefault().toLanguageTag()): String = when {
        tag.startsWith("ko", true) -> "ko"
        tag.startsWith("ja", true) -> "ja"
        tag.startsWith("zh", true) -> "zh-CN"
        else -> "en"
    }

    private val table: Map<String, Map<String, String>> = mapOf(
        "AUTH_REQUIRED" to mapOf("ko" to Ui.t("인증이 필요합니다. 다시 페어링해 주세요."), "en" to "Authentication required. Pair again.", "ja" to "認証が必要です。もう一度ペアリングしてください。", "zh-CN" to "需要认证。请重新配对。"),
        "PAIRING_EXPIRED" to mapOf("ko" to Ui.t("QR 코드가 만료되었습니다. PC에서 새 QR을 만들어 주세요."), "en" to "The QR code expired. Create a new one on the PC.", "ja" to "QR コードの有効期限が切れました。PC で新しい QR を作成してください。", "zh-CN" to "QR 码已过期。请在电脑上重新创建。"),
        "PAIRING_REUSED" to mapOf("ko" to Ui.t("이미 사용된 QR 코드입니다. 새 QR을 만들어 주세요."), "en" to "That QR code was already used. Create a new one.", "ja" to "すでに使用された QR コードです。新しい QR を作成してください。", "zh-CN" to "该 QR 码已被使用。请创建新的。"),
        "PAIRING_INVALID" to mapOf("ko" to Ui.t("올바르지 않은 페어링 정보입니다."), "en" to "The pairing details are not valid.", "ja" to "ペアリング情報が正しくありません。", "zh-CN" to "配对信息无效。"),
        "PAIRING_DENIED" to mapOf("ko" to Ui.t("PC에서 연결을 거절했습니다."), "en" to "The PC rejected the connection.", "ja" to "PC が接続を拒否しました。", "zh-CN" to "电脑拒绝了连接。"),
        "DEVICE_REVOKED" to mapOf("ko" to Ui.t("PC에서 이 기기의 연결이 해제되었습니다. 다시 페어링해 주세요."), "en" to "The PC removed this device. Pair again.", "ja" to "PC 側でこの端末の接続が解除されました。再ペアリングしてください。", "zh-CN" to "电脑已移除此设备。请重新配对。"),
        "HOST_KEY_CHANGED" to mapOf("ko" to Ui.t("PC 보안 키가 저장된 값과 다릅니다. 의도한 변경이 아니면 연결하지 마세요."), "en" to "The PC security key differs from the saved one. Do not connect unless you expected this change.", "ja" to "PC のセキュリティキーが保存された値と異なります。意図した変更でなければ接続しないでください。", "zh-CN" to "电脑安全密钥与保存的不一致。若非您本人更改，请勿连接。"),
        "NETWORK_UNREACHABLE" to mapOf("ko" to Ui.t("PC에 연결할 수 없습니다. 같은 Wi-Fi/LAN, PC 엔진 실행, 방화벽(개인 네트워크)을 확인해 주세요."), "en" to "Cannot reach the PC. Check the same Wi-Fi/LAN, that the engine is running, and the firewall (private network).", "ja" to "PC に接続できません。同じ Wi-Fi/LAN、PC のエンジン起動、ファイアウォール（プライベートネットワーク）を確認してください。", "zh-CN" to "无法连接电脑。请检查是否在同一 Wi-Fi/局域网、引擎是否运行、防火墙（专用网络）。"),
        "DISCOVERY_BLOCKED" to mapOf("ko" to Ui.t("네트워크에서 PC를 찾지 못했습니다. AP 격리/게스트 Wi-Fi 여부를 확인해 주세요."), "en" to "The PC was not found on the network. Check for AP isolation or guest Wi-Fi.", "ja" to "ネットワークで PC が見つかりません。AP アイソレーション/ゲスト Wi-Fi を確認してください。", "zh-CN" to "网络中未找到电脑。请检查 AP 隔离或访客 Wi-Fi。"),
        "VERSION_MISMATCH" to mapOf("ko" to Ui.t("PC와 태블릿 앱 버전이 호환되지 않습니다. 두 프로그램을 업데이트해 주세요."), "en" to "The PC and tablet app versions are not compatible. Update both.", "ja" to "PC とタブレットアプリのバージョンが互換ではありません。両方を更新してください。", "zh-CN" to "电脑与平板应用版本不兼容。请更新两者。"),
        "REVISION_STALE" to mapOf("ko" to Ui.t("PC에서 조작대가 변경되었습니다. 최신 화면을 동기화한 뒤 다시 눌러 주세요."), "en" to "The deck changed on the PC. Wait for the latest screen to sync, then tap again.", "ja" to "PC でデッキが変更されました。最新の画面が同期されてから再度押してください。", "zh-CN" to "电脑上的面板已更改。请等最新画面同步后再点击。"),
        "RATE_LIMITED" to mapOf("ko" to Ui.t("요청이 너무 많습니다. 잠시 후 다시 시도해 주세요."), "en" to "Too many requests. Try again in a moment.", "ja" to "リクエストが多すぎます。しばらくしてから再度お試しください。", "zh-CN" to "请求过多。请稍后再试。"),
        "SESSION_LOCKED" to mapOf("ko" to Ui.t("PC가 잠겨 있어 입력 명령을 실행할 수 없습니다."), "en" to "The PC is locked, so input commands cannot run.", "ja" to "PC がロックされているため、入力コマンドを実行できません。", "zh-CN" to "电脑已锁定，无法执行输入命令。"),
        "ASSET_HASH_MISMATCH" to mapOf("ko" to Ui.t("전송된 파일이 손상되었습니다."), "en" to "A transferred file is damaged.", "ja" to "転送されたファイルが破損しています。", "zh-CN" to "传输的文件已损坏。"),
        "DISK_FULL" to mapOf("ko" to Ui.t("태블릿 저장 공간이 부족합니다."), "en" to "The tablet is out of storage.", "ja" to "タブレットの空き容量が不足しています。", "zh-CN" to "平板存储空间不足。"),
        "SYNC_FAILED" to mapOf("ko" to Ui.t("동기화에 실패했습니다. 이전 조작대를 유지합니다."), "en" to "Sync failed. The previous deck is kept.", "ja" to "同期に失敗しました。以前のデッキを維持します。", "zh-CN" to "同步失败。继续使用之前的面板。"),
        "MEDIA_DECODER_UNSUPPORTED" to mapOf("ko" to Ui.t("이 기기에서 재생할 수 없는 영상 형식입니다."), "en" to "This device cannot play this video format.", "ja" to "この端末では再生できない動画形式です。", "zh-CN" to "此设备无法播放该视频格式。"),
        "WOL_UNCONFIRMED" to mapOf("ko" to Ui.t("PC 켜짐을 확인하지 못했습니다. BIOS/NIC Wake-on-LAN 설정을 확인해 주세요."), "en" to "Could not confirm the PC woke. Check the BIOS/NIC Wake-on-LAN settings.", "ja" to "PC の起動を確認できません。BIOS/NIC の Wake-on-LAN 設定を確認してください。", "zh-CN" to "未能确认电脑已开机。请检查 BIOS/网卡 Wake-on-LAN 设置。"),
        "REMOTE_PAUSED" to mapOf("ko" to Ui.t("PC에서 원격 조작이 일시 중지되었습니다."), "en" to "Remote control is paused on the PC.", "ja" to "PC でリモート操作が一時停止されています。", "zh-CN" to "电脑上的远程控制已暂停。"),
        "CONFIRMATION_REQUIRED" to mapOf("ko" to Ui.t("확인이 필요한 동작입니다."), "en" to "This action needs confirmation.", "ja" to "確認が必要な動作です。", "zh-CN" to "此操作需要确认。"),
        "OFFLINE" to mapOf("ko" to Ui.t("PC와 연결되어 있지 않아 실행하지 않았습니다."), "en" to "Not run because the PC is not connected.", "ja" to "PC と接続していないため実行しませんでした。", "zh-CN" to "电脑未连接，未执行。"),
    )

    fun of(code: String?, fallback: String? = null): String {
        val l = lang()
        return fallback?.takeIf { it.isNotBlank() } ?: table[code]?.get(l) ?: table[code]?.get("en") ?: code ?: "Unknown error"
    }
}

/** Spec §04.3 reconnect schedule 0.5/1/2/4/8/15/30 s with ±20% jitter. */
class Backoff(private val random: Random = Random.Default) {
    private val steps = longArrayOf(500, 1000, 2000, 4000, 8000, 15000, 30000)
    var attempt = 0; private set
    fun next(): Long { val base = steps[attempt.coerceAtMost(steps.size - 1)]; attempt++; return (base * (0.8 + random.nextDouble() * 0.4)).toLong() }
    fun reset() { attempt = 0 }
}

class RttStats(private val cap: Int = 60) {
    private val q = ArrayDeque<Double>()
    var last: Double? = null; private set
    @Synchronized fun add(ms: Double) { last = ms; q.addLast(ms); while (q.size > cap) q.removeFirst() }
    @Synchronized fun median(): Double? = q.sorted().let { if (it.isEmpty()) null else it[it.size / 2] }
    @Synchronized fun p95(): Double? = q.sorted().let { if (it.isEmpty()) null else it[(kotlin.math.ceil(it.size * 0.95).toInt() - 1).coerceIn(0, it.size - 1)] }
    @Synchronized fun count() = q.size
}

object Wol {
    /** Standard magic packet: 6 × 0xFF followed by the MAC 16 times. */
    fun magicPacket(mac: String): ByteArray {
        val hex = mac.replace(Regex("[^0-9A-Fa-f]"), "")
        require(hex.length == 12) { Ui.t("MAC 주소 형식 오류") }
        val m = ByteArray(6) { hex.substring(it * 2, it * 2 + 2).toInt(16).toByte() }
        return ByteArray(6) { 0xFF.toByte() } + ByteArray(96) { m[it % 6] }
    }
}

object Crockford {
    private const val ALPHABET = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"
    fun normalize(s: String) = s.uppercase().replace('O', '0').replace('I', '1').replace('L', '1').filter { it in ALPHABET }
    /** Same as ShortCodeGen.Fingerprint (C#): first 26 base32 chars of SHA-256(SPKI). */
    fun fingerprintFromPin(pinB64: String): String = fingerprint(java.util.Base64.getDecoder().decode(pinB64))
    fun fingerprint(bytes: ByteArray): String {
        val sb = StringBuilder(); var buf = 0; var bits = 0
        for (b in bytes) { buf = (buf shl 8) or (b.toInt() and 0xFF); bits += 8; while (bits >= 5 && sb.length < 26) { sb.append(ALPHABET[(buf shr (bits - 5)) and 31]); bits -= 5 }; buf = buf and 0xFFFF }
        return sb.toString()
    }
}

fun sha256Hex(bytes: ByteArray): String = MessageDigest.getInstance("SHA-256").digest(bytes).joinToString("") { "%02x".format(it) }

fun jsonOf(vararg pairs: Pair<String, Any?>): JsonObject = buildJsonObject {
    for ((k, v) in pairs) when (v) {
        null -> {}
        is String -> put(k, v)
        is Number -> put(k, v)
        is Boolean -> put(k, v)
        is JsonElement -> put(k, v)
        is Collection<*> -> put(k, kotlinx.serialization.json.JsonArray(v.map { e -> when (e) { is String -> JsonPrimitive(e); is Number -> JsonPrimitive(e); is JsonElement -> e; else -> JsonPrimitive(e.toString()) } }))
        else -> put(k, v.toString())
    }
}
