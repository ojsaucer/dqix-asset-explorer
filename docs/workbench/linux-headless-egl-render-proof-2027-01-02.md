# Linux headless EGL render proof

## Verified environment and result

Proven on Ubuntu 24.04 x86_64 at `88dcfd33`: the Avalonia OpenGL viewport harness passed **12/12** and the EGL contracts harness passed **12/12**. Each render iteration passed device detection, triangle readback, and release/rebind with no GL error. Expected readback is **16,384 RGBA bytes** for a 64x64 frame with visible geometry. No ROM or prepared workspace is needed. The viewport harness requires Xvfb even with `EGL_PLATFORM=surfaceless`.

The extracted Ubuntu 24.04 package set includes `libwayland-client0` 1.22.0-2.1build1, `libsensors5` 3.6.0-9build1, `libxshmfence1` 1.3-1build5, and `libpciaccess0` 0.17-3ubuntu0.24.04.3.

For the plain `net10.0` build, `dotnet restore` needs `-p:EnableWindowsTargeting=true` because restore traverses the referenced Windows Desktop project. Without it, `NETSDK1100` is a targeting-flag failure, not a code error.

## Recipe

Run this from the repository root on Ubuntu 24.04 x86_64:

```bash
#!/usr/bin/env bash
set -euo pipefail

# Proven 2027-01-02 on Ubuntu 24.04 x86_64, head 88dcfd33879a425a1781ca71a49a22ccf4339bb1.
# Result: viewport harness 12/12 exit 0, EGL contracts 12/12 exit 0,
# each triangle readback 16,384 RGBA bytes for a 64x64 frame with visible geometry.
# No ROM and no prepared workspace are needed for either harness.
# Run from the repository root on Ubuntu 24.04 x86_64.
export PATH="$HOME/.dotnet:$PATH"
export DOTNET_ROOT="$HOME/.dotnet"

RUN_ROOT="${TMPDIR:-/tmp}/dqix-linux-egl-run"
HEADLESS_CACHE="$RUN_ROOT/headless"
HEADLESS_ROOTFS="$HEADLESS_CACHE/rootfs"
MESA_DEB_DIR="$RUN_ROOT/mesa-debs"
MESA_ROOTFS="$RUN_ROOT/mesa-rootfs"
mkdir -p "$MESA_DEB_DIR" "$MESA_ROOTFS"

# Restore and build the portable target. The restore flag is needed because
# restore traverses the referenced Windows Desktop project.
dotnet restore src/DqixAvalonia/DqixAvalonia.csproj \
  -p:EnableWindowsTargeting=true
dotnet build src/DqixAvalonia/DqixAvalonia.csproj \
  -c Release -f net10.0 --no-restore

# Prepare the rootless fonts and Xvfb files using the repository script.
DQIX_HEADLESS_CACHE="$HEADLESS_CACHE" scripts/linux/prepare-headless-deps.sh

# Extract the Ubuntu Mesa/GLVND runtime files into a separate rootfs.
# URLs follow:
# https://mirrors.kernel.org/ubuntu/pool/main/<component>/<filename>
mesa_packages=(
  'libd/libdrm/libdrm-amdgpu1_2.4.125-1ubuntu0.1~24.04.2_amd64.deb'
  'libd/libdrm/libdrm-intel1_2.4.125-1ubuntu0.1~24.04.2_amd64.deb'
  'libd/libdrm/libdrm2_2.4.125-1ubuntu0.1~24.04.2_amd64.deb'
  'm/mesa/libegl-mesa0_25.2.8-0ubuntu0.24.04.5_amd64.deb'
  'libg/libglvnd/libegl1_1.7.0-1build1_amd64.deb'
  'm/mesa/libgbm1_25.2.8-0ubuntu0.24.04.5_amd64.deb'
  'm/mesa/libgl1-mesa-dri_25.2.8-0ubuntu0.24.04.5_amd64.deb'
  'm/mesa/libglapi-mesa_24.2.8-1ubuntu1~24.04.1_amd64.deb'
  'libg/libglvnd/libglvnd0_1.7.0-1build1_amd64.deb'
  'm/mesa/libglx-mesa0_25.2.8-0ubuntu0.24.04.5_amd64.deb'
  'l/llvm-toolchain-20/libllvm20_20.1.2-0ubuntu1~24.04.3_amd64.deb'
  'm/mesa/mesa-libgallium_25.2.8-0ubuntu0.24.04.5_amd64.deb'
  'w/wayland/libwayland-client0_1.22.0-2.1build1_amd64.deb'
  'l/lm-sensors/libsensors5_3.6.0-9build1_amd64.deb'
  'libx/libxshmfence/libxshmfence1_1.3-1build5_amd64.deb'
  'libp/libpciaccess/libpciaccess0_0.17-3ubuntu0.24.04.3_amd64.deb'
)

for package in "${mesa_packages[@]}"; do
  deb="$MESA_DEB_DIR/${package##*/}"
  curl --fail --location --retry 3 \
    "https://mirrors.kernel.org/ubuntu/pool/main/$package" \
    --output "$deb"
  dpkg-deb -x "$deb" "$MESA_ROOTFS"
done

# Runtime paths used by both harnesses.
export LD_LIBRARY_PATH="$MESA_ROOTFS/usr/lib/x86_64-linux-gnu:$HEADLESS_ROOTFS/usr/lib/x86_64-linux-gnu${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
export FONTCONFIG_FILE="$HEADLESS_CACHE/fonts.conf"
export LIBGL_DRIVERS_PATH="$MESA_ROOTFS/usr/lib/x86_64-linux-gnu/dri"
export __EGL_VENDOR_LIBRARY_DIRS="$MESA_ROOTFS/usr/share/glvnd/egl_vendor.d"
export LIBGL_ALWAYS_SOFTWARE=1
export EGL_PLATFORM=surfaceless

# Restore each harness with Windows targeting enabled, then run it without
# another implicit restore.
dotnet restore tests/agent1/avalonia-opengl-viewport/AvaloniaOpenGlViewport.csproj \
  -p:EnableWindowsTargeting=true
dotnet restore tests/agent1/egl-contracts/EglContracts.csproj \
  -p:EnableWindowsTargeting=true

# Start extracted Xvfb rootlessly. The mount namespace makes its extracted
# xkbcomp visible at the /usr/bin/xkbcomp path Xvfb uses.
if [[ -S /tmp/.X11-unix/X99 ]]; then
  echo "Display :99 is already in use" >&2
  exit 1
fi

unshare --user --map-root-user --mount python3 - "$HEADLESS_ROOTFS" \
  >"$RUN_ROOT/xvfb.log" 2>&1 <<'PY' &
import ctypes
import os
import sys

root = os.path.realpath(sys.argv[1])
libc = ctypes.CDLL(None, use_errno=True)
if libc.mount(os.fsencode(root + "/usr/bin"), b"/usr/bin", None, 4096, None) != 0:
    error = ctypes.get_errno()
    raise OSError(error, os.strerror(error))

xvfb = root + "/usr/bin/Xvfb"
os.execv(xvfb, [
    xvfb, ":99", "-screen", "0", "1280x1024x24",
    "-ac", "-nolisten", "tcp", "-xkbdir", root + "/usr/share/X11/xkb",
])
PY
XVFB_PID=$!

stop_xvfb() {
  kill "$XVFB_PID" 2>/dev/null || true
  wait "$XVFB_PID" 2>/dev/null || true
}
trap stop_xvfb EXIT INT TERM

for _ in $(seq 1 100); do
  [[ -S /tmp/.X11-unix/X99 ]] && break
  kill -0 "$XVFB_PID" 2>/dev/null || {
    cat "$RUN_ROOT/xvfb.log" >&2
    exit 1
  }
  sleep 0.1
done
[[ -S /tmp/.X11-unix/X99 ]] || {
  cat "$RUN_ROOT/xvfb.log" >&2
  echo "Xvfb did not create display :99" >&2
  exit 1
}

# The viewport harness initializes Avalonia's X11 platform, so it needs Xvfb
# even though EGL itself uses the surfaceless platform.
export DISPLAY=:99
echo "Expected: viewport harness reports 12 assertions."
dotnet run --no-restore --configuration Release \
  --project tests/agent1/avalonia-opengl-viewport/AvaloniaOpenGlViewport.csproj

# EGL contracts use the surfaceless software path without DISPLAY.
unset DISPLAY
echo "Expected: EGL contracts report 12 assertions."
echo "Expected per triangle frame: 16,384 RGBA bytes (64x64x4) and visible geometry."
dotnet run --no-restore --configuration Release \
  --project tests/agent1/egl-contracts/EglContracts.csproj

# No ROM or prepared workspace is needed for either harness.
```
