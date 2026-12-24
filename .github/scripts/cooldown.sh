#!/usr/bin/env bash
# Waits until MINUTES have passed since the time recorded in STAMP (seconds since the epoch, written by the run
# that last got this far), then records the present time there. Used by .github/actions/cooldown.
#
# No stamp (the first run, or an evicted cache), or one that is not a time in the past: no wait.
set -euo pipefail

window=$(( MINUTES * 60 ))
now=$(date +%s)
last=$(head -c 20 "$STAMP" 2>/dev/null | tr -d '[:space:]' || true)

wait=0
if [[ "$last" =~ ^[1-9][0-9]{0,10}$ ]] && (( last <= now )); then
  wait=$(( last + window - now ))
fi

if (( wait > 0 )); then
  echo "::notice title=Waiting::The last run started $(( (now - last) / 60 )) min ago; this one starts at $(date -u -d "@$(( now + wait ))" +%H:%M) UTC, or is cancelled if another commit is pushed first."
  sleep "$wait"
else
  echo "No run in the last $MINUTES minutes; starting now."
fi

mkdir -p "$(dirname "$STAMP")"
date +%s > "$STAMP"
