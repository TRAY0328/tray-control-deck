package com.tray.controldeck.web

import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import android.os.BatteryManager
import android.os.Build
import android.os.Handler
import android.os.Looper
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put

/**
 * v2.1.0 air-mouse sensor stream. Raw rotation-vector + gyroscope values at ~60 Hz; the page converts them into pointer
 * deltas (sensitivity, dead-zone and centring all live in the UI, so the same stream can drive a laser too).
 */
class MotionBridge(private val ctx: Context, private val emit: (String, JsonElement?) -> Unit) : SensorEventListener {
    private val sm = ctx.getSystemService(Context.SENSOR_SERVICE) as? SensorManager
    private val rotation = sm?.getDefaultSensor(Sensor.TYPE_ROTATION_VECTOR)
    private val gyro = sm?.getDefaultSensor(Sensor.TYPE_GYROSCOPE)
    private var running = false
    private var lastEmit = 0L
    private val main = Handler(Looper.getMainLooper())

    val available: Boolean get() = rotation != null || gyro != null

    fun start() {
        if (running || sm == null) return
        running = true
        main.post {
            rotation?.let { sm?.registerListener(this, it, SensorManager.SENSOR_DELAY_GAME) }
            gyro?.let { sm?.registerListener(this, it, SensorManager.SENSOR_DELAY_GAME) }
        }
    }

    fun stop() {
        if (!running) return
        running = false
        main.post { try { sm?.unregisterListener(this) } catch (_: Exception) { } }
    }

    override fun onSensorChanged(e: SensorEvent) {
        val now = android.os.SystemClock.elapsedRealtime()
        if (now - lastEmit < 15) return
        lastEmit = now
        val v = e.values
        val body = when (e.sensor.type) {
            Sensor.TYPE_ROTATION_VECTOR -> buildJsonObject {
                put("kind", "rotation")
                put("x", v.getOrNull(0)?.toDouble() ?: 0.0); put("y", v.getOrNull(1)?.toDouble() ?: 0.0)
                put("z", v.getOrNull(2)?.toDouble() ?: 0.0); put("w", v.getOrNull(3)?.toDouble() ?: 0.0)
                put("ts", now)
            }
            Sensor.TYPE_GYROSCOPE -> buildJsonObject {
                put("kind", "gyro")
                put("gx", v.getOrNull(0)?.toDouble() ?: 0.0); put("gy", v.getOrNull(1)?.toDouble() ?: 0.0)
                put("gz", v.getOrNull(2)?.toDouble() ?: 0.0); put("ts", now)
            }
            else -> return
        }
        emit("motion", body)
    }

    override fun onAccuracyChanged(sensor: Sensor?, accuracy: Int) { }
}

/**
 * v2.1.0 power/device trigger source: charger in/out, battery percentage, screen on/off, pushed as it happens.
 * The page evaluates the user's rules against these events (so they work while the PC is asleep) and reports the
 * snapshot to the engine for the audit log.
 */
class PowerMonitor(private val ctx: Context, private val emit: (String, JsonElement?) -> Unit) {
    private var registered = false
    private var lastCharging: Boolean? = null
    private var lastLevel = -1

    private val receiver = object : BroadcastReceiver() {
        override fun onReceive(c: Context?, intent: Intent?) {
            when (intent?.action) {
                Intent.ACTION_POWER_CONNECTED -> publish(charging = true, event = "charge.connected")
                Intent.ACTION_POWER_DISCONNECTED -> publish(charging = false, event = "charge.disconnected")
                Intent.ACTION_SCREEN_ON -> publish(screenOn = true)
                Intent.ACTION_SCREEN_OFF -> publish(screenOn = false)
                Intent.ACTION_BATTERY_CHANGED -> publish(level = batteryLevel(intent))
            }
        }
    }

    fun start() {
        if (registered) return
        registered = true
        val f = IntentFilter().apply {
            addAction(Intent.ACTION_POWER_CONNECTED); addAction(Intent.ACTION_POWER_DISCONNECTED)
            addAction(Intent.ACTION_BATTERY_CHANGED); addAction(Intent.ACTION_SCREEN_ON); addAction(Intent.ACTION_SCREEN_OFF)
        }
        try {
            if (Build.VERSION.SDK_INT >= 33) ctx.registerReceiver(receiver, f, Context.RECEIVER_NOT_EXPORTED)
            else ctx.registerReceiver(receiver, f)
        } catch (_: Exception) { registered = false }
        // seed the first snapshot so the page knows the current state before any change
        publish(level = lastLevel)
    }

    fun stop() {
        if (!registered) return
        registered = false
        try { ctx.unregisterReceiver(receiver) } catch (_: Exception) { }
    }

    /** Current snapshot, for the page's first paint (null fields when the system has not reported them). */
    fun snapshot(): kotlinx.serialization.json.JsonObject = buildJsonObject {
        put("kind", "power"); put("charging", lastCharging ?: false); put("battery", lastLevel)
        put("screenOn", isScreenOn()); put("ts", System.currentTimeMillis())
        put("available", true)
    }

    private fun publish(charging: Boolean? = null, level: Int = -1, screenOn: Boolean? = null, event: String? = null) {
        var changed = false
        if (charging != null && charging != lastCharging) { lastCharging = charging; changed = true }
        if (level in 0..100 && level != lastLevel) { lastLevel = level; changed = true }
        if (!changed && event == null) return
        emit("power", buildJsonObject {
            put("kind", "power")
            put("charging", lastCharging ?: false)
            put("battery", lastLevel)
            put("screenOn", screenOn ?: isScreenOn())
            put("event", event)
            put("ts", System.currentTimeMillis())
            put("available", true)
        })
    }

    private fun batteryLevel(intent: Intent?): Int {
        val l = intent?.getIntExtra(BatteryManager.EXTRA_LEVEL, -1) ?: -1
        val s = intent?.getIntExtra(BatteryManager.EXTRA_SCALE, 100) ?: 100
        if (l < 0 || s <= 0) return -1
        return (l * 100 / s).coerceIn(0, 100)
    }

    private fun isScreenOn(): Boolean = try {
        val pm = ctx.getSystemService(Context.POWER_SERVICE) as android.os.PowerManager
        if (Build.VERSION.SDK_INT >= 20) pm.isInteractive else @Suppress("DEPRECATION") pm.isScreenOn
    } catch (_: Exception) { true }
}
