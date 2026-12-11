#!/bin/bash
# Writes <build dir>/sources.txt: what the player in that directory was built from (build.ps1 runs it before
# and after the build). run.sh copies it into each run's meta.txt and checks it against the tree it runs from.
#   ./stamp.sh Build-IL2CPP pre    before the build: writes .stamp-pre-Build-IL2CPP.txt
#   ./stamp.sh Build-IL2CPP        after the build: writes Build-IL2CPP/sources.txt, and fails if the sources
#                                  differ from the pre stamp (a file edited while the player was being built)
#   ./stamp.sh --sources           prints the source lines only (run.sh compares them with a build's)
# The source lines come from stamp_sources.py, which fails as a whole if anything cannot be read. sources.txt adds
# the backend (MEAT_BACKEND, from build.ps1), a hash of every file of the build (run.sh checks it again) and the
# time of its newest file.
set -o pipefail
cd "$(dirname "$0")" || exit 1
B=${1:?build directory, or --sources}
MEAT=Packages/com.garume.meat-motion; [ -d "$MEAT" ] || MEAT=../../src/MeatMotion/Assets/MeatMotion
sources() { py stamp_sources.py "$MEAT" "${MEAT_DEFINES:-}"; }
if [ "$B" = --sources ]; then sources; exit $?; fi
if [ "${2:-}" = pre ]; then sources > ".stamp-pre-$B.txt" || { rm -f ".stamp-pre-$B.txt"; exit 1; }; exit 0; fi
NOW=$(sources) || exit 1
[ -f ".stamp-pre-$B.txt" ] || { echo "no pre stamp for $B (build.ps1 writes one before the build)" >&2; exit 1; }
PRE=$(cat ".stamp-pre-$B.txt")
rm -f ".stamp-pre-$B.txt"
if [ "$NOW" != "$PRE" ]; then
  echo "the sources changed while $B was being built:" >&2
  diff <(echo "$PRE") <(echo "$NOW") >&2
  exit 1
fi
[ -n "${MEAT_BACKEND:-}" ] || { echo "MEAT_BACKEND is not set (build.ps1 sets it)" >&2; exit 1; }
ART=$(py stamp_sources.py --artifact "$B") || exit 1
NEWEST=$(find "$B" -type f ! -name sources.txt -printf '%TY-%Tm-%Td %TH:%TM:%TS\n' | sort | tail -1 | cut -c1-19) || exit 1
{
  echo "$NOW"
  echo "backend $MEAT_BACKEND"
  echo "artifact $ART"
  echo "built $NEWEST (newest file)"
} > "$B/sources.txt" || exit 1
cat "$B/sources.txt"
