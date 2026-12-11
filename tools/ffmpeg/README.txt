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
