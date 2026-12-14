#!/usr/bin/env bash
# Cross-build the same single-file Windows exe on a Linux runner, and report exactly what came out.
#
# This is proof, not a release. It runs the same publish the Windows package job runs, with
# EnableWindowsTargeting so a win-x64 target can be built on Linux, then prints the file name, the
# size, the sha256, the file type and the files the publish wrote. Anything missing stops it.
#
# The pinned FFmpeg is restored here because the project refuses a one-file publish without it.
# Both hashes are checked, so the decoder inside the exe is the pinned one.
set -euo pipefail

FFMPEG_URL="${DQIX_FFMPEG_URL:-https://github.com/FFmpeg-Builds/FFmpeg-Builds/releases/download/autobuild-2026-12-08-12-40/ffmpeg-N-129650-g2b5f17425f-win64-lgpl.zip}"
ARCHIVE_BYTES=179597070
ARCHIVE_SHA256=358467820200295c208e2c58c42f8abb810b998fd794fc80ac41350bb865d048
EXE_BYTES=139274240
EXE_SHA256=6e1e81c2a3968d6bc365a6ee2acd00578e8882751bd25b68ddbf13062b15d15d

PROJECT="src/DqixDesktop/DqixDesktop.csproj"
OUT="dist"

step() { printf '\n== %s ==\n' "$1"; }
fail() { printf '\nLINUX BUILD: FAIL\n%s\n' "$1"; exit 1; }

step 'dotnet --info'
dotnet --info

step 'system tools'
export DEBIAN_FRONTEND=noninteractive
if ! command -v file >/dev/null 2>&1 || ! command -v unzip >/dev/null 2>&1 || ! command -v curl >/dev/null 2>&1; then
  apt-get update -qq
  apt-get install -y -qq --no-install-recommends file unzip curl ca-certificates >/dev/null
fi
file --version | head -1
unzip -v | head -1
curl --version | head -1

step 'restore the pinned FFmpeg and prove both hashes'
work="$(mktemp -d)"
curl -sSL --retry 3 --retry-delay 5 -o "$work/ffmpeg.zip" "$FFMPEG_URL"
archive_bytes="$(stat -c '%s' "$work/ffmpeg.zip")"
archive_sha="$(sha256sum "$work/ffmpeg.zip" | cut -d' ' -f1)"
printf '   archive bytes   %s  (pin %s)\n' "$archive_bytes" "$ARCHIVE_BYTES"
printf '   archive sha256  %s\n' "$archive_sha"
[ "$archive_bytes" = "$ARCHIVE_BYTES" ] || fail "the archive is $archive_bytes bytes, the pin is $ARCHIVE_BYTES."
[ "$archive_sha" = "$ARCHIVE_SHA256" ] || fail "the archive sha256 is $archive_sha, the pin is $ARCHIVE_SHA256."
mkdir -p "$work/extract"
unzip -q "$work/ffmpeg.zip" -d "$work/extract"
ffmpeg_path="$(find "$work/extract" -type f -name ffmpeg.exe | head -1)"
[ -n "$ffmpeg_path" ] || fail 'the archive holds no ffmpeg.exe.'
ffmpeg_bytes="$(stat -c '%s' "$ffmpeg_path")"
ffmpeg_sha="$(sha256sum "$ffmpeg_path" | cut -d' ' -f1)"
printf '   exe bytes       %s  (pin %s)\n' "$ffmpeg_bytes" "$EXE_BYTES"
printf '   exe sha256      %s\n' "$ffmpeg_sha"
[ "$ffmpeg_bytes" = "$EXE_BYTES" ] || fail "ffmpeg.exe is $ffmpeg_bytes bytes, the pin is $EXE_BYTES."
[ "$ffmpeg_sha" = "$EXE_SHA256" ] || fail "ffmpeg.exe sha256 is $ffmpeg_sha, the pin is $EXE_SHA256."
mkdir -p tools/ffmpeg
cp "$ffmpeg_path" tools/ffmpeg/ffmpeg.exe
printf 'TOOLCHAIN: PASS\n'

step 'commit and tree state'
dirty="$(git status --porcelain --untracked-files=no | wc -l | tr -d ' ')"
[ "$dirty" = "0" ] || fail "the tree holds $dirty uncommitted change(s); a build here could not name its commit."
short="$(git rev-parse --short=12 HEAD)"
printf '   commit          %s\n' "$short"

step 'build, so the preparation manifest is written beside the output'
dotnet build "$PROJECT" -c Release -r win-x64 -p:SourceCommit="$short" -p:EnableWindowsTargeting=true

step 'the preparation manifest'
bin_out="src/DqixDesktop/bin/Release/net10.0-windows/win-x64"
printf '   build output folder: %s\n' "$bin_out"
ls -la "$bin_out" || true
# The manifest is written by a build target that RUNS the built Windows exe. If that did not happen,
# a publish would carry no stage keys and the shipped exe would refuse preparation by name, so the
# build stops here rather than shipping a weaker file.
manifest="$(find "$bin_out" -maxdepth 1 -name 'dqix-preparation-manifest.json' -print -quit 2>/dev/null || true)"
if [ -z "$manifest" ]; then
  fail "the build wrote no preparation manifest at $bin_out/dqix-preparation-manifest.json. The manifest target runs the built win-x64 exe, which this Linux runner cannot start, so a publish here would carry no stage keys and the exe would refuse preparation. Nothing was published."
fi
printf '   manifest        %s (%s bytes)\n' "$manifest" "$(stat -c '%s' "$manifest")"

step 'publish, one file, win-x64, cross-targeted'
rm -rf "$OUT"
dotnet publish "$PROJECT" -c Release -r win-x64 --self-contained true \
  -p:DqixPreparationManifest="$manifest" \
  -p:SourceCommit="$short" \
  -p:PublishSingleFile=true \
  -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=false \
  -p:DebugType=none \
  -p:SatelliteResourceLanguages=en \
  -p:EnableWindowsTargeting=true \
  -o "$OUT"

exe="$OUT/DQIXAssetExplorer.exe"
[ -f "$exe" ] || fail "no DQIXAssetExplorer.exe in $OUT"
exe_bytes="$(stat -c '%s' "$exe")"
exe_sha="$(sha256sum "$exe" | cut -d' ' -f1)"

step 'the result'
printf '   file name       %s\n' "$(basename "$exe")"
printf '   size            %s bytes\n' "$exe_bytes"
printf '   sha256          %s\n' "$exe_sha"
printf '   file type       %s\n' "$(file -b "$exe")"
printf '   files written:\n'
ls -la "$OUT"
printf '   manifest beside the exe: %s\n' "$( [ -f "$OUT/dqix-preparation-manifest.json" ] && echo yes || echo no )"

printf '\nLINUX BUILD: PASS\n'
