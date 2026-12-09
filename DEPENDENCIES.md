# Dependencies and distribution

The application uses Windows PowerShell 5.1, .NET Framework, Windows Forms, and
WPF supplied by Windows. No SDK, Python, network service, or ROM upload is needed.

## Public runtime

`dqix-release-files.json` is the explicit runtime file allowlist. The verifier
requires every listed file and license notice; missing files are fatal.

| Tool | Version | License | SHA256 |
| --- | --- | --- | --- |
| [Apicula](https://github.com/scurest/apicula/tree/3d4e91e) | commit `3d4e91e`, Windows binary | 0BSD | `b546d35960a9b48514457d9998a1ae8b214019fcbd2406c782cb7a15d98597d8` |

Apicula performs model conversion and Nitro metadata inspection. Its upstream
license text is included in `THIRD-PARTY-NOTICES.txt`. Binary bundles copy only
this pinned executable, not the entire local tool directory. Source-only bundles
omit it; install that exact binary at `apicula-latest-windows/apicula.exe` before
preparing a ROM. Arbitrary downloaded executables are not accepted.

## Optional: FFmpeg, supplied by the user

The movie features need **FFmpeg 4.4 or newer**, which this project does not bundle
and does not download. `DqixMovieTools.Locate()` looks for `ffmpeg.exe` in
`tools/ffmpeg`, then on `PATH`, and reports what to install when it is absent.

FFmpeg is used for two jobs only: its MODS demuxer reads the `.mods` container, and
its MobiClip decoder turns that stream into frames the viewer can show and the MP4
export can write. Every other section of the tool works without it; without FFmpeg
the movie buttons state the requirement instead of failing.

FFmpeg is licensed under the LGPL 2.1 or later, or GPL 2 or later depending on the
build. Whoever installs it takes on the licence duties for that build: keeping the
licence text, offering the corresponding source for the binaries used, and using a
build that matches the licence they redistribute. Installing FFmpeg for personal
use needs none of that, because nothing is redistributed with this project.

NARC/GPC extraction and Nitro LZ10/LZ11 decompression use managed readers in this
repository. Narchive, DQIXDecompress, DQIXCompress, and NitroPaint are not public
runtime dependencies. Older research scripts may still refer to local tools;
those workflows are not the supported first-run pipeline.

## Game data is private

ROMs, extracted files, generated PNGs, font masks, symbol packages, caches, and
validation receipts are game-derived/local data, not redistributable app data.
Hash verification or transforming a source does not establish redistribution
rights. Public bundles never copy those directories. The user's own ROM is
processed locally into a separate hash-scoped workspace.

The historical Fonts and Battle UI packages are not shipped or copied by first-run
setup. Without independently prepared packages those optional sections report
unavailability; this does not imply a guessed palette or full private-catalog parity.
