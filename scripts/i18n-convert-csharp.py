#!/usr/bin/env python3
"""Maintainer tool: wraps user-facing Korean literals in Loc.T/Loc.F (phrase keys) and reports keys that still need
a translation in i18n/{en,ja,zh-CN}.json.

This is how the engine classes (TrayContext, ProfileValidator, Weather, ThemePackage) were converted for v1.5.0. The
classic WPF fallback has not been converted yet — running this on it is the first step of that work:

    python3 scripts/i18n-convert-csharp.py --check            # report only (no writes)
    python3 scripts/i18n-convert-csharp.py windows/src/TrayDeck.Studio/Views/*.cs
    python3 scripts/i18n-build.py && python3 scripts/i18n-check.py

Strings with format specifiers inside braces ({x:HH:mm}) are skipped and must be converted by hand, because the
placeholder would lose its format in the catalogue. Comments are never touched.
"""
import glob
import json
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
HAN = re.compile('[\uac00-\ud7a3]')
LIT = re.compile(r'(?P<pre>\$@|@\$|@|\$)?(?P<q>")')


def unescape(s):
    return s.replace('\\n', '\n').replace('\\"', '"').replace('\\\\', '\\').replace('\\t', '\t')


def escape(s):
    return s.replace('\\', '\\\\').replace('"', '\\"').replace('\n', '\\n').replace('\t', '\\t')


def convert(path, write):
    src = open(path, encoding='utf-8').read()
    out, i, keys, skipped = [], 0, {}, []
    while i < len(src):
        m = LIT.search(src, i)
        if not m:
            out.append(src[i:])
            break
        out.append(src[i:m.start()])
        pre = m.group('pre') or ''
        j = m.end()
        buf = []
        while j < len(src):
            c = src[j]
            if c == '\\':
                buf.append(src[j:j + 2]); j += 2; continue
            if c == '"':
                break
            buf.append(c); j += 1
        raw = ''.join(buf)
        closing = j + 1 if j < len(src) else j
        if not HAN.search(raw):
            out.append(src[m.start():closing]); i = closing; continue
        exprs = re.findall(r'\{([^{}"\n]+)\}', raw) if pre.startswith('$') else []
        if any('"' in e or re.search(r':\s*[A-Za-z0-9#]', e) for e in exprs):
            skipped.append(raw[:70]); out.append(src[m.start():closing]); i = closing; continue
        key, args = raw, []
        for n, e in enumerate(exprs):
            key = key.replace('{' + e + '}', '{p%d}' % n, 1)
            args.append(('p%d' % n, e.strip()))
        key = unescape(key)
        keys.setdefault(key, raw)
        if args:
            call = 'Loc.F("%s", %s)' % (escape(key), ', '.join('("%s", %s)' % (a, b) for a, b in args))
        else:
            call = 'Loc.T("%s")' % escape(key)
        out.append(call)
        i = closing
    text = ''.join(out)
    if write and 'using TrayDeck.Core.I18n;' not in text:
        lines = text.split('\n')
        idx = max([k for k, l in enumerate(lines) if l.startswith('using ') and l.rstrip().endswith(';')] or [-1])
        lines.insert(idx + 1, 'using TrayDeck.Core.I18n;')
        text = '\n'.join(lines)
    if write:
        open(path, 'w', encoding='utf-8').write(text)
    return keys, skipped


def main():
    args = [a for a in sys.argv[1:] if not a.startswith('--')]
    write = '--check' not in sys.argv
    files = args or sorted(glob.glob(os.path.join(ROOT, 'windows/src/TrayDeck.Core/**/*.cs'), recursive=True)
                           + glob.glob(os.path.join(ROOT, 'windows/src/TrayDeck.Engine/*.cs')))
    catalogue = json.load(open(os.path.join(ROOT, 'i18n/en.json'), encoding='utf-8'))
    allkeys = {}
    for f in files:
        if not os.path.exists(f):
            continue
        keys, skipped = convert(f, write)
        allkeys.update(keys)
        if keys or skipped:
            print(f'{os.path.relpath(f, ROOT)}: {len(keys)} sentences, {len(skipped)} skipped')
    missing = sorted(k for k in allkeys if k not in catalogue)
    print(f'\n{len(allkeys)} sentences found, {len(missing)} still need en/ja/zh-CN entries:')
    for k in missing:
        print('  ' + k.replace('\n', '\\n'))
    if not write:
        print('\n(--check: nothing written)')


if __name__ == '__main__':
    main()
