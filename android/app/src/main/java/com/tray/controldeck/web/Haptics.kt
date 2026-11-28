package com.tray.controldeck.web

import android.content.Context
import android.os.Build
import android.os.VibrationEffect
import android.os.Vibrator
import android.os.VibratorManager
import android.view.HapticFeedbackConstants
import android.view.View
import com.tray.controldeck.DeckApp

/**
 * Haptics for the player (v1.5.0). The kind of touch decides the pattern: a light click for a tap, a tick for a slider
 * stop, a short swell for a long press, a two-beat "done" for a confirmed action and a distinct three-beat pulse for a
 * finished macro. Amplitude and duration follow the user's strength setting, and the whole thing is off when the
 * haptics switch in settings is off. Devices without an amplitude-controlled vibrator fall back to the platform's
 * HapticFeedbackConstants, so nothing pretends to buzz when the hardware cannot.
 */
object Haptics {
    fun play(app: DeckApp, view: View, kind: String) {
        if (!app.prefs.haptics) return
        val device = if (Build.VERSION.SDK_INT >= 31) {
            (app.getSystemService(Context.VIBRATOR_MANAGER_SERVICE) as? VibratorManager)?.defaultVibrator
        } else {
            @Suppress("DEPRECATION") app.getSystemService(Context.VIBRATOR_SERVICE) as? Vibrator
        }
        val strength = app.prefs.hapticStrength.coerceIn(0f, 1f)
        if (Build.VERSION.SDK_INT >= 29 && device != null && device.hasAmplitudeControl() && strength > 0.02f) {
            val amp = { base: Int -> (base * strength).toInt().coerceIn(1, 255) }
            val effect = when (kind) {
                "tick" -> VibrationEffect.createOneShot(8, amp(70))
                "long" -> VibrationEffect.createOneShot(26, amp(190))
                "confirm" -> VibrationEffect.createWaveform(longArrayOf(0, 12, 55, 20), intArrayOf(0, amp(150), 0, amp(210)), -1)
                "reject" -> VibrationEffect.createWaveform(longArrayOf(0, 34, 60, 34), intArrayOf(0, amp(230), 0, amp(230)), -1)
                "macro" -> VibrationEffect.createWaveform(longArrayOf(0, 10, 45, 10, 45, 18), intArrayOf(0, amp(120), 0, amp(160), 0, amp(230)), -1)
                else -> VibrationEffect.createOneShot(10, amp(110))
            }
            device.vibrate(effect)
            return
        }
        view.performHapticFeedback(when (kind) {
            "long" -> HapticFeedbackConstants.LONG_PRESS
            "confirm" -> if (Build.VERSION.SDK_INT >= 30) HapticFeedbackConstants.CONFIRM else HapticFeedbackConstants.VIRTUAL_KEY
            "reject" -> if (Build.VERSION.SDK_INT >= 30) HapticFeedbackConstants.REJECT else HapticFeedbackConstants.LONG_PRESS
            "tick" -> HapticFeedbackConstants.CLOCK_TICK
            else -> HapticFeedbackConstants.VIRTUAL_KEY
        })
    }
}
