#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd -- "$SCRIPT_DIR/../.." && pwd)"
CACHE_ROOT="${DQIX_HEADLESS_CACHE:-${XDG_CACHE_HOME:-$HOME/.cache}/dqix-asset-explorer-headless}"
ROOTFS="$CACHE_ROOT/rootfs"
LOG_FILE="$CACHE_ROOT/xvfb.log"
PID_FILE="$CACHE_ROOT/xvfb.pid"
DISPLAY_NUMBER=99
SOCKET="/tmp/.X11-unix/X$DISPLAY_NUMBER"

if [[ ! -x "$ROOTFS/usr/bin/Xvfb" || ! -x "$ROOTFS/usr/bin/xkbcomp" ]]; then
  printf 'Headless packages are missing. Run %s/scripts/linux/prepare-headless-deps.sh first.\n' "$REPO_ROOT" >&2
  exit 1
fi
if [[ -S "$SOCKET" ]]; then
  printf 'Display :%s already has a socket at %s; stop its owner before retrying.\n' "$DISPLAY_NUMBER" "$SOCKET" >&2
  exit 1
fi
mkdir -p "$CACHE_ROOT"

# This namespace-only bind makes the extracted xkbcomp visible at Xvfb's compiled
# /usr/bin/xkbcomp path. It does not modify the host /usr tree and needs no root.
LD_LIBRARY_PATH="$ROOTFS/usr/lib/x86_64-linux-gnu${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
export LD_LIBRARY_PATH
unshare --user --map-root-user --mount python3 - "$ROOTFS" <<'PY' >"$LOG_FILE" 2>&1 &
import ctypes
import os
import sys

root = os.path.realpath(sys.argv[1])
libc = ctypes.CDLL(None, use_errno=True)
if libc.mount(os.fsencode(root + "/usr/bin"), b"/usr/bin", None, 4096, None) != 0:
    error = ctypes.get_errno()
    raise OSError(error, os.strerror(error))
os.execv(root + "/usr/bin/Xvfb", [
    root + "/usr/bin/Xvfb", ":99", "-screen", "0", "1600x1000x24",
    "-ac", "-nolisten", "tcp", "-xkbdir", root + "/usr/share/X11/xkb",
])
PY

XVFB_PID=$!
printf '%s\n' "$XVFB_PID" > "$PID_FILE"
for _ in {1..100}; do
  if [[ -S "$SOCKET" ]]; then
    printf 'DISPLAY=:%s\n' "$DISPLAY_NUMBER"
    printf 'Xvfb PID: %s\n' "$XVFB_PID"
    printf 'Xvfb log: %s\n' "$LOG_FILE"
    exit 0
  fi
  if ! kill -0 "$XVFB_PID" 2>/dev/null; then
    cat "$LOG_FILE" >&2
    exit 1
  fi
  sleep 0.1
done
cat "$LOG_FILE" >&2
kill "$XVFB_PID" 2>/dev/null || true
printf 'Xvfb did not create %s in time.\n' "$SOCKET" >&2
exit 1
