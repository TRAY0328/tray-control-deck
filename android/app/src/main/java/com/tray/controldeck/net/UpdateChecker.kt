package com.tray.controldeck.net

import android.content.Context
import android.content.Intent
import android.net.Uri
import android.os.Build
import androidx.core.content.FileProvider
import com.tray.controldeck.BuildConfig
import com.tray.controldeck.protocol.DeckJson
import com.tray.controldeck.protocol.jsonOf
import kotlinx.serialization.json.*
import okhttp3.OkHttpClient
import okhttp3.Request
import java.io.File
import java.security.MessageDigest
import java.util.Locale

/**
 * In-app update for the tablet/phone player.
 *
 * The published manifest (GET https://tray-control-deck.pages.dev/api/version — the same JSON the website shows) is
 * read by the native side because the WebView is not allowed to reach the network at all. The file is downloaded to
 * the app's own folder, its SHA-256 is checked against the manifest while streaming, and only a verified file is
 * offered to the Android installer. A failed or partially downloaded file never leaves the .part name behind.
 */
object UpdateChecker {
    const val MANIFEST_URL = "https://tray-control-deck.pages.dev/api/version"

    /** Which edition this build is: DEFAULT_LANG=ko/en, or the system language when it is 'auto'. */
    fun edition(): String = when (BuildConfig.DEFAULT_LANG) {
        "en" -> "en"
        "ko" -> "ko"
        else -> if (Locale.getDefault().language == "ko") "ko" else "en"
    }

    private fun packageId(): String = BuildConfig.APPLICATION_ID

    fun platform(): String = "Android"

    private fun versionOf(v: String): List<Int>? =
        Regex("^[vV]?(\\d+(?:\\.\\d+)*)").find(v)?.groupValues?.get(1)?.split('.')?.mapNotNull { it.toIntOrNull() }

    fun isNewer(current: String, latest: String): Boolean {
        val a = versionOf(current) ?: return current != latest
        val b = versionOf(latest) ?: return current != latest
        for (i in 0 until maxOf(a.size, b.size)) {
            val x = a.getOrElse(i) { 0 }; val y = b.getOrElse(i) { 0 }
            if (y != x) return y > x
        }
        return false
    }

    /** Reads the manifest and picks the file for this app; never throws. */
    fun check(http: OkHttpClient, url: String = MANIFEST_URL): JsonObject = try {
        val req = Request.Builder().url(url).header("User-Agent", "TRAY-Deck/${BuildConfig.VERSION_NAME}").build()
        http.newCall(req).execute().use { r ->
            if (!r.isSuccessful) return jsonOf("ok" to false, "error" to "HTTP ${r.code}")
            val root = DeckJson.parseToJsonElement(r.body?.string() ?: "") as? JsonObject ?: return jsonOf("ok" to false, "error" to "invalid JSON")
            if (root["ok"]?.jsonPrimitive?.booleanOrNull == false) return jsonOf("ok" to false, "error" to (root["error"]?.jsonPrimitive?.contentOrNull ?: "manifest error"))
            val latest = root["version"]?.jsonPrimitive?.contentOrNull ?: return jsonOf("ok" to false, "error" to "manifest has no version")
            val targets = (root["targets"] as? JsonArray)?.mapNotNull { it as? JsonObject } ?: emptyList()
            val samePackage = targets.filter { it["packageId"]?.jsonPrimitive?.contentOrNull == packageId() }
            val android = targets.filter { it["platform"]?.jsonPrimitive?.contentOrNull.equals("Android", true) }
            val pool = samePackage.ifEmpty { android }
            fun english(o: JsonObject): Boolean {
                val e = o["edition"]?.jsonPrimitive?.contentOrNull
                val n = o["fileName"]?.jsonPrimitive?.contentOrNull ?: ""
                return e == "en" || n.contains("_EN.")
            }
            val mine = edition()
            val target = pool.firstOrNull { english(it) == (mine == "en") } ?: pool.firstOrNull()
            val other = pool.firstOrNull { target != null && it !== target && english(it) != english(target) }
            jsonOf(
                "ok" to true, "current" to BuildConfig.VERSION_NAME, "latest" to latest,
                "available" to (target != null && isNewer(BuildConfig.VERSION_NAME, target["version"]?.jsonPrimitive?.contentOrNull ?: latest)),
                "target" to (target?.let { slim(it) } ?: JsonNull), "otherEdition" to (other?.let { slim(it) } ?: JsonNull),
                "releaseNotesUrl" to (root["releaseNotesUrl"]?.jsonPrimitive?.contentOrNull ?: root["releaseUrl"]?.jsonPrimitive?.contentOrNull),
                "packageId" to packageId(),
            )
        }
    } catch (e: Exception) { jsonOf("ok" to false, "error" to (e.message ?: e.javaClass.simpleName)) }

    private fun slim(t: JsonObject): JsonObject = jsonOf(
        "id" to (t["id"]?.jsonPrimitive?.contentOrNull ?: ""), "edition" to (t["edition"]?.jsonPrimitive?.contentOrNull ?: ""),
        "appName" to (t["appName"]?.jsonPrimitive?.contentOrNull ?: ""), "version" to (t["version"]?.jsonPrimitive?.contentOrNull ?: ""),
        "fileName" to (t["fileName"]?.jsonPrimitive?.contentOrNull ?: ""), "size" to (t["size"]?.jsonPrimitive?.longOrNull ?: 0L),
        "sha256" to (t["sha256"]?.jsonPrimitive?.contentOrNull ?: ""), "downloadUrl" to (t["downloadUrl"]?.jsonPrimitive?.contentOrNull ?: ""),
        "updateMode" to (t["updateMode"]?.jsonPrimitive?.contentOrNull ?: "in_place"),
    )

    /** Streams the file, hashing as it goes; the result only gets its final name after the hash matches. */
    fun download(ctx: Context, http: OkHttpClient, url: String, sha256: String, fileName: String, onProgress: (Int) -> Unit): JsonObject {
        if (sha256.length != 64) return jsonOf("ok" to false, "error" to "manifest has no SHA-256")
        val dir = File(ctx.getExternalFilesDir(null), "updates").apply { mkdirs() }
        val safe = fileName.replace(Regex("[^A-Za-z0-9._-]"), "_").ifEmpty { "update.apk" }
        val final = File(dir, safe)
        val part = File(dir, "$safe.part")
        return try {
            val req = Request.Builder().url(url).header("User-Agent", "TRAY-Deck/${BuildConfig.VERSION_NAME}").build()
            http.newCall(req).execute().use { r ->
                if (!r.isSuccessful) return jsonOf("ok" to false, "error" to "HTTP ${r.code}")
                val body = r.body ?: return jsonOf("ok" to false, "error" to "empty body")
                val total = body.contentLength().takeIf { it > 0 } ?: 1L
                val md = MessageDigest.getInstance("SHA-256")
                var done = 0L
                part.outputStream().use { out ->
                    body.byteStream().use { input ->
                        val buf = ByteArray(1 shl 16)
                        while (true) {
                            val n = input.read(buf)
                            if (n <= 0) break
                            md.update(buf, 0, n); out.write(buf, 0, n); done += n
                            onProgress(((done * 100) / total).toInt().coerceIn(0, 100))
                        }
                    }
                }
                val hash = md.digest().joinToString("") { "%02x".format(it) }
                if (!hash.equals(sha256, true)) {
                    part.delete()
                    return jsonOf("ok" to false, "error" to "SHA-256 mismatch", "sha256" to hash, "expected" to sha256)
                }
                if (final.exists()) final.delete()
                if (!part.renameTo(final)) return jsonOf("ok" to false, "error" to "could not finalise the file")
                jsonOf("ok" to true, "path" to final.absolutePath, "bytes" to done, "sha256" to hash, "verified" to true, "fileName" to safe)
            }
        } catch (e: Exception) {
            runCatching { part.delete() }
            jsonOf("ok" to false, "error" to (e.message ?: e.javaClass.simpleName))
        }
    }

    /**
     * v2.1.1: Android only lets an app hand an APK to the installer when the user allowed "install unknown apps" for
     * it. That is a per-app switch the app cannot grant itself, so the check happens before the intent and the settings
     * screen is one call away.
     */
    fun canInstall(ctx: Context): Boolean =
        Build.VERSION.SDK_INT < 26 || ctx.packageManager.canRequestPackageInstalls()

    /** Opens the OS screen where this app may be allowed to install packages. */
    fun openInstallSettings(ctx: Context): JsonObject = try {
        val i = if (Build.VERSION.SDK_INT >= 26)
            Intent(android.provider.Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, Uri.parse("package:" + ctx.packageName))
        else Intent(android.provider.Settings.ACTION_SECURITY_SETTINGS)
        i.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)
        ctx.startActivity(i)
        jsonOf("ok" to true, "opened" to true)
    } catch (e: Exception) { jsonOf("ok" to false, "error" to (e.message ?: e.javaClass.simpleName)) }

    /** Hands a verified APK to the Android installer. The user still confirms the install dialog (OS policy). */
    fun install(ctx: Context, path: String): JsonObject {
        val f = File(path)
        if (!f.exists()) return jsonOf("ok" to false, "error" to "file not found")
        if (!f.name.endsWith(".apk", true)) return jsonOf("ok" to false, "error" to "not an APK")
        if (!canInstall(ctx)) return jsonOf("ok" to false, "error" to "install permission not granted", "needsPermission" to true, "path" to path)
        return try {
            val uri: Uri = FileProvider.getUriForFile(ctx, "${BuildConfig.APPLICATION_ID}.fileprovider", f)
            // ACTION_INSTALL_PACKAGE carries the package archive hint on older devices; ACTION_VIEW with the APK MIME
            // type is the form every current Android accepts. Both open the standard installer sheet.
            val i = Intent(Intent.ACTION_VIEW).apply {
                setDataAndType(uri, "application/vnd.android.package-archive")
                addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION or Intent.FLAG_ACTIVITY_NEW_TASK)
                putExtra(Intent.EXTRA_NOT_UNKNOWN_SOURCE, true)
                putExtra("android.intent.extra.RETURN_RESULT", true)
            }
            ctx.startActivity(i)
            jsonOf("ok" to true, "started" to true, "sdk" to Build.VERSION.SDK_INT, "restartsAfterInstall" to true)
        } catch (e: Exception) { jsonOf("ok" to false, "error" to (e.message ?: e.javaClass.simpleName)) }
    }
}
