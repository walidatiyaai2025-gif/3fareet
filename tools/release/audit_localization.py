#!/usr/bin/env python3
"""EN/AR localization audit for 3Fareet (no Unity needed).

Checks, failing (exit 1) on any gap:
 1. RuntimeLocalization + ContentLocalization: En/Ar key parity,
    no duplicate keys, no blank values.
 2. Every literal RuntimeLocalization.Text/LogicalText("key") and
    ContentLocalization.Text/LogicalText("key") call site resolves.
 3. Dynamically built keys resolve: achievement ach_<id>[_desc] for
    every AchievementCatalog id, tutorial_* prompt keys,
    quality_desc_<tier> for low/mid/high/ultra, quality_<tier>,
    controls_* steering keys, settings row keys passed to Add*Row.
 4. MenuUiKit.L(arabic, english) call sites: both sides non-blank
    (interpolated strings count as present).
 5. LoadingTips: Arabic and English pools have equal, non-blank counts.

Run: python3 tools/release/audit_localization.py [--verbose]
"""
import glob
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SCRIPTS = os.path.join(ROOT, "unity_game", "Assets", "Afareet", "Scripts")
TABLES = {
    "RuntimeLocalization": os.path.join(SCRIPTS, "UI", "RuntimeLocalization.cs"),
    "ContentLocalization": os.path.join(
        SCRIPTS, "UI", "Content", "ContentLocalization.cs"),
}

problems = []
notes = []


def read(path):
    with open(path, encoding="utf-8") as f:
        return f.read()


def parse_table(path):
    """Return {'En': {key: value}, 'Ar': {...}} from dictionary literals.
    Values may be concatenated string literals; only blank-ness matters,
    so join the literal fragments."""
    src = read(path)
    tables = {}
    for name in ("En", "Ar"):
        m = re.search(
            r"Dictionary<string, string> " + name + r" = new\(\)\s*\{(.*?)\n        \};",
            src, re.S)
        if not m:
            problems.append(f"{path}: could not parse {name} table")
            tables[name] = {}
            continue
        body = m.group(1)
        entries = {}
        for em in re.finditer(r'\["([^"]+)"\]\s*=\s*(.*?)(?=,\s*\n\s*\[|\s*$)',
                              body, re.S):
            key, expr = em.group(1), em.group(2)
            fragments = re.findall(r'"((?:[^"\\]|\\.)*)"', expr)
            value = "".join(fragments)
            # decode \uXXXX / \n escapes for blank/identity checks
            try:
                value = value.encode("utf-8").decode("unicode_escape")
            except (UnicodeDecodeError, UnicodeEncodeError):
                pass
            if key in entries:
                problems.append(f"{path}: duplicate {name} key '{key}'")
            entries[key] = value
        tables[name] = entries
    return tables


def check_parity(name, tables):
    en, ar = tables["En"], tables["Ar"]
    for key in sorted(set(en) - set(ar)):
        problems.append(f"{name}: '{key}' missing Arabic")
    for key in sorted(set(ar) - set(en)):
        problems.append(f"{name}: '{key}' Arabic-only")
    for lang, table in tables.items():
        for key, value in table.items():
            if not value.strip():
                problems.append(f"{name}: blank {lang} value for '{key}'")
    untranslated = [k for k in en if k in ar and en[k] == ar[k]]
    if untranslated:
        notes.append(f"{name}: identical EN/AR (check intentional): "
                     + ", ".join(sorted(untranslated)))
    notes.append(f"{name}: {len(en)} EN / {len(ar)} AR keys")
    return en


def all_cs():
    return glob.glob(os.path.join(SCRIPTS, "**", "*.cs"), recursive=True)


def main():
    verbose = "--verbose" in sys.argv
    parsed = {name: parse_table(path) for name, path in TABLES.items()}
    keys = {name: set(check_parity(name, t)) for name, t in parsed.items()}

    # 2. literal call sites
    for path in all_cs():
        src = read(path)
        for table in TABLES:
            for key in re.findall(
                    table + r'\.(?:Text|LogicalText)\("([^"]+)"', src):
                if key not in keys[table]:
                    problems.append(
                        f"{os.path.relpath(path, ROOT)}: {table} key "
                        f"'{key}' not in table")

    # 3. dynamic keys
    ach_src = read(os.path.join(SCRIPTS, "UI", "Content", "Achievements.cs"))
    ach_ids = re.findall(r'new AchievementDefinition\("([^"]+)"', ach_src)
    for ach_id in ach_ids:
        for key in (f"ach_{ach_id}", f"ach_{ach_id}_desc"):
            if key not in keys["ContentLocalization"]:
                problems.append(f"achievement key '{key}' missing")
    notes.append(f"achievements: {len(ach_ids)} ids x2 keys checked")

    dynamic_content = (
        [f"quality_desc_{t}" for t in ("low", "mid", "high", "ultra")]
        + [f"quality_{t}" for t in ("low", "mid", "high", "ultra")]
        + ["controls_hybrid", "controls_touch", "controls_tilt",
           "tutorial_steer", "tutorial_steer_tilt", "tutorial_nitro",
           "tutorial_drift", "tutorial_checkpoint", "tutorial_done",
           "settings", "achievements", "leaderboards", "credits"])
    for key in dynamic_content:
        if key not in keys["ContentLocalization"]:
            problems.append(f"dynamic ContentLocalization key '{key}' missing")

    # settings row keys: Add*Row(..., "key", ...)
    overlay = read(os.path.join(
        SCRIPTS, "UI", "Content", "ContentScreensOverlay.cs"))
    for key in re.findall(r'Add\w+Row\([^)]*?"([a-z_]+)"', overlay, re.S):
        if key not in keys["ContentLocalization"]:
            problems.append(f"settings row key '{key}' missing")
    # main-menu content buttons
    menu = read(os.path.join(SCRIPTS, "UI", "Menu", "MainMenuOverlay.cs"))
    for key in re.findall(r'\(ContentScreen\.\w+, "([a-z_]+)"\)', menu):
        if key not in keys["ContentLocalization"]:
            problems.append(f"menu content key '{key}' missing")

    # 4. MenuUiKit.L pairs
    pair_count = 0
    for path in all_cs():
        src = read(path)
        for m in re.finditer(r'MenuUiKit\.L\(\s*(\$?"(?:[^"\\]|\\.)*")\s*,'
                             r'\s*(\$?"(?:[^"\\]|\\.)*")', src):
            pair_count += 1
            for side in m.groups():
                if not side.strip('$"').strip():
                    problems.append(
                        f"{os.path.relpath(path, ROOT)}: blank side in "
                        f"MenuUiKit.L pair {m.group(0)[:60]}")
    notes.append(f"MenuUiKit.L pairs checked: {pair_count} "
                 "(multi-line pairs counted by first literal)")

    # 5. LoadingTips pools
    tips = read(os.path.join(SCRIPTS, "UI", "Menu", "LoadingTips.cs"))
    counts = {}
    for pool in ("ArabicTips", "EnglishTips"):
        m = re.search(pool + r"\s*=\s*\{(.*?)\};", tips, re.S)
        entries = re.findall(r'"([^"]*)"', m.group(1)) if m else []
        counts[pool] = len(entries)
        if any(not e.strip() for e in entries):
            problems.append(f"LoadingTips {pool} has a blank tip")
    if counts.get("ArabicTips") != counts.get("EnglishTips"):
        problems.append(f"LoadingTips pool mismatch: {counts}")
    notes.append(f"LoadingTips: {counts}")

    for note in notes:
        print("  " + note)
    if problems:
        print(f"localization audit FAILED ({len(problems)} problems):")
        for problem in problems:
            print("  " + problem)
        return 1
    print("localization audit OK: EN/AR parity, all literal + dynamic "
          "keys resolve")
    if verbose:
        for name in TABLES:
            print(name, sorted(keys[name]))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
