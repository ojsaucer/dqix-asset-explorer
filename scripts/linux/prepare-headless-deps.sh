#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd -- "$SCRIPT_DIR/../.." && pwd)"
CACHE_ROOT="${DQIX_HEADLESS_CACHE:-${XDG_CACHE_HOME:-$HOME/.cache}/dqix-asset-explorer-headless}"
DEB_DIR="$CACHE_ROOT/debs"
ROOTFS="$CACHE_ROOT/rootfs"

mkdir -p "$DEB_DIR"
rm -rf -- "$ROOTFS"
mkdir -p "$ROOTFS"

# Ubuntu 24.04 packages used by the tested rootless headless setup. Debian expat is
# used because Noble's old libexpat archive URL has rotated; it is ABI-compatible.
DEB_URLS=(
  'https://archive.ubuntu.com/ubuntu/pool/main/f/fontconfig/libfontconfig1_2.15.0-1.1ubuntu2_amd64.deb'
  'https://deb.debian.org/debian/pool/main/e/expat/libexpat1_2.11.0-2_amd64.deb'
  'https://security.ubuntu.com/ubuntu/pool/main/f/freetype/libfreetype6_2.13.2+dfsg-1ubuntu0.2_amd64.deb'
  'https://security.ubuntu.com/ubuntu/pool/main/libp/libpng1.6/libpng16-16t64_1.6.43-5ubuntu0.7_amd64.deb'
  'https://archive.ubuntu.com/ubuntu/pool/main/f/fonts-dejavu/fonts-dejavu-core_2.37-8_all.deb'
  'https://security.ubuntu.com/ubuntu/pool/universe/x/xorg-server/xvfb_21.1.12-1ubuntu1.5_amd64.deb'
  'https://security.ubuntu.com/ubuntu/pool/main/x/xorg-server/xserver-common_21.1.12-1ubuntu1.5_all.deb'
  'https://security.ubuntu.com/ubuntu/pool/main/libx/libxfont/libxfont2_2.0.6-1+deb13u1build0.24.04.2_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/p/pixman/libpixman-1-0_0.42.2-1build1_amd64.deb'
  'https://security.ubuntu.com/ubuntu/pool/main/libx/libx11/libx11-6_1.8.7-1ubuntu0.1_amd64.deb'
  'https://security.ubuntu.com/ubuntu/pool/main/libx/libx11/libx11-xcb1_1.8.7-1ubuntu0.1_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/libx/libxcb/libxcb1_1.15-1ubuntu2_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/libx/libxau/libxau6_1.0.9-1build6_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/libx/libxdmcp/libxdmcp6_1.1.3-0ubuntu6_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/libi/libice/libice6_1.0.10-1build3_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/libs/libsm/libsm6_1.2.3-1build3_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/libx/libxcb/libxcb-render0_1.15-1ubuntu2_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/libx/libxcb/libxcb-shm0_1.15-1ubuntu2_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/libx/libxcb/libxcb-randr0_1.15-1ubuntu2_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/libx/libxcb/libxcb-xfixes0_1.15-1ubuntu2_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/libx/libxcb/libxcb-sync1_1.15-1ubuntu2_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/libx/libxcb/libxcb-present0_1.15-1ubuntu2_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/libx/libxcb/libxcb-dri3-0_1.15-1ubuntu2_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/libx/libxcb/libxcb-glx0_1.15-1ubuntu2_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/libx/libxcb/libxcb-dri2-0_1.15-1ubuntu2_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/libx/libxkbfile/libxkbfile1_1.1.0-1build4_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/x/x11-xkb-utils/x11-xkb-utils_7.7+8build2_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/x/xkeyboard-config/xkb-data_2.41-2ubuntu1_all.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/libu/libunwind/libunwind8_1.6.2-3build1_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/libf/libfontenc/libfontenc1_1.1.8-1build1_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/libg/libglvnd/libgl1_1.7.0-1build1_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/libg/libglvnd/libglx0_1.7.0-1build1_amd64.deb'
  'https://mirrors.kernel.org/ubuntu/pool/main/libg/libglvnd/libglvnd0_1.7.0-1build1_amd64.deb'
)

for url in "${DEB_URLS[@]}"; do
  deb="$DEB_DIR/${url##*/}"
  if [[ ! -s "$deb" ]]; then
    printf 'Downloading %s\n' "${url##*/}"
    curl --fail --location --retry 3 --output "$deb" "$url"
  fi
  dpkg-deb --extract "$deb" "$ROOTFS"
done

# Xvfb invokes /usr/bin/xkbcomp by absolute path. Make that path resolve only in
# the temporary user/mount namespace used by start-headless-xvfb.sh.
mkdir -p "$ROOTFS/usr/bin"
cp /bin/dash "$ROOTFS/usr/bin/dash"
ln -sfn dash "$ROOTFS/usr/bin/sh"

FONTCONFIG_FILE="$CACHE_ROOT/fonts.conf"
mkdir -p "$CACHE_ROOT/font-cache"
cat > "$FONTCONFIG_FILE" <<FONTCONFIG
<?xml version="1.0"?>
<!DOCTYPE fontconfig SYSTEM "urn:fontconfig:fonts.dtd">
<fontconfig>
  <dir>$ROOTFS/usr/share/fonts/truetype/dejavu</dir>
  <cachedir>$CACHE_ROOT/font-cache</cachedir>
</fontconfig>
FONTCONFIG

printf 'Headless rootfs: %s\n' "$ROOTFS"
printf 'Fontconfig file: %s\n' "$FONTCONFIG_FILE"
printf 'Next: %s/scripts/linux/start-headless-xvfb.sh\n' "$REPO_ROOT"
