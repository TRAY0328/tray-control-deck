package com.tray.controldeck.protocol

import com.tray.controldeck.L10n
import com.tray.controldeck.R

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

/** User text for an error code, from resources so it follows the chosen language (mirrors ErrorCodes.cs). */
object ErrorText {
    private val resIds = mapOf(
        "AUTH_REQUIRED" to R.string.err_auth_required,
        "PAIRING_EXPIRED" to R.string.err_pairing_expired,
        "PAIRING_REUSED" to R.string.err_pairing_reused,
        "PAIRING_INVALID" to R.string.err_pairing_invalid,
        "PAIRING_DENIED" to R.string.err_pairing_denied,
        "DEVICE_REVOKED" to R.string.err_device_revoked,
        "HOST_KEY_CHANGED" to R.string.err_host_key_changed,
        "NETWORK_UNREACHABLE" to R.string.err_network_unreachable,
        "DISCOVERY_BLOCKED" to R.string.err_discovery_blocked,
        "VERSION_MISMATCH" to R.string.err_version_mismatch,
        "REVISION_STALE" to R.string.err_revision_stale,
        "RATE_LIMITED" to R.string.err_rate_limited,
        "SESSION_LOCKED" to R.string.err_session_locked,
        "ASSET_HASH_MISMATCH" to R.string.err_asset_hash_mismatch,
        "DISK_FULL" to R.string.err_disk_full,
        "SYNC_FAILED" to R.string.err_sync_failed,
        "MEDIA_DECODER_UNSUPPORTED" to R.string.err_media_decoder_unsupported,
        "WOL_UNCONFIRMED" to R.string.err_wol_unconfirmed,
        "REMOTE_PAUSED" to R.string.err_remote_paused,
        "CONFIRMATION_REQUIRED" to R.string.err_confirmation_required,
        "OFFLINE" to R.string.err_offline,
    )
    fun of(code: String?, fallback: String? = null): String =
        fallback?.takeIf { it.isNotBlank() }
            ?: resIds[code]?.let { L10n.strOrNull(it) }
            ?: (code ?: L10n.str(R.string.err_unknown))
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
        require(hex.length == 12) { L10n.str(R.string.err_mac_format) }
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
