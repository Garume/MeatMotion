#!/bin/bash
# Writes <build dir>/sources.txt: what the player in that directory was built from (build.ps1 runs it before
# and after the build). run.sh copies it into each run's meta.txt and checks it against the tree it runs from.
#   ./stamp.sh Build-IL2CPP pre    before the build: writes .stamp-pre-Build-IL2CPP.txt
#   ./stamp.sh Build-IL2CPP        after the build: writes Build-IL2CPP/sources.txt, and fails if the sources
#                                  differ from the pre stamp (a file edited while the player was being built)
#   ./stamp.sh --sources           prints the source lines only (run.sh compares them with a build's)
# tree hash: sha256 of the sorted list of sha256sum lines of Runtime/**/*.cs
cd "$(dirname "$0")"
B=${1:?build directory, or --sources}
MEAT=Packages/com.garume.meat-motion; [ -d "$MEAT" ] || MEAT=../../src/MeatMotion/Assets/MeatMotion
tree_hash() {
  local files
  files=$(cd "$1" && find Runtime -name '*.cs' 2>/dev/null | LC_ALL=C sort)
  [ -n "$files" ] || { echo "no Runtime/**/*.cs under $1" >&2; return 1; }
  (cd "$1" && echo "$files" | xargs sha256sum | sha256sum | cut -d' ' -f1)
}
sources() {
  local lock lits meat lit
  # The LitMotion the project resolved (the lock: version and commit), and its one copy in the PackageCache.
  lock=$(py -c "import json;d=json.load(open('Packages/packages-lock.json',encoding='utf-8'))['dependencies']['com.annulusgames.lit-motion'];print(d['version']+' '+d.get('hash',''))") && [ -n "$lock" ] ||
    { echo "could not read LitMotion from Packages/packages-lock.json (open the project once so Unity resolves the packages)" >&2; return 1; }
  # The commit the manifest asks for must be the one the lock resolved (Unity resolves again when it next opens).
  local want
  want=$(grep -o '"com.annulusgames.lit-motion": *"[^"]*' Packages/manifest.json | grep -o '#[0-9a-f]*$' | tr -d '#')
  [ -n "$want" ] && [ "$want" = "${lock##* }" ] ||
    { echo "Packages/manifest.json asks for LitMotion ${want:-(no commit)}, the lock has ${lock##* }: open the project so Unity resolves it" >&2; return 1; }
  lits=(Library/PackageCache/com.annulusgames.lit-motion@*)
  [ ${#lits[@]} = 1 ] && [ -d "${lits[0]}" ] || { echo "expected one LitMotion in Library/PackageCache: ${lits[*]}" >&2; return 1; }
  meat=$(tree_hash "$MEAT") || return 1
  lit=$(tree_hash "${lits[0]}") || return 1
  echo "meatmotion $(grep -o '"version": "[^"]*' "$MEAT/package.json" | cut -d'"' -f4) runtime $meat"
  echo "litmotion $lock runtime $lit"
  echo "harness $(cat Assets/Audit/*.cs | sha256sum | cut -d' ' -f1)"
  echo "buildscript $(cat Assets/Editor/*.cs | sha256sum | cut -d' ' -f1)"
  # The project settings without the two blocks AuditBuild.Build writes for each player (the scripting backend,
  # which the build directory names, and the define symbols, the defines line below).
  echo "projectsettings $(py -c "
import re,sys
s=open('ProjectSettings/ProjectSettings.asset',encoding='utf-8').read().replace(chr(13)+chr(10),chr(10))
s=re.sub(r'(?m)^  (scriptingBackend|scriptingDefineSymbols):'+chr(10)+r'(    .*'+chr(10)+r')*','',s)
sys.stdout.write(s)" | sha256sum | cut -d' ' -f1)"
  echo "editor $(grep m_EditorVersion: ProjectSettings/ProjectVersion.txt | cut -d' ' -f2)"
  echo "defines '${MEAT_DEFINES:-}'"
}
if [ "$B" = --sources ]; then sources; exit $?; fi
if [ "${2:-}" = pre ]; then sources > ".stamp-pre-$B.txt" || exit 1; exit 0; fi
NOW=$(sources) || exit 1
[ -f ".stamp-pre-$B.txt" ] || { echo "no pre stamp for $B (build.ps1 writes one before the build)" >&2; exit 1; }
PRE=$(cat ".stamp-pre-$B.txt")
rm -f ".stamp-pre-$B.txt"
if [ "$NOW" != "$PRE" ]; then
  echo "the sources changed while $B was being built:" >&2
  diff <(echo "$PRE") <(echo "$NOW") >&2
  exit 1
fi
{
  echo "$NOW"
  echo "built $(find "$B" -type f -printf '%TY-%Tm-%Td %TH:%TM:%TS\n' | sort | tail -1 | cut -c1-19) (newest file)"
} > "$B/sources.txt"
cat "$B/sources.txt"
