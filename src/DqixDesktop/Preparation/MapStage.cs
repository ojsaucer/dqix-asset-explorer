using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Dqix.Preparation
{
    /// <summary>
    /// Port of Export-DqixMapSources.ps1: the minimap OBG rows of the 2D inventory become a
    /// source-only index. Same 268-source gate, same row validation, same bytes out.
    /// </summary>
    public static class MapStage
    {
        public const string OutputDirectoryName = "TEXTURE_MAPS";
        public const string ManifestRelative = "TEXTURE_2D\\files.csv";
        const int ExpectedSources = 268;

        static readonly string[] Columns = new string[]
        {
            "Source", "SourcePath", "SourceSHA256", "OriginalId", "Name", "Width", "Height", "TileCount",
            "PaletteOffset", "PixelOffset", "ScreenOffset", "PreviewPath", "Category", "Language", "Disposition"
        };

        // The script's -match is case-insensitive, so this expression is too.
        static readonly Regex MinimapSource = new Regex(@"^data\\pack_lv5\\minimap\.gp2 > [^>]+\.obg$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex DrivePath = new Regex(@"^[A-Za-z]:[\\/]", RegexOptions.CultureInvariant);
        static readonly Regex UnsafeSegmentChars = new Regex("[:<>\"|?*\\x00-\\x1f]", RegexOptions.CultureInvariant);
        static readonly Regex DeviceName = new Regex("^(?i:CON|PRN|AUX|NUL|CONIN\\$|CONOUT\\$|COM[1-9\u00b9\u00b2\u00b3]|LPT[1-9\u00b9\u00b2\u00b3]) *(?:\\..*)?$", RegexOptions.CultureInvariant);

        public sealed class Summary
        {
            public int Sources;
            public string OutputDirectory;
        }

        sealed class Row
        {
            public string Source, Id, Path;
            public string SourcePath, SourceSHA256, Name;
            public int Width, Height, TileCount, ScreenOffset;
        }

        /// <summary>The pipeline entry: reads the 2D inventory and writes TEXTURE_MAPS beside it.</summary>
        public static string Run(string dataDirectory, Action<string> log, CancellationToken token)
        {
            return Run(dataDirectory, null, log, token);
        }

        /// <summary>The same stage with a separate output directory, so the caller can move it in on success.</summary>
        public static string Run(string dataDirectory, string outputDirectory, Action<string> log, CancellationToken token)
        {
            string data = Path.GetFullPath(dataDirectory);
            string manifest = Path.Combine(data, ManifestRelative);
            string output = String.IsNullOrEmpty(outputDirectory) ? Path.Combine(data, OutputDirectoryName) : Path.GetFullPath(outputDirectory);
            Summary summary = RunManifest(manifest, output, data, log, token);
            return summary.Sources.ToString(CultureInfo.InvariantCulture) + " sources.";
        }

        public static Summary RunManifest(string manifestPath, string outputDirectory, string dataRoot, Action<string> log, CancellationToken token)
        {
            if (log == null) log = delegate(string message) { };
            string inventory = DqixPreparationFiles.LocalPath(manifestPath);
            if (!File.Exists(inventory)) throw new InvalidDataException("Map source inventory missing: " + inventory);
            string data = DqixPreparationFiles.LocalPath(dataRoot);
            if (!Directory.Exists(data)) throw new InvalidDataException("Prepared data workspace missing: " + data);
            string output = Path.GetFullPath(outputDirectory);
            if (Directory.Exists(output) || File.Exists(output)) throw new InvalidDataException("Map source output must be fresh.");

            List<string[]> records = new List<string[]>();
            Dictionary<string, int> index = ReadCsv(inventory, records);
            foreach (string column in new string[] { "Source", "Id", "Path" })
                if (!index.ContainsKey(column)) throw new InvalidDataException("Map inventory is missing required column: " + column);

            List<Row> matched = new List<Row>();
            foreach (string[] row in records)
            {
                token.ThrowIfCancellationRequested();
                string source = Cell(row, index, "Source");
                if (!MinimapSource.IsMatch(source)) continue;
                matched.Add(new Row { Source = source, Id = Cell(row, index, "Id"), Path = Cell(row, index, "Path") });
            }
            matched.Sort(delegate(Row left, Row right) { return StringComparer.CurrentCulture.Compare(left.Source, right.Source); });
            if (matched.Count != ExpectedSources)
                throw new InvalidDataException("Expected a " + ExpectedSources.ToString(CultureInfo.InvariantCulture) +
                    "-source minimap OBG inventory; found " + matched.Count.ToString(CultureInfo.InvariantCulture) + ".");

            // The script builds the id namespace from the inventory's own folder name.
            string inventoryFolder = Path.GetDirectoryName(inventory);
            string namespaceName = Path.GetFileName(inventoryFolder);
            HashSet<string> sourceKeys = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> idKeys = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> pathKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<Row> sources = new List<Row>();
            log("DQIX maps: inventorying " + matched.Count.ToString(CultureInfo.InvariantCulture) + " minimap OBG sources; output " + output);
            foreach (Row row in matched)
            {
                token.ThrowIfCancellationRequested();
                if (String.IsNullOrWhiteSpace(row.Id)) throw new InvalidDataException("Map source row has no inventory id: " + row.Source);
                if (!sourceKeys.Add(row.Source) || !idKeys.Add(row.Id))
                    throw new InvalidDataException("Map inventory contains duplicate Source or Id identities.");
                // New 2D manifests store build-relative paths; old manifests store absolute paths.
                // Resolve both against the active build so a copied workspace reads its own files.
                if (!Path.IsPathRooted(row.Path)) row.Path = PreparationPaths.Resolve(data, row.Path);
                if (!Path.IsPathRooted(row.Path)) throw new InvalidDataException("Map source path is not rooted: " + row.Source);
                if (!DrivePath.IsMatch(row.Path)) throw new InvalidDataException("Map source path must be a fully qualified local drive path.");
                string pathRoot = Path.GetPathRoot(row.Path);
                if (!SafeRelativePath(row.Path.Substring(pathRoot.Length))) throw new InvalidDataException("Map source path contains unsafe path segments.");
                string sourcePath = PreparationPaths.Resolve(data, row.Path);
                if (!Inside(sourcePath, data)) throw new InvalidDataException("Map source escapes the prepared data workspace: " + row.Source);
                if (!File.Exists(sourcePath)) throw new InvalidDataException("Map source file missing: " + sourcePath);
                row.SourcePath = ManagedRelativePath(sourcePath, data, "Map SourcePath");
                if (!pathKeys.Add(sourcePath)) throw new InvalidDataException("Map inventory contains duplicate resolved source paths.");
                byte[] bytes = File.ReadAllBytes(DqixPreparationFiles.LocalPath(sourcePath));
                row.SourceSHA256 = Sha256Hex(bytes);
                ObgHeader header = ReadObgHeader(bytes);
                row.Width = header.WidthTiles * 8;
                row.Height = header.HeightTiles * 8;
                row.TileCount = header.TileCount;
                row.ScreenOffset = header.ScreenOffset;
                row.Name = Path.GetFileNameWithoutExtension(sourcePath);
                sources.Add(row);
            }

            Directory.CreateDirectory(output);
            WriteIndex(Path.Combine(output, "obg-sources.csv"), sources, namespaceName);
            WriteSummary(Path.Combine(output, "summary.json"), sources.Count, DqixPreparationFiles.Hash(inventory, token).ToLowerInvariant());
            log("DQIX maps: wrote " + sources.Count.ToString(CultureInfo.InvariantCulture) + " sources to " + output);
            return new Summary { Sources = sources.Count, OutputDirectory = output };
        }

        sealed class ObgHeader
        {
            public int WidthTiles, HeightTiles, TileCount, ScreenOffset;
        }

        /// <summary>Same layout checks as Read-DqixObgHeader: mode 0, exact length, palette bank 0, in-range tiles.</summary>
        static ObgHeader ReadObgHeader(byte[] bytes)
        {
            if (bytes.Length < 8) throw new InvalidDataException("Truncated OBG header.");
            if (bytes[0] == 0 || bytes[1] == 0) throw new InvalidDataException("OBG dimensions must be 1..255 tiles.");
            if (bytes[2] != 0) throw new InvalidDataException("Only OBG mode 0 is supported.");
            long count = (long)bytes[4] | ((long)bytes[5] << 8) | ((long)bytes[6] << 16) | ((long)bytes[7] << 24);
            if (count < 1 || count > 1024) throw new InvalidDataException("OBG tile count must be 1..1024.");
            int screenOffset = 40 + (int)count * 32;
            int entries = bytes[0] * bytes[1];
            int length = screenOffset + entries * 2;
            if (bytes.Length != length) throw new InvalidDataException("OBG length does not exactly match its native layout.");
            for (int i = 0; i < entries; i++)
            {
                int entry = bytes[screenOffset + i * 2] | (bytes[screenOffset + i * 2 + 1] << 8);
                if ((entry & 0xf000) != 0) throw new InvalidDataException("OBG screen entries must use palette bank 0.");
                if ((entry & 0x03ff) >= count) throw new InvalidDataException("OBG screen tile index exceeds its tile bank.");
            }
            return new ObgHeader { WidthTiles = bytes[0], HeightTiles = bytes[1], TileCount = (int)count, ScreenOffset = screenOffset };
        }

        static void WriteIndex(string path, List<Row> rows, string namespaceName)
        {
            StringBuilder text = new StringBuilder();
            text.Append(HeaderLine(Columns));
            foreach (Row row in rows)
            {
                string[] values = new string[]
                {
                    row.Source, row.SourcePath, row.SourceSHA256, namespaceName + ":" + row.Id, row.Name,
                    row.Width.ToString(CultureInfo.InvariantCulture), row.Height.ToString(CultureInfo.InvariantCulture),
                    row.TileCount.ToString(CultureInfo.InvariantCulture), "8", "40",
                    row.ScreenOffset.ToString(CultureInfo.InvariantCulture), "", "Environments", "Unknown", "source-preview-only"
                };
                text.Append(RowLine(values));
            }
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(true));
        }

        // PowerShell's ConvertTo-Json -Depth 4 layout, then Set-Content -Encoding UTF8: same bytes as the script.
        static void WriteSummary(string path, int sources, string inventorySHA256)
        {
            StringBuilder text = new StringBuilder();
            text.Append("{\r\n");
            text.Append("    \"SchemaVersion\":  1,\r\n");
            text.Append("    \"Kind\":  \"dqix-public-map-sources\",\r\n");
            text.Append("    \"Sources\":  ").Append(sources.ToString(CultureInfo.InvariantCulture)).Append(",\r\n");
            text.Append("    \"NativeTileTargets\":  0,\r\n");
            text.Append("    \"InspectionPreviews\":  0,\r\n");
            text.Append("    \"NativeAdmissions\":  0,\r\n");
            text.Append("    \"PaletteGuesses\":  0,\r\n");
            text.Append("    \"AssembledPreviewsAreReplacementAssets\":  false,\r\n");
            text.Append("    \"Scope\":  \"source-preview-only\",\r\n");
            text.Append("    \"SourcePathRoot\":  \"prepared-data-workspace\",\r\n");
            text.Append("    \"InventorySHA256\":  \"").Append(inventorySHA256).Append("\"\r\n");
            text.Append("}\r\n");
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(true));
        }

        static string HeaderLine(string[] columns)
        {
            string[] quoted = new string[columns.Length];
            for (int i = 0; i < columns.Length; i++) quoted[i] = Quote(columns[i]);
            return String.Join(",", quoted) + "\r\n";
        }

        static string RowLine(string[] values)
        {
            string[] quoted = new string[values.Length];
            for (int i = 0; i < values.Length; i++) quoted[i] = Quote(values[i] ?? "");
            return String.Join(",", quoted) + "\r\n";
        }

        static string Quote(string value)
        {
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }

        static string Cell(string[] row, Dictionary<string, int> index, string column)
        {
            int position;
            if (!index.TryGetValue(column, out position) || position >= row.Length) return "";
            return row[position];
        }

        static string Sha256Hex(byte[] bytes)
        {
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            {
                StringBuilder text = new StringBuilder(64);
                foreach (byte value in sha.ComputeHash(bytes)) text.Append(value.ToString("x2", CultureInfo.InvariantCulture));
                return text.ToString();
            }
        }

        static bool Inside(string path, string root)
        {
            string trimmed = Path.GetFullPath(root).TrimEnd('\\');
            string full = Path.GetFullPath(path).TrimEnd('\\');
            return full.Equals(trimmed, StringComparison.OrdinalIgnoreCase) ||
                full.StartsWith(trimmed + "\\", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Port of Test-DqixSafeRelativePath: no roots, traversal, device names or unsafe segments.</summary>
        static bool SafeRelativePath(string relativePath)
        {
            if (String.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath)) return false;
            if (relativePath.StartsWith("\\\\", StringComparison.Ordinal) || Regex.IsMatch(relativePath, "^[A-Za-z]:")) return false;
            foreach (string segment in relativePath.Split(new char[] { '\\', '/' }))
            {
                if (segment.Length == 0 || segment == "." || segment == "..") return false;
                if (UnsafeSegmentChars.IsMatch(segment)) return false;
                if (segment.EndsWith(".", StringComparison.Ordinal) || segment.EndsWith(" ", StringComparison.Ordinal)) return false;
                if (DeviceName.IsMatch(segment)) return false;
            }
            return true;
        }

        /// <summary>Port of Get-DqixSafeRelativePath: a stable spelling of a file inside its managed root.</summary>
        static string ManagedRelativePath(string path, string root, string label)
        {
            string full = DqixPreparationFiles.LocalPath(path);
            string rootPath = DqixPreparationFiles.LocalPath(root);
            if (!Inside(full, rootPath)) throw new InvalidDataException(label + " is outside its managed root.");
            string basePath = rootPath.TrimEnd('\\');
            if (full.Equals(basePath, StringComparison.OrdinalIgnoreCase)) return "";
            string relative = full.Substring(basePath.Length).TrimStart('\\');
            if (!SafeRelativePath(relative)) throw new InvalidDataException(label + " is not representable as a safe relative path.");
            return relative;
        }

        /// <summary>Reads the CSV the 2D stage wrote: quoted fields, doubled quotes, CRLF line ends.</summary>
        static Dictionary<string, int> ReadCsv(string path, List<string[]> rows)
        {
            string text = File.ReadAllText(path, Encoding.UTF8);
            List<string> fields = new List<string>();
            StringBuilder field = new StringBuilder();
            bool quoted = false;
            int length = text.Length;
            for (int i = 0; i < length; i++)
            {
                char character = text[i];
                if (quoted)
                {
                    if (character == '"')
                    {
                        if (i + 1 < length && text[i + 1] == '"') { field.Append('"'); i++; }
                        else quoted = false;
                    }
                    else field.Append(character);
                    continue;
                }
                if (character == '"') { quoted = true; continue; }
                if (character == ',') { fields.Add(field.ToString()); field.Length = 0; continue; }
                if (character == '\r' || character == '\n')
                {
                    if (character == '\r' && i + 1 < length && text[i + 1] == '\n') i++;
                    fields.Add(field.ToString());
                    field.Length = 0;
                    if (fields.Count > 1 || fields[0].Length > 0) rows.Add(fields.ToArray());
                    fields.Clear();
                    continue;
                }
                field.Append(character);
            }
            if (field.Length > 0 || fields.Count > 0)
            {
                fields.Add(field.ToString());
                if (fields.Count > 1 || fields[0].Length > 0) rows.Add(fields.ToArray());
            }
            if (rows.Count == 0) throw new InvalidDataException("Map inventory is empty: " + path);
            string[] header = rows[0];
            rows.RemoveAt(0);
            Dictionary<string, int> index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < header.Length; i++) if (!index.ContainsKey(header[i])) index[header[i]] = i;
            return index;
        }
    }
}
