using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

// One rule for every export destination. The caller names the place, the exported name must be a
// plain file name, an existing file or a folder that already holds files is refused, and a destination
// inside a protected location (a ROM, the data workspace, the application folder, a prepared build) is
// refused. Every exporter calls this instead of writing its own check.
public static class DqixExportRules
{
    static readonly char[] Reserved = new char[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' };
    // Places no export may write into. Registered once at startup from the paths the app already knows,
    // so every exporter shares one containment rule.
    static readonly List<string> Protected = new List<string>();
    // Folders under a protected root that are still for the user's exports. The workspace is
    // protected as a whole, but its Exports folder is the one place an export may go.
    static readonly List<string> Allowed = new List<string>();
    // The folder that holds each registered ROM. A destination folder that is that folder, inside
    // it, or one of its parent folders is refused: the ROM folder and the folders above it are
    // read-only, so a stray export can never land beside the ROM.
    static readonly List<string> RomFolders = new List<string>();
    // Off unless a caller turns it on. No window offers it yet, so in the shipped application an
    // existing file is always refused.
    static bool overwriteAllowed;

    public static void ProtectFolder(string path)
    {
        if (String.IsNullOrEmpty(path)) return;
        string full = Path.GetFullPath(path).TrimEnd('\\', '/');
        if (!Protected.Contains(full)) Protected.Add(full);
    }

    // A single file that no export may replace, such as the ROM.
    public static void ProtectFile(string path)
    {
        if (String.IsNullOrEmpty(path)) return;
        string full = Path.GetFullPath(path);
        if (!Protected.Contains(full)) Protected.Add(full);
    }

    // A ROM named by -RomPath or -Prepare, or by the environment: the exact file, its containing
    // folder and the folders above that folder are protected as destinations. Other folders on the
    // same drive remain usable destinations. A ROM placed directly in a drive root protects the file
    // and the root folder itself, not the whole drive.
    public static void ProtectRom(string path)
    {
        if (String.IsNullOrEmpty(path)) return;
        string full = Path.GetFullPath(path);
        ProtectFile(full);
        string parent = Path.GetDirectoryName(full);
        if (String.IsNullOrEmpty(parent)) return;
        string root = Path.GetPathRoot(full);
        string folder = parent.TrimEnd('\\', '/');
        if (folder.Length > 0 && !RomFolders.Contains(folder)) RomFolders.Add(folder);
        if (!String.IsNullOrEmpty(root) && String.Equals(folder, root.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) return;
        ProtectFolder(parent);
    }

    // A folder inside a protected root that is still a legal export destination, such as the
    // workspace's own Exports folder. A path under it is accepted before the protected roots are
    // checked; every other folder of the workspace stays protected.
    public static void AllowFolder(string path)
    {
        if (String.IsNullOrEmpty(path)) return;
        string full = Path.GetFullPath(path).TrimEnd('\\', '/');
        if (!Allowed.Contains(full)) Allowed.Add(full);
    }

    public static void AllowOverwrite(bool value) { overwriteAllowed = value; }

    public static IList<string> ProtectedRoots() { return Protected.AsReadOnly(); }

    public static IList<string> AllowedRoots() { return Allowed.AsReadOnly(); }

    public static void Reset() { Protected.Clear(); Allowed.Clear(); RomFolders.Clear(); overwriteAllowed = false; }

    // True when path is the folder itself or a path inside it. A drive root trimmed to "C:" after
    // its trailing separator still contains every path on that drive.
    public static bool IsAtOrUnder(string path, string folder)
    {
        if (String.IsNullOrEmpty(path) || String.IsNullOrEmpty(folder)) return false;
        string p = path.TrimEnd('\\', '/');
        string f = folder.TrimEnd('\\', '/');
        if (p.Length == 0 || f.Length == 0) return false;
        if (String.Equals(p, f, StringComparison.OrdinalIgnoreCase)) return true;
        if (p.Length <= f.Length) return false;
        if (!String.Equals(p.Substring(0, f.Length), f, StringComparison.OrdinalIgnoreCase)) return false;
        char next = p[f.Length];
        return next == '\\' || next == '/';
    }

    static bool Inside(string full, string root)
    {
        return String.Equals(full, root, StringComparison.OrdinalIgnoreCase) ||
            (full.Length > root.Length && full.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) ||
            (full.Length > root.Length && full.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase));
    }

    static void EnsureAllowed(string full, string what) { EnsureAllowed(full, what, false); }

    static void EnsureAllowed(string full, string what, bool destinationIsFile)
    {
        string destinationFolder = full;
        if (destinationIsFile)
        {
            try { destinationFolder = Path.GetDirectoryName(full); } catch (ArgumentException) { destinationFolder = full; }
        }
        // The ROM folder rule is checked first so every refusal in or above the ROM folder carries
        // the read-only ROM folder message, even when the same folder is also a protected root.
        foreach (string romFolder in RomFolders)
        {
            // The destination folder is refused when it is the ROM folder, a folder inside it, or one
            // of its parent folders. For a file destination the parent is the folder that gets the file.
            string root = null;
            try { root = Path.GetPathRoot(romFolder); } catch (ArgumentException) { }
            bool romAtDriveRoot = !String.IsNullOrEmpty(root) && String.Equals(romFolder.TrimEnd('\\', '/'), root.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
            bool insideRom = !romAtDriveRoot && IsAtOrUnder(destinationFolder, romFolder);
            bool atOrAboveRom = IsAtOrUnder(romFolder, destinationFolder);
            if (insideRom || atOrAboveRom)
                throw new IOException("Export refused: the " + what + " \"" + full + "\" is in the ROM folder or a parent folder of the ROM folder \"" + romFolder +
                    "\" (a protected location). The ROM folder and the folders above it are read-only; choose a destination outside them.");
        }
        foreach (string allow in Allowed) if (Inside(full, allow)) return;
        foreach (string guard in Protected)
        {
            if (!Inside(full, guard)) continue;
            throw new IOException("Export refused: the " + what + " \"" + full + "\" is inside a protected location \"" + guard +
                "\". Choose a destination outside the ROM, the data workspace, the application folder and any prepared build.");
        }
    }

    // The containment rule alone, for a caller that has its own message for the destination.
    public static void AssertAllowed(string path, string what)
    {
        if (String.IsNullOrEmpty(path)) throw new ArgumentException("A " + what + " is required.");
        EnsureAllowed(Local(path), what, false);
    }

    // A local destination with no reparse point in any existing part. A junction, a symbolic link
    // or a mount point would make a path look inside a folder it does not belong to, so a write is
    // refused before it starts. A part that does not exist yet has no link to follow.
    static string Local(string path)
    {
        string full = Path.GetFullPath(path);
        if (full.StartsWith("\\\\", StringComparison.Ordinal)) throw new IOException("Export refused: a normal local drive path is required: " + full);
        for (string current = full; !String.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
        {
            try
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Export refused: the destination passes through a reparse point (junction, symbolic link or mount point): " + current);
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
        return full;
    }

    // A validated export name: non-empty, bounded, no separator and no reserved character.
    public static string Name(string value, string what)
    {
        if (String.IsNullOrEmpty(value) || value.Length > 128)
            throw new ArgumentException("A " + what + " is required and may not exceed 128 characters.");
        if (value == "." || value == ".." || value.IndexOfAny(Reserved) >= 0 || value.Trim() != value)
            throw new ArgumentException("The " + what + " is not a plain file name: \"" + value + "\".");
        return value;
    }

    // A destination that holds nothing yet: no file of that name and no non-empty folder.
    public static void RequireNewFolder(string path)
    {
        if (String.IsNullOrEmpty(path)) throw new ArgumentException("A destination folder is required.");
        string full = Local(path);
        EnsureAllowed(full, "destination folder", false);
        if (File.Exists(full)) throw new IOException("Export refused: \"" + full + "\" already holds a file; choose a new name.");
        if (!overwriteAllowed && Directory.Exists(full) && Directory.GetFileSystemEntries(full).Length > 0)
            throw new IOException("Export refused: \"" + full + "\" already holds files; choose an empty folder.");
    }

    // A basket is a folder of exported files that appears complete or not at all. The files are written
    // into "<destination>.partial-<id>" beside the destination, a manifest is written last, and the
    // folder is then moved into place in one step. A process that dies before the move leaves only the
    // partial folder, which the next export attempt for the same destination removes, even when the
    // destination itself now exists. Nothing is ever written into the destination itself, so a
    // half-written basket cannot look finished.
    public sealed class DqixExportBasket : IDisposable
    {
        public const string ManifestName = "basket.json";
        public const string PartialJournal = "basket.partial.txt";
        public const string PartialSuffix = ".partial-";
        // Schema 2 gives each entry a length and a hash of the delivered bytes. Schema 1 named the
        // files only, so a reader can still list one but cannot verify it.
        public const int ManifestSchemaVersion = 2;

        // One delivered file, as the manifest records it.
        sealed class ManifestEntry
        {
            public string Name;
            public long? Bytes;
            public string SHA256;
        }

        public string Destination;
        public string Folder;
        bool committed;
        bool keep;

        /// <summary>Starts a basket for a destination that holds nothing yet.</summary>
        public static DqixExportBasket Create(string destination)
        {
            if (String.IsNullOrEmpty(destination)) throw new ArgumentException("A destination folder is required.");
            string full = Local(destination);
            // Containment first, so a protected location keeps its own message. Then sweep any stale
            // partial folder for this destination before the destination checks can stop this retry.
            AssertAllowed(full, "destination folder");
            Recover(full);
            if (File.Exists(full)) throw new IOException("Export refused: \"" + full + "\" already holds a file; choose a new name.");
            if (Directory.Exists(full))
                throw new IOException("Export refused: \"" + full + "\" already holds a basket or other files; a basket is written into a new folder. Choose a new name.");
            DqixExportBasket basket = new DqixExportBasket();
            basket.Destination = full;
            basket.Folder = full + PartialSuffix + Guid.NewGuid().ToString("N").Substring(0, 8);
            Directory.CreateDirectory(basket.Folder);
            WriteText(Path.Combine(basket.Folder, PartialJournal),
                "destination=" + full + "\r\nstarted=" + DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture) + "\r\n");
            return basket;
        }

        /// <summary>
        /// Removes the unfinished attempts for this destination and returns what it removed. An attempt
        /// that names another destination, or that has no journal, is left alone: it is not ours.
        /// </summary>
        public static IList<string> Recover(string destination)
        {
            List<string> removed = new List<string>();
            if (String.IsNullOrEmpty(destination)) return removed;
            string full = Path.GetFullPath(destination);
            string parent = Path.GetDirectoryName(full);
            if (String.IsNullOrEmpty(parent) || !Directory.Exists(parent)) return removed;
            string prefix = Path.GetFileName(full) + PartialSuffix;
            foreach (string folder in Directory.GetDirectories(parent, prefix + "*"))
            {
                string name = Path.GetFileName(folder);
                if (name.Length <= prefix.Length || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                string journal = Path.Combine(folder, PartialJournal);
                if (!File.Exists(journal)) continue;
                if (!String.Equals(ReadDestination(journal), full, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    Directory.Delete(folder, true);
                    removed.Add(folder);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return removed;
        }

        /// <summary>Writes the manifest and moves the folder into place in one step.</summary>
        public void Commit()
        {
            if (committed) return;
            List<string> names = new List<string>();
            foreach (string file in Directory.GetFiles(Folder))
            {
                string name = Path.GetFileName(file);
                if (!String.Equals(name, PartialJournal, StringComparison.OrdinalIgnoreCase)) names.Add(name);
            }
            names.Sort(StringComparer.Ordinal);
            List<ManifestEntry> entries = new List<ManifestEntry>();
            foreach (string name in names)
            {
                // The length and hash are read back from the file this basket wrote, never from the
                // source the exporter copied. The folder is then renamed into the destination, so these
                // are the bytes the destination holds.
                entries.Add(Measure(name, Path.Combine(Folder, name)));
            }
            WriteText(Path.Combine(Folder, ManifestName), Manifest(entries));
            File.Delete(Path.Combine(Folder, PartialJournal));
            if (Directory.Exists(Destination) || File.Exists(Destination))
            {
                // Nothing is ever deleted here. A destination that appeared while the basket was
                // written is left exactly as it is, and the basket is kept, so neither side loses a
                // byte. The commit is one step, or it does not happen.
                keep = true;
                throw new IOException("Export refused: \"" + Destination + "\" appeared while the basket was written; the basket is kept at \"" + Folder + "\". Choose a new name.");
            }
            Directory.Move(Folder, Destination);
            committed = true;
        }

        /// <summary>A basket that was not committed removes its own temporary folder.</summary>
        public void Dispose()
        {
            if (committed || keep) return;
            try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        /// <summary>What a destination holds: a whole basket, an unfinished attempt, damage, or nothing.</summary>
        public sealed class BasketState
        {
            public string Destination;
            /// <summary>complete, incomplete, damaged or missing.</summary>
            public string State;
            public string Reason;
            public List<string> Files = new List<string>();
            public List<string> Missing = new List<string>();
            /// <summary>Files whose entry names no length or hash, so their bytes were not checked.</summary>
            public List<string> Unpinned = new List<string>();
            /// <summary>True only when every file was read back and matched its Bytes and SHA256.</summary>
            public bool Verified;
            public int SchemaVersion;
            public bool Complete { get { return State == "complete"; } }
        }

        /// <summary>
        /// Reads a destination and says what is there. A completed basket is checked against every file
        /// it lists, so a reader verifies it instead of assuming it. An attempt that never reached the
        /// move is reported as incomplete, never as a basket.
        /// </summary>
        public static BasketState Inspect(string destination)
        {
            if (String.IsNullOrEmpty(destination)) throw new ArgumentException("A destination folder is required.");
            string full = Path.GetFullPath(destination);
            BasketState state = new BasketState { Destination = full };
            if (!Directory.Exists(full))
            {
                if (File.Exists(full)) { state.State = "damaged"; state.Reason = "The destination is a file, not a basket."; return state; }
                IList<string> partials = Unfinished(full);
                if (partials.Count > 0)
                {
                    state.State = "incomplete";
                    state.Reason = "An earlier export did not finish; the unfinished attempt is at \"" + partials[0] + "\" and no basket was written.";
                    return state;
                }
                state.State = "missing";
                state.Reason = "The destination holds nothing.";
                return state;
            }
            string manifest = Path.Combine(full, ManifestName);
            if (!File.Exists(manifest))
            {
                state.State = "damaged";
                state.Reason = "The destination holds no " + ManifestName + ", so it is not a basket this tool wrote.";
                return state;
            }
            string text;
            try { text = File.ReadAllText(manifest); }
            catch (IOException error) { state.State = "damaged"; state.Reason = "The basket manifest cannot be read: " + error.Message; return state; }
            if (text.IndexOf("\"Kind\": \"dqix-export-basket\"", StringComparison.Ordinal) < 0)
            {
                state.State = "damaged";
                state.Reason = "The basket manifest does not name a dqix-export-basket.";
                return state;
            }
            state.SchemaVersion = SchemaVersionOf(text);
            List<ManifestEntry> entries = ManifestEntries(text);
            if (entries.Count == 0)
            {
                state.State = "damaged";
                state.Reason = "The basket manifest names no files, so it is not a basket this tool wrote.";
                return state;
            }
            foreach (ManifestEntry entry in entries)
            {
                state.Files.Add(entry.Name);
                if (!File.Exists(Path.Combine(full, entry.Name))) state.Missing.Add(entry.Name);
            }
            if (state.Missing.Count > 0)
            {
                state.State = "damaged";
                state.Reason = "The basket is missing " + state.Missing.Count + " file(s) it names: " + String.Join(", ", state.Missing.ToArray()) + ".";
                return state;
            }
            foreach (ManifestEntry entry in entries)
            {
                if (entry.Bytes == null || String.IsNullOrEmpty(entry.SHA256))
                {
                    state.Unpinned.Add(entry.Name);
                    continue;
                }
                string path = Path.Combine(full, entry.Name);
                long length = new FileInfo(path).Length;
                if (length != entry.Bytes.Value)
                {
                    state.State = "damaged";
                    state.Reason = "The basket is damaged: \"" + entry.Name + "\" failed its Bytes check; the manifest says " +
                        entry.Bytes.Value.ToString(CultureInfo.InvariantCulture) + " bytes and the file holds " +
                        length.ToString(CultureInfo.InvariantCulture) + ".";
                    return state;
                }
                string hash;
                try { hash = HashFile(path); }
                catch (IOException error) { state.State = "damaged"; state.Reason = "The basket is damaged: \"" + entry.Name + "\" could not be read for its SHA256 check: " + error.Message; return state; }
                catch (UnauthorizedAccessException error) { state.State = "damaged"; state.Reason = "The basket is damaged: \"" + entry.Name + "\" could not be read for its SHA256 check: " + error.Message; return state; }
                if (!String.Equals(hash, entry.SHA256, StringComparison.OrdinalIgnoreCase))
                {
                    state.State = "damaged";
                    state.Reason = "The basket is damaged: \"" + entry.Name + "\" failed its SHA256 check; the manifest says " +
                        entry.SHA256 + " and the file hashes to " + hash + ".";
                    return state;
                }
            }
            if (state.Unpinned.Count > 0)
            {
                state.State = "unpinned";
                state.Verified = false;
                state.Reason = "The basket holds every file it names (" + entries.Count.ToString(CultureInfo.InvariantCulture) +
                    ") but the manifest is unpinned: schema " + state.SchemaVersion.ToString(CultureInfo.InvariantCulture) +
                    " names files without Bytes and SHA256, so " + String.Join(", ", state.Unpinned.ToArray()) + " was not verified.";
                return state;
            }
            state.Verified = true;
            state.State = "complete";
            state.Reason = "The basket holds every file it names (" + entries.Count.ToString(CultureInfo.InvariantCulture) + ") and each matches its Bytes and SHA256.";
            return state;
        }

        /// <summary>The unfinished attempts for a destination, without removing them.</summary>
        public static IList<string> Unfinished(string destination)
        {
            List<string> found = new List<string>();
            if (String.IsNullOrEmpty(destination)) return found;
            string full = Path.GetFullPath(destination);
            string parent = Path.GetDirectoryName(full);
            if (String.IsNullOrEmpty(parent) || !Directory.Exists(parent)) return found;
            string prefix = Path.GetFileName(full) + PartialSuffix;
            foreach (string folder in Directory.GetDirectories(parent, prefix + "*"))
            {
                string name = Path.GetFileName(folder);
                if (name.Length <= prefix.Length || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                string journal = Path.Combine(folder, PartialJournal);
                if (!File.Exists(journal)) continue;
                if (!String.Equals(ReadDestination(journal), full, StringComparison.OrdinalIgnoreCase)) continue;
                found.Add(folder);
            }
            return found;
        }

        // The entries the manifest lists, read back from our own writer. Schema 2 writes an object per
        // file; schema 1 wrote a bare quoted name, which reads as an entry with no length and no hash.
        static List<ManifestEntry> ManifestEntries(string text)
        {
            List<ManifestEntry> entries = new List<ManifestEntry>();
            int start = text.IndexOf("\"Files\": [", StringComparison.Ordinal);
            if (start < 0) return entries;
            int index = start + "\"Files\": [".Length;
            while (index < text.Length)
            {
                char current = text[index];
                if (current == ']') break;
                if (current == '"')
                {
                    entries.Add(new ManifestEntry { Name = ReadQuoted(text, ref index) });
                    continue;
                }
                if (current == '{')
                {
                    int end = ClosingBrace(text, index);
                    if (end < 0) break;
                    string body = text.Substring(index + 1, end - index - 1);
                    ManifestEntry entry = new ManifestEntry();
                    entry.Name = Field(body, "Name");
                    entry.SHA256 = Field(body, "SHA256");
                    string bytes = Field(body, "Bytes");
                    long length;
                    if (bytes != null && Int64.TryParse(bytes, NumberStyles.Integer, CultureInfo.InvariantCulture, out length)) entry.Bytes = length;
                    entries.Add(entry);
                    index = end + 1;
                    continue;
                }
                index++;
            }
            return entries;
        }

        // A JSON string that starts at the quote under index; index ends just after the closing quote.
        static string ReadQuoted(string text, ref int index)
        {
            StringBuilder value = new StringBuilder();
            index++;
            while (index < text.Length && text[index] != '"')
            {
                if (text[index] == '\\' && index + 1 < text.Length) { index++; value.Append(text[index]); }
                else value.Append(text[index]);
                index++;
            }
            index++;
            return value.ToString();
        }

        static int ClosingBrace(string text, int start)
        {
            int depth = 0;
            bool quoted = false;
            for (int index = start; index < text.Length; index++)
            {
                char current = text[index];
                if (quoted)
                {
                    if (current == '\\') { index++; continue; }
                    if (current == '"') quoted = false;
                    continue;
                }
                if (current == '"') { quoted = true; continue; }
                if (current == '{') depth++;
                else if (current == '}')
                {
                    depth--;
                    if (depth == 0) return index;
                }
            }
            return -1;
        }

        // A quoted or bare value of one field, such as Bytes (a number) or SHA256 (a string).
        static string Field(string body, string name)
        {
            int at = body.IndexOf("\"" + name + "\":", StringComparison.Ordinal);
            if (at < 0) return null;
            int index = at + name.Length + 3;
            while (index < body.Length && Char.IsWhiteSpace(body[index])) index++;
            if (index >= body.Length) return null;
            if (body[index] == '"') return ReadQuoted(body, ref index);
            int stop = index;
            while (stop < body.Length && body[stop] != ',' && body[stop] != '}') stop++;
            return body.Substring(index, stop - index).Trim();
        }

        static int SchemaVersionOf(string text)
        {
            int at = text.IndexOf("\"SchemaVersion\":", StringComparison.Ordinal);
            if (at < 0) return 0;
            int index = at + "\"SchemaVersion\":".Length;
            while (index < text.Length && !Char.IsDigit(text[index])) index++;
            int stop = index;
            while (stop < text.Length && Char.IsDigit(text[stop])) stop++;
            int version;
            return Int32.TryParse(text.Substring(index, stop - index), NumberStyles.Integer, CultureInfo.InvariantCulture, out version) ? version : 0;
        }

        // Length and hash of a file as it now sits on disk.
        static ManifestEntry Measure(string name, string path)
        {
            ManifestEntry entry = new ManifestEntry { Name = name };
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                entry.Bytes = stream.Length;
                using (SHA256 sha = SHA256.Create()) entry.SHA256 = Hex(sha.ComputeHash(stream));
            }
            return entry;
        }

        static string HashFile(string path)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (SHA256 sha = SHA256.Create()) return Hex(sha.ComputeHash(stream));
        }

        static string Hex(byte[] bytes)
        {
            StringBuilder text = new StringBuilder(bytes.Length * 2);
            foreach (byte value in bytes) text.Append(value.ToString("x2", CultureInfo.InvariantCulture));
            return text.ToString();
        }

        static string ReadDestination(string journal)
        {
            try
            {
                foreach (string line in File.ReadAllLines(journal))
                    if (line.StartsWith("destination=", StringComparison.Ordinal)) return line.Substring("destination=".Length);
            }
            catch (IOException) { }
            return null;
        }

        string Manifest(List<ManifestEntry> entries)
        {
            StringBuilder text = new StringBuilder();
            text.Append("{\r\n  \"SchemaVersion\": ").Append(ManifestSchemaVersion.ToString(CultureInfo.InvariantCulture));
            text.Append(",\r\n  \"Kind\": \"dqix-export-basket\",\r\n  \"Destination\": \"").Append(Quote(Destination)).Append("\",\r\n  \"Files\": [");
            for (int i = 0; i < entries.Count; i++)
            {
                text.Append(i > 0 ? ",\r\n" : "\r\n");
                text.Append("    { \"Name\": \"").Append(Quote(entries[i].Name)).Append("\", \"Bytes\": ")
                    .Append(entries[i].Bytes.Value.ToString(CultureInfo.InvariantCulture))
                    .Append(", \"SHA256\": \"").Append(entries[i].SHA256).Append("\" }");
            }
            text.Append("\r\n  ],\r\n  \"CreatedUtc\": \"").Append(DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)).Append("\"\r\n}\r\n");
            return text.ToString();
        }

        static string Quote(string value)
        {
            return (value ?? String.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        static void WriteText(string path, string text)
        {
            using (FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                byte[] bytes = new UTF8Encoding(false, true).GetBytes(text);
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
        }
    }

    // A path with no reparse point in any existing part, for a writer that has no destination rule of
    // its own. An internal write (a thumbnail, a stage output) must not follow a junction out of the
    // workspace, so the writer asks for this before it creates a file. Replayed from v1/01 2398cc7.
    public static string RequireLocal(string path, string what)
    {
        if (String.IsNullOrEmpty(path)) throw new ArgumentException("A " + what + " is required.");
        return Local(path);
    }

    static bool IsStageFolderName(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length != 32) return false;
        foreach (char c in value)
            if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false;
        return true;
    }

    // A staged panel copy is application state, not a user export: one new file inside the exact
    // transient folder <workspace>\Staging\members\<guid> that DqixRuntimeLayout.NewStage (or the
    // viewer's StageMember fallback) created. The protected-location rule still applies to every
    // workspace source path; this method accepts only a destination inside that stage folder.
    public static string RequireNewStageFile(string path, string stageFolder, string workspaceRoot, string what)
    {
        if (String.IsNullOrEmpty(path)) throw new ArgumentException("A destination file is required.");
        if (String.IsNullOrEmpty(stageFolder)) throw new ArgumentException("A stage folder is required.", "stageFolder");
        if (String.IsNullOrWhiteSpace(workspaceRoot)) throw new ArgumentException("A workspace folder is required.", "workspaceRoot");
        string full = Local(path);
        string folder = Local(stageFolder).TrimEnd('\\', '/');
        string workspace = Local(workspaceRoot).TrimEnd('\\', '/');
        string members = Path.Combine(Path.Combine(workspace, "Staging"), "members").TrimEnd('\\', '/');
        if (!IsStageFolderName(Path.GetFileName(folder))
            || !String.Equals(Path.GetDirectoryName(folder), members, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Stage refused: the stage folder is not a workspace Staging\\members folder: \"" + folder + "\".");
        string name = Path.GetFileName(full);
        Name(name, what);
        if (!Inside(full, folder) || String.Equals(full, folder, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Stage refused: the staged file \"" + full + "\" is outside its stage folder \"" + folder + ".");
        if (File.Exists(full) || Directory.Exists(full))
            throw new IOException("Export refused: \"" + full + "\" already holds " + name + "; choose a new name.");
        return full;
    }

    // A destination file that does not exist yet.
    public static string RequireNewFile(string path, string what)
    {
        if (String.IsNullOrEmpty(path)) throw new ArgumentException("A destination file is required.");
        string full = Local(path);
        string name = Path.GetFileName(full);
        Name(name, what);
        EnsureAllowed(full, what, true);
        if (overwriteAllowed && File.Exists(full)) return full;
        if (File.Exists(full) || Directory.Exists(full))
            throw new IOException("Export refused: \"" + full + "\" already holds " + name + "; choose a new name.");
        return full;
    }
}
