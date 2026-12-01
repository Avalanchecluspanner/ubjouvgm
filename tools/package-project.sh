#!/usr/bin/env bash
# Packages the Unity project into a ready-to-open ZIP without launching Unity.
# Usage: [PROJECT_NAME=Name] tools/package-project.sh [output.zip]
# Result: <name>.zip containing a single top-level folder with Assets/, Packages/, ProjectSettings/, README.txt.
set -euo pipefail

PROJECT_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
NAME="${PROJECT_NAME:-$(basename "$PROJECT_ROOT")}"
OUT="${1:-$(dirname "$PROJECT_ROOT")/${NAME}_$(date +%Y%m%d_%H%M).zip}"
case "$OUT" in /*) ;; *) OUT="$PWD/$OUT" ;; esac
mkdir -p "$(dirname "$OUT")"

command -v zip >/dev/null || { echo "error: 'zip' is required (apt install zip / brew install zip)" >&2; exit 1; }
for required in Assets Packages/manifest.json ProjectSettings/ProjectVersion.txt; do
  [ -e "$PROJECT_ROOT/$required" ] || { echo "error: missing $required — is this a Unity project root?" >&2; exit 1; }
done

STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT
ln -s "$PROJECT_ROOT" "$STAGE/$NAME"

rm -f "$OUT"
(
  cd "$STAGE"
  includes=("$NAME/Assets" "$NAME/Packages" "$NAME/ProjectSettings")
  for f in README.txt README.md .gitignore docs tools; do [ -e "$NAME/$f" ] && includes+=("$NAME/$f"); done
  zip -r -q -9 "$OUT" "${includes[@]}" \
    -x "*/Library/*" "*/Temp/*" "*/Logs/*" "*/obj/*" "*/Build/*" "*/Builds/*" "*/UserSettings/*" \
       "*/MemoryCaptures/*" "*/Recordings/*" "*/.git/*" "*/.vs/*" "*/.vscode/*" "*/.idea/*" "*/__MACOSX/*" \
       "*.csproj" "*.sln" "*.suo" "*.user" "*.userprefs" "*.pidb" "*.pdb" "*.mdb" "*.opendb" "*.tmp" \
       "*/.DS_Store" "*/Thumbs.db" "*/desktop.ini"
)

echo "Wrote $OUT ($(du -h "$OUT" | cut -f1), $(unzip -Z1 "$OUT" | grep -vc '/$') files)"
