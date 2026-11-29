"""Split C# class bodies into top-level members (rough but string/comment aware).

Usage as module: members(text, class_name) -> list of dicts
  {name, kind, start, end, text}
"""
import re
import sys
import json

IDENT = re.compile(r"[A-Za-z_][A-Za-z0-9_]*")


def scan(text):
    """Yield (index, char) for code chars only, skipping strings/comments/char literals."""
    i, n = 0, len(text)
    while i < n:
        c = text[i]
        nxt = text[i + 1] if i + 1 < n else ""
        if c == "/" and nxt == "/":
            j = text.find("\n", i)
            i = n if j == -1 else j
            continue
        if c == "/" and nxt == "*":
            j = text.find("*/", i + 2)
            i = n if j == -1 else j + 2
            continue
        if c == "'":
            # char literal
            j = i + 1
            while j < n and text[j] != "'":
                j += 2 if text[j] == "\\" else 1
            i = j + 1
            continue
        if c in "$@" or c == '"':
            # detect string prefix: $", @", $@", @$", ", also raw """ (rare, ignore)
            k = i
            verbatim = interp = False
            while k < n and text[k] in "$@":
                if text[k] == "@":
                    verbatim = True
                else:
                    interp = True
                k += 1
            if k < n and text[k] == '"':
                i = skip_string(text, k + 1, verbatim, interp)
                continue
            yield i, c
            i += 1
            continue
        yield i, c
        i += 1


def skip_string(text, i, verbatim, interp):
    n = len(text)
    depth = 0
    while i < n:
        c = text[i]
        if interp and c == "{":
            if i + 1 < n and text[i + 1] == "{" and depth == 0:
                i += 2
                continue
            depth += 1
            i += 1
            continue
        if interp and c == "}" and depth > 0:
            depth -= 1
            i += 1
            continue
        if depth > 0:
            # inside interpolation hole: may contain nested strings
            if c == '"':
                i = skip_string(text, i + 1, False, False)
                continue
            i += 1
            continue
        if verbatim:
            if c == '"':
                if i + 1 < n and text[i + 1] == '"':
                    i += 2
                    continue
                return i + 1
            i += 1
            continue
        if c == "\\":
            i += 2
            continue
        if c == '"':
            return i + 1
        if c == "\n":
            return i + 1
        i += 1
    return n


def find_class_body(text, class_name):
    """Return list of (body_start, body_end) for every `class class_name` occurrence."""
    spans = []
    code = dict(scan(text))
    for m in re.finditer(r"\bclass\s+" + class_name + r"\b", text):
        if m.start() not in code:
            continue
        # find next '{' in code
        j = m.end()
        while j < len(text) and not (text[j] == "{" and j in code):
            j += 1
        depth = 0
        for idx in sorted(k for k in code if k >= j):
            ch = code[idx]
            if ch == "{":
                depth += 1
            elif ch == "}":
                depth -= 1
                if depth == 0:
                    spans.append((j + 1, idx))
                    break
    return spans


def split_members(text, start, end):
    members = []
    depth = 0
    paren = 0
    seg_start = start
    for idx, ch in scan(text):
        if idx < start:
            continue
        if idx >= end:
            break
        if ch == "(":
            paren += 1
        elif ch == ")":
            paren -= 1
        elif ch == "{":
            depth += 1
        elif ch == "}":
            depth -= 1
            if depth == 0 and paren == 0:
                # end of a block member unless followed by `= ...;` (property init) or `;`
                rest = text[idx + 1: idx + 200]
                if re.match(r"\s*(=|;)", rest) and not re.match(r"\s*;\s*$", rest[:1]):
                    continue
                members.append((seg_start, idx + 1))
                seg_start = idx + 1
        elif ch == ";" and depth == 0 and paren == 0:
            members.append((seg_start, idx + 1))
            seg_start = idx + 1
    out = []
    for s, e in members:
        chunk = text[s:e]
        name, kind = member_name(chunk)
        out.append({"name": name, "kind": kind, "start": s, "end": e, "text": chunk})
    return out


def strip_comments(chunk):
    keep = [False] * len(chunk)
    for i, _ in scan(chunk):
        keep[i] = True
    # keep string contents too for header parsing? not needed
    return "".join(c if keep[i] else " " for i, c in enumerate(chunk))


def member_name(chunk):
    code = strip_comments(chunk)
    code = re.sub(r"^\s*#.*$", " ", code, flags=re.M)  # preprocessor
    code = re.sub(r"\[[^\[\]]*(\[[^\[\]]*\][^\[\]]*)*\]", " ", code, count=0) if code.lstrip().startswith("[") else code
    head = code.split("{")[0].split("=>")[0]
    # method: name before first '(' (handles generics)
    m = re.search(r"([A-Za-z_][A-Za-z0-9_]*)\s*(<[^()]*>)?\s*\(", head)
    if m and not re.search(r"\b(class|struct|enum|record|interface)\b", head[: m.start()]):
        # make sure it's not a field initializer like `= new Foo(`
        pre = head[: m.start()]
        if "=" not in pre:
            return m.group(1), "method"
    m = re.search(r"\b(class|struct|enum|record|interface)\s+([A-Za-z_][A-Za-z0-9_]*)", head)
    if m:
        return m.group(2), "type"
    # field / property: last identifier before '=' or ';' or '{'
    h = re.split(r"[=;{]", code)[0]
    ids = IDENT.findall(h)
    if ids:
        return ids[-1], "field"
    return None, "other"


def members(text, class_name):
    res = []
    for s, e in find_class_body(text, class_name):
        res.extend(split_members(text, s, e))
    return res


if __name__ == "__main__":
    t = open(sys.argv[1], encoding="utf-8-sig").read()
    ms = members(t, sys.argv[2])
    for m in ms:
        print(m["kind"], m["name"], m["text"].count("\n"))
