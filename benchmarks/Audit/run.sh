#!/bin/bash
# Runs the audit (Git Bash on Windows). Players come from build.ps1 (Build-<backend>/Audit.exe next to this
# script; BUILD_SUFFIX picks Build-<backend><suffix>). Every build must come from the sources here now, so a build of an
# older MeatMotion (another tree) is refused: check that tree out, build it, and run from there.
#   ./run.sh [out-dir]          then: python summarize.py <out-dir>
# DEFINES: the -Defines the players were built with (empty by default); run.sh checks every build's sources.txt.
# The plan is plan-fable-2026-12-11 section 2 (records). Every launch is listed in <out-dir>/plan.txt before the
# first one starts; summarize.py fails on any launch, row or value dump that is missing, on any #error line
# (exceptions logged by the player, a workload whose values did not move) and on any launch that did not exit 0.
# Every launch uses each library's default player-loop scheduler (AUDIT_LOOP); there is no manual mode.
#   loop : sets ui (real uGUI components, 1-256), scale (gate rows, 2,048-64,000) and info (disclosed only),
#          several rows per launch in an order shuffled by the round; base (the setters alone) runs the ui set
#   loop : mix.<row>        one row of the 50,000-tween mixed set per launch (a fresh process each)
#   cold : cold.<row>.<n>   one ui row per launch at 16 and 256, timed frame by frame from creation
#   w1/w3/w7 (IL2CPP only, WORKER_ROUNDS rounds): the 64,000-tween scale rows and the two gate mix rows with
#          JobWorkerCount 1, 3 and 7 for both libraries, in place of the phones this machine is not
#   mem  : 64,000 and 128,000 Vector3 tweens (v3-ui.64000, v3-ui.128000), each in a fresh process: managed memory and
#          private bytes while they run and after; gate U3 judges the memory per tween at each size and what is kept
#          after the end; the 64,000 to 128,000 difference per tween is disclosed
#   alloc (Mono and IL2CPP, round 1): the ui, scale and info sets and the two gate mix rows with automatic GC off, which those runtimes need to
#          count allocations (AUDIT_ALLOC); CoreCLR counts them in every launch
# In a round both libraries run in separate launches with the same seed: meat first in even rounds, lit first in
# odd ones. The backend order rotates from round to round.
cd "$(dirname "$0")"; O=${1:-runs/$(date +%Y%m%d-%H%M)}
if [ -e "$O/plan.txt" ]; then echo "$O already holds a run: give a new directory" >&2; exit 1; fi
mkdir -p "$O"
# Only the variables set below reach the players.
for v in $(compgen -e | grep '^AUDIT_'); do unset "$v"; done
ROUNDS=${ROUNDS:-8}; INFO_ROUNDS=${INFO_ROUNDS:-$ROUNDS}; WORKER_ROUNDS=${WORKER_ROUNDS:-4}
BACKENDS=${BACKENDS:-"Mono2x IL2CPP CoreCLR"}; SETS=${SETS:-"ui scale info mix cold workers mem alloc"}; SUFFIX=${BUILD_SUFFIX:-}
SOURCE=${SOURCE:-$(git -C . rev-parse HEAD 2>/dev/null || echo unknown)} # set SOURCE when the project is a copy outside the repository
read -ra BE <<< "$BACKENDS"
# The settings must make a plan with launches: a known backend and set each, and at least one round.
for r in ROUNDS INFO_ROUNDS WORKER_ROUNDS; do [[ "${!r}" =~ ^[1-9][0-9]*$ ]] || { echo "$r must be 1 or more: ${!r}" >&2; exit 1; }; done
[ ${#BE[@]} -gt 0 ] || { echo "no backend in BACKENDS" >&2; exit 1; }
for be in "${BE[@]}"; do case $be in Mono2x|IL2CPP|CoreCLR) ;; *) echo "unknown backend: $be" >&2; exit 1 ;; esac; done
for s in $SETS; do case $s in ui|scale|info|mix|cold|workers|mem|alloc) ;; *) echo "unknown set: $s" >&2; exit 1 ;; esac; done
[ -n "$SETS" ] || { echo "no set in SETS" >&2; exit 1; }
# The LitMotion the project resolves now (the lock: version and commit), as stamp.sh writes it.
# Every build must come from the sources here now (stamp.sh --sources: MeatMotion's and LitMotion's runtime
# trees, the harness, the build script, the project settings, the editor; the defines must match DEFINES).
NOW=$(MEAT_DEFINES=${DEFINES:-} bash stamp.sh --sources) || { echo "stamp.sh --sources failed" >&2; exit 1; }
# Each build directory must hold a player of its own backend (the backend line) whose files are still the ones
# stamped after the build (the artifact line); the player also checks its compiled backend against AUDIT_BACKEND.
for be in "${BE[@]}"; do
  S="Build-$be$SUFFIX/sources.txt"
  [ -f "$S" ] || { echo "$S is missing: build with build.ps1" >&2; exit 1; }
  BUILT=$(grep -v -e '^built ' -e '^backend ' -e '^artifact ' "$S")
  [ "$BUILT" = "$NOW" ] || { echo "Build-$be$SUFFIX was built from other sources than these: build again" >&2; diff <(echo "$BUILT") <(echo "$NOW") >&2; exit 1; }
  [ "$(grep '^backend ' "$S")" = "backend $be" ] || { echo "Build-$be$SUFFIX holds a $(grep '^backend ' "$S" | cut -d' ' -f2) player" >&2; exit 1; }
  ART=$(py stamp_sources.py --artifact "Build-$be$SUFFIX") || exit 1
  [ "$(grep '^artifact ' "$S")" = "artifact $ART" ] || { echo "the files of Build-$be$SUFFIX changed after it was stamped: build again" >&2; exit 1; }
done
{
  echo "source $SOURCE"
  echo "build-suffix '$SUFFIX' rounds $ROUNDS info-rounds $INFO_ROUNDS worker-rounds $WORKER_ROUNDS backends $BACKENDS sets $SETS"
  git -C . status --porcelain -- . ../../src/MeatMotion/Assets/MeatMotion/Runtime 2>/dev/null | sed 's/^/dirty /'
  echo "# sha256 of each file's bytes as built (line endings as checked out)"
  sha256sum Assets/Audit/*.cs Assets/Editor/*.cs
  echo "# the sources each player was built from (stamp.sh, run by build.ps1 after the build)"
  for be in "${BE[@]}"; do sed "s/^/Build-$be$SUFFIX: /" "Build-$be$SUFFIX/sources.txt"; done
  powershell -NoProfile -Command "(Get-CimInstance Win32_Processor).Name; (Get-CimInstance Win32_OperatingSystem).Caption + ' ' + (Get-CimInstance Win32_OperatingSystem).BuildNumber; 'RAM ' + [math]::Round((Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory / 1GB) + ' GB'" 2>/dev/null
  grep m_EditorVersion: ProjectSettings/ProjectVersion.txt
} > "$O/meta.txt"

has() { [[ " $SETS " == *" $1 "* ]]; }
MIX=(mix50k-run mix50k-recreate mix50k-run-t3 mix50k-run-t1)
UI=(ui-fade ui-move ui-pulse ui-screen)
plan=()
pair() { # mode backend set round [base]
  local libs="meat lit"; [ $(( $4 % 2 )) = 1 ] && libs="lit meat"; [ -n "$5" ] && libs="$libs base"
  for lib in $libs; do plan+=("$1 $2 $3 $lib $4"); done
}
for (( k = 1; k <= ROUNDS; k++ )); do
  for (( i = 0; i < ${#BE[@]}; i++ )); do be=${BE[$(( (i + k - 1) % ${#BE[@]} ))]}
    has ui && pair loop $be ui $k base
    has scale && pair loop $be scale $k
    has info && [ $k -le $INFO_ROUNDS ] && pair loop $be info $k
    if has mix; then for r in "${MIX[@]}"; do pair loop $be mix.$r $k; done; fi
    if has cold; then for r in "${UI[@]}"; do for n in 16 256; do pair cold $be cold.$r.$n $k; done; done; fi
    if has mem && [ $k -le $WORKER_ROUNDS ]; then pair mem $be v3-ui.64000 $k; pair mem $be v3-ui.128000 $k; fi
    if has alloc && [ $k = 1 ] && [ $be != CoreCLR ]; then
      for st in ui scale info mix.mix50k-run mix.mix50k-recreate; do pair alloc $be $st $k; done
    fi
    if has workers && [ $be = IL2CPP ] && [ $k -le $WORKER_ROUNDS ]; then
      for w in 1 3 7; do pair w$w $be scale64k $k; pair w$w $be mix.mix50k-run $k; pair w$w $be mix.mix50k-recreate $k; done
    fi
  done
done
[ ${#plan[@]} -gt 0 ] || { echo "these settings select no launch (BACKENDS=$BACKENDS SETS=$SETS ROUNDS=$ROUNDS)" >&2; exit 1; }
printf '%s\n' "${plan[@]}" > "$O/plan.txt"
# summarize.py checks plan.txt against this count and hash (a launch taken out of the plan afterwards fails).
echo "plan ${#plan[@]} launches sha256 $(sha256sum "$O/plan.txt" | cut -d' ' -f1)" >> "$O/meta.txt"

one() { # mode backend set lib round
  local mode=$1 be=$2 set=$3 lib=$4 k=$5 out=$O/$1-$2-$3-$4-$5 extra=()
  case $set in
    mix.*) extra+=(AUDIT_SET=mix AUDIT_ONLY=${set#mix.}) ;;
    cold.*) local r=${set#cold.}; extra+=(AUDIT_SET=ui AUDIT_COLD=1 AUDIT_ONLY=${r%.*} AUDIT_N=${r##*.}) ;;
    scale64k) extra+=(AUDIT_SET=scale AUDIT_N=64000) ;;
    *) extra+=(AUDIT_SET=$set) ;;
  esac
  case $mode in w*) extra+=(AUDIT_WORKERS=${mode#w}) ;; alloc) extra+=(AUDIT_ALLOC=1) ;; mem) extra=(AUDIT_MEMORY=${set%%.*} AUDIT_N=${set#*.}) ;; esac
  env "${extra[@]}" AUDIT_LOOP=1 AUDIT_SOURCE=$SOURCE AUDIT_SEED=$k AUDIT_CSV="$(cygpath -w "$out.csv")" AUDIT_DUMP="$(cygpath -w "$O/dump-$mode-$be-$set-$k")" \
    AUDIT_LIB=$lib AUDIT_BACKEND=$be AUDIT_WARM=0.5 AUDIT_WARMFRAMES=30 AUDIT_FRAMES=240 \
    timeout 2400 ./Build-$be$SUFFIX/Audit.exe -batchmode -nographics -logFile "$(cygpath -w "$out.log")" </dev/null >/dev/null 2>&1
  local rc=$?
  echo "$mode $be $set $lib $k exit=$rc $(date +%H:%M:%S)" >> "$O/progress.txt"
  return $rc
}
failed=0
while read -r mode be set lib k; do one $mode $be $set $lib $k || failed=$((failed + 1)); done < "$O/plan.txt"
if [ $failed -gt 0 ]; then echo "$failed launches did not exit with 0 (progress.txt)" >&2; exit 1; fi
