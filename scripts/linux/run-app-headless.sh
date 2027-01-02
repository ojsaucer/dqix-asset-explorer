#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd -- "$SCRIPT_DIR/../.." && pwd)"
CACHE_ROOT="${DQIX_HEADLESS_CACHE:-${XDG_CACHE_HOME:-$HOME/.cache}/dqix-asset-explorer-headless}"
ROOTFS="$CACHE_ROOT/rootfs"
PROJECT="$REPO_ROOT/src/DqixAvalonia/DqixAvalonia.csproj"
export PATH="$HOME/.dotnet:$PATH"

if [[ ! -x "$ROOTFS/usr/bin/Xvfb" ]]; then
  "$SCRIPT_DIR/prepare-headless-deps.sh"
fi
"$SCRIPT_DIR/start-headless-xvfb.sh"
XVFB_PID="$(cat "$CACHE_ROOT/xvfb.pid")"
cleanup() {
  kill "$XVFB_PID" 2>/dev/null || true
  wait "$XVFB_PID" 2>/dev/null || true
  rm -f "$CACHE_ROOT/xvfb.pid"
}
trap cleanup EXIT INT TERM

WORKSPACE="${DQIX_WORKSPACE:-$CACHE_ROOT/synthetic-workspace}"
mkdir -p "$WORKSPACE/TEXTURE_LIBRARY"
if [[ ! -e "$WORKSPACE/TEXTURE_LIBRARY/assets.csv" \
   && ! -e "$WORKSPACE/TEXTURE_EXPORT/files.csv" \
   && ! -e "$WORKSPACE/SEMANTIC_INDEX/semantic-index.json" \
   && ! -e "$WORKSPACE/FONT_MASK_LIBRARY/manifest.json" ]]; then
  printf 'AssetId,SourceTexture,Source,Category,Subcategory,ThumbnailPath\n' \
    > "$WORKSPACE/TEXTURE_LIBRARY/assets.csv"
fi

export DISPLAY=:99
export LD_LIBRARY_PATH="$ROOTFS/usr/lib/x86_64-linux-gnu${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
export FONTCONFIG_FILE="$CACHE_ROOT/fonts.conf"
export LIBGL_ALWAYS_SOFTWARE=1
export EGL_PLATFORM=surfaceless
export DQIX_WORKSPACE="$WORKSPACE"

# Linux restore currently traverses the Windows project reference. Keep the
# property on restore only; the actual Linux build below has a plain net10.0 target.
dotnet restore "$PROJECT" -p:EnableWindowsTargeting=true
dotnet build "$PROJECT" -c Release -f net10.0 --no-restore
dotnet run --no-build --no-restore --project "$PROJECT" -c Release -f net10.0
