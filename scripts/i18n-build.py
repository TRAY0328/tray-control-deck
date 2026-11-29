#!/usr/bin/env python3
"""Generate the WebView message modules from i18n/*.json.

The WebView pages run under a strict CSP (`connect-src 'none'`), so they cannot fetch the JSON at
runtime. This script bakes the same catalogue into ES modules that are imported directly:

    windows/src/TrayDeck.Studio/ui/i18n/messages.js   (studio.*, common.*, error.*)
    android/app/src/main/assets/ui/i18n/messages.js   (deck.*, common.*, error.*)

i18n/ko.json is the source of truth for the Korean text; every language file must have exactly the
same keys (checked by scripts/i18n-check.py). Run this after editing any language file:

    python3 scripts/i18n-build.py
"""
import json
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
KOTLIN_SOURCES = [
    'android/app/src/main/java/com/tray/controldeck/net/DeckClient.kt',
    'android/app/src/main/java/com/tray/controldeck/web/WebDeck.kt',
    'android/app/src/main/java/com/tray/controldeck/protocol/Protocol.kt',
    'android/app/src/main/java/com/tray/controldeck/net/PinnedTls.kt',
    'android/app/src/main/java/com/tray/controldeck/net/InstallReceiver.kt',
]
I18N = os.path.join(ROOT, 'i18n')
OUT = {
    'studio': os.path.join(ROOT, 'windows/src/TrayDeck.Studio/ui/i18n/messages.js'),
    'deck': os.path.join(ROOT, 'android/app/src/main/assets/ui/i18n/messages.js'),
    # Native Kotlin cannot read the WebView catalogue, so the same source sentences are baked into a Kotlin object.
    'android': os.path.join(ROOT, 'android/app/src/main/java/com/tray/controldeck/protocol/Ui.kt'),
}
LANGS = ['ko', 'en', 'ja', 'zh-CN']
PREFIXES = {
    # The Studio page ships the whole catalogue (it is the reference UI and shares strings with the deck);
    # the tablet/phone bundle keeps only what it can show.
    'studio': ('',),
    'deck': ('deck.', 'common.', 'error.', 'patchnotes.'),
    'android': None,   # phrase keys (the Korean sentence itself) — see PHRASE_KEYS
}
HEADER_KT = """// GENERATED FILE — do not edit by hand.
// Source: i18n/ko.json + en + ja + zh-CN (python3 scripts/i18n-build.py).
"""
HEADER = """// GENERATED FILE — do not edit by hand.
// Source: i18n/ko.json + i18n/en.json + i18n/ja.json + i18n/zh-CN.json (python3 scripts/i18n-build.py).
// Bundled as an ES module because the page runs with connect-src 'none' (no fetch at runtime).
"""


def load():
    out = {}
    for lang in LANGS:
        path = os.path.join(I18N, f'{lang}.json')
        with open(path, encoding='utf-8') as f:
            out[lang] = json.load(f)
    return out


def kotlin(catalogue):
    """Ui.kt: the Korean source sentences the native code shows, with the same four translations."""
    # Only the sentences the native code actually asks for (Ui.t/Ui.f keys in the Kotlin sources);
    # chained map parts keep every function well under the JVM's 64 KiB method limit.
    used = set()
    for path in KOTLIN_SOURCES:
        for m in re.finditer(r'Ui\.(?:t|f)\("((?:[^"\\]|\\.)*)"', open(os.path.join(ROOT, path), encoding='utf-8').read()):
            used.add(m.group(1).replace('\\"', '"').replace('\\\\', '\\'))
    keys = sorted(used)

    def lit(v):
        bs = chr(92)
        out = v.replace(bs, bs + bs)
        out = out.replace(chr(34), bs + chr(34))
        out = out.replace('$', bs + '$')
        out = out.replace(chr(10), bs + 'n').replace(chr(13), bs + 'r').replace(chr(9), bs + 't')
        return chr(34) + out + chr(34)

    parts = [keys[i:i + 250] for i in range(0, len(keys), 250)] or [[]]
    funcs = []
    for n, chunk in enumerate(parts, 1):
        rows = []
        for k in chunk:
            vals = ', '.join(f'{lit(l)} to {lit(str(catalogue[l].get(k, k)))}' for l in LANGS)
            rows.append(f'        {lit(k)} to mapOf({vals}),')
        funcs.append(f'    private fun part{n}(): Map<String, Map<String, String>> = mapOf(\n' + '\n'.join(rows) + '\n    )')
    table = '\n    ) + '.join(f'part{n}()' for n in range(1, len(parts) + 1))
    return HEADER_KT + f'''package com.tray.controldeck.protocol

import com.tray.controldeck.BuildConfig
import java.util.Locale

/**
 * Native texts for the Android app (connection status, diagnostics, pairing errors).
 * GENERATED from i18n/{{ko,en,ja,zh-CN}}.json by scripts/i18n-build.py — edit the language files, not this object.
 * Keys are the Korean source sentence, so a missing translation falls back to Korean instead of showing an id.
 * Only the sentences the Kotlin sources use are included.
 */
object Ui {{
{chr(10).join(funcs)}

    private val TABLE: Map<String, Map<String, String>> = {table}

    /** Build default language, else the system locale. */
    @Volatile
    var lang: String = when (BuildConfig.DEFAULT_LANG) {{
        "ko", "en", "ja", "zh-CN" -> BuildConfig.DEFAULT_LANG
        else -> when (Locale.getDefault().language.lowercase()) {{
            "ko" -> "ko"; "ja" -> "ja"; "zh" -> "zh-CN"; else -> "en"
        }}
    }}

    fun t(key: String): String = TABLE[key]?.get(lang) ?: TABLE[key]?.get("ko") ?: key

    fun t(lang: String, key: String): String = TABLE[key]?.get(lang) ?: TABLE[key]?.get("ko") ?: key

    /** Fills {{name}} placeholders. */
    fun f(key: String, vararg args: Pair<String, Any?>): String {{
        var s = t(key)
        for ((k, v) in args) s = s.replace("{{" + k + "}}", v?.toString() ?: "")
        return s
    }}
}}
'''


def build(catalogue, target):
    if target == 'android':
        return kotlin(catalogue)
    prefixes = PREFIXES[target]
    keep = {}
    for lang, table in catalogue.items():
        keep[lang] = {k: v for k, v in table.items() if k.startswith(prefixes)}
    ko_keys = set(keep['ko'])
    for lang in LANGS:
        extra = set(keep[lang]) - ko_keys
        missing = ko_keys - set(keep[lang])
        if extra or missing:
            raise SystemExit(f'{target}/{lang}: key mismatch (extra {len(extra)}, missing {len(missing)}) — run scripts/i18n-check.py')
    body = ',\n'.join(f'  {json.dumps(lang)}: {json.dumps(keep[lang], ensure_ascii=False, sort_keys=True)}' for lang in LANGS)
    return HEADER + 'export const MESSAGES = {\n' + body + ',\n};\n'


def main():
    catalogue = load()
    for target, path in OUT.items():
        text = build(catalogue, target)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, 'w', encoding='utf-8') as f:
            f.write(text)
        print(f'{os.path.relpath(path, ROOT)}: {os.path.getsize(path)} bytes')


if __name__ == '__main__':
    main()
