FFmpeg for the DQIX Asset Explorer
===================================

Binary: ffmpeg.exe, version N-129650-g2b5f17425f-20261208 (build date 2026-12-08).
Source:  https://git.ffmpeg.org/ffmpeg.git at commit 2b5f17425f, built with
         --enable-version3 --disable-libx264 --disable-libx265 --disable-libxvid
         (the full configure line is printed by `ffmpeg.exe -version`).
Licence: GNU Lesser General Public License, version 3. The text is in LICENSE.txt
         beside this file and is copied beside ffmpeg.exe in the application.

The application uses FFmpeg for two jobs only: its MODS demuxer reads .mods movie
containers, and its MobiClip decoder turns the stream into frames for the movie
preview and the MP4 export.

Keep LICENSE.txt with the binary when you copy or redistribute either one.

Where the binary comes from in CI
---------------------------------
A fresh clone has no ffmpeg.exe, because .gitignore keeps tools/ffmpeg/* out of git. The
validate and package jobs take it from a tool cache at C:\ci\toolcache, a folder the build
cleanup never touches. The cache holds the archive, the extracted ffmpeg.exe and a
pins.txt that records both hashes. ci/Get-DqixToolchain.ps1 checks the cached exe against
the pinned size and sha256 and says TOOLCHAIN: cache hit when it can be used. Only when
the cache is missing or does not match does the script download the pinned archive named
by DQIX_FFMPEG_URL (autobuild-2026-12-08-12-40 on the FFmpeg-Builds releases page) and
check the archive size and sha256, then the sha256 of the extracted bin/ffmpeg.exe. A
download gets two retries, each a fresh request to the same URL, and says TOOLCHAIN:
downloaded when it succeeds. A mismatch stops the job, names the failed check, and
installs nothing; the script never takes another build.

To seed the cache by hand, put the pinned archive and the extracted ffmpeg.exe in
C:\ci\toolcache as ffmpeg-N-129650-g2b5f17425f-win64-lgpl.zip and ffmpeg.exe, and write
pins.txt beside them with the two hashes. A local build still needs its own copy at
tools\ffmpeg\ffmpeg.exe; the script fills it from the cache or accepts an existing file
when its hash matches the pin.

Pins, in ci/Get-DqixToolchain.ps1:
  archive  ffmpeg-N-129650-g2b5f17425f-win64-lgpl.zip
  archive  size 179597070 bytes, sha256 358467820200295c208e2c58c42f8abb810b998fd794fc80ac41350bb865d048
  exe      size 139274240 bytes, sha256 6e1e81c2a3968d6bc365a6ee2acd00578e8882751bd25b68ddbf13062b15d15d
