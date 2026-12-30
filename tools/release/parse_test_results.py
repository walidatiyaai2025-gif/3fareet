#!/usr/bin/env python3
"""Summarize a Unity Test Framework results XML (NUnit format).

  python3 tools/release/parse_test_results.py <results.xml>

Prints totals and every failed test with its message; exit 1 if any
test failed/errored or the file is missing/unparseable, else 0.
"""
import sys
import xml.etree.ElementTree as ET


def main():
    if len(sys.argv) != 2:
        print(__doc__)
        return 2
    try:
        root = ET.parse(sys.argv[1]).getroot()
    except (OSError, ET.ParseError) as exc:
        print(f"cannot read results: {exc}")
        return 1

    # Unity writes <test-run total= passed= failed= skipped= ...>
    total = int(root.get("total", 0))
    passed = int(root.get("passed", 0))
    failed = int(root.get("failed", 0))
    skipped = int(root.get("skipped", 0))
    duration = root.get("duration", "?")
    print(f"EditMode results: {passed}/{total} passed, {failed} failed, "
          f"{skipped} skipped, {duration}s")

    failures = []
    for case in root.iter("test-case"):
        if case.get("result") in ("Failed", "Error"):
            message = ""
            failure = case.find("failure/message")
            if failure is not None and failure.text:
                message = failure.text.strip().splitlines()[0]
            failures.append((case.get("fullname", case.get("name")),
                             message))
    for name, message in failures:
        print(f"  FAIL {name}")
        if message:
            print(f"       {message}")
    if failed and not failures:
        print("  (failures reported in totals but no test-case detail)")
    return 1 if failed or failures else 0


if __name__ == "__main__":
    raise SystemExit(main())
