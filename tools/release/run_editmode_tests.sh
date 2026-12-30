#!/usr/bin/env bash
# Run the 3Fareet Unity EditMode test suite headlessly.
#
# Usage:
#   tools/release/run_editmode_tests.sh [--filter <regex>] [--list]
#
# Unity discovery order:
#   1. $UNITY_PATH (full path to the Unity editor binary)
#   2. Unity Hub installs: ~/Unity/Hub/Editor/*/Editor/Unity (Linux),
#      /Applications/Unity/Hub/Editor/*/Unity.app/Contents/MacOS/Unity
#   3. `Unity` / `unity-editor` on PATH
# The project pins its editor version in
# unity_game/ProjectSettings/ProjectVersion.txt; a mismatched editor may
# reimport/upgrade the project, so prefer the pinned version.
#
# Exit code: Unity's test result (0 = all passed), or 2 when no Unity
# editor is found. Results XML + log land in artifacts/editmode/
# (gitignored). Windows: use run_editmode_tests.ps1.
set -u
cd "$(dirname "$0")/../.." || exit 2
ROOT="$(pwd)"
PROJECT="$ROOT/unity_game"
OUT="$ROOT/artifacts/editmode"
FILTER=""

while [ $# -gt 0 ]; do
  case "$1" in
    --filter) FILTER="${2:-}"; shift 2 ;;
    --list)
      python3 tools/release/list_editmode_tests.py --full
      exit 0 ;;
    *) echo "unknown arg: $1" >&2; exit 2 ;;
  esac
done

find_unity() {
  if [ -n "${UNITY_PATH:-}" ] && [ -x "$UNITY_PATH" ]; then
    echo "$UNITY_PATH"; return 0
  fi
  local pinned
  pinned="$(sed -n 's/^m_EditorVersion: //p' \
    "$PROJECT/ProjectSettings/ProjectVersion.txt" 2>/dev/null)"
  for candidate in \
    "$HOME/Unity/Hub/Editor/$pinned/Editor/Unity" \
    "/Applications/Unity/Hub/Editor/$pinned/Unity.app/Contents/MacOS/Unity" \
    "$HOME"/Unity/Hub/Editor/*/Editor/Unity \
    /Applications/Unity/Hub/Editor/*/Unity.app/Contents/MacOS/Unity; do
    if [ -x "$candidate" ]; then echo "$candidate"; return 0; fi
  done
  command -v Unity || command -v unity-editor || return 1
}

UNITY="$(find_unity)" || {
  echo "ERROR: no Unity editor found. Set UNITY_PATH to the editor" >&2
  echo "binary (pinned version: see unity_game/ProjectSettings/" >&2
  echo "ProjectVersion.txt). Test inventory without Unity:" >&2
  echo "  python3 tools/release/list_editmode_tests.py" >&2
  exit 2
}
echo "Unity: $UNITY"
python3 tools/release/list_editmode_tests.py || true

mkdir -p "$OUT"
RESULTS="$OUT/editmode-results.xml"
LOG="$OUT/editmode.log"
rm -f "$RESULTS"

ARGS=(-batchmode -nographics -projectPath "$PROJECT"
      -runTests -testPlatform EditMode
      -testResults "$RESULTS" -logFile "$LOG")
if [ -n "$FILTER" ]; then
  ARGS+=(-testFilter "$FILTER")
fi

echo "Running EditMode tests (log: $LOG) ..."
"$UNITY" "${ARGS[@]}"
STATUS=$?
echo "Unity exit code: $STATUS"

if [ -f "$RESULTS" ]; then
  python3 tools/release/parse_test_results.py "$RESULTS"
  PARSE_STATUS=$?
  # Trust the XML over the process code when both exist; a compile
  # error produces no XML and Unity's non-zero code stands.
  exit $PARSE_STATUS
fi
echo "No results XML produced — likely a compile error. Last log lines:" >&2
tail -n 40 "$LOG" >&2 2>/dev/null || true
exit $STATUS
