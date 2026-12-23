using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

// The movie family contract, one record per .mods file.
//
// A movie is a container fact plus an export fact. The container fact is read by DqixModsMovie from
// the file's own header and verified by its chunk walk; nothing here is guessed. The export fact is
// measured from the file the application's own export path wrote, decoded again by the shipped
// FFmpeg, so a size or a sentence alone never counts as proof.
//
// Every field below is what the application consumes today:
//   Id         the build catalog id, a006407 to a006412 for the six retail movies
//   Source     the path the build catalog lists, relative to the unpacked data root
//   Path       the file on disk
//   Container  the six magic bytes, MODSN3 in all six
//   Codec      the video codec id from the header, 10 in all six, named Mobiclip
//   Width/Height, FrameRate, FrameCount, KeyFrameCount   the header's own numbers
//   Duration   FrameCount / FrameRate; the container carries no timestamp, so this is the only
//              duration the bytes describe. It is computed here and is never stored in the file.
//   HasAudio   the audio codec id is not 0, or any chunk declares audio blocks; false in all six
//   Export     what the export path produced and what the decoder said about it
//
// The export is MP4, MPEG-4 Part 2 video, no audio track: the pinned LGPL FFmpeg carries no encoder
// for the Mobiclip stream and the exporter passes -an. A movie with sound would lose its sound; see
// HasAudio and the named limit in docs/specs/movies-family.md.
public sealed class DqixMovieResource
{
    public string Id;
    public string Source;
    public string Path;
    public string Sha256;
    public string Container;
    public long Bytes;
    // Offset where the whole file was found inside the ROM, or -1 when it was not looked for or
    // not found. A found offset is proof the row's bytes came from the ROM, not from a copy.
    public long RomOffset = -1;
    public int VideoCodec;
    public int Width;
    public int Height;
    public int FrameCount;
    public int KeyFrameCount;
    public float FrameRate;
    public int AudioCodec;
    public int Channels;
    public int SampleRate;
    public bool HasAudio;
    // Set by the export proof: what was written and what a decode of it said.
    public DqixMovieExport Export;

    public double DurationSeconds { get { return FrameRate > 0f ? FrameCount / (double)FrameRate : 0.0; } }
    public string DurationText { get { return FormatDuration(FrameCount, FrameRate); } }
    public string CodecName { get { return VideoCodec == 10 ? "Mobiclip" : "codec id " + VideoCodec.ToString(CultureInfo.InvariantCulture); } }

    public static string FormatDuration(int frames, float rate)
    {
        if (rate <= 0f) return "no rate";
        TimeSpan span = TimeSpan.FromSeconds(frames / (double)rate);
        return span.ToString(@"hh\:mm\:ss\.fff", CultureInfo.InvariantCulture);
    }

    // The one line the Movies page shows. Read from the container, then the computed duration.
    public string Describe()
    {
        return (Id == null ? "" : Id + ": ") + Container + ", " + Width + "x" + Height + " at "
            + FrameRate.ToString("0.###", CultureInfo.InvariantCulture) + " fps, " + FrameCount + " frame(s) ("
            + DurationText + "), " + KeyFrameCount + " keyframe(s), " + CodecName + ", audio "
            + (HasAudio ? "present" : "none") + ".";
    }

    // Reads one file and checks it against the catalog row it came from. A size or a hash that does
    // not match the row is a refusal, not a warning: the row must name these bytes or the row is wrong.
    public static DqixMovieResource FromFile(string id, string source, string path, long bytes, string sha256)
    {
        if (String.IsNullOrEmpty(path) || !File.Exists(path)) throw new FileNotFoundException("Movie file not found.", path);
        byte[] data = File.ReadAllBytes(path);
        if (bytes > 0 && data.Length != bytes)
            throw new InvalidDataException("Catalog row " + id + " says " + bytes + " byte(s) but " + path + " holds " + data.Length + ".");
        string actual = DqixMovieCensus.HashBytes(data);
        if (!String.IsNullOrEmpty(sha256) && !String.Equals(actual, sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Catalog row " + id + " says SHA-256 " + sha256 + " but " + path + " hashes to " + actual + ".");
        DqixModsMovie movie = DqixModsMovie.Read(data, path);
        DqixMovieResource resource = new DqixMovieResource();
        resource.Id = id;
        resource.Source = source;
        resource.Path = System.IO.Path.GetFullPath(path);
        resource.Sha256 = actual;
        resource.Bytes = data.Length;
        resource.Container = Encoding.ASCII.GetString(data, 0, 6);
        resource.VideoCodec = movie.VideoCodec;
        resource.Width = movie.Width;
        resource.Height = movie.Height;
        resource.FrameRate = movie.Fps;
        resource.FrameCount = movie.FrameCount;
        resource.KeyFrameCount = movie.KeyFrameCount;
        resource.AudioCodec = movie.AudioCodec;
        resource.Channels = movie.Channels;
        resource.SampleRate = movie.SampleRate;
        // The header's audio id and every chunk's audio-block count, so neither one alone can hide sound.
        resource.HasAudio = movie.AudioCodec != 0;
        foreach (int blocks in movie.FrameAudioBlocks) if (blocks != 0) { resource.HasAudio = true; break; }
        return resource;
    }
}

// What the export path wrote, and what a decode of that file said. Both halves are needed: a file
// that exists is not a file that plays, and a decoder that reads it proves the frame count and the
// duration from the produced bytes.
public sealed class DqixMovieExport
{
    public bool Produced;
    public string File;
    public string Detail;
    public string Sha256;
    public long Bytes;
    public int DecodedFrames;
    public double DecodedSeconds;
    public int DecodedWidth;
    public int DecodedHeight;
    public float DecodedRate;
    public string VideoCodec;
    public bool Verified;

    public string Sentence()
    {
        if (!Produced) return "not exported: " + Detail;
        return Bytes + " byte(s), sha256 " + Sha256 + ", decoded " + DecodedFrames + " frame(s) in " + DecodedSeconds.ToString("0.###", CultureInfo.InvariantCulture)
            + " s at " + DecodedWidth + "x" + DecodedHeight + ", " + DecodedRate.ToString("0.###", CultureInfo.InvariantCulture) + " fps, "
            + (String.IsNullOrEmpty(VideoCodec) ? "codec not read" : VideoCodec)
            + (Verified ? "; verified against the container." : "; NOT verified: " + Detail);
    }
}

// Reads the build catalog, hashes each row's file, finds the file inside the ROM, and checks an
// exported MP4 with the pinned FFmpeg. The catalog is the list of rows; nothing here invents a row.
public static class DqixMovieCensus
{
    // The catalog file itself. A prepared build holds TEXTURE_EXPORT beside its checkpoint, and that build
    // folder is what the application hands its pages, so the direct path is the normal one. A caller that
    // passes the workspace root instead of its build folder is answered by looking two folders down, the
    // same depth DqixAreaScenes.MapFolder uses. Only folder names are read: this lookup never enumerates
    // files, so a catalog is not found by searching a tree of resources.
    public static string FindCatalog(string root)
    {
        string tried;
        return FindCatalog(root, out tried);
    }

    // The same lookup, and the paths it tried, so a caller can name them instead of saying "not found".
    public static string FindCatalog(string root, out string tried)
    {
        List<string> paths = new List<string>();
        string full = String.IsNullOrEmpty(root) ? null : Path.GetFullPath(root);
        if (full == null || !Directory.Exists(full))
        {
            tried = (root ?? "no workspace") + " (not there)";
            return null;
        }
        string direct = Path.Combine(full, @"TEXTURE_EXPORT\files.csv");
        if (File.Exists(direct)) { tried = direct; return direct; }
        paths.Add(direct);
        try
        {
            foreach (string first in Directory.GetDirectories(full))
            {
                string one = Path.Combine(first, @"TEXTURE_EXPORT\files.csv");
                if (File.Exists(one)) { tried = one; return one; }
                paths.Add(one);
                foreach (string second in Directory.GetDirectories(first))
                {
                    string two = Path.Combine(second, @"TEXTURE_EXPORT\files.csv");
                    if (File.Exists(two)) { tried = two; return two; }
                    paths.Add(two);
                }
            }
        }
        catch (UnauthorizedAccessException) { }
        catch (IOException) { }
        tried = String.Join("; ", paths.ToArray());
        return null;
    }

    public static List<DqixMovieResource> Read(string catalogPath)
    {
        return Read(catalogPath, null);
    }

    // The same rows, and every row that cannot be read written into differences instead of ending the
    // whole list. A page needs one bad row named next to the good ones; a proof needs the strict form
    // above, which still throws. A bad row is named and left out: it is never repaired and never guessed.
    public static List<DqixMovieResource> Read(string catalogPath, IList<string> differences)
    {
        if (String.IsNullOrEmpty(catalogPath) || !File.Exists(catalogPath))
            throw new FileNotFoundException("No build catalog at " + catalogPath + ".", catalogPath);
        List<string[]> rows = ReadCsv(catalogPath);
        if (rows.Count == 0) throw new InvalidDataException("The build catalog " + catalogPath + " is empty.");
        Dictionary<string, int> columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < rows[0].Length; i++) if (!columns.ContainsKey(rows[0][i])) columns[rows[0][i]] = i;
        foreach (string needed in new string[] { "Id", "Source", "Path", "Signature", "Extension", "Bytes", "SHA256" })
            if (!columns.ContainsKey(needed)) throw new InvalidDataException("The build catalog has no " + needed + " column.");
        List<DqixMovieResource> movies = new List<DqixMovieResource>();
        for (int r = 1; r < rows.Count; r++)
        {
            string[] row = rows[r];
            string extension = Cell(row, columns["Extension"]);
            if (!String.Equals(extension, ".mods", StringComparison.OrdinalIgnoreCase)) continue;
            string signature = Cell(row, columns["Signature"]);
            // The catalog names the bytes; a .mods row that does not hold a MODS signature is not a movie.
            if (!signature.StartsWith("MODS", StringComparison.Ordinal)) continue;
            long bytes = 0;
            Int64.TryParse(Cell(row, columns["Bytes"]), NumberStyles.Integer, CultureInfo.InvariantCulture, out bytes);
            string id = Cell(row, columns["Id"]), source = Cell(row, columns["Source"]), path = Cell(row, columns["Path"]);
            try { movies.Add(DqixMovieResource.FromFile(id, source, path, bytes, Cell(row, columns["SHA256"]))); }
            catch (Exception error)
            {
                if (differences == null) throw;
                differences.Add("catalog row " + id + " names " + source + " (" + path + ") and the workspace cannot supply it: " + error.Message);
            }
        }
        movies.Sort(delegate(DqixMovieResource a, DqixMovieResource b) { return String.CompareOrdinal(a.Id, b.Id); });
        return movies;
    }

    // Finds every movie's whole byte string inside the ROM in one pass. A head of 32 bytes is
    // compared first, then the rest of the file, so a match is the whole file and not a prefix.
    public static int LocateInRom(byte[] rom, List<DqixMovieResource> movies)
    {
        if (rom == null || movies == null || movies.Count == 0) return 0;
        List<byte[]> payloads = new List<byte[]>();
        foreach (DqixMovieResource movie in movies) payloads.Add(File.ReadAllBytes(movie.Path));
        int matched = 0;
        int smallest = Int32.MaxValue;
        foreach (byte[] payload in payloads) if (payload.Length < smallest) smallest = payload.Length;
        for (int at = 0; at + smallest <= rom.Length; at++)
        {
            if (rom[at] != (byte)'M' || rom[at + 1] != (byte)'O' || rom[at + 2] != (byte)'D' || rom[at + 3] != (byte)'S') continue;
            for (int m = 0; m < movies.Count; m++)
            {
                if (movies[m].RomOffset >= 0) continue;
                byte[] payload = payloads[m];
                if (at + payload.Length > rom.Length) continue;
                bool same = true;
                for (int k = 0; k < payload.Length; k++)
                    if (rom[at + k] != payload[k]) { same = false; break; }
                if (!same) continue;
                movies[m].RomOffset = at;
                matched++;
            }
        }
        return matched;
    }

    // Decodes the produced MP4 to a null output and reads the frame count, the duration, the size,
    // the rate and the codec from that decode. The container's own numbers are the yardstick.
    public static DqixMovieExport Verify(DqixMovieResource movie, string mp4)
    {
        DqixMovieExport export = new DqixMovieExport();
        export.File = mp4;
        if (String.IsNullOrEmpty(mp4) || !File.Exists(mp4)) { export.Detail = "the export wrote no file"; return export; }
        export.Produced = true;
        export.Bytes = new FileInfo(mp4).Length;
        export.Sha256 = HashFile(mp4);
        string ffmpeg = DqixMovieTools.Locate();
        if (String.IsNullOrEmpty(ffmpeg)) { export.Detail = DqixMovieTools.Requirement; return export; }
        DqixProcessResult result = DqixMovieTools.Run(ffmpeg,
            "-hide_banner -nostdin -i \"" + mp4 + "\" -progress pipe:1 -f null -", CancellationToken.None);
        if (result.ExitCode != 0)
        {
            export.Detail = "the decoder exited " + result.ExitCode.ToString(CultureInfo.InvariantCulture) + ": " + DqixMovieTools.Trim(result.Error);
            return export;
        }
        // Progress lines are machine-readable: frame=, out_time_us=, progress=end.
        foreach (string raw in result.Output.Split('\n'))
        {
            string line = raw.Trim();
            int equals = line.IndexOf('=');
            if (equals <= 0) continue;
            string key = line.Substring(0, equals), value = line.Substring(equals + 1).Trim();
            if (key == "frame")
            {
                int frames;
                if (Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out frames)) export.DecodedFrames = frames;
            }
            else if (key == "out_time_us")
            {
                long micros;
                if (Int64.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out micros)) export.DecodedSeconds = micros / 1000000.0;
            }
            else if (key == "out_time")
            {
                TimeSpan span;
                if (export.DecodedSeconds == 0.0 && TimeSpan.TryParseExact(value, @"hh\:mm\:ss\.ffffff", CultureInfo.InvariantCulture, out span))
                    export.DecodedSeconds = span.TotalSeconds;
            }
        }
        // The stream line names the codec, the size and the rate of the file that was written. Only
        // the input section is read: the null muxer writes its own video line with another codec name.
        bool input = true;
        foreach (string raw in result.Error.Split('\n'))
        {
            string line = raw.Trim();
            if (line.StartsWith("Output #", StringComparison.Ordinal)) { input = false; continue; }
            if (!input || line.IndexOf("Video:", StringComparison.Ordinal) < 0) continue;
            int colon = line.IndexOf("Video:", StringComparison.Ordinal) + 6;
            string after = line.Substring(colon).Trim();
            int comma = after.IndexOf(',');
            export.VideoCodec = comma > 0 ? after.Substring(0, comma).Trim() : after;
            // The size is its own comma-separated token, such as "256x192" or "256x192 [SAR 1:1 ...]".
            // A raw search for an 'x' finds the 'x' in a codec tag like "0x7634706D" instead.
            foreach (string rawToken in after.Split(','))
            {
                string token = rawToken.Trim();
                int space = token.IndexOf(' ');
                if (space > 0) token = token.Substring(0, space);
                int x = token.IndexOf('x');
                if (x <= 0 || x >= token.Length - 1) continue;
                bool digits = true;
                for (int k = 0; k < x && digits; k++) if (!Char.IsDigit(token[k])) digits = false;
                for (int k = x + 1; k < token.Length && digits; k++) if (!Char.IsDigit(token[k])) digits = false;
                if (!digits) continue;
                Int32.TryParse(token.Substring(0, x), NumberStyles.Integer, CultureInfo.InvariantCulture, out export.DecodedWidth);
                Int32.TryParse(token.Substring(x + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out export.DecodedHeight);
                break;
            }
            int fps = after.IndexOf(" fps", StringComparison.Ordinal);
            if (fps > 0)
            {
                int start = fps;
                while (start > 0 && (Char.IsDigit(after[start - 1]) || after[start - 1] == '.')) start--;
                float rate;
                if (Single.TryParse(after.Substring(start, fps - start), NumberStyles.Float, CultureInfo.InvariantCulture, out rate)) export.DecodedRate = rate;
            }
            // One input video stream is enough; a second Video line is an output stream.
            break;
        }
        // Every number the file's own header gives must come back from the produced file.
        string failure = null;
        if (export.DecodedFrames != movie.FrameCount)
            failure = "the decode counted " + export.DecodedFrames + " frame(s), the header says " + movie.FrameCount;
        else if (movie.FrameRate <= 0f)
            failure = "the header carries no frame rate";
        else if (Math.Abs(export.DecodedSeconds - movie.DurationSeconds) > (1.0 / movie.FrameRate) + 0.001)
            failure = "the decode ran " + export.DecodedSeconds.ToString("0.###", CultureInfo.InvariantCulture) + " s, the header implies " + movie.DurationSeconds.ToString("0.###", CultureInfo.InvariantCulture) + " s";
        else if (export.DecodedWidth != movie.Width || export.DecodedHeight != movie.Height)
            failure = "the decode is " + export.DecodedWidth + "x" + export.DecodedHeight + ", the header says " + movie.Width + "x" + movie.Height;
        else if (Math.Abs(export.DecodedRate - movie.FrameRate) > 0.05)
            failure = "the decode is " + export.DecodedRate.ToString("0.###", CultureInfo.InvariantCulture) + " fps, the header says " + movie.FrameRate.ToString("0.###", CultureInfo.InvariantCulture) + " fps";
        export.Verified = failure == null;
        export.Detail = failure == null ? "the header, the export and the decode agree" : failure;
        return export;
    }

    // The app build that did the work, so the record names it instead of describing it.
    public static string MachineJson(string key, string value)
    {
        return "\"" + key + "\":\"" + Escape(value) + "\"";
    }

    public static string Escape(string text)
    {
        if (String.IsNullOrEmpty(text)) return "";
        StringBuilder escaped = new StringBuilder(text.Length + 8);
        foreach (char c in text)
        {
            switch (c)
            {
                case '"': escaped.Append("\\\""); break;
                case '\\': escaped.Append("\\\\"); break;
                case '\r': escaped.Append("\\r"); break;
                case '\n': escaped.Append("\\n"); break;
                case '\t': escaped.Append("\\t"); break;
                default: escaped.Append(c); break;
            }
        }
        return escaped.ToString();
    }

    public static string HashFile(string path)
    {
        using (FileStream stream = File.OpenRead(path))
        using (SHA256 sha = SHA256.Create())
            return ToHex(sha.ComputeHash(stream));
    }

    public static string HashBytes(byte[] data)
    {
        using (SHA256 sha = SHA256.Create())
            return ToHex(sha.ComputeHash(data));
    }

    static string ToHex(byte[] hash)
    {
        StringBuilder text = new StringBuilder(hash.Length * 2);
        foreach (byte value in hash) text.Append(value.ToString("X2", CultureInfo.InvariantCulture));
        return text.ToString();
    }

    // A minimal CSV reader: quoted cells, doubled quotes inside a cell, and the UTF-8 byte order mark.
    static List<string[]> ReadCsv(string path)
    {
        List<string[]> rows = new List<string[]>();
        using (StreamReader reader = new StreamReader(path, Encoding.UTF8, true))
        {
            StringBuilder cell = new StringBuilder();
            List<string> row = new List<string>();
            bool quoted = false;
            int read;
            while ((read = reader.Read()) >= 0)
            {
                char c = (char)read;
                if (quoted)
                {
                    if (c == '"')
                    {
                        if (reader.Peek() == '"') { cell.Append('"'); reader.Read(); }
                        else quoted = false;
                    }
                    else cell.Append(c);
                    continue;
                }
                if (c == '"') { quoted = true; continue; }
                if (c == ',') { row.Add(cell.ToString()); cell.Length = 0; continue; }
                if (c == '\n' || c == '\r')
                {
                    if (c == '\r' && reader.Peek() == '\n') reader.Read();
                    row.Add(cell.ToString()); cell.Length = 0;
                    if (row.Count > 1 || row[0].Length > 0) rows.Add(row.ToArray());
                    row = new List<string>();
                    continue;
                }
                cell.Append(c);
            }
            if (cell.Length > 0 || row.Count > 0)
            {
                row.Add(cell.ToString());
                if (row.Count > 1 || row[0].Length > 0) rows.Add(row.ToArray());
            }
        }
        // The first cell of the header can carry the byte order mark.
        if (rows.Count > 0 && rows[0].Length > 0) rows[0][0] = rows[0][0].TrimStart('\uFEFF');
        return rows;
    }

    static string Cell(string[] row, int index)
    {
        return index >= 0 && index < row.Length ? (row[index] ?? "").Trim() : "";
    }
}
