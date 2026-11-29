#!/usr/bin/env python3
"""i18n string scanner / rewriter for the TRAY Control Deck HTML UIs.

Walks JavaScript source with a real tokenizer (comments, quotes, template literals with
nested ${...} expressions, regular-expression literals) and reports or wraps every string
literal that contains Hangul — i.e. every user-visible Korean string.

  python3 scripts/i18n_scan.py report  <files...>     # list candidates that are still unwrapped
  python3 scripts/i18n_scan.py keys    <files...>     # unique keys (placeholder form)
  python3 scripts/i18n_scan.py used    <files...>     # keys already used by i18n('…') calls
  python3 scripts/i18n_scan.py rewrite <files...>     # wrap Hangul literals with i18n(…)

Rewrite rules
  * plain literal          '설정'                     → i18n('설정')
  * template literal       `타일 ${n}개`              → i18n('타일 {1}개', { 1: n })
  * expressions inside ${} are rewritten first, innermost first, so nested templates and
    nested literals (`${x ? '예' : '아니오'}`) are translated as well
  * object-literal keys, import/export clauses and text that is already inside i18n(…) are left alone
"""
import json
import re
import sys

HANGUL = re.compile(r'[\uac00-\ud7a3]')


class Tok:
    __slots__ = ('kind', 'start', 'end', 'text')

    def __init__(self, kind, start, end, text):
        self.kind = kind      # 'code' | 'sq' | 'dq' | 'tpl' | 'comment'
        self.start = start
        self.end = end
        self.text = text

    def __repr__(self):
        return f'<{self.kind} {self.text[:28]!r}>'


def _regex_allowed(src, i):
    """A '/' starts a regex literal when the previous meaningful character cannot end an expression."""
    j = i - 1
    while j >= 0 and src[j] in ' \t\r\n':
        j -= 1
    if j < 0:
        return True
    prev = src[j]
    if prev in ')]}"':
        return False
    if prev.isalnum() or prev in '_$':
        return False        # division after an identifier/number
    return True


def tokenize(src):
    """Split JS source into code / string / comment tokens. Never raises."""
    out, i, n = [], 0, len(src)
    code_start = 0

    def flush(upto):
        nonlocal code_start
        if upto > code_start:
            out.append(Tok('code', code_start, upto, src[code_start:upto]))

    while i < n:
        c = src[i]
        if c == '/' and i + 1 < n and src[i + 1] == '/':
            flush(i)
            j = src.find('\n', i)
            j = n if j < 0 else j
            out.append(Tok('comment', i, j, src[i:j]))
            i = code_start = j
            continue
        if c == '/' and i + 1 < n and src[i + 1] == '*':
            flush(i)
            j = src.find('*/', i + 2)
            j = n if j < 0 else j + 2
            out.append(Tok('comment', i, j, src[i:j]))
            i = code_start = j
            continue
        if c == '/' and _regex_allowed(src, i):
            flush(i)
            j = i + 1
            in_class = False
            while j < n:
                ch = src[j]
                if ch == '\\':
                    j += 2
                    continue
                if ch == '[':
                    in_class = True
                elif ch == ']':
                    in_class = False
                elif ch == '/' and not in_class:
                    j += 1
                    while j < n and src[j].isalpha():
                        j += 1
                    break
                elif ch == '\n':
                    break
                j += 1
            out.append(Tok('code', i, j, src[i:j]))
            i = code_start = j
            continue
        if c in '"\'':
            flush(i)
            j = i + 1
            while j < n:
                if src[j] == '\\':
                    j += 2
                    continue
                if src[j] == c:
                    j += 1
                    break
                if src[j] == '\n':      # unterminated – stop at the newline
                    break
                j += 1
            kind = 'sq' if c == "'" else 'dq'
            out.append(Tok(kind, i, j, src[i:j]))
            i = code_start = j
            continue
        if c == '`':
            flush(i)
            j = i + 1
            depth = 0
            while j < n:
                ch = src[j]
                if ch == '\\':
                    j += 2
                    continue
                if depth == 0 and ch == '`':
                    j += 1
                    break
                if ch == '$' and j + 1 < n and src[j + 1] == '{':
                    depth += 1
                    j += 2
                    continue
                if depth and ch == '}':
                    depth -= 1
                    j += 1
                    continue
                j += 1
            out.append(Tok('tpl', i, j, src[i:j]))
            i = code_start = j
            continue
        i += 1
    flush(n)
    return out


def split_template(text):
    """'`a${x}b`' -> (['a', 'b'], ['x']) ; returns (None, None) when the literal is unterminated."""
    if not text.startswith('`'):
        return None, None
    body = text[1:-1] if text.endswith('`') and len(text) > 1 else text[1:]
    parts, exprs, cur, i, n = [], [], [], 0, len(body)
    while i < n:
        ch = body[i]
        if ch == '\\':
            cur.append(body[i:i + 2])
            i += 2
            continue
        if ch == '$' and i + 1 < n and body[i + 1] == '{':
            depth, j = 1, i + 2
            while j < n and depth:
                cj = body[j]
                if cj == '\\':
                    j += 2
                    continue
                if cj in '"\'':
                    q, j = cj, j + 1
                    while j < n and body[j] != q:
                        j += 2 if body[j] == '\\' else 1
                    j += 1
                    continue
                if cj == '`':
                    k, d2 = j + 1, 0
                    while k < n:
                        if body[k] == '\\':
                            k += 2
                            continue
                        if d2 == 0 and body[k] == '`':
                            k += 1
                            break
                        if body[k] == '$' and k + 1 < n and body[k + 1] == '{':
                            d2 += 1
                            k += 2
                            continue
                        if d2 and body[k] == '}':
                            d2 -= 1
                        k += 1
                    j = k
                    continue
                if cj == '{':
                    depth += 1
                elif cj == '}':
                    depth -= 1
                j += 1
            parts.append(''.join(cur))
            cur = []
            exprs.append(body[i + 2:j - 1])
            i = j
            continue
        cur.append(ch)
        i += 1
    parts.append(''.join(cur))
    return parts, exprs


def unq(text):
    return text[1:-1] if len(text) >= 2 else ''


_UNESC = {'n': '\n', 'r': '\r', 't': '\t', '\\': '\\', "'": "'", '"': '"', '`': '`'}


def unjs(text):
    """Turns a JS string literal body into the value the browser sees."""
    out, i = [], 0
    while i < len(text):
        if text[i] == '\\' and i + 1 < len(text):
            c = text[i + 1]
            out.append(_UNESC.get(c, '\\' + c))
            i += 2
        else:
            out.append(text[i])
            i += 1
    return ''.join(out)


_ESC = {'\\': '\\\\', '\n': '\\n', '\r': '\\r', '\t': '\\t', '\u2028': '\\u2028', '\u2029': '\\u2029'}


def jsesc(s, quote="'"):
    """Escapes a runtime string for a JS single-quoted literal (backslash, quote, control chars)."""
    return ''.join(_ESC.get(ch) or ('\\' + ch if ch == quote else ch) for ch in s)


def is_property_key(src, tok, toks, idx):
    """True when the literal sits in `{ key: … }` position."""
    j = tok.end
    while j < len(src) and src[j] in ' \t':
        j += 1
    if j >= len(src) or src[j] != ':':
        return False
    k = idx - 1
    while k >= 0 and toks[k].kind == 'comment':
        k -= 1
    if k < 0:
        return False
    prev = toks[k]
    if prev.kind != 'code':
        return False
    tail = prev.text.rstrip()
    return tail.endswith('{') or tail.endswith(',')


def _wrapped_before(toks, idx):
    k = idx - 1
    while k >= 0 and toks[k].kind == 'comment':
        k -= 1
    return k >= 0 and toks[k].kind == 'code' and re.search(r'(^|[^A-Za-z0-9_.$])i18n\(\s*$', toks[k].text) is not None


def rewrite(src):
    """Rewrites one JS source string. Returns (new_source, wrapped_count, skipped:[text])."""
    toks = tokenize(src)
    out, pos, wrapped, skipped = [], 0, 0, []
    last_code = None
    for idx, tk in enumerate(toks):
        out.append(src[pos:tk.start])
        pos = tk.end
        if tk.kind == 'comment' or not HANGUL.search(tk.text):
            out.append(tk.text)
            if tk.kind == 'code':
                last_code = tk.text
            continue
        if _wrapped_before(toks, idx) or is_property_key(src, tk, toks, idx):
            out.append(tk.text)
            if tk.kind == 'code':
                last_code = tk.text
            continue
        if tk.kind in ('sq', 'dq'):
            out.append('i18n(' + tk.text[0] + jsesc(unq(tk.text), tk.text[0]) + tk.text[0] + ')')
            wrapped += 1
            continue
        # template literal
        parts, exprs = split_template(tk.text)
        if parts is None:
            skipped.append(tk.text)
            out.append(tk.text)
            continue
        new_exprs = []
        for e in exprs:
            sub, w, sk = rewrite(e)
            wrapped += w
            skipped += sk
            new_exprs.append(sub.strip())
        key, vars_ = '', {}
        for i, p in enumerate(parts):
            key += unjs(p)
            if i < len(new_exprs):
                vars_[str(i + 1)] = new_exprs[i]
                key += '{%d}' % (i + 1)
        if not HANGUL.search(key):
            # nothing to translate: keep it a template, with any inner rewrites applied
            body = ''.join(p + (('${' + new_exprs[i] + '}') if i < len(new_exprs) else '') for i, p in enumerate(parts))
            out.append('`' + body + '`')
            continue
        args = ''
        if vars_:
            args = ', { ' + ', '.join(f'{k}: {v}' for k, v in vars_.items()) + ' }'
        out.append("i18n('" + jsesc(key) + "'" + args + ')')
        wrapped += 1
    out.append(src[pos:])
    return ''.join(out), wrapped, skipped


def used_keys(src):
    """Every literal that follows an `i18n(` call, as the browser sees it."""
    toks = tokenize(src)
    out = []
    for idx, tk in enumerate(toks):
        if tk.kind != 'code' or not re.search(r'(^|[^A-Za-z0-9_.$])i18n\(\s*$', tk.text):
            continue
        j = idx + 1
        while j < len(toks) and toks[j].kind == 'comment':
            j += 1
        if j < len(toks) and toks[j].kind in ('sq', 'dq'):
            out.append(unjs(unq(toks[j].text)))
    return out


def candidates(src):
    """Literals that still hold Hangul outside i18n(): (token, key, vars) — key uses {1},{2} placeholders."""
    found = []
    toks = tokenize(src)
    for idx, tk in enumerate(toks):
        if tk.kind in ('comment', 'code') or not HANGUL.search(tk.text):
            continue
        if _wrapped_before(toks, idx) or is_property_key(src, tk, toks, idx):
            continue
        if tk.kind == 'tpl':
            parts, exprs = split_template(tk.text)
            if parts is None:
                found.append((tk, None, None))
                continue
            key = ''.join(unjs(p) + (f'{{{i + 1}}}' if i < len(exprs) else '') for i, p in enumerate(parts))
            if HANGUL.search(key):
                found.append((tk, key, {str(i + 1): e for i, e in enumerate(exprs)}))
        else:
            found.append((tk, unjs(unq(tk.text)), {}))
    return found


def main():
    if len(sys.argv) < 3:
        print(__doc__)
        return 2
    mode, files = sys.argv[1], sys.argv[2:]
    if mode == 'report':
        total = 0
        for f in files:
            src = open(f, encoding='utf-8').read()
            cs = candidates(src)
            total += len(cs)
            print(f'--- {f}: {len(cs)} candidates')
            for tk, key, vars_ in cs:
                print('   ', (key if key is not None else '!! ' + tk.text[:60]).replace('\n', '\\n')[:150])
        print('total', total)
    elif mode == 'keys':
        keys = []
        for f in files:
            for tk, key, vars_ in candidates(open(f, encoding='utf-8').read()):
                if key is not None and key not in keys:
                    keys.append(key)
        print(json.dumps(keys, ensure_ascii=False, indent=0))
    elif mode == 'used':
        keys = []
        for f in files:
            for k in used_keys(open(f, encoding='utf-8').read()):
                if k not in keys:
                    keys.append(k)
        print(json.dumps(keys, ensure_ascii=False, indent=0))
    elif mode == 'rewrite':
        for f in files:
            src = open(f, encoding='utf-8').read()
            new, n, skipped = rewrite(src)
            open(f, 'w', encoding='utf-8').write(new)
            print(f'{f}: wrapped {n}, skipped {len(skipped)}')
            for s in skipped:
                print('   skipped:', s[:80])
    else:
        print(__doc__)
        return 2
    return 0


if __name__ == '__main__':
    sys.exit(main())
