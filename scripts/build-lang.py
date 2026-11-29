#!/usr/bin/env python3
"""Builds ui/i18n/en.<group>.js from the Korean keys found in the UI sources.

Groups and their sources:
  common  core.js, main.js, index.html
  views   views.js
  editor  editor.js

English text is authored in scripts/lang-en.<group>.json as an index -> string map, where the
index is the position in the numbered dump produced by `--dump`. Keeping keys out of the JSON
means never retyping a Korean key (and never mistyping an escape sequence).

  python3 scripts/build-lang.py --dump         # numbered keys per group (authoring aid)
  python3 scripts/build-lang.py                # write the three dictionaries
"""
import glob
import json
import os
import re
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import i18n_scan as scan

UI = 'windows/src/TrayDeck.Studio/ui'
AUI = 'android/app/src/main/assets/ui'
GROUPS = {
    'common': [f'{UI}/core.js', f'{UI}/main.js', f'{UI}/index.html'],
    'views': [f'{UI}/views.js'],
    'editor': [f'{UI}/editor.js'],
    'android': [f'{AUI}/app.js', f'{AUI}/index.html'],
}
OUT_DIR = {'android': f'{AUI}/i18n'}


def html_keys(path):
    """Korean keys used by data-i18n* attributes in an HTML file."""
    if not path.endswith('.html'):
        return []
    src = open(path, encoding='utf-8').read()
    return [m.group(1) for m in re.finditer(r'data-i18n(?:-title|-aria|-ph)?="([^"]*)"', src)]


def marked_keys(path):
    """Keys carried in a data map: every Korean literal on a line marked i18n-key."""
    out = []
    for line in open(path, encoding='utf-8'):
        if 'i18n-key' not in line:
            continue
        for m in re.finditer(r"'((?:[^'\\]|\\.)*)'", line):
            text = m.group(1)
            if re.search(r'[\uac00-\ud7a3]', text):
                out.append(scan.unjs(text))
    return out


def keys_for(group):
    out = []
    for f in GROUPS[group]:
        if f.endswith('.html'):
            found = html_keys(f)
        else:
            src = open(f, encoding='utf-8').read()
            found = scan.used_keys(src) + marked_keys(f)
        for k in found:
            if k not in out:
                out.append(k)
    return out


def js_key(s):
    return js_val(s)


def js_val(s):
    """English text authored as plain text: escape backslashes, quotes and newlines."""
    return "'" + s.replace('\\', '\\\\').replace("'", "\\'").replace('\n', '\\n') + "'"


EMITTED = {}   # surface -> keys already written (one Korean string, one English string per surface)


def load_values(group):
    values = {}
    for extra in sorted(glob.glob(f'scripts/lang-en.{group}*.json')):
        values.update(json.load(open(extra, encoding='utf-8')))
    return values


def resolve_all():
    """key -> English, taken from whichever group already translated that key."""
    resolved, keys_by_group = {}, {}
    for g in GROUPS:
        keys_by_group[g] = keys_for(g)
        values = load_values(g)
        for i, k in enumerate(keys_by_group[g]):
            v = values.get(str(i))
            if v and k not in resolved:
                resolved[k] = v
    return keys_by_group, resolved


def build(group, keys, resolved=None):
    values = load_values(group)
    missing = [i for i, _ in enumerate(keys) if not values.get(str(i))]
    lines = [
        f'// English strings for the {group} UI module. Key = Korean source text.',
        '// Generated from the sources by scripts/build-lang.py — do not edit by hand except via',
        f'// scripts/lang-en.{group}.json (index -> English).',
        'export default {',
    ]
    dropped = 0
    surface = 'studio' if group in ('common', 'views', 'editor') else group
    emitted = EMITTED.setdefault(surface, set())
    for i, k in enumerate(keys):
        v = values.get(str(i)) or '' or (resolved or {}).get(k, '')
        if k in emitted:            # one Korean string = one English string, defined once
            dropped += 1
            continue
        emitted.add(k)
        lines.append(f'  {js_key(k)}: {js_val(v)},')
    lines.append('};')
    target = OUT_DIR.get(group, f'{UI}/i18n')
    os.makedirs(target, exist_ok=True)
    open(f'{target}/en.{group}.js' if group != 'android' else f'{target}/en.js', 'w', encoding='utf-8').write('\n'.join(lines) + '\n')
    return len(keys), len(missing), missing, dropped


def main():
    os.makedirs(f'{UI}/i18n', exist_ok=True)
    os.makedirs(f'{AUI}/i18n', exist_ok=True)
    if '--dump' in sys.argv:
        for g in GROUPS:
            print(f'== {g}')
            for i, k in enumerate(keys_for(g)):
                print(f'{i}\t{k}')
        return 0
    keys_by_group, resolved = resolve_all()
    for g in GROUPS:
        n, miss, missing_idx, dropped = build(g, keys_by_group[g], resolved)
        print(f'{g}: {n} keys, {n - miss} translated, {dropped} already defined earlier, '
              f'missing {missing_idx[:20]}')
    return 0


if __name__ == '__main__':
    sys.exit(main())
