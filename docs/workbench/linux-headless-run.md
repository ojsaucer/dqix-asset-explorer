# Linux headless app run

These scripts run the `net10.0` Avalonia target on Ubuntu 24.04 x64 without root or system package installation. They need `bash`, `curl`, `dpkg-deb`, `python3`, `unshare` with user namespaces enabled, and the .NET 10 SDK. Downloaded package files and the extracted runtime stay in `${DQIX_HEADLESS_CACHE:-${XDG_CACHE_HOME:-$HOME/.cache}/dqix-asset-explorer-headless}`.

## Commands

From the repository root:

```sh
scripts/linux/prepare-headless-deps.sh
scripts/linux/start-headless-xvfb.sh
```

The second command backgrounds Xvfb on `:99` at 1600x1000x24 and prints `DISPLAY=:99`. To run and automatically stop the display on exit:

```sh
scripts/linux/run-app-headless.sh
```

To use another prepared workspace:

```sh
DQIX_WORKSPACE=/absolute/path/to/workspace scripts/linux/run-app-headless.sh
```

`run-app-headless.sh` starts Xvfb, exports `DISPLAY=:99`, the extracted library path, `FONTCONFIG_FILE`, `LIBGL_ALWAYS_SOFTWARE=1`, `EGL_PLATFORM=surfaceless`, and `DQIX_WORKSPACE`, then restores and builds the plain `net10.0` target and launches it. Current restore still walks the Windows project reference, so only the restore command uses `-p:EnableWindowsTargeting=true`; the build command has no Windows-targeting property. The Xvfb launcher uses a private user/mount namespace to expose the extracted `xkbcomp` at the absolute `/usr/bin/xkbcomp` path expected by Ubuntu's Xvfb. It does not write to `/usr` or require root.

The package script downloads pinned Ubuntu 24.04 `.deb` files (plus Debian `libexpat1`) with `curl`, extracts them using `dpkg-deb -x`, copies `/bin/dash` into the local rootfs, and links `sh` to it. It also writes a minimal fontconfig file that points to the extracted DejaVu fonts.

## Synthetic workspace

No ROM is needed. If `DQIX_WORKSPACE` is unset, `run-app-headless.sh` creates a cache-local workspace containing a header-only `TEXTURE_LIBRARY/assets.csv`. `WorkspaceDiscovery` considers a directory prepared when it contains any one of these catalog files:

- `TEXTURE_LIBRARY/assets.csv`
- `TEXTURE_EXPORT/files.csv`
- `SEMANTIC_INDEX/semantic-index.json`
- `FONT_MASK_LIBRARY/manifest.json`

The texture CSV can contain just its header row to represent an empty catalog. Do not add ROMs or private workspace data to the fixture.

## Current result and blocker

At head `2e9a650836b4246b34932993333a50eea561753c`, Xvfb and Avalonia's X11 backend start, then the app throws `PlatformNotSupportedException` at `src/DqixAvalonia/App.axaml.cs:81`. That Linux-target guard is a product-code task for A1. Removing the guard is not part of these scripts; after A1's change, this setup can verify whether the synthetic workspace opens.
