package com.tray.controldeck

import android.content.Context
import android.content.res.Configuration
import java.util.Locale

/**
 * Language for the native side (connection states, error messages, diagnostics, the QR overlay).
 *
 * The visible app is the WebView UI, which translates itself from `assets/ui/i18n.js`; the native
 * text that reaches it (JSON payloads) and the Compose overlay use these resources instead, so both
 * sides agree on one language. The choice is a device preference: `system` follows Android, `ko` and
 * `en` force one language. Resources are read from a configuration-overridden context, so switching
 * takes effect on the next lookup without recreating the activity.
 */
object L10n {
    const val SYSTEM = "system"
    private const val KO = "ko"
    private const val EN = "en"

    @Volatile var lang: String = SYSTEM
        private set

    private var appContext: Context? = null
    private var localized: Context? = null

    fun init(ctx: Context, saved: String?) {
        appContext = ctx.applicationContext
        setLanguage(saved)
    }

    /** [next] is "system", "ko" or "en"; anything else means "follow Android". */
    fun setLanguage(next: String?) {
        lang = if (next == KO || next == EN) next!! else SYSTEM
        val base = appContext ?: return
        localized = if (lang == SYSTEM) null else wrap(base, lang)
    }

    private fun wrap(base: Context, tag: String): Context {
        val cfg = Configuration(base.resources.configuration)
        cfg.setLocale(Locale.forLanguageTag(tag))
        return base.createConfigurationContext(cfg)
    }

    /** True when the strings currently resolve to English (used by callers that compose text). */
    fun isEnglish(): Boolean = when (lang) {
        EN -> true
        KO -> false
        else -> Locale.getDefault().language != "ko"
    }

    private fun ctx(): Context? = localized ?: appContext

    fun str(id: Int): String = ctx()?.getString(id) ?: ""
    fun str(id: Int, vararg args: Any?): String = ctx()?.getString(id, *args) ?: ""
    fun strOrNull(id: Int): String? = ctx()?.getString(id)

    /** Display name of a language choice for the settings sheet. */
    fun languageName(choice: String): String = when (choice) {
        KO -> "한국어"
        EN -> "English"
        else -> "System"
    }
}
