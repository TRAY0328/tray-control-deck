package com.tray.controldeck.web

import android.app.NotificationChannel
import android.app.NotificationManager
import android.content.ContentValues
import android.content.Context
import android.os.Build
import android.os.Environment
import android.provider.MediaStore
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import java.io.File
import java.util.Base64

/**
 * v2.1.0 "save to phone": a PC file the user picked in the remote explorer, streamed in chunks and written into the
 * phone's Downloads folder. Chunks are staged in the app cache and only published once the byte count matches, so a
 * dropped connection never leaves a half file in Downloads.
 */
class FileSaver(private val ctx: Context) {
    private data class Job(val name: String, val total: Long, val file: File, var written: Long = 0)

    private val jobs = mutableMapOf<String, Job>()
    private var seq = 0

    fun begin(name: String, total: Long): String {
        val safe = name.replace(Regex("[^A-Za-z0-9._가-힣 ()\\[\\]-]"), "_").take(120).ifBlank { "tray-file" }
        val id = "f" + (++seq)
        val dir = File(ctx.cacheDir, "incoming").apply { mkdirs() }
        val f = File(dir, "$id-$safe")
        jobs[id] = Job(safe, total.coerceAtLeast(0), f)
        return id
    }

    fun chunk(id: String, base64: String): Boolean {
        val job = jobs[id] ?: return false
        return try {
            val bytes = Base64.getDecoder().decode(base64.replace("-", "+").replace("_", "/"))
            job.file.appendBytes(bytes)
            job.written += bytes.size
            true
        } catch (_: Exception) { false }
    }

    fun finish(id: String): String {
        val job = jobs.remove(id) ?: return err("unknown download")
        return try {
            if (job.total > 0 && job.written != job.total) return err("size mismatch: ${job.written}/${job.total}")
            val uri = if (Build.VERSION.SDK_INT >= 29) publishApi29(job) else publishLegacy(job)
            job.file.delete()
            if (uri == null) err("could not write to Downloads") else
                buildJsonObject { put("ok", true); put("uri", uri); put("bytes", job.written); put("name", job.name) }.toString()
        } catch (e: Exception) {
            try { job.file.delete() } catch (_: Exception) { }
            err(e.message ?: "save failed")
        }
    }

    fun cancel(id: String) {
        jobs.remove(id)?.let { try { it.file.delete() } catch (_: Exception) { } }
    }

    private fun publishApi29(job: Job): String? {
        val values = ContentValues().apply {
            put(MediaStore.Downloads.DISPLAY_NAME, job.name)
            put(MediaStore.Downloads.MIME_TYPE, mime(job.name))
            put(MediaStore.Downloads.IS_PENDING, 1)
        }
        val resolver = ctx.contentResolver
        val uri = resolver.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, values) ?: return null
        resolver.openOutputStream(uri)?.use { out -> job.file.inputStream().use { it.copyTo(out) } } ?: return null
        values.clear(); values.put(MediaStore.Downloads.IS_PENDING, 0)
        resolver.update(uri, values, null, null)
        return uri.toString()
    }

    @Suppress("DEPRECATION")
    private fun publishLegacy(job: Job): String? {
        val dir = File(Environment.getExternalStoragePublicDirectory(Environment.DIRECTORY_DOWNLOADS), "")
        if (!dir.exists() && !dir.mkdirs()) return null
        var target = File(dir, job.name)
        var n = 1
        while (target.exists()) { target = File(dir, job.name.substringBeforeLast('.') + " ($n)." + job.name.substringAfterLast('.', "bin")); n++ }
        job.file.copyTo(target, overwrite = false)
        return target.toURI().toString()
    }

    private fun mime(name: String) = AssetServer.mimeOf(name)
    private fun err(msg: String) = buildJsonObject { put("ok", false); put("error", msg) }.toString()
}

/** v2.1.0 local notifications: Pomodoro ends, cooldowns complete, an action finishes while the screen is off. */
class Notifier(private val ctx: Context) {
    companion object { const val CHANNEL = "tray-deck-alerts" }

    fun notify(title: String, body: String, tag: String? = null): Boolean = try {
        val nm = ctx.getSystemService(Context.NOTIFICATION_SERVICE) as NotificationManager
        if (Build.VERSION.SDK_INT >= 26) {
            nm.createNotificationChannel(NotificationChannel(CHANNEL, "TRAY Control Deck", NotificationManager.IMPORTANCE_DEFAULT))
        }
        val n = if (Build.VERSION.SDK_INT >= 26)
            android.app.Notification.Builder(ctx, CHANNEL)
        else @Suppress("DEPRECATION") android.app.Notification.Builder(ctx)
        val built = n.setSmallIcon(android.R.drawable.ic_dialog_info).setContentTitle(title).setContentText(body)
            .setAutoCancel(true).build()
        nm.notify(tag, (System.currentTimeMillis() and 0xFFFF).toInt(), built)
        true
    } catch (_: Exception) { false }
}
