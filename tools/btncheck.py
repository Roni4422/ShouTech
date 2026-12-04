#!/usr/bin/env python3
"""Button-minimum audit (owner directive 2026-12-01).

Asserts the central button-minimum pass exists in BaseWin and that
every window whose bottom action bar statically exceeds six action
buttons is covered by it (derives BaseWin) or is a documented
exception. See docs/BUTTON_MINIMUM_STUDY.md.
"""
import os
import re
import sys

ROOT = os.path.join(os.path.dirname(__file__), "..")
VIEWS = os.path.join(ROOT, "app", "Views")
MAX_VISIBLE = 6

# Windows outside the central pass, with the reason recorded in
# docs/BUTTON_MINIMUM_STUDY.md.
EXCEPTIONS = {
    "PosWin": "POS touch surface; ButtonMinimumExempt override",
    "ComWin": "company-opening window; exempt by owner rule",
    "MWin": "main shell chrome, out of scope",
    "SplWin": "startup chain, no action bar",
    "LogWin": "startup chain, two buttons",
    "Lang": "startup chain, two buttons",
    "BkpWin": "standalone window, five buttons",
    "RestoreCoWin": "standalone window, three buttons",
}


def window_name(fn):
    return re.sub(r"\.(xaml\.cs|xaml|cs)$", "", os.path.basename(fn))


def bottom_count(txt):
    best = 0
    for m in re.finditer(r"BottomBar\(([^)]*)\)", txt, re.S):
        best = max(best, len([x for x in m.group(1).split(",") if x.strip()]))
    adds = {}
    for m in re.finditer(r"(\w+)\.Children\.Add\(\s*(_?\w*[Bb]tn\w*)\s*\)", txt):
        adds.setdefault(m.group(1), []).append(m.group(2))
    for m in re.finditer(r"foreach\s*\(var \w+ in new\[\]\s*\{([^}]+)\}\)\s*(\w+)\.Children\.Add", txt):
        adds.setdefault(m.group(2), []).extend(
            [x.strip() for x in m.group(1).split(",") if x.strip()])
    for name, items in adds.items():
        if re.search(r"bar|toolbar|action|cmd|bottom|button", name, re.I):
            best = max(best, len(items))
    return best


def main():
    failures = []
    basewin = open(os.path.join(VIEWS, "BaseWin.cs"), encoding="utf-8").read()
    if "ApplyButtonMinimum" not in basewin or f"MaxVisibleActionButtons = {MAX_VISIBLE}" not in basewin:
        failures.append("BaseWin button-minimum pass missing or cap changed")

    texts = {}
    for fn in sorted(os.listdir(VIEWS)):
        path = os.path.join(VIEWS, fn)
        if os.path.isdir(path) or not (fn.endswith(".cs") or fn.endswith(".xaml")):
            continue
        texts.setdefault(window_name(fn), "")
        texts[window_name(fn)] += open(path, encoding="utf-8", errors="ignore").read()

    over = []
    for win, txt in sorted(texts.items()):
        count = bottom_count(txt)
        if count <= MAX_VISIBLE:
            continue
        over.append((win, count))
        derives_base = re.search(rf"class {win}\b[^:]*:\s*BaseWin", txt) or ": BaseWin" in txt
        if win in EXCEPTIONS:
            continue
        if not derives_base:
            failures.append(f"{win}: {count} bottom buttons but not covered by BaseWin pass")

    poswin = texts.get("PosWin", "")
    if "ButtonMinimumExempt => true" not in poswin:
        failures.append("PosWin exemption override missing")

    print(f"windows over the static limit: {len(over)}")
    for win, count in over:
        print(f"  {win}: {count}")
    if failures:
        print("FAIL")
        for f in failures:
            print(" -", f)
        return 1
    print("PASS: every over-limit window is covered by the central pass or a documented exception")
    return 0


if __name__ == "__main__":
    sys.exit(main())
