package com.tray.controldeck.net

import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.jsonPrimitive
import java.io.ByteArrayOutputStream
import java.math.BigInteger
import java.security.AlgorithmParameters
import java.security.KeyFactory
import java.security.KeyPairGenerator
import java.security.MessageDigest
import java.security.PublicKey
import java.security.SecureRandom
import java.security.interfaces.ECPublicKey
import java.security.spec.ECGenParameterSpec
import java.security.spec.ECPoint
import java.security.spec.ECParameterSpec
import java.security.spec.ECPublicKeySpec
import javax.crypto.Cipher
import javax.crypto.KeyAgreement
import javax.crypto.Mac
import javax.crypto.spec.GCMParameterSpec
import javax.crypto.spec.SecretKeySpec

/**
 * v2.2.0 end-to-end encryption for the deck, byte-compatible with TrayDeck.Core.Security.E2ee.
 *
 * Key agreement is P-256 ECDH here (every Android version has it in Conscrypt; the engine also supports X25519 for
 * clients that do), then HKDF-SHA256 derives two AES-256-GCM keys, a 4-byte direction prefix per side and a
 * confirmation key. The handshake proofs are HMAC-SHA256 over the transcript keyed by the pairing secret, so a relay
 * that swaps ephemeral keys cannot complete it. Frame layout, nonce construction and the replay window mirror the PC.
 */
object E2eeSuite {
    const val P256 = "p256-hkdf-sha256-aes256gcm"
    const val X25519 = "x25519-hkdf-sha256-aes256gcm"
    const val INFO = "TRAY-DECK-E2EE-v1"
    val supported = listOf(P256)

    private const val ALPHABET = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"

    fun b64u(bytes: ByteArray): String {
        val s = android.util.Base64.encodeToString(bytes, android.util.Base64.URL_SAFE or android.util.Base64.NO_WRAP or android.util.Base64.NO_PADDING)
        return s
    }

    fun fromB64u(text: String): ByteArray =
        android.util.Base64.decode(text, android.util.Base64.URL_SAFE or android.util.Base64.NO_WRAP or android.util.Base64.NO_PADDING)

    fun hkdf(salt: ByteArray, ikm: ByteArray, info: ByteArray, length: Int): ByteArray {
        val mac = Mac.getInstance("HmacSHA256")
        mac.init(SecretKeySpec(if (salt.isEmpty()) ByteArray(32) else salt, "HmacSHA256"))
        val prk = mac.doFinal(ikm)
        val out = ByteArray(length)
        var t = ByteArray(0)
        var pos = 0
        var counter = 1
        while (pos < length) {
            mac.init(SecretKeySpec(prk, "HmacSHA256"))
            mac.update(t); mac.update(info); mac.update(byteArrayOf(counter++.toByte()))
            t = mac.doFinal()
            val n = minOf(t.size, length - pos)
            System.arraycopy(t, 0, out, pos, n)
            pos += n
        }
        return out
    }

    fun sha256(data: ByteArray): ByteArray = MessageDigest.getInstance("SHA-256").digest(data)

    fun hmac(key: ByteArray, data: ByteArray): ByteArray {
        val mac = Mac.getInstance("HmacSHA256")
        mac.init(SecretKeySpec(key, "HmacSHA256"))
        return mac.doFinal(data)
    }

    /** PSK = HKDF(salt = device salt, ikm = device token, "…|psk"); the PC stores only the token hash and the salt. */
    fun psk(token: String, salt: ByteArray): ByteArray =
        hkdf(salt, token.toByteArray(Charsets.UTF_8), (INFO + "|psk").toByteArray(Charsets.US_ASCII), 32)

    /** Crockford base32 of SHA-256(INFO || clientEpk || serverEpk), first 26 symbols — the code two screens compare. */
    fun fingerprint(clientEpk: ByteArray, serverEpk: ByteArray): String {
        val md = MessageDigest.getInstance("SHA-256")
        md.update(INFO.toByteArray(Charsets.US_ASCII)); md.update(clientEpk); md.update(serverEpk)
        val h = md.digest()
        val sb = StringBuilder()
        var buf = 0
        var bits = 0
        for (b in h) {
            buf = (buf shl 8) or (b.toInt() and 0xFF); bits += 8
            while (bits >= 5 && sb.length < 26) { sb.append(ALPHABET[(buf shr (bits - 5)) and 31]); bits -= 5 }
        }
        return sb.toString()
    }
}

/** One side (deck) of the handshake: offer → accept(server reply) → confirm proof → finish(). */
class E2eeHandshake(
    private val psk: ByteArray,
    private val hostId: String,
    private val deviceId: String,
    private val suite: String = E2eeSuite.P256,
) {
    private val random = SecureRandom()
    private val keyPair = KeyPairGenerator.getInstance("EC").apply { initialize(ECGenParameterSpec("secp256r1"), random) }.generateKeyPair()
    val publicKey: ByteArray = E2eeCrypto.uncompressed(keyPair.public as ECPublicKey)
    val nonce: ByteArray = ByteArray(16).also { random.nextBytes(it) }

    private var peerEpk: ByteArray? = null
    private var peerNonce: ByteArray? = null
    private var shared: ByteArray? = null
    private var transcript: ByteArray? = null
    private var complete = false
    var fingerprint: String = ""
        private set
    var sas: String = ""
        private set

    fun offer(): JsonObject = buildJsonObject {
        put("suite", JsonPrimitive(suite))
        put("epk", JsonPrimitive(E2eeSuite.b64u(publicKey)))
        put("nonce", JsonPrimitive(E2eeSuite.b64u(nonce)))
    }

    fun accept(reply: JsonObject): JsonObject {
        require(reply["suite"]?.jsonPrimitive?.content == suite) { "suite mismatch" }
        val epk = E2eeSuite.fromB64u(reply["epk"]?.jsonPrimitive?.content ?: "")
        val n = E2eeSuite.fromB64u(reply["nonce"]?.jsonPrimitive?.content ?: "")
        require(epk.size == 65 && n.size == 16) { "bad handshake" }
        peerEpk = epk; peerNonce = n
        val ka = KeyAgreement.getInstance("ECDH")
        ka.init(keyPair.private)
        ka.doPhase(E2eeCrypto.importP256(epk), true)
        shared = ka.generateSecret()
        transcript = buildTranscript()
        val expected = proof('s')
        val got = E2eeSuite.fromB64u(reply["proof"]?.jsonPrimitive?.content ?: "")
        require(expected.size == got.size && MessageDigest.isEqual(expected, got)) { "server proof did not verify" }
        fingerprint = E2eeSuite.fingerprint(publicKey, epk)
        sas = ""
        complete = true
        return buildJsonObject { put("proof", JsonPrimitive(E2eeSuite.b64u(proof('c')))) }
    }

    fun finish(): E2eeSession {
        check(complete) { "handshake incomplete" }
        val t = transcript!!
        val okm = E2eeSuite.hkdf(shared!!, E2eeSuite.sha256(t), (E2eeSuite.INFO + "|keys").toByteArray(Charsets.US_ASCII) + publicKey + peerEpk!!, 72)
        val confirmKey = E2eeSuite.hkdf(psk, (E2eeSuite.INFO + "|confirm").toByteArray(Charsets.US_ASCII), t, 32)
        return E2eeSession(
            sendKey = okm.copyOfRange(0, 32), recvKey = okm.copyOfRange(32, 64),
            sendPrefix = okm.copyOfRange(64, 68), recvPrefix = okm.copyOfRange(68, 72),
            confirmKey = confirmKey, fingerprint = fingerprint, sas = sas,
        )
    }

    private fun proof(who: Char): ByteArray {
        val key = E2eeSuite.hkdf(psk, (E2eeSuite.INFO + "|proof").toByteArray(Charsets.US_ASCII), "mac".toByteArray(Charsets.US_ASCII), 32)
        val t = transcript ?: ByteArray(0)
        return E2eeSuite.hmac(key, byteArrayOf(who.code.toByte()) + t)
    }

    private fun buildTranscript(): ByteArray {
        val out = ByteArrayOutputStream()
        fun w(s: String) { out.write(s.toByteArray(Charsets.UTF_8)); out.write(0) }
        w(E2eeSuite.INFO); w(suite); w(hostId); w(deviceId)
        out.write(nonce); out.write(peerNonce!!); out.write(publicKey); out.write(peerEpk!!)
        return out.toByteArray()
    }
}

private object E2eeCrypto {
    private fun params(): ECParameterSpec {
        val ap = AlgorithmParameters.getInstance("EC")
        ap.init(ECGenParameterSpec("secp256r1"))
        return ap.getParameterSpec(ECParameterSpec::class.java)
    }

    fun uncompressed(k: ECPublicKey): ByteArray {
        val x = k.w.affineX.toByteArray()
        val y = k.w.affineY.toByteArray()
        val out = ByteArray(65)
        out[0] = 0x04
        System.arraycopy(x, maxOf(0, x.size - 32), out, 33 - minOf(32, x.size), minOf(32, x.size))
        System.arraycopy(y, maxOf(0, y.size - 32), out, 65 - minOf(32, y.size), minOf(32, y.size))
        return out
    }

    fun importP256(point: ByteArray): PublicKey {
        require(point.size == 65 && point[0] == 0x04.toByte()) { "P-256 point must be uncompressed" }
        val x = BigInteger(1, point.copyOfRange(1, 33))
        val y = BigInteger(1, point.copyOfRange(33, 65))
        return KeyFactory.getInstance("EC").generatePublic(ECPublicKeySpec(ECPoint(x, y), params()))
    }
}

/** The frame cipher: 4-byte prefix || 8-byte counter || AES-GCM(ciphertext||tag), nonce = prefix||counter, AAD = nonce. */
class E2eeSession(
    private val sendKey: ByteArray,
    private val recvKey: ByteArray,
    private val sendPrefix: ByteArray,
    private val recvPrefix: ByteArray,
    private val confirmKey: ByteArray,
    val fingerprint: String,
    val sas: String,
) {
    private var sendSeq = 0L
    private var highest = 0L
    private var anyReceived = false
    private var window = 0L
    var sent = 0L; private set
    var received = 0L; private set
    var replayRejected = 0L; private set
    var tamperRejected = 0L; private set

    @Synchronized
    fun seal(plain: ByteArray): Pair<Long, ByteArray> {
        val seq = ++sendSeq
        val nonce = nonce(sendPrefix, seq)
        val cipher = Cipher.getInstance("AES/GCM/NoPadding")
        cipher.init(Cipher.ENCRYPT_MODE, SecretKeySpec(sendKey, "AES"), GCMParameterSpec(128, nonce))
        cipher.updateAAD(nonce)
        val ct = cipher.doFinal(plain)
        sent++
        val out = ByteArray(4 + 8 + ct.size)
        System.arraycopy(sendPrefix, 0, out, 0, 4)
        writeLong(out, 4, seq)
        System.arraycopy(ct, 0, out, 12, ct.size)
        return seq to out
    }

    @Synchronized
    fun open(payload: ByteArray): ByteArray? {
        if (payload.size < 28) { tamperRejected++; return null }
        for (i in 0 until 4) if (payload[i] != recvPrefix[i]) { tamperRejected++; return null }
        val seq = readLong(payload, 4)
        if (seq <= 0) { tamperRejected++; return null }
        if (anyReceived && seq <= highest - 128) { replayRejected++; return null }
        val nonce = nonce(recvPrefix, seq)
        val plain = try {
            val cipher = Cipher.getInstance("AES/GCM/NoPadding")
            cipher.init(Cipher.DECRYPT_MODE, SecretKeySpec(recvKey, "AES"), GCMParameterSpec(128, nonce))
            cipher.updateAAD(nonce)
            cipher.doFinal(payload, 12, payload.size - 12)
        } catch (e: Exception) { tamperRejected++; return null }
        if (anyReceived && seq <= highest) {
            val back = (highest - seq).toInt()
            if (back >= 64 || ((window shr back) and 1L) == 1L) { replayRejected++; return null }
            window = window or (1L shl back)
        } else {
            val shift = if (anyReceived) (seq - highest).toInt() else 0
            window = if (shift >= 64) 0L else window shl shift
            window = window or 1L
            highest = seq
            anyReceived = true
        }
        received++
        return plain
    }

    fun confirmationCode(): String {
        val mac = E2eeSuite.hmac(confirmKey, "confirm".toByteArray(Charsets.US_ASCII))
        val v = ((mac[0].toInt() and 0xFF).toLong() shl 24) or ((mac[1].toInt() and 0xFF).toLong() shl 16) or ((mac[2].toInt() and 0xFF).toLong() shl 8) or (mac[3].toInt() and 0xFF).toLong()
        return (v % 100_000_000L).toString().padStart(8, '0')
    }

    private fun nonce(prefix: ByteArray, seq: Long): ByteArray {
        val n = ByteArray(12)
        System.arraycopy(prefix, 0, n, 0, 4)
        writeLong(n, 4, seq)
        return n
    }

    private fun writeLong(b: ByteArray, off: Int, v: Long) { for (i in 7 downTo 0) { b[off + i] = (v ushr (8 * (7 - i))).toByte() } }
    private fun readLong(b: ByteArray, off: Int): Long { var v = 0L; for (i in 0 until 8) v = (v shl 8) or (b[off + i].toLong() and 0xFF); return v }
}
