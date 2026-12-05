#!/usr/bin/env bash
# Runs one batch Unity job with a hard time limit, so a hung test can't sit for hours
# (2026-12-05: a PlayMode shot test hung for 7 hours before anyone noticed).
#
# Usage: Tools/unity-batch.sh <minutes> <Unity args...>
#   Tools/unity-batch.sh 30 -batchmode -projectPath "$PWD" -runTests -testPlatform PlayMode \
#       -testFilter "SaveSceneTests" -testResults "$PWD/results.xml" -logFile "$PWD/log.txt"
#
# What it does:
#   - refuses -nographics (Unity crashes in Camera.Render without a graphics device);
#   - refuses to start while any Unity.exe already has this project open, and waits 20 s
#     after a previous run exits (a run started a few seconds after another can stall);
#   - sets UNITY_MCP_DISABLE_BATCH=1;
#   - kills Unity and everything it started (taskkill /T) once <minutes> have passed,
#     prints the end of the log and exits 124.
# Exit code: Unity's own, or 124 on timeout. Pick a limit about twice the run's normal length
# (EditMode suite ~10 min, a few PlayMode fixtures ~10-20 min, the whole PlayMode suite ~45 min).
set -u
UNITY="${UNITY_EXE:-/c/Program Files/Unity/Hub/Editor/6000.3.8f1/Editor/Unity.exe}"

minutes="${1:?usage: unity-batch.sh <minutes> <Unity args...>}"; shift
case "$minutes" in ''|*[!0-9]*) echo "unity-batch: first argument must be whole minutes" >&2; exit 2;; esac

project=""; log=""; prev=""
for a in "$@"; do
  [ "$a" = "-nographics" ] && { echo "unity-batch: never pass -nographics" >&2; exit 2; }
  [ "$prev" = "-projectPath" ] && project="$a"
  [ "$prev" = "-logFile" ] && log="$a"
  prev="$a"
done

# Another Unity with this project open (or any batch Unity still shutting down)?
if tasklist //FI "IMAGENAME eq Unity.exe" 2>/dev/null | grep -qi "unity.exe"; then
  if [ -n "$project" ] && powershell -NoProfile -Command \
      "Get-CimInstance Win32_Process -Filter \"Name='Unity.exe'\" | Where-Object { \$_.CommandLine -like '*$(basename "$project")*' } | Select-Object -First 1" | grep -q .; then
    echo "unity-batch: a Unity.exe already has this project open; close it or wait for it" >&2; exit 3
  fi
fi
sleep 20

export UNITY_MCP_DISABLE_BATCH=1
"$UNITY" "$@" &
pid=$!
winpid=$(cat "/proc/$pid/winpid" 2>/dev/null || echo "")
deadline=$(( $(date +%s) + minutes * 60 ))

while kill -0 "$pid" 2>/dev/null; do
  if [ "$(date +%s)" -ge "$deadline" ]; then
    echo "unity-batch: TIMED OUT after $minutes min; killing Unity (pid ${winpid:-?}) and its children" >&2
    [ -n "$winpid" ] && taskkill //T //F //PID "$winpid" >/dev/null 2>&1
    kill -9 "$pid" 2>/dev/null
    if [ -n "$log" ] && [ -f "$log" ]; then
      echo "unity-batch: last lines of $log:" >&2
      tail -n 40 "$log" >&2
    fi
    exit 124
  fi
  sleep 15
done
wait "$pid"
