#!/usr/bin/env python3
"""Reports how much user-facing text in the non-webview sources is still a bare Korean literal.

Not a gate (scripts/i18n-check.py is the gate for the web UIs): this prints the honest coverage of the
engine and the classic WPF fallback so release notes can state it precisely.

    python3 scripts/i18n-source-coverage.py [--csv path]
"""
import glob
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
HAN = re.compile('[\uac00-\ud7a3]')
LIT = re.compile(r'(?:\$@|@\$|@|\$)?"((?:[^"\\]|\\.)*)"')
TARGETS = [
    ('engine (Core/Engine/Platform.Windows)', glob.glob(os.path.join(ROOT, 'windows/src/TrayDeck.Core/**/*.cs'), recursive=True)
        + glob.glob(os.path.join(ROOT, 'windows/src/TrayDeck.Engine/*.cs')) + glob.glob(os.path.join(ROOT, 'windows/src/TrayDeck.SensorHelper/*.cs'))),
    ('classic WPF Studio', glob.glob(os.path.join(ROOT, 'windows/src/TrayDeck.Studio/Views/*.cs'))
        + [os.path.join(ROOT, 'windows/src/TrayDeck.Studio/MainWindow.xaml.cs')]),
    ('Android native (Kotlin)', [f for f in glob.glob(os.path.join(ROOT, 'android/app/src/main/java/**/*.kt'), recursive=True)
                                 if not f.endswith('Ui.kt')]),   # Ui.kt is generated from the catalogue
]


def strip_comments(text):
    out, i, n = [], 0, len(text)
    while i < n:
        if text.startswith('//', i):
            j = text.find('\n', i); i = n if j < 0 else j; continue
        if text.startswith('/*', i):
            j = text.find('*/', i + 2); i = n if j < 0 else j + 2; continue
        c = text[i]
        if c in '"\'':
            q = c; j = i + 1
            while j < n:
                if text[j] == '\\': j += 2; continue
                if text[j] == q: break
                j += 1
            out.append(text[i:j + 1]); i = j + 1; continue
        out.append(c); i += 1
    return ''.join(out)


def main():
    rows = []
    for label, files in TARGETS:
        total = wrapped = 0
        per_file = []
        for f in sorted(set(files)):
            if not os.path.exists(f):
                continue
            text = strip_comments(open(f, encoding='utf-8').read())
            n = w = 0
            for m in LIT.finditer(text):
                s = m.group(1)
                if not HAN.search(s):
                    continue
                n += 1
                before = text[max(0, m.start() - 22):m.start()]
                if 'Loc.T(' in before or 'Loc.F(' in before or 'Ui.t(' in before or 'Ui.f(' in before:
                    w += 1
            if n:
                per_file.append((os.path.relpath(f, ROOT), n, w))
                total += n; wrapped += w
        rows.append((label, total, wrapped, per_file))
    grand_t = sum(r[1] for r in rows); grand_w = sum(r[2] for r in rows)
    for label, total, wrapped, per_file in rows:
        pct = (wrapped / total * 100) if total else 100.0
        print(f'{label}: {wrapped}/{total} user-facing literals localised ({pct:.1f}%)')
        if '--verbose' in sys.argv:
            for path, n, w in per_file:
                print(f'    {n - w:4d} bare  {path}')
    print(f'TOTAL: {grand_w}/{grand_t} ({(grand_w / grand_t * 100) if grand_t else 100:.1f}%)')
    print('Bare literals in the classic WPF fallback and in engine classes not yet converted still render in Korean;')
    print('they fall back to the Korean source text by design (see docs/KNOWN_LIMITATIONS.md).')
    return 0


if __name__ == '__main__':
    sys.exit(main())
