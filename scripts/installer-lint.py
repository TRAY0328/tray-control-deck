#!/usr/bin/env python3
"""Static checks for installer/setup.nsi — the things makensis would only reveal on Windows.

There is no NSIS compiler on this machine, so the script verifies what can be verified from the file itself:

1. `Unicode true` and a DPI-aware manifest are present (Korean/Japanese/Chinese text and 125–200 % scaling).
2. Every `$(S_…)` string used anywhere is defined for all four languages.
3. Every `LangString` name is defined for all four languages (no half-translated dialog).
4. Every literal file the script installs or includes exists (skipping the ${APPDIR} payload, which is built separately).
5. `Section`/`SectionEnd`, `Function`/`FunctionEnd`, `!ifdef`/`!endif`, `!macro`/`!macroend` are balanced.
6. No `MUI_PAGE_LICENSE` pointing at Markdown (raw markup in a dialog) and no SMALLDESC (clipped descriptions).

    python3 scripts/installer-lint.py
"""
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
NSI = os.path.join(ROOT, 'installer', 'setup.nsi')
INST = os.path.dirname(NSI)
LANGS = ['LANG_KOREAN', 'LANG_ENGLISH', 'LANG_JAPANESE', 'LANG_SIMPCHINESE']


def strip_comments(text):
    return '\n'.join(line for line in text.split('\n') if not line.lstrip().startswith(';'))


def main():
    text = open(NSI, encoding='utf-8').read()
    code = strip_comments(text)
    problems = []

    if not re.search(r'^Unicode true', text, re.M):
        problems.append('missing: Unicode true')
    if not re.search(r'^ManifestDPIAware true', text, re.M):
        problems.append('missing: ManifestDPIAware true')
    if not re.search(r'^ManifestSupportedOS', text, re.M):
        problems.append('missing: ManifestSupportedOS')

    defined = {}
    for m in re.finditer(r'^LangString\s+(S_\w+)\s+\$\{(\w+)\}\s+', text, re.M):
        defined.setdefault(m.group(1), set()).add(m.group(2))
    for name in sorted(defined):
        missing = [l for l in LANGS if l not in defined[name]]
        if missing:
            problems.append(f'LangString {name} missing for {", ".join(missing)}')

    used = set(re.findall(r'\$\((S_\w+)\)', code))
    for name in sorted(used - set(defined)):
        problems.append(f'$(%s) is used but never defined' % name)

    for m in re.finditer(r'!include\s+"([^"]+)"', code):
        name = m.group(1)
        if '/' not in name and '\\' not in name:
            continue   # MUI2.nsh, LogicLib.nsh … come with NSIS, not with the repository
        if not os.path.isfile(os.path.join(INST, name.replace('\\', '/'))):
            problems.append('!include file not found: ' + name)
    for m in re.finditer(r'^\s*(?:File|MUI_WELCOMEFINISHPAGE_BITMAP|MUI_HEADERIMAGE_BITMAP|MUI_ICON|MUI_UNICON)\s+"([^"$]+)"', text, re.M):
        raw = m.group(1)
        if not os.path.isfile(os.path.join(INST, raw.replace('\\', '/'))):
            problems.append('file referenced but missing: ' + raw)

    for opener, closer in [(r'Section(?!End)', r'^SectionEnd'), (r'Function(?!End)', r'^FunctionEnd'), ('!macro ', '!macroend')]:
        opens = len(re.findall(r'^' + opener, code, re.M))
        closes = len(re.findall(r'^' + closer, code, re.M))
        if opens != closes:
            problems.append(f'{opener} ({opens}) and {closer} ({closes}) do not match')
    ifdefs = len(re.findall(r'^!if(n?def|)\b', code, re.M))
    endifs = len(re.findall(r'^!endif', code, re.M))
    if ifdefs != endifs:
        problems.append(f'!if/!ifdef ({ifdefs}) and !endif ({endifs}) do not match')

    if re.search(r'MUI_PAGE_LICENSE', code):
        problems.append('MUI_PAGE_LICENSE is used: the license page shows raw Markdown')
    if re.search(r'MUI_COMPONENTSPAGE_SMALLDESC', code):
        problems.append('MUI_COMPONENTSPAGE_SMALLDESC clips long translated descriptions')

    if problems:
        print('INSTALLER LINT FAILED')
        for p in problems:
            print('  -', p)
        return 1
    print(f'INSTALLER LINT OK — {len(defined)} LangStrings × {len(LANGS)} languages, {len(used)} strings used')
    return 0


if __name__ == '__main__':
    sys.exit(main())
