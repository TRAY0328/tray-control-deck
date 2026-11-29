#!/usr/bin/env python3
"""Verifies the TRAY Control Deck language support without a JS/Android toolchain.

Surfaces
  studio   windows/src/TrayDeck.Studio/ui      (HTML UI in WebView2; i18n.js + i18n/en.*.js)
  android  android/app/src/main/assets/ui      (WebView UI; i18n.js + i18n/en.js)
  native   android/app/src/main/res            (values/ English default, values-ko/, values-en/)
  engine   windows/src/**.cs                   (L10n.T("…") dictionary in TrayDeck.Core/L10n.cs)

Checks
  1. every Korean UI string used by a surface has English text in that surface's dictionary
  2. no English entry is orphaned (a key nothing uses any more)
  3. placeholders {1},{2}… match between the Korean key and the English text
  4. within a surface no key is translated two different ways
  5. JS source sanity: comments/strings/templates terminate, brackets balance, every i18n(…)
     call starts with a string literal, and no Hangul is left outside i18n()/data-i18n
     (a line marked `i18n-key` may carry keys, `i18n-raw` reviewed endonyms)
  6. Android resources: XML well-formed, values/ and values-ko/ hold the same keys with the same
     format placeholders, the default is English, and every @string/… reference resolves
  7. every L10n.T("…") key in the C# sources exists in L10n.cs, and every entry is used
  8. nothing here needs Node, Java, Gradle or dotnet — it is pure Python

Exit status 0 only when every check passes.
"""
import glob
import os
import re
import sys
import xml.etree.ElementTree as ET

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
os.chdir(ROOT)
sys.path.insert(0, HERE)
import i18n_scan as scan  # noqa: E402

STUDIO = 'windows/src/TrayDeck.Studio/ui'
AUI = 'android/app/src/main/assets/ui'
RES = 'android/app/src/main/res'

SURFACES = {
    'studio': {
        'screens': [f'{STUDIO}/core.js', f'{STUDIO}/main.js', f'{STUDIO}/views.js', f'{STUDIO}/editor.js'],
        'html': f'{STUDIO}/index.html',
        'dicts': sorted(glob.glob(f'{STUDIO}/i18n/en.*.js')),
    },
    'android': {
        'screens': [f'{AUI}/app.js'],
        'html': f'{AUI}/index.html',
        'dicts': [f'{AUI}/i18n/en.js'],
    },
}
JS_EXTRA = [f'{STUDIO}/i18n.js', f'{AUI}/i18n.js', f'{STUDIO}/icons.js', f'{AUI}/icons.js']

failures, notes = [], []


def fail(msg):
    failures.append(msg)


def ok(msg):
    notes.append(msg)


def placeholders(s):
    return set(re.findall(r'\{(\d+)\}', s))


def load_dict(path):
    """Parses `'key': 'value',` lines of a generated dictionary module."""
    src = open(path, encoding='utf-8').read()
    entries, declared = {}, 0
    for line in src.split('\n'):
        if not line.startswith('  '):
            continue
        declared += 1
        m = re.match(r"^  ('(?:[^'\\]|\\.)*'): ('(?:[^'\\]|\\.)*'),$", line)
        if not m:
            fail(f'{path}: cannot parse dictionary line {line[:70]!r}')
            continue
        entries[scan.unjs(m.group(1)[1:-1])] = scan.unjs(m.group(2)[1:-1])
    if declared != len(entries):
        fail(f'{path}: {declared} lines but {len(entries)} unique keys')
    return entries


def keys_used(surface):
    spec = SURFACES[surface]
    used = set()
    for f in spec['screens']:
        used.update(scan.used_keys(open(f, encoding='utf-8').read()))
        used.update(marked_keys(f))
    if os.path.exists(spec['html']):
        src = open(spec['html'], encoding='utf-8').read()
        used.update(m.group(1) for m in re.finditer(r'data-i18n(?:-title|-aria|-ph)?="([^"]*)"', src))
    return used


def marked_keys(path):
    """Keys carried in data maps: Korean literals on a line marked i18n-key."""
    out = []
    for line in open(path, encoding='utf-8'):
        if 'i18n-key' not in line:
            continue
        for m in re.finditer(r"'((?:[^'\\]|\\.)*)'", line):
            text = m.group(1)
            if re.search(r'[\uac00-\ud7a3]', text):
                out.append(scan.unjs(text))
    return out


def check_surface(surface):
    spec = SURFACES[surface]
    entries, owners = {}, {}
    for path in spec['dicts']:
        for k, v in load_dict(path).items():
            if not v.strip():
                fail(f'{path}: empty translation for {k[:60]!r}')
            if k in owners and owners[k][1] != v:
                fail(f'{surface}: {k[:50]!r} translated differently in {owners[k][0]} and {path}')
            owners[k] = (path, v)
            entries[k] = v
    for k, v in entries.items():
        if placeholders(k) != placeholders(v):
            fail(f'{surface}: placeholder mismatch {k[:50]!r} → {v[:50]!r}')
    if not entries:
        fail(f'{surface}: no English dictionary entries')
    return entries


def check_js():
    files = JS_EXTRA + [f for s in SURFACES.values() for f in s['screens']]
    for path in files:
        if not os.path.exists(path):
            fail(f'{path}: missing')
            continue
        src = open(path, encoding='utf-8').read()
        toks = scan.tokenize(src)
        if ''.join(t.text for t in toks) != src:
            fail(f'{path}: tokenizer did not cover the whole file')
        for t in toks:
            if t.kind in ('sq', 'dq') and not t.text.endswith(t.text[0]):
                fail(f'{path}: unterminated string at offset {t.start}')
            if t.kind == 'tpl' and not t.text.endswith('`'):
                fail(f'{path}: unterminated template literal at offset {t.start}')
        pairs = {')': '(', ']': '[', '}': '{'}
        stack = []
        bad = False
        for t in toks:
            if t.kind != 'code':
                continue
            for ch in t.text:
                if ch in '([{':
                    stack.append(ch)
                elif ch in ')]}':
                    if not stack or stack.pop() != pairs[ch]:
                        fail(f'{path}: unbalanced {ch!r} near offset {t.start}')
                        bad = True
                        break
            if bad:
                break
        if not bad and stack:
            fail(f'{path}: {len(stack)} unclosed bracket(s) at end of file')
        for i, t in enumerate(toks):
            if t.kind == 'code' and re.search(r'(^|[^A-Za-z0-9_.$])i18n\(\s*$', t.text):
                j = i + 1
                while j < len(toks) and toks[j].kind == 'comment':
                    j += 1
                if j >= len(toks) or toks[j].kind not in ('sq', 'dq'):
                    fail(f'{path}: i18n() call at offset {t.end} has no string literal')
        for tk, key, _ in scan.candidates(src):
            line_start = src.rfind('\n', 0, tk.start) + 1
            line_end = src.find('\n', tk.end)
            line = src[line_start:line_end if line_end > 0 else len(src)]
            if 'i18n-key' in line or 'i18n-raw' in line:
                continue
            fail(f'{path}: untranslated literal {tk.text[:50]!r}')
    ok(f'{len(files)} JS files: tokenizer, bracket balance, i18n() calls, no stray Hangul')


def module_exports(src):
    """Names a module exports: `export const|function|class|let …` and `export { a, b as c }`."""
    names = set(re.findall(r'^export\s+(?:async\s+)?(?:function|const|let|var|class)\s+([A-Za-z0-9_$]+)', src, re.M))
    for m in re.finditer(r'^export\s*\{([^}]*)\}', src, re.M):
        for part in m.group(1).split(','):
            part = part.strip()
            if not part:
                continue
            names.add(part.split(' as ')[-1].strip())
    if re.search(r'^export\s+default', src, re.M):
        names.add('default')
    return names


def check_imports():
    """Every named import must exist in the module it comes from (catches a missing i18n import)."""
    files = [f for s in SURFACES.values() for f in s['screens']] + JS_EXTRA + \
            sorted(glob.glob(f'{STUDIO}/i18n/en.*.js')) + [f'{AUI}/i18n/en.js']
    checked = 0
    for path in files:
        if not os.path.exists(path):
            continue
        src = open(path, encoding='utf-8').read()
        pattern = r"""^import\s+(?:\{([^}]*)\}|([A-Za-z0-9_$]+))\s+from\s+['"]([^'"]+)['"]"""
        for m in re.finditer(pattern, src, re.M):
            names, default, target = m.group(1), m.group(2), m.group(3)
            if not target.startswith('.'):
                continue
            target_path = os.path.normpath(os.path.join(os.path.dirname(path), target))
            if not os.path.exists(target_path):
                fail(f'{path}: imports missing module {target}')
                continue
            exported = module_exports(open(target_path, encoding='utf-8').read())
            checked += 1
            wanted = [n.strip().split(' as ')[0].strip() for n in (names or '').split(',') if n.strip()]
            if default:
                wanted.append('default')
            for w in wanted:
                if w and w not in exported:
                    fail(f'{path}: imports {w!r} but {target} does not export it')
    ok(f'{checked} import statements resolve to existing, exported names')


def check_call_placeholders(path):
    """i18n('a {1} b', { 1: x }) — every {n} in the key must be supplied by the argument object."""
    src = open(path, encoding='utf-8').read()
    toks = scan.tokenize(src)
    for i, t in enumerate(toks):
        if t.kind != 'code' or not re.search(r'(^|[^A-Za-z0-9_.$])i18n\(\s*$', t.text):
            continue
        j = i + 1
        while j < len(toks) and toks[j].kind == 'comment':
            j += 1
        if j >= len(toks) or toks[j].kind not in ('sq', 'dq'):
            continue
        key = scan.unjs(scan.unq(toks[j].text))
        needed = set(re.findall(r'\{(\d+)\}', key))
        if not needed:
            continue
        # the argument object follows the key literal: i18n('…', { 1: …, 2: … })
        rest = src[toks[j].end:toks[j].end + 4000]
        if not re.match(r'\s*,\s*\{', rest):
            fail(f'{path}: {key[:40]!r} needs {sorted(needed)} but no argument object follows')
            continue
        depth, start = 0, rest.index('{')
        end, k = start, start
        while k < len(rest):
            if rest[k] == '{':
                depth += 1
            elif rest[k] == '}':
                depth -= 1
                if depth == 0:
                    end = k
                    break
            k += 1
        given = set(re.findall(r'(?:^|[,{])\s*(\d+)\s*:', rest[start:end]))
        if not needed <= given:
            fail(f'{path}: {key[:40]!r} needs {sorted(needed)} but supplies {sorted(given)}')


def check_used(surface, entries):
    used = keys_used(surface)
    missing = sorted(k for k in used if k not in entries)
    for k in missing[:40]:
        fail(f'{surface}: missing English text for {k[:70]!r}')
    if len(missing) > 40:
        fail(f'{surface}: … and {len(missing) - 40} more missing keys')
    orphan = sorted(k for k in entries if k not in used)
    for k in orphan[:40]:
        fail(f'{surface}: orphaned English entry {k[:70]!r}')
    ok(f'{surface}: {len(used)} keys used, {len(entries)} translated, '
       f'{len(missing)} missing, {len(orphan)} orphaned')
    return len(used)


def android_placeholders(s):
    return set(re.findall(r'%(?:\d+\$)?[a-zA-Z]', s))


def strings_of(path):
    return {el.get('name'): ''.join(el.itertext()) for el in ET.parse(path).getroot() if el.tag == 'string'}


def check_android_resources():
    base, ko, en = f'{RES}/values/strings.xml', f'{RES}/values-ko/strings.xml', f'{RES}/values-en/strings.xml'
    for p in (base, ko, en):
        if not os.path.exists(p):
            fail(f'{p}: missing')
            return 0
        try:
            ET.parse(p)
        except ET.ParseError as e:
            fail(f'{p}: not well-formed XML: {e}')
            return 0
    b, k, e = strings_of(base), strings_of(ko), strings_of(en)
    if set(b) != set(k):
        fail(f'values/ and values-ko/ disagree: {sorted(set(b) ^ set(k))[:8]}')
    if set(b) != set(e):
        fail(f'values/ and values-en/ disagree: {sorted(set(b) ^ set(e))[:8]}')
    if b != e:
        fail('values-en/ must repeat the English default exactly')
    for name, text in k.items():
        if name in b and android_placeholders(text) != android_placeholders(b[name]):
            fail(f'string {name}: placeholder mismatch ko {sorted(android_placeholders(text))} '
                 f'vs default {sorted(android_placeholders(b[name]))}')
    if any(re.search(r'[\uac00-\ud7a3]', t) for t in b.values()):
        fail('values/strings.xml is the English default and must not hold Korean')
    for f in glob.glob(f'{RES}/**/*.xml', recursive=True):
        for m in re.finditer(r'@string/([A-Za-z0-9_]+)', open(f, encoding='utf-8').read()):
            if m.group(1) not in b:
                fail(f'{f}: @string/{m.group(1)} is not defined')
    ok(f'Android resources: {len(b)} strings in values/, {len(k)} in values-ko/, {len(e)} in values-en/, '
       f'keys and placeholders match, references resolve')
    return len(b)


def check_csharp():
    l10n = 'windows/src/TrayDeck.Core/L10n.cs'
    if not os.path.exists(l10n):
        fail(f'{l10n}: missing')
        return 0
    src = open(l10n, encoding='utf-8').read()
    entries = {}
    for m in re.finditer(r'^\s*\["((?:[^"\\]|\\.)*)"\]\s*=\s*"((?:[^"\\]|\\.)*)",\s*$', src, re.M):
        entries[scan.unjs(m.group(1))] = scan.unjs(m.group(2))
    used = set()
    for f in glob.glob('windows/src/**/*.cs', recursive=True):
        code = open(f, encoding='utf-8').read()
        for m in re.finditer(r'L10n\.T\(\s*@?"((?:[^"\\]|\\.)*)"', code):
            used.add(scan.unjs(m.group(1)))
    missing = sorted(k for k in used if k not in entries)
    for k in missing[:30]:
        fail(f'engine: L10n.T({k[:60]!r}) has no English entry')
    orphan = sorted(k for k in entries if k not in used)
    for k in orphan[:30]:
        fail(f'engine: orphaned L10n entry {k[:60]!r}')
    for k in used:
        if k in entries and set(re.findall(r'\{(\d+)\}', k)) != set(re.findall(r'\{(\d+)\}', entries[k])):
            fail(f'engine: placeholder mismatch for {k[:50]!r}')
    ok(f'engine: {len(used)} L10n.T() keys used, {len(entries)} entries, '
       f'{len(missing)} missing, {len(orphan)} orphaned')
    return len(used)


def main():
    totals = {}
    for surface in SURFACES:
        entries = check_surface(surface)
        totals[surface] = (check_used(surface, entries), len(entries))
    check_js()
    check_imports()
    for surface in SURFACES:
        for f in SURFACES[surface]['screens']:
            if os.path.exists(f):
                check_call_placeholders(f)
    ok('placeholders in i18n(…) calls are all supplied')
    n_res = check_android_resources()
    n_cs = check_csharp()
    print('── results ──')
    for n in notes:
        print('  ok  ', n)
    for f in failures:
        print('  FAIL', f)
    print()
    for surface, (u, d) in totals.items():
        print(f'  {surface}: {u} keys / {d} English strings')
    print(f'  native resources: {n_res} strings · engine (C#): {n_cs} keys')
    print(f'{len(failures)} failure(s)')
    return 1 if failures else 0


if __name__ == '__main__':
    sys.exit(main())
