using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Dqix.Working
{
    /// <summary>
    /// The folders of one workspace, as this build will really use them. Every field is a full path.
    /// A reader shows what it found; nothing here creates or moves a folder.
    /// </summary>
    public sealed class WorkspacePaths
    {
        public string Root;
        public string Config;
        /// <summary>legacy (no workspace.json) or contract (workspace.json present).</summary>
        public string Layout;
        /// <summary>True when the contract was adopted over an older layout in place.</summary>
        public bool Adopted;
        public string Roms;
        public string Exports;
        public string Cache;
        public string Settings;
        public string Runtime;
        public string Diagnostics;
        public string Staging;
        /// <summary>The folder the viewer keeps selections and layout in.</summary>
        public string Viewer;
        /// <summary>The display theme recorded in workspace.json, or null when no preference is stored.</summary>
        public bool? DarkMode;
        /// <summary>True when the theme came from the older VIEWER_USER_DATA\preferences file.</summary>
        public bool DarkModeFromLegacy;
        /// <summary>The file the theme value was read from, for a report.</summary>
        public string PreferencesSource;
        /// <summary>Every folder that came from an older layout instead of its contract name.</summary>
        public Dictionary<string, string> Mapped = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public override string ToString()
        {
            return Root + " (" + Layout + (Adopted ? ", adopted in place" : "") + ")";
        }
    }

    /// <summary>
    /// The one rule for where a workspace folder is. A workspace is a folder the user chose; every
    /// application-managed path is built from it, and nothing is written to AppData, to the system TEMP
    /// folder or beside the executable.
    ///
    /// The layout is a contract, not an order to move data. A workspace made before the contract has no
    /// workspace.json; <see cref="Inspect"/> reads it as it is and maps the folders that already exist.
    /// <see cref="Adopt"/> then writes one small file and moves nothing, so a prepared workspace of any
    /// size keeps working byte for byte.
    /// </summary>
    public static class DqixWorkspaceContract
    {
        public const int SchemaVersion = 1;
        public const string FileName = "workspace.json";

        // Contract folder names.
        public const string RomsFolder = "Roms";
        public const string ExportsFolder = "Exports";
        public const string CacheFolder = "Cache";
        public const string SettingsFolder = "Settings";
        public const string RuntimeFolder = "Runtime";
        public const string DiagnosticsFolder = "Diagnostics";
        public const string StagingFolder = "Staging";
        public const string ViewerUnderSettings = "Viewer";
        /// <summary>The settings section of workspace.json. The theme lives here, not in a second file.</summary>
        public const string PreferencesSection = "Preferences";
        public const string LegacyPreferencesFile = "viewer-preferences.json";
        public const string BuildsFolder = "Builds";

        // Folder names an older workspace really has. A file with this map is authoritative after
        // adoption; without a file the same names are probed on disk.
        public const string LegacyViewer = "VIEWER_USER_DATA";
        public const string LegacyCache = "startup-cache";
        public const string LegacySettings = "preferences";

        /// <summary>Reads the workspace without writing anything. The folder must exist.</summary>
        public static WorkspacePaths Inspect(string root)
        {
            if (String.IsNullOrWhiteSpace(root)) throw new ArgumentException("A workspace folder is required.");
            string full = Dqix.Preparation.AtomicFile.Canonical(root);
            if (!Directory.Exists(full)) throw new DirectoryNotFoundException("The workspace folder is not there: " + full);

            WorkspacePaths paths = new WorkspacePaths();
            paths.Root = full;
            paths.Config = Path.Combine(full, FileName);

            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string layout = "legacy";
            if (File.Exists(paths.Config))
            {
                string text = File.ReadAllText(paths.Config);
                int schema = SchemaOf(text);
                if (schema != SchemaVersion)
                    throw new InvalidDataException("Unsupported " + FileName + " schema " + schema.ToString(CultureInfo.InvariantCulture)
                        + "; this build reads schema " + SchemaVersion.ToString(CultureInfo.InvariantCulture) + " only.");
                layout = "contract";
                string declared = TextOf(text, "Layout");
                paths.Adopted = String.Equals(declared, "adopted-in-place", StringComparison.OrdinalIgnoreCase);
                foreach (string key in new string[] { "Viewer", "Cache", "Settings" })
                {
                    string value = MapOf(text, "Folders", key);
                    if (!String.IsNullOrEmpty(value)) map[key] = value;
                }
            }
            paths.Layout = layout;

            paths.Roms = Path.Combine(full, RomsFolder);
            paths.Exports = Path.Combine(full, ExportsFolder);
            paths.Cache = FolderOf(full, CacheFolder, map, "Cache", LegacyCache);
            paths.Settings = FolderOf(full, SettingsFolder, map, "Settings", LegacySettings);
            paths.Viewer = FolderOf(full, Path.Combine(SettingsFolder, ViewerUnderSettings), map, "Viewer", LegacyViewer);
            paths.Runtime = Path.Combine(full, RuntimeFolder);
            paths.Diagnostics = Path.Combine(full, DiagnosticsFolder);
            paths.Staging = Path.Combine(full, StagingFolder);

            Record(paths, "Cache", CacheFolder, paths.Cache);
            Record(paths, "Settings", SettingsFolder, paths.Settings);
            Record(paths, "Viewer", Path.Combine(SettingsFolder, ViewerUnderSettings), paths.Viewer);

            // The theme is one field of workspace.json. A workspace that has the field reads it from
            // there; a workspace that does not yet have it, or has not been adopted, keeps its value in
            // the older viewer-preferences.json, which is read as it is and migrated by Upgrade.
            if (File.Exists(paths.Config))
            {
                string stored = MapOf(File.ReadAllText(paths.Config), PreferencesSection, "DarkMode");
                if (stored != null)
                {
                    paths.DarkMode = String.Equals(stored, "true", StringComparison.OrdinalIgnoreCase);
                    paths.PreferencesSource = paths.Config;
                }
            }
            // The viewer kept the theme in VIEWER_USER_DATA\preferences, and an older build beside it.
            string olderFile = Path.Combine(Path.Combine(paths.Viewer, LegacySettings), LegacyPreferencesFile);
            if (!File.Exists(olderFile)) olderFile = Path.Combine(paths.Viewer, LegacyPreferencesFile);
            if (!paths.DarkMode.HasValue && File.Exists(olderFile))
            {
                string stored = TextOf(File.ReadAllText(olderFile), "DarkMode");
                if (stored != null)
                {
                    paths.DarkMode = String.Equals(stored, "true", StringComparison.OrdinalIgnoreCase);
                    paths.DarkModeFromLegacy = true;
                    paths.PreferencesSource = olderFile;
                }
            }
            return paths;
        }

        /// <summary>
        /// Writes the contract into an existing workspace without moving or copying anything. One file
        /// appears; every folder keeps its name and its bytes. It is safe to call on a workspace that
        /// already has the file: the file is then left as it is.
        /// </summary>
        public static WorkspacePaths Adopt(string root)
        {
            WorkspacePaths paths = Inspect(root);
            if (File.Exists(paths.Config))
            {
                // Already adopted: the map in the file decides, so nothing is rewritten.
                return paths;
            }

            StringBuilder text = new StringBuilder();
            text.AppendLine("{");
            text.AppendLine("  \"SchemaVersion\": " + SchemaVersion.ToString(CultureInfo.InvariantCulture) + ",");
            text.AppendLine("  \"Kind\": \"dqix-workspace\",");
            text.AppendLine("  \"Layout\": \"adopted-in-place\",");
            text.AppendLine("  \"Created\": \"" + DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) + "\",");
            text.AppendLine("  \"Folders\": {");
            List<string> lines = new List<string>();
            foreach (string key in new string[] { "Viewer", "Cache", "Settings" })
            {
                string folder = key == "Viewer" ? paths.Viewer : key == "Cache" ? paths.Cache : paths.Settings;
                if (String.Equals(folder, ContractName(key, paths.Root), StringComparison.OrdinalIgnoreCase)) continue;
                lines.Add("    \"" + key + "\": \"" + Path.GetFileName(folder.TrimEnd('\\', '/')) + "\"");
            }
            text.AppendLine(String.Join("," + Environment.NewLine, lines.ToArray()));
            text.AppendLine("  },");
            text.AppendLine("  \"" + PreferencesSection + "\": {");
            text.AppendLine("    \"DarkMode\": " + (paths.DarkMode.HasValue && paths.DarkMode.Value ? "true" : "false"));
            text.AppendLine("  }");
            text.AppendLine("}");
            // One file, in one step, and only if no other process made it first.
            Dqix.Preparation.AtomicFile.WriteNew(paths.Config, text.ToString());
            return Inspect(root);
        }

        /// <summary>
        /// Adds the Preferences field to a workspace.json written by an earlier build, and keeps every
        /// other byte of the file. A workspace with no file is adopted first, so the upgrade path is one
        /// call for both cases. A second call changes no byte.
        /// </summary>
        public static WorkspacePaths Upgrade(string root)
        {
            WorkspacePaths paths = Inspect(root);
            if (!File.Exists(paths.Config)) return Adopt(root);
            string text = File.ReadAllText(paths.Config);
            if (MapOf(text, PreferencesSection, "DarkMode") != null) return paths;
            bool dark = paths.DarkMode.HasValue && paths.DarkMode.Value;
            Dqix.Preparation.AtomicFile.Write(paths.Config, AddPreferences(text, dark));
            return Inspect(root);
        }

        /// <summary>Reads the theme from workspace.json alone; false when the file has no such field.</summary>
        public static bool ReadDarkMode(string workspaceRoot, out bool dark)
        {
            dark = false;
            if (String.IsNullOrWhiteSpace(workspaceRoot)) return false;
            string config = Path.Combine(Dqix.Preparation.AtomicFile.Canonical(workspaceRoot), FileName);
            if (!File.Exists(config)) return false;
            string stored = MapOf(File.ReadAllText(config), PreferencesSection, "DarkMode");
            if (stored == null) return false;
            dark = String.Equals(stored, "true", StringComparison.OrdinalIgnoreCase);
            return true;
        }

        /// <summary>Writes the theme into an existing workspace.json. False when there is no file to write.</summary>
        public static bool StoreDarkMode(string workspaceRoot, bool dark)
        {
            if (String.IsNullOrWhiteSpace(workspaceRoot)) return false;
            string config = Path.Combine(Dqix.Preparation.AtomicFile.Canonical(workspaceRoot), FileName);
            if (!File.Exists(config)) return false;
            string text = File.ReadAllText(config);
            if (SchemaOf(text) != SchemaVersion) return false;
            Dqix.Preparation.AtomicFile.Write(config,
                MapOf(text, PreferencesSection, "DarkMode") == null ? AddPreferences(text, dark) : ReplaceDarkMode(text, dark));
            return true;
        }

        /// <summary>
        /// Reads the viewer preferences from workspace.json. A null value means the field is not in
        /// the file, so the caller can keep a legacy preference value it already read.
        /// </summary>
        public static void ReadPreferences(string workspaceRoot, out bool? dark, out bool? mapAreaAutoSelect)
        {
            dark = null;
            mapAreaAutoSelect = null;
            if (String.IsNullOrWhiteSpace(workspaceRoot)) return;
            string config = Path.Combine(Dqix.Preparation.AtomicFile.Canonical(workspaceRoot), FileName);
            if (!File.Exists(config)) return;
            string text = File.ReadAllText(config);
            string stored = MapOf(text, PreferencesSection, "DarkMode");
            if (stored != null) dark = String.Equals(stored, "true", StringComparison.OrdinalIgnoreCase);
            string map = MapOf(text, PreferencesSection, "MapAreaAutoSelect");
            if (map != null) mapAreaAutoSelect = String.Equals(map, "true", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Writes both viewer preferences into the Preferences section of workspace.json. The optional
        /// MapAreaAutoSelect field is added when the file has only DarkMode; other bytes stay as they
        /// are. Returns false when there is no readable contract file to write.
        /// </summary>
        public static bool StorePreferences(string workspaceRoot, bool dark, bool mapAreaAutoSelect)
        {
            if (String.IsNullOrWhiteSpace(workspaceRoot)) return false;
            string config = Path.Combine(Dqix.Preparation.AtomicFile.Canonical(workspaceRoot), FileName);
            if (!File.Exists(config)) return false;
            string text = File.ReadAllText(config);
            if (SchemaOf(text) != SchemaVersion) return false;
            Dqix.Preparation.AtomicFile.Write(config, SetPreferences(text, dark, mapAreaAutoSelect));
            return true;
        }

        static string SetPreferences(string text, bool dark, bool mapAreaAutoSelect)
        {
            int at = IndexOfKey(text, PreferencesSection);
            if (at < 0) return AddPreferences(text, dark, mapAreaAutoSelect);
            int open = text.IndexOf('{', at);
            int close = open < 0 ? -1 : text.IndexOf('}', open);
            if (open < 0 || close < 0) return AddPreferences(text, dark, mapAreaAutoSelect);
            string inside = text.Substring(open + 1, close - open - 1);
            inside = SetBoolInObject(inside, "DarkMode", dark);
            inside = SetBoolInObject(inside, "MapAreaAutoSelect", mapAreaAutoSelect);
            return text.Substring(0, open + 1) + inside + text.Substring(close);
        }

        static string AddPreferences(string text, bool dark, bool mapAreaAutoSelect)
        {
            int close = text.LastIndexOf('}');
            if (close < 0) throw new InvalidDataException(FileName + " has no closing brace.");
            string head = text.Substring(0, close).TrimEnd();
            string separator = head.EndsWith("{", StringComparison.Ordinal) ? Environment.NewLine : "," + Environment.NewLine;
            return head + separator + "  \"" + PreferencesSection + "\": {" + Environment.NewLine
                + "    \"DarkMode\": " + (dark ? "true" : "false") + "," + Environment.NewLine
                + "    \"MapAreaAutoSelect\": " + (mapAreaAutoSelect ? "true" : "false") + Environment.NewLine
                + "  }" + Environment.NewLine + "}" + Environment.NewLine;
        }

        static string SetBoolInObject(string inside, string key, bool value)
        {
            System.Text.RegularExpressions.Match match = System.Text.RegularExpressions.Regex.Match(
                inside, "\"" + key + "\"\\s*:\\s*(true|false)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            string wanted = "\"" + key + "\": " + (value ? "true" : "false");
            if (match.Success) return inside.Substring(0, match.Index) + wanted + inside.Substring(match.Index + match.Length);
            string newline = inside.IndexOf('\n') >= 0 ? (inside.Contains("\r\n") ? "\r\n" : "\n") : Environment.NewLine;
            int trailing = inside.Length - inside.TrimEnd().Length;
            string body = inside.Substring(0, inside.Length - trailing);
            string tail = inside.Substring(inside.Length - trailing);
            if (body.Length == 0) return newline + "    " + wanted + (tail.Length > 0 ? tail : newline + "  ");
            return body + "," + newline + "    " + wanted + (tail.Length > 0 ? tail : newline + "  ");
        }

        static string AddPreferences(string text, bool dark)
        {
            int close = text.LastIndexOf('}');
            if (close < 0) throw new InvalidDataException(FileName + " has no closing brace.");
            string head = text.Substring(0, close).TrimEnd();
            string separator = head.EndsWith("{", StringComparison.Ordinal) ? Environment.NewLine : "," + Environment.NewLine;
            return head + separator + "  \"" + PreferencesSection + "\": {" + Environment.NewLine
                + "    \"DarkMode\": " + (dark ? "true" : "false") + Environment.NewLine
                + "  }" + Environment.NewLine + "}" + Environment.NewLine;
        }

        static string ReplaceDarkMode(string text, bool dark)
        {
            string wanted = "\"DarkMode\": " + (dark ? "true" : "false");
            string current = "\"DarkMode\": " + (dark ? "false" : "true");
            int at = text.LastIndexOf(current, StringComparison.Ordinal);
            if (at < 0) return text;
            return text.Substring(0, at) + wanted + text.Substring(at + current.Length);
        }

        /// <summary>The folder of one ROM, by its full SHA-256. The hash is checked, not shortened by trust.</summary>
        public static string RomScope(WorkspacePaths paths, string romSha256)
        {
            if (paths == null) throw new ArgumentNullException("paths");
            if (romSha256 == null || !System.Text.RegularExpressions.Regex.IsMatch(romSha256, "^[a-f0-9]{64}$"))
                throw new ArgumentException("A full 64-character lower-case ROM SHA-256 is required.");
            string name = romSha256.Substring(0, 16);
            // A scope that already exists keeps its place, so adoption moves nothing. The contract
            // name is used for a ROM the workspace does not hold yet.
            string contract = Path.Combine(paths.Roms, name);
            if (Directory.Exists(contract)) return contract;
            string legacy = Path.Combine(paths.Root, name);
            if (Directory.Exists(legacy)) return legacy;
            return contract;
        }

        /// <summary>Where a decoded family goes in a workspace made under the contract.</summary>
        public static string Decoded(WorkspacePaths paths, string romSha256, string family)
        {
            if (String.IsNullOrWhiteSpace(family)) throw new ArgumentException("A family name is required.");
            return Path.Combine(Path.Combine(RomScope(paths, romSha256), "Decoded"), family);
        }

        /// <summary>Where one prepared generation of a ROM lives. A fresh name is used for each attempt.</summary>
        public static string Generation(WorkspacePaths paths, string romSha256, string name)
        {
            string scope = RomScope(paths, romSha256);
            string parent = Directory.Exists(Path.Combine(scope, BuildsFolder)) ? Path.Combine(scope, BuildsFolder) : scope;
            return Path.Combine(parent, name);
        }

        /// <summary>A generation name for a new attempt: b- and twelve hex characters.</summary>
        public static string NewGenerationName()
        {
            return "b-" + Guid.NewGuid().ToString("N").Substring(0, 12);
        }

        /// <summary>The generations that exist now, oldest name first, so a failed attempt is never the only one.</summary>
        public static List<string> ExistingBuilds(WorkspacePaths paths, string romSha256)
        {
            string scope = RomScope(paths, romSha256);
            List<string> found = new List<string>();
            if (!Directory.Exists(scope)) return found;
            foreach (string folder in Directory.GetDirectories(scope))
                if (Path.GetFileName(folder).StartsWith("b-", StringComparison.OrdinalIgnoreCase)) found.Add(folder);
            string builds = Path.Combine(scope, BuildsFolder);
            if (Directory.Exists(builds))
                foreach (string folder in Directory.GetDirectories(builds))
                    if (Path.GetFileName(folder).StartsWith("b-", StringComparison.OrdinalIgnoreCase)) found.Add(folder);
            found.Sort(StringComparer.OrdinalIgnoreCase);
            return found;
        }

        /// <summary>True when the path is the root or below it, as the operating system will use it.</summary>
        public static bool Inside(WorkspacePaths paths, string path)
        {
            if (paths == null || String.IsNullOrEmpty(path)) return false;
            string inner = Dqix.Preparation.AtomicFile.Canonical(path).TrimEnd('\\', '/') + "\\";
            string outer = Dqix.Preparation.AtomicFile.Canonical(paths.Root).TrimEnd('\\', '/') + "\\";
            return inner.StartsWith(outer, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>A path under the workspace root, refused when it would land outside it.</summary>
        public static string Under(WorkspacePaths paths, string relative)
        {
            if (paths == null) throw new ArgumentNullException("paths");
            if (String.IsNullOrWhiteSpace(relative)) throw new ArgumentException("A relative path is required.");
            string full = Path.GetFullPath(Path.Combine(paths.Root, relative));
            if (!Inside(paths, full)) throw new IOException("The path leaves the workspace: " + full);
            return full;
        }

        // ---- reading the small file without a JSON library ----

        static int SchemaOf(string text)
        {
            string value = TextOf(text, "SchemaVersion");
            int number;
            return !String.IsNullOrEmpty(value) && Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) ? number : -1;
        }

        static string TextOf(string text, string name)
        {
            int at = IndexOfKey(text, name);
            if (at < 0) return null;
            int colon = text.IndexOf(':', at);
            if (colon < 0) return null;
            int start = SkipSpace(text, colon + 1);
            if (start >= text.Length) return null;
            if (text[start] == '"')
            {
                int end = text.IndexOf('"', start + 1);
                return end < 0 ? null : text.Substring(start + 1, end - start - 1);
            }
            int stop = start;
            // A bare value is a number or a word such as true or false.
            while (stop < text.Length && (Char.IsLetterOrDigit(text[stop]) || text[stop] == '-' || text[stop] == '.')) stop++;
            return stop > start ? text.Substring(start, stop - start) : null;
        }

        static string MapOf(string text, string section, string key)
        {
            int at = IndexOfKey(text, section);
            if (at < 0) return null;
            int open = text.IndexOf('{', at);
            if (open < 0) return null;
            int close = text.IndexOf('}', open);
            if (close < 0) return null;
            return TextOf(text.Substring(open, close - open), key);
        }

        static int IndexOfKey(string text, string name)
        {
            return text.IndexOf("\"" + name + "\"", StringComparison.Ordinal);
        }

        static int SkipSpace(string text, int at)
        {
            while (at < text.Length && (text[at] == ' ' || text[at] == '\t' || text[at] == '\r' || text[at] == '\n')) at++;
            return at;
        }

        // ---- choosing a folder ----

        static string FolderOf(string root, string contract, Dictionary<string, string> map, string key, string legacy)
        {
            // The file wins, because it recorded the folder this workspace really has.
            string mapped;
            if (map.TryGetValue(key, out mapped) && !String.IsNullOrEmpty(mapped))
            {
                // A map names a folder of this workspace, never a place outside it.
                if (mapped.IndexOf('\\') >= 0 || mapped.IndexOf('/') >= 0 || mapped == "." || mapped == "..")
                    throw new InvalidDataException("The " + key + " folder in " + FileName + " is not a folder of this workspace: " + mapped);
                return Path.Combine(root, mapped);
            }
            return Folder(root, contract, legacy);
        }

        static string Folder(string root, string contract, string legacy)
        {
            if (!String.IsNullOrEmpty(legacy))
            {
                string older = Path.Combine(root, legacy);
                if (Directory.Exists(older)) return older;
            }
            return Path.Combine(root, contract);
        }

        static string ContractName(string key, string root)
        {
            if (key == "Viewer") return Path.Combine(root, SettingsFolder, ViewerUnderSettings);
            if (key == "Cache") return Path.Combine(root, CacheFolder);
            return Path.Combine(root, SettingsFolder);
        }

        static void Record(WorkspacePaths paths, string key, string contract, string actual)
        {
            if (!String.Equals(actual, Path.Combine(paths.Root, contract), StringComparison.OrdinalIgnoreCase))
                paths.Mapped[key] = actual;
        }
    }
}
