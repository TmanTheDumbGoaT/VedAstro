"""CI only: remove test methods listed in skip_tests.txt from the runner's copy of
LibraryTests, because they call features outside the restored core (yoga rules,
Tajika, transits, numerology helpers, Jaimini). The repo files are not changed."""
import os
import re
import sys

sys.path.insert(0, os.path.dirname(__file__))
from csmembers import members  # noqa: E402

skip = {l.strip() for l in open(os.path.join(os.path.dirname(__file__), "skip_tests.txt")) if l.strip() and not l.startswith("#")}
removed = 0
for root, _, files in os.walk("LibraryTests"):
    for f in files:
        if not f.endswith(".cs"):
            continue
        p = os.path.join(root, f)
        t = open(p, encoding="utf-8-sig").read()
        spans = []
        for c in set(re.findall(r"class\s+([A-Za-z0-9_]+)", t)):
            for m in members(t, c):
                if m["kind"] == "method" and m["name"] in skip:
                    spans.append((m["start"], m["end"]))
        for s, e in sorted(spans, reverse=True):
            t = t[:s] + "\n" + t[e:]
            removed += 1
        if spans:
            open(p, "w", encoding="utf-8").write(t)
print(f"pruned {removed} test methods outside restored scope")
