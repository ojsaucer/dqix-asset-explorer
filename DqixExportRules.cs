using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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

    public static void AllowOverwrite(bool value) { overwriteAllowed = value; }

    public static IList<string> ProtectedRoots() { return Protected.AsReadOnly(); }

    public static void Reset() { Protected.Clear(); overwriteAllowed = false; }

    static void EnsureAllowed(string full, string what)
    {
        foreach (string guard in Protected)
        {
            bool inside = String.Equals(full, guard, StringComparison.OrdinalIgnoreCase) ||
                (full.Length > guard.Length && full.StartsWith(guard + "\\", StringComparison.OrdinalIgnoreCase)) ||
                (full.Length > guard.Length && full.StartsWith(guard + "/", StringComparison.OrdinalIgnoreCase));
            if (!inside) continue;
            throw new IOException("Export refused: the " + what + " \"" + full + "\" is inside a protected location \"" + guard +
                "\". Choose a destination outside the ROM, the data workspace, the application folder and any prepared build.");
        }
    }

    // The containment rule alone, for a caller that has its own message for the destination.
    public static void AssertAllowed(string path, string what)
    {
        if (String.IsNullOrEmpty(path)) throw new ArgumentException("A " + what + " is required.");
        EnsureAllowed(Path.GetFullPath(path), what);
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
        string full = Path.GetFullPath(path);
        EnsureAllowed(full, "destination folder");
        if (File.Exists(full)) throw new IOException("Export refused: \"" + full + "\" already holds a file; choose a new name.");
        if (!overwriteAllowed && Directory.Exists(full) && Directory.GetFileSystemEntries(full).Length > 0)
            throw new IOException("Export refused: \"" + full + "\" already holds files; choose an empty folder.");
    }

    // A basket is a folder of exported files that appears complete or not at all. The files are written
    // into "<destination>.partial-<id>" beside the destination, a manifest is written last, and the
    // folder is then moved into place in one step. A process that dies before the move leaves only the
    // partial folder, which the next export for the same destination removes. Nothing is ever written
    // into the destination itself, so a half-written basket cannot look finished.
    public sealed class DqixExportBasket : IDisposable
    {
        public const string ManifestName = "basket.json";
        public const string PartialJournal = "basket.partial.txt";
        public const string PartialSuffix = ".partial-";

        public string Destination;
        public string Folder;
        bool committed;
        bool keep;

        /// <summary>Starts a basket for a destination that holds nothing yet.</summary>
        public static DqixExportBasket Create(string destination)
        {
            if (String.IsNullOrEmpty(destination)) throw new ArgumentException("A destination folder is required.");
            string full = Path.GetFullPath(destination);
            // Containment first, so a protected location keeps its own message; then the destination
            // itself, so a basket that is already there is named as a basket.
            AssertAllowed(full, "destination folder");
            if (File.Exists(full)) throw new IOException("Export refused: \"" + full + "\" already holds a file; choose a new name.");
            if (Directory.Exists(full))
                throw new IOException("Export refused: \"" + full + "\" already holds a basket or other files; a basket is written into a new folder. Choose a new name.");
            Recover(full);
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
            WriteText(Path.Combine(Folder, ManifestName), Manifest(names));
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
            state.Files = ManifestFiles(text);
            foreach (string name in state.Files)
                if (!File.Exists(Path.Combine(full, name))) state.Missing.Add(name);
            if (state.Missing.Count > 0)
            {
                state.State = "damaged";
                state.Reason = "The basket is missing " + state.Missing.Count + " file(s) it names: " + String.Join(", ", state.Missing.ToArray()) + ".";
                return state;
            }
            state.State = "complete";
            state.Reason = "The basket holds every file it names (" + state.Files.Count + ").";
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

        // The file names the manifest lists, read back from our own writer: a plain JSON array of
        // quoted names. A name never holds a quote, so a quoted-string scan is enough.
        static List<string> ManifestFiles(string text)
        {
            List<string> names = new List<string>();
            int start = text.IndexOf("\"Files\": [", StringComparison.Ordinal);
            if (start < 0) return names;
            int index = start + "\"Files\": [".Length;
            while (index < text.Length)
            {
                if (text[index] == ']') break;
                if (text[index] == '"')
                {
                    StringBuilder name = new StringBuilder();
                    index++;
                    while (index < text.Length && text[index] != '"')
                    {
                        if (text[index] == '\\' && index + 1 < text.Length) { index++; name.Append(text[index]); }
                        else name.Append(text[index]);
                        index++;
                    }
                    names.Add(name.ToString());
                }
                index++;
            }
            return names;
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

        string Manifest(List<string> names)
        {
            StringBuilder text = new StringBuilder();
            text.Append("{\r\n  \"SchemaVersion\": 1,\r\n  \"Kind\": \"dqix-export-basket\",\r\n  \"Destination\": \"").Append(Quote(Destination)).Append("\",\r\n  \"Files\": [");
            for (int i = 0; i < names.Count; i++)
            {
                if (i > 0) text.Append(", ");
                text.Append('"').Append(Quote(names[i])).Append('"');
            }
            text.Append("],\r\n  \"CreatedUtc\": \"").Append(DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)).Append("\"\r\n}\r\n");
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

    // A destination file that does not exist yet.
    public static string RequireNewFile(string path, string what)
    {
        if (String.IsNullOrEmpty(path)) throw new ArgumentException("A destination file is required.");
        string full = Path.GetFullPath(path);
        string name = Path.GetFileName(full);
        Name(name, what);
        EnsureAllowed(full, what);
        if (overwriteAllowed && File.Exists(full)) return full;
        if (File.Exists(full) || Directory.Exists(full))
            throw new IOException("Export refused: \"" + full + "\" already holds " + name + "; choose a new name.");
        return full;
    }
}
