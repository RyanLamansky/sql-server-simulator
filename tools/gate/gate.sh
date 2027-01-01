#!/usr/bin/env bash
# The full gate: what a commit passes before it is pushed. README.md says why each part is there.
#
#   bash tools/gate/gate.sh [--only <part>[,<part>…]] [--keep] [<commit>]
#
# Without a commit it takes the checkout as it stands, uncommitted and untracked
# files included. Either way it builds and runs in worktrees of its own under
# $TMPDIR, removed at the end unless --keep is given, so the checkout can be
# edited meanwhile. The parts: debug release transcripts grammar replay races
# scenarios stress.
#
# The last line says how it ended, and the exit status with it:
#   0  GATE COMPLETE, or GATE PARTS PASSED under --only
#   1  GATE FAILED: <parts>
#   2  GATE PASSED BUT FOR <parts>, which had no data to run on
#
# SLT_DATA   the sqllogictest data directory, as for tools/sqllogictest/replay.sh
# GATE_SEED  the number a gate printed in its first line, to have its races and its stress run again
set -uo pipefail

# How many seeds each race is given: fewer where one costs more. One not listed gets 1000.
declare -A SEEDS=(
    [RolledBackWrites_NeverShow]=2000 [KeysPutBack_AreMetOnce]=2000 [Increments_AllLand]=2000 [SerializableReads_Repeat]=2000
    [SnapshotIncrements_AllLand]=1500 [QueuedRows_AreTakenOnce]=1500 [Upserts_AllLand]=1500 [Keys_StayUnique]=1500
    [Children_KeepTheirParents]=1500 [Edges_KeepTheirNodes]=1500 [Cursors_MeetRolledBackRowsOnce]=1500 [LargeValues_StayTheirRows]=1500
    [IndexedViews_StayUnique]=1500 [JoinViews_StayUnique]=1500 [CascadeBesideItsLike_StaysUnique]=1500
    [RowsPutBack_AreFoundByEveryWrite]=600 [WritesOfARange_MeetEveryRowMovedOn]=600
    [KeysMovedAndBack_AreMetOnce]=500 [RowsOutOfRangeAndBack_AreMetOnce]=500 [Writes_MeetAMovedRowOnce]=500
)
PARTS=(debug release transcripts grammar replay races scenarios stress)

usage() { echo "usage: gate.sh [--only <part>[,<part>…]] [--keep] [<commit>]    parts: ${PARTS[*]}" >&2; exit 1; }
tell() { tee -a "$logs/gate.log"; }
say() { echo "[${SECONDS}s] $*" | tell; }
fail() { echo "$1" >> "$logs/failed"; }
skip() { echo "$1" >> "$logs/skipped"; say "$1 skipped: $2"; }
wanted() { local part; for part; do [[ " ${only[*]} " == *" $part "* ]] && return; done; return 1; }

# In the background and waited for, since a trap runs during a wait but not during a command.
stage() { "$@" & wait $!; }

# By parent rather than by name: a name matches other people's processes, and the shell that asks.
descendants() { local child; for child in $(pgrep -P "$1"); do echo "$child"; descendants "$child"; done; }

cleanup() {
    trap - EXIT HUP INT TERM
    # shellcheck disable=SC2046 # One word for each process.
    kill $(descendants $$) 2> /dev/null
    wait
    if [ -n "$keep" ]; then
        say "worktrees kept in $work; git worktree remove --force takes each away"
        return
    fi
    for tree in debug release; do
        [ ! -d "$work/$tree" ] || git -C "$repo" worktree remove --force "$work/$tree"
    done
    rm -rf "$work"
}

verdict() { # <exit status> <last line>
    cleanup
    echo "$2, ${SECONDS}s, logs in $logs" | tell
    exit "$1"
}

# The checkout as a commit no branch names, written through an index of its own.
snapshot() {
    cp "$(git rev-parse --git-path index)" "$work/index"
    export GIT_INDEX_FILE="$work/index"
    git add -A && tree=$(git write-tree) || return
    if [ "$tree" = "$(git rev-parse 'HEAD^{tree}')" ]; then
        git rev-parse HEAD
    else
        git -c user.name=gate -c user.email=gate@localhost commit-tree -p HEAD -m "the working tree over $(git rev-parse --short HEAD)" "$tree"
    fi
}

# One configuration after the other: side by side they took as long and 2 GB more (measured 2026-12-28 on 20 threads).
builds() {
    local tree log
    for tree in "${trees[@]}"; do
        log="$logs/build-$tree.log"
        (cd "$work/$tree" && dotnet build -c "${tree^}") > "$log" 2>&1 && continue
        say "the $tree build failed"
        grep -aE ' error ' "$log" | sed "s|$work/$tree/||g" | sort -u | cut -c1-240 | head | tell
        fail "build-$tree"
        return
    done
    say built
}

suite() { # <worktree> <project>
    local began=$SECONDS log="$logs/$1-$2.log" status
    (cd "$work/$1" && timeout -k 10 1800 dotnet test "tests/$2/bin/${1^}/net10.0/$2.dll" --nologo \
        --blame-hang-timeout 5m --blame-hang-dump-type none --results-directory "$logs/results") > "$log" 2>&1
    status=$?
    say "$1 $2 in $((SECONDS - began))s: $(grep -aE '^(Passed|Failed)!' "$log" | tail -1 | grep -oE 'Failed: .*Total: +[0-9]+' || echo 'no result')"
    # A run that found no tests exits 0 too.
    if [ $status != 0 ] || ! grep -qa '^Passed!' "$log"; then
        grep -a -A8 -E '^\s+Failed ' "$log" | cut -c1-260 | head -40 | tell
        fail "$1-$2"
    fi
}

# The big suite with the small ones beside it, one at a time: some of its tests have time limits, and want cores of their own.
suites() { # <worktree>
    suite "$1" SqlServerSimulator.Tests &
    for project in "$work/$1"/tests/*/; do
        project=$(basename "$project")
        [ "$project" = SqlServerSimulator.Tests ] || suite "$1" "$project"
    done
    wait
}

parity() { # <mode>
    local log="$logs/$1.log" status
    timeout -k 10 900 dotnet "$work/release/tools/parity/bin/Release/net10.0/ParityRunner.dll" "$1" > "$log" 2>&1
    status=$?
    say "$1: $(grep -aE '^[a-z-]+: [0-9]+ ' "$log" | awk '{ n++; for (i = 2; i < NF; i++) { if ($(i + 1) ~ /^(batches|sentences)/) all += $i; if ($(i + 1) == "known") known += $i; if ($(i + 1) == "unexpected") not += $i } } END { print all + 0 " in " n + 0 " files, " known + 0 " known to differ, " not + 0 " unexpected" }')"
    if [ $status != 0 ] || ! grep -qa ' unexpected$' "$log"; then
        { grep -aE 'DIFFERS|NOW AGREES|here alone|NOT CAPTURED' "$log" || tail -5 "$log"; } | head | cut -c1-240 | tell
        fail "$1"
    fi
}

# Each read of the scripts again on its connection, for what a kept plan answers wrongly.
again() {
    local log="$logs/transcripts-again.log"
    timeout -k 10 600 dotnet "$work/release/tools/parity/bin/Release/net10.0/ParityRunner.dll" transcripts --again > "$log" 2>&1
    local status=$?
    say "transcripts again: $(tail -1 "$log" | cut -c1-120)"
    if [ $status != 0 ]; then
        { grep -a 'OTHERWISE' "$log" || tail -5 "$log"; } | head | cut -c1-240 | tell
        fail transcripts-again
    fi
}

# The exit status tells of stale references only, not of findings.
# They are written beside the logs, where no earlier replay can have left any.
replay() { # <slice>
    local out="$logs/replay-$1"
    if ! [ -d "$SLT_DATA/refs/$1" ] || ! [ -d "$SLT_DATA/test/$1" ]; then
        skip "replay-$1" "$SLT_DATA has no refs/$1 or no test/$1"
    elif bash "$work/release/tools/sqllogictest/replay.sh" "refs/$1" "$out" "lists/sweep-$1.txt" > "$out.txt" 2>&1 && [ ! -s "$out/findings.jsonl" ]; then
        say "replay-$1: $(grep -aoE 'records=[0-9]+' "$out/summary.txt" | head -1), no findings"
    else
        say "replay-$1 failed: $(cat "$out/findings.jsonl" 2> /dev/null | wc -l) findings"
        if [ -s "$out/findings.jsonl" ]; then head -3 "$out/findings.jsonl"; else tail -5 "$out.txt"; fi | cut -c1-600 | tell
        fail "replay-$1"
    fi
}

race() { # <test>
    local log="$logs/race-$1.log"
    (cd "$work/debug" && RACE_FROM=$((seed * 10000)) RACE_RUNS=${SEEDS[$1]:-1000} timeout -k 10 900 \
        dotnet test tests/SqlServerSimulator.Tests.Internal/bin/Debug/net10.0/SqlServerSimulator.Tests.Internal.dll \
        --nologo --filter "FullyQualifiedName=SqlServerSimulator.RaceTests.$1") > "$log" 2>&1
    grep -qa '^Passed!' "$log" && return
    say "race $1 failed"
    { grep -a -m1 RACE_SEED "$log" || tail -5 "$log"; } | cut -c1-900 | tell
    fail "race-$1"
}

# The tests are read from the source, so one added there runs here without being listed.
races() {
    local tests test
    tests=$(sed -nE 's/^ *public void (\w+)\(\) => Race\(.*/\1/p' "$work/debug/tests/SqlServerSimulator.Tests.Internal/RaceTests.cs")
    [ -n "$tests" ] || { say "no races found in RaceTests.cs"; fail races; }
    for test in $tests; do
        while [ "$(jobs -rp | wc -l)" -ge $((cores < 8 ? 1 : cores / 4)) ]; do wait -n; done
        race "$test" &
    done
    wait
    say "races done: $(wc -w <<< "$tests")"
}

concurrency() { # <log> <limit> <argument>…
    local log="$logs/$1.log" limit=$2
    shift 2
    timeout -k 10 "$limit" dotnet "$work/release/tools/concurrency/bin/Release/net10.0/ConcurrencyRunner.dll" "$@" > "$log" 2>&1
}

scenarios() {
    local status
    concurrency scenarios 900 scenarios
    status=$?
    say "scenarios: $(awk '/ scenarios, / { all += $2; known += $7; not += $(NF - 1) } END { print all + 0 " played, " known + 0 " known to differ, " not + 0 " unexpected" }' "$logs/scenarios.log")"
    if [ $status != 0 ] || ! grep -qa ' scenarios, ' "$logs/scenarios.log"; then
        { grep -aE '^## ' "$logs/scenarios.log" || tail -5 "$logs/scenarios.log"; } | head | tell
        fail scenarios
    fi
}

stress() {
    if concurrency stress 180 stress 30 "$seed"; then
        say "stress: every rule held"
    else
        say "stress failed"
        { grep -aE '^(FAILED|HANG)' "$logs/stress.log" || tail -5 "$logs/stress.log"; } | head -5 | cut -c1-600 | tell
        fail stress
    fi
}

main() {
    only=("${PARTS[@]}") keep='' commit='' trees=()
    while [ $# != 0 ]; do
        case $1 in
            --only) IFS=, read -ra only <<< "${2-}"; shift ;;
            --keep) keep=yes ;;
            -*) usage ;;
            *) [ -z "$commit" ] || usage; commit=$1 ;;
        esac
        shift
    done
    [ ${#only[@]} != 0 ] || usage
    for part in "${only[@]}"; do [[ " ${PARTS[*]} " == *" $part "* ]] || usage; done
    for tool in dotnet git nproc pgrep timeout; do
        command -v "$tool" > /dev/null || { echo "gate.sh needs $tool" >&2; exit 1; }
    done
    [ -z "${SLT_DATA-}" ] || SLT_DATA=$(realpath -m "$SLT_DATA")
    cd "$(dirname "${BASH_SOURCE[0]}")" && repo=$(git rev-parse --show-toplevel) && cd "$repo" || exit 1

    cores=$(nproc)
    seed=${GATE_SEED:-$(($(date +%s) % 200000))}
    export SLT_DATA="${SLT_DATA:-$repo/.vs/sqllogictest}"
    # The output is searched for its English words.
    export DOTNET_CLI_UI_LANGUAGE=en
    # A build beside another long-lived dotnet process can otherwise fail with CS0246 for types that are there.
    export MSBUILDDISABLENODEREUSE=1
    # Set for a replay of one race, it would make every one here a single seed.
    unset RACE_SEED RACE_FROM RACE_RUNS

    logs="$repo/TestResults/gate/$(date +%Y%m%d-%H%M%S)"
    mkdir -p "$logs" && work=$(mktemp -d "${TMPDIR:-/tmp}/gate.XXXXXX") || exit 1
    trap cleanup EXIT
    trap 'verdict 1 "GATE FAILED: interrupted"' HUP INT TERM
    if [ -n "$commit" ]; then
        commit=$(git rev-parse --verify "$commit^{commit}")
    else
        commit=$(snapshot)
    fi || verdict 1 "GATE FAILED: no such commit"
    what=$(git log -1 --format='%h %s' "$commit")
    what=${what:0:60}
    say "$what, seed $seed, $cores processors, .NET SDK $(dotnet --version)"

    ! wanted debug races || trees+=(debug)
    ! wanted release transcripts grammar replay scenarios stress || trees+=(release)
    for tree in "${trees[@]}"; do
        git worktree add -q --detach "$work/$tree" "$commit" || verdict 1 "GATE FAILED: no worktree"
    done
    stage builds
    [ ! -s "$logs/failed" ] || verdict 1 "GATE FAILED: $(paste -sd' ' "$logs/failed"), nothing else run"

    ! wanted debug || stage suites debug
    ! wanted release || stage suites release
    ! wanted transcripts || stage parity transcripts
    ! wanted transcripts || stage again
    ! wanted grammar || stage parity grammar
    ! wanted replay || { stage replay random; stage replay evidence; }
    ! wanted races || stage races
    ! wanted scenarios || stage scenarios
    ! wanted stress || stage stress

    local skipped=''
    [ ! -s "$logs/skipped" ] || skipped=$(paste -sd' ' "$logs/skipped")
    [ ! -s "$logs/failed" ] || verdict 1 "GATE FAILED: $(paste -sd' ' "$logs/failed")${skipped:+, and skipped $skipped}"
    [ -z "$skipped" ] || verdict 2 "GATE PASSED BUT FOR $skipped, skipped"
    [ ${#only[@]} = ${#PARTS[@]} ] || verdict 0 "GATE PARTS PASSED: ${only[*]}"
    verdict 0 "GATE COMPLETE: $what"
}

# Bash reads a script as it runs it: called from the last line, the whole of it has been read, and an edit meanwhile does no harm.
main "$@"
