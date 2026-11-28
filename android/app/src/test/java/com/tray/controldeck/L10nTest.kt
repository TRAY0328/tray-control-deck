package com.tray.controldeck

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

/**
 * Language selection on the native side. Runs on the JVM: the language choice, the "follow Android"
 * fallback and the placeholder-free string lookup are all testable without a Context, while the
 * resource lookups themselves are covered by the resource files (values/, values-ko/, values-en/)
 * that scripts/verify-i18n.py checks for key and placeholder parity.
 */
class L10nTest {
    @Test fun forcedLanguages() {
        L10n.setLanguage("en")
        assertTrue(L10n.isEnglish())
        L10n.setLanguage("ko")
        assertFalse(L10n.isEnglish())
    }

    @Test fun unknownChoiceFollowsTheSystem() {
        L10n.setLanguage("system")
        assertEquals("system", L10n.lang)
        L10n.setLanguage(null)
        assertEquals("system", L10n.lang)
        L10n.setLanguage("klingon")
        assertEquals("system", L10n.lang)
    }

    @Test fun withoutAContextLookupIsEmptyNotACrash() {
        L10n.setLanguage("en")
        assertEquals("", L10n.str(android.R.string.ok))
        assertNull(L10n.strOrNull(android.R.string.ok))
    }

    @Test fun languageNamesAreEndonyms() {
        assertEquals("한국어", L10n.languageName("ko"))
        assertEquals("English", L10n.languageName("en"))
        assertEquals("System", L10n.languageName("system"))
    }
}
