package com.tray.controldeck.web

import android.content.Context
import android.content.Intent
import android.os.Bundle
import android.os.Handler
import android.os.Looper
import android.speech.RecognitionListener
import android.speech.RecognizerIntent
import android.speech.SpeechRecognizer
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put

/**
 * v2.1.0 voice bridge. SpeechRecognizer lives in the native layer because the WebView's SpeechRecognition is not
 * available in an Android WebView; the page falls back to DeviceMotion/its own API when this bridge is missing (an
 * older APK receiving the new OTA bundle), so every method here is optional to the UI.
 *
 * Only recognised text crosses into the page; audio is never stored and never leaves the device.
 */
class VoiceBridge(private val ctx: Context, private val emit: (String, JsonElement?) -> Unit) {
    companion object {
        fun available(ctx: Context): Boolean = try { SpeechRecognizer.isRecognitionAvailable(ctx) } catch (_: Exception) { false }
    }

    private val main = Handler(Looper.getMainLooper())
    private var recognizer: SpeechRecognizer? = null
    private var language = "ko-KR"
    private var continuous = false
    private var wantListening = false

    fun start(lang: String?, continuous: Boolean) {
        language = (lang ?: language).ifBlank { "ko-KR" }
        this.continuous = continuous
        wantListening = true
        main.post { listen() }
    }

    fun stop() {
        wantListening = false
        main.post {
            try { recognizer?.stopListening() } catch (_: Exception) { }
            state("idle")
        }
    }

    fun destroy() {
        wantListening = false
        main.post {
            try { recognizer?.destroy() } catch (_: Exception) { }
            recognizer = null
        }
    }

    private fun ensure(): SpeechRecognizer? {
        if (recognizer != null) return recognizer
        if (!available(ctx)) { error("NOT_AVAILABLE"); return null }
        val r = try { SpeechRecognizer.createSpeechRecognizer(ctx) } catch (e: Exception) { error("CREATE_FAILED"); return null }
        r.setRecognitionListener(object : RecognitionListener {
            override fun onReadyForSpeech(params: Bundle?) { state("ready") }
            override fun onBeginningOfSpeech() { state("speech") }
            override fun onRmsChanged(rmsdB: Float) { emit("voice", buildJsonObject { put("kind", "rms"); put("rms", rmsdB.toDouble()) }) }
            override fun onBufferReceived(buffer: ByteArray?) { }
            override fun onEndOfSpeech() { state("processing") }
            override fun onError(error: Int) {
                val code = when (error) {
                    SpeechRecognizer.ERROR_NO_MATCH, SpeechRecognizer.ERROR_SPEECH_TIMEOUT -> "NO_MATCH"
                    SpeechRecognizer.ERROR_NETWORK, SpeechRecognizer.ERROR_NETWORK_TIMEOUT -> "NETWORK"
                    SpeechRecognizer.ERROR_INSUFFICIENT_PERMISSIONS -> "PERMISSION"
                    SpeechRecognizer.ERROR_RECOGNIZER_BUSY -> "BUSY"
                    SpeechRecognizer.ERROR_CLIENT -> "CANCELLED"
                    else -> "ERROR_" + error
                }
                if (code != "NO_MATCH" && code != "CANCELLED") error(code) else state("idle")
                if (continuous && wantListening && code != "PERMISSION") restartSoon()
            }
            override fun onResults(results: Bundle?) {
                val list = results?.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION) ?: arrayListOf()
                val conf = results?.getFloatArray(SpeechRecognizer.CONFIDENCE_SCORES)
                emit("voice", buildJsonObject {
                    put("kind", "result"); put("final", true); put("text", list.firstOrNull() ?: "")
                    put("alternatives", kotlinx.serialization.json.JsonArray(list.take(3).map { kotlinx.serialization.json.JsonPrimitive(it) }))
                    if (conf != null && conf.isNotEmpty()) put("confidence", conf[0].toDouble())
                })
                state("idle")
                if (continuous && wantListening) restartSoon()
            }
            override fun onPartialResults(partialResults: Bundle?) {
                val list = partialResults?.getStringArrayList(SpeechRecognizer.RESULTS_RECOGNITION) ?: return
                emit("voice", buildJsonObject { put("kind", "partial"); put("final", false); put("text", list.firstOrNull() ?: "") })
            }
            override fun onEvent(eventType: Int, params: Bundle?) { }
        })
        recognizer = r
        return r
    }

    private fun listen() {
        val r = ensure() ?: return
        state("listening")
        val intent = Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH).apply {
            putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL, RecognizerIntent.LANGUAGE_MODEL_FREE_FORM)
            putExtra(RecognizerIntent.EXTRA_LANGUAGE, language)
            putExtra(RecognizerIntent.EXTRA_PARTIAL_RESULTS, true)
            putExtra(RecognizerIntent.EXTRA_MAX_RESULTS, 3)
            putExtra(RecognizerIntent.EXTRA_CALLING_PACKAGE, ctx.packageName)
        }
        try { r.startListening(intent) } catch (_: Exception) { error("START_FAILED") }
    }

    private fun restartSoon() {
        main.postDelayed({ if (wantListening) listen() }, 350)
    }

    private fun state(s: String) = emit("voice", buildJsonObject { put("kind", "state"); put("state", s) })
    private fun error(code: String) = emit("voice", buildJsonObject { put("kind", "error"); put("code", code) })
}
