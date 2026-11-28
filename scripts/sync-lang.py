#!/usr/bin/env python3
"""Keeps scripts/lang-en.<group>.json in step with the sources.

Index-based value files are convenient to author but break when a key is inserted: every later
index moves. This script re-anchors them by *key*:

  1. parse the dictionaries that are on disk (key → English) — the previously agreed wording
  2. add scripts/lang-en.by-key.json (a hand-kept key → English map)
  3. write scripts/lang-en.<group>.json for the current key order
  4. print the keys that still need English, with their indices

Run it after any UI change, then `python3 scripts/build-lang.py` and `verify-i18n.py`.
"""
import glob
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
os.chdir(os.path.dirname(HERE))
sys.path.insert(0, HERE)
import i18n_scan as scan  # noqa: E402
import importlib.util


def load_builder():
    spec = importlib.util.spec_from_file_location('build_lang', os.path.join(HERE, 'build-lang.py'))
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod


def known_english(builder):
    known = {}
    for path in glob.glob(builder.UI + '/i18n/en.*.js') + [builder.AUI + '/i18n/en.js']:
        if not os.path.exists(path):
            continue
        for line in open(path, encoding='utf-8'):
            if not line.startswith('  '):
                continue
            parts = line.rstrip('\n')[2:].split("': '")
            if len(parts) < 2:
                continue
            k = parts[0][1:]
            v = parts[-1]
            if v.endswith("',"):
                v = v[:-2]
            known.setdefault(scan.unjs(k), scan.unjs(v))
    bykey = os.path.join(HERE, 'lang-en.by-key.json')
    if os.path.exists(bykey):
        for k, v in json.load(open(bykey, encoding='utf-8')).items():
            known.setdefault(scan.unjs(k), scan.unjs(v))
    return known


def main():
    builder = load_builder()
    known = known_english(builder)
    pending = {}
    for group in builder.GROUPS:
        keys = builder.keys_for(group)
        values, missing = {}, []
        for i, k in enumerate(keys):
            if k in known:
                values[str(i)] = known[k]
            else:
                missing.append(i)
        path = os.path.join(HERE, f'lang-en.{group}.json')
        old = json.load(open(path, encoding='utf-8')) if os.path.exists(path) else {}
        # keep hand-written text for keys that are still missing from the known map
        for i in missing:
            if str(i) in old and old[str(i)].strip() and keys[i] not in known:
                values[str(i)] = old[str(i)]
        json.dump(values, open(path, 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
        still = [i for i in missing if str(i) not in values or not values[str(i)].strip()]
        pending[group] = [(i, keys[i]) for i in still]
        print(f'{group}: {len(keys)} keys, {len(values)} with English, {len(pending[group])} to translate')
    for group, items in pending.items():
        for i, k in items:
            print(f'  {group}\t{i}\t{k[:100]!r}')
    return 0


if __name__ == '__main__':
    sys.exit(main())
