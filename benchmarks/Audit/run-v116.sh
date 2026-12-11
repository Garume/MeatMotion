#!/bin/bash
# The audit as it was run up to v116 (manual, loop and w2 modes; main, validation, odd and small sets). Kept to
# reproduce those results; run.sh is the current plan. Players come from build.ps1 (Build-<backend>/Audit.exe).
#   ./run.sh [out-dir]          then: python summarize.py <out-dir>
# Every launch is listed in <out-dir>/plan.txt before the first one starts; summarize.py fails on any launch,
# row or value dump that is missing, and on any launch that did not exit with 0.
#   manual: ManualMotionDispatcher, sets main / validation / odd / small, 6 rounds, every backend
#   loop  : each library's default player-loop scheduler, no WithScheduler call (AUDIT_LOOP), same sets, 6 rounds
#   w2    : manual, main set, job workers limited to 2 for both libraries, IL2CPP and CoreCLR, 4 rounds
# In a round both libraries run in separate launches with the same workload order (AUDIT_SEED = round):
# meat first in even rounds, lit first in odd ones, so each goes first in half the rounds. The backend order
# rotates from round to round, and the modes alternate within a round.
cd "$(dirname "$0")"; O=${1:-runs/$(date +%Y%m%d-%H%M)}; mkdir -p "$O"
SOURCE=${SOURCE:-$(git -C . rev-parse HEAD 2>/dev/null || echo unknown)} # set SOURCE when the project is a copy outside the repository
# The MeatMotion package the players were built with: a copy in Packages/ or the repository's own.
MEAT=Packages/com.garume.meat-motion; [ -d "$MEAT" ] || MEAT=../../src/MeatMotion/Assets/MeatMotion
LIT=$(ls -d Library/PackageCache/com.annulusgames.lit-motion@* 2>/dev/null | head -1)
tree_hash() { (cd "$1" && find Runtime -name '*.cs' | LC_ALL=C sort | xargs sha256sum | sha256sum | cut -d' ' -f1); }
{
  echo "source $SOURCE"
  git -C . status --porcelain -- . ../../src/MeatMotion/Assets/MeatMotion/Runtime 2>/dev/null | sed 's/^/dirty /'
  echo "# sha256 of each file's bytes as built (line endings as checked out)"
  sha256sum Assets/Audit/*.cs Assets/Editor/*.cs
  echo "meatmotion-runtime $(tree_hash "$MEAT") ($MEAT)"
  echo "litmotion-runtime $( [ -n "$LIT" ] && tree_hash "$LIT") ($(grep -o 'lit-motion": "[^"]*' Packages/manifest.json))"
  echo "# tree hash: sha256 of the sorted list of sha256sum lines of Runtime/**/*.cs"
  powershell -NoProfile -Command "(Get-CimInstance Win32_Processor).Name; (Get-CimInstance Win32_OperatingSystem).Caption + ' ' + (Get-CimInstance Win32_OperatingSystem).BuildNumber; 'RAM ' + [math]::Round((Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory / 1GB) + ' GB'" 2>/dev/null
  grep m_EditorVersion: ProjectSettings/ProjectVersion.txt
} > "$O/meta.txt"

plan=()
add() { plan+=("$1 $2 $3 $4"); } # mode backend set round
BE=(Mono2x IL2CPP CoreCLR)
for k in 1 2 3 4 5 6; do
  for i in 0 1 2; do be=${BE[$(( (i + k - 1) % 3 ))]}
    for set in main validation odd small; do add manual $be $set $k; add loop $be $set $k; done
    if [ $k -le 4 ] && [ $be != Mono2x ]; then add w2 $be main $k; fi
  done
done
: > "$O/plan.txt"
for p in "${plan[@]}"; do set -- $p; if [ $(( $4 % 2 )) = 0 ]; then echo "$1 $2 $3 meat $4"; echo "$1 $2 $3 lit $4"; else echo "$1 $2 $3 lit $4"; echo "$1 $2 $3 meat $4"; fi; done >> "$O/plan.txt"

one() { # mode backend set lib round
  local mode=$1 be=$2 set=$3 lib=$4 k=$5 out=$O/$1-$2-$3-$4-$5 extra=()
  [ $mode = loop ] && extra+=(AUDIT_LOOP=1)
  [ $mode = w2 ] && extra+=(AUDIT_WORKERS=2)
  env "${extra[@]}" AUDIT_SOURCE=$SOURCE AUDIT_SET=$set AUDIT_SEED=$k AUDIT_CSV="$(cygpath -w "$out.csv")" AUDIT_DUMP="$(cygpath -w "$O/dump-$mode-$be-$set-$k")" \
    AUDIT_LIB=$lib AUDIT_BACKEND=$be AUDIT_WARM=0.5 AUDIT_WARMFRAMES=30 AUDIT_FRAMES=240 AUDIT_NOPEAK=1 \
    timeout 2400 ./Build-$be/Audit.exe -batchmode -nographics -logFile "$(cygpath -w "$out.log")" </dev/null >/dev/null 2>&1
  echo "$mode $be $set $lib $k exit=$? $(date +%H:%M:%S)" >> "$O/progress.txt"
}
while read -r mode be set lib k; do one $mode $be $set $lib $k; done < "$O/plan.txt"
