#!/bin/bash
# Runs the audit as it was run for the published results (Git Bash on Windows). Players come from build.ps1.
#   ./run.sh [out-dir]          then: python summarize.py <out-dir>
# manual: ManualMotionDispatcher, main, validation and odd sets, 5 rounds, every backend
# loop  : each library's default player-loop scheduler (AUDIT_LOOP), main set, 3 rounds, every backend
# w2    : manual, main set, job workers limited to 2 for both, CoreCLR, 3 rounds
# Each round runs both libraries, meat first in even rounds and lit first in odd ones, with the same
# workload order (AUDIT_SEED = round). Values are dumped for compare.py / summarize.py.
cd "$(dirname "$0")"; O=${1:-runs/$(date +%Y%m%d-%H%M)}; mkdir -p "$O"
{ echo "source $(git rev-parse HEAD 2>/dev/null)"; sha256sum Assets/Audit/*.cs; } > "$O/meta.txt"
one() { # mode backend lib round set
  local mode=$1 be=$2 lib=$3 k=$4 set=$5 out=$O/$1-$2-$5-$3-$4 extra=()
  [ $mode = loop ] && extra+=(AUDIT_LOOP=1)
  [ $mode = w2 ] && extra+=(AUDIT_WORKERS=2)
  env "${extra[@]}" AUDIT_SET=$set AUDIT_SEED=$k AUDIT_CSV="$(cygpath -w "$out.csv")" AUDIT_DUMP="$(cygpath -w "$O/dump-$mode-$be-$set-$k")" \
    AUDIT_LIB=$lib AUDIT_BACKEND=$be AUDIT_WARM=0.5 AUDIT_WARMFRAMES=30 AUDIT_FRAMES=240 AUDIT_NOPEAK=1 \
    timeout 2400 ./Build-$be/Audit.exe -batchmode -nographics -logFile "$(cygpath -w "$out.log")" >/dev/null 2>&1
  echo "$mode $be $set $lib $k exit=$?" >> "$O/progress.txt"
}
pair() { if [ $(( $3 % 2 )) = 0 ]; then one $1 $2 meat $3 $4; one $1 $2 lit $3 $4; else one $1 $2 lit $3 $4; one $1 $2 meat $3 $4; fi; }
for k in 1 2 3 4 5; do for be in Mono2x IL2CPP CoreCLR; do pair manual $be $k main; pair manual $be $k validation; pair manual $be $k odd; done; done
for k in 1 2 3; do for be in Mono2x IL2CPP CoreCLR; do pair loop $be $k main; done; done
for k in 1 2 3; do pair w2 CoreCLR $k main; done
