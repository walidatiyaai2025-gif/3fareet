#!/usr/bin/env python3
"""Inventory the Unity EditMode test suite from source (no Unity needed).

Scans unity_game/Assets/Afareet/Tests/EditMode for [Test]/[TestCase]
methods, grouped by test assembly (nearest .asmdef). Use it to see what
a run SHOULD execute before invoking Unity, and to diff coverage after
adding tests.

  python3 tools/release/list_editmode_tests.py           # summary
  python3 tools/release/list_editmode_tests.py --full    # every test
  python3 tools/release/list_editmode_tests.py --markdown
"""
import glob
import json
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
TESTS_DIR = os.path.join(
    ROOT, "unity_game", "Assets", "Afareet", "Tests", "EditMode")


def assembly_for(path):
    folder = os.path.dirname(path)
    while folder.startswith(TESTS_DIR):
        asmdefs = glob.glob(os.path.join(folder, "*.asmdef"))
        if asmdefs:
            with open(asmdefs[0], encoding="utf-8") as f:
                return json.load(f)["name"]
        folder = os.path.dirname(folder)
    return "(none)"


def inventory():
    """assembly -> {file: [test names]}; TestCase rows counted."""
    result = {}
    for path in sorted(glob.glob(
            os.path.join(TESTS_DIR, "**", "*.cs"), recursive=True)):
        with open(path, encoding="utf-8") as f:
            src = f.read()
        names = []
        # [Test] / [TestCase(...)] possibly stacked, then the method.
        for m in re.finditer(
                r"((?:\s*\[(?:Test|TestCase)[^\]]*\]\s*)+)"
                r"(?:public\s+)?(?:static\s+)?"
                r"(?:void|IEnumerator|Task)\s+(\w+)\s*\(",
                src):
            attrs, name = m.group(1), m.group(2)
            cases = attrs.count("[TestCase")
            names.append(name if cases <= 1 else f"{name} x{cases} cases")
        if names:
            result.setdefault(assembly_for(path), {})[
                os.path.relpath(path, ROOT)] = names
    return result


def main():
    inv = inventory()
    total_files = sum(len(files) for files in inv.values())
    total_tests = sum(len(names) for files in inv.values()
                      for names in files.values())
    if "--markdown" in sys.argv:
        print("| Assembly | Files | Test methods |")
        print("|---|---|---|")
        for asm in sorted(inv):
            files = inv[asm]
            print(f"| {asm} | {len(files)} | "
                  f"{sum(len(n) for n in files.values())} |")
        print(f"| **Total** | **{total_files}** | **{total_tests}** |")
        return 0
    for asm in sorted(inv):
        files = inv[asm]
        count = sum(len(n) for n in files.values())
        print(f"{asm}: {count} test methods in {len(files)} files")
        if "--full" in sys.argv:
            for path in sorted(files):
                print(f"  {path}")
                for name in files[path]:
                    print(f"    - {name}")
    print(f"TOTAL: {total_tests} EditMode test methods "
          f"in {total_files} files, {len(inv)} assemblies")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
