using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Dqix.Working
{
    /// <summary>
    /// One entry of the universal resource inventory, exactly as Agent 2's contract defines it.
    /// The inventory is the only source of rows: this page never rescans the workspace or the ROM.
    /// </summary>
    public sealed class DqixInventoryRow
    {
        public string OriginalFilename { get; set; }
        public string ResourceId { get; set; }
        public string SourceContainer { get; set; }
        public string OriginalPath { get; set; }
        public long Offset { get; set; }
        public long CompressedSize { get; set; }
        public long DecompressedSize { get; set; }
        public string DetectedFormat { get; set; }
        public string DetectionConfidence { get; set; }
        public string ResourceCategory { get; set; }
        public string ParentResourceId { get; set; }
        public int ChildCount { get; set; }
        public string ExtractionAvailability { get; set; }
        public string ParsingStatus { get; set; }
        public string IdentificationStatus { get; set; }
        public string WorkspacePath { get; set; }
        public long Size { get; set; }
        public string SHA256 { get; set; }
        public string Signature { get; set; }
        public string ParseMessage { get; set; }
        public string DuplicateOf { get; set; }
        public int Depth { get; set; }
        public string Layer { get; set; }
        public string Note { get; set; }

        public DqixInventoryRow()
        {
            OriginalFilename = "";
            ResourceId = "";
            SourceContainer = "";
            OriginalPath = "";
            Offset = -1;
            DecompressedSize = -1;
            DetectedFormat = "unknown";
            DetectionConfidence = "none";
            ResourceCategory = "unknown";
            ParentResourceId = "";
            ExtractionAvailability = "on-demand";
            ParsingStatus = "not-attempted";
            IdentificationStatus = "unknown";
            WorkspacePath = "";
            SHA256 = "";
            Signature = "";
            ParseMessage = "";
            DuplicateOf = "";
            Layer = "";
            Note = "";
        }

        public bool IsUnknown
        {
            get { return String.Equals(IdentificationStatus, "unknown", StringComparison.OrdinalIgnoreCase); }
        }

        public bool IsRefused
        {
            get { return String.Equals(ParsingStatus, "refused", StringComparison.OrdinalIgnoreCase); }
        }

        public bool IsWrapperOnly
        {
            get { return String.Equals(DetectionConfidence, "wrapper-only", StringComparison.OrdinalIgnoreCase); }
        }

        public string Extension
        {
            get
            {
                string name = OriginalFilename ?? "";
                try { return (Path.GetExtension(name) ?? "").ToLowerInvariant(); }
                catch (ArgumentException) { return ""; }
            }
        }

        public string Markers
        {
            get
            {
                List<string> marks = new List<string>();
                if (IsUnknown) marks.Add("[UNKNOWN]");
                if (IsWrapperOnly) marks.Add("[WRAPPER-ONLY]");
                if (IsRefused) marks.Add("[REFUSED]");
                return String.Join(" ", marks.ToArray());
            }
        }

        public override string ToString()
        {
            string marks = Markers;
            if (marks.Length == 0) marks = "[known]";
            string children = ChildCount > 0 ? "  {" + ChildCount.ToString(CultureInfo.InvariantCulture) + " children}" : "";
            return marks + " " + (String.IsNullOrEmpty(OriginalFilename) ? "(unnamed)" : OriginalFilename)
                + "  | " + DetectedFormat + " | " + ResourceCategory + " | " + IdentificationStatus + "/" + DetectionConfidence
                + " | " + ExtractionAvailability + " | " + OriginalPath + children;
        }
    }

    /// <summary>The inventory document loaded from universal-inventory.json.</summary>
    public sealed class DqixUniversalInventory
    {
        public int SchemaVersion = 1;
        public string Kind = "";
        public string Method = "";
        public string RomSHA256 = "";
        public long RomBytes;
        public string GameCode = "";
        public string Title = "";
        public string MakerCode = "";
        public readonly List<DqixInventoryRow> Entries = new List<DqixInventoryRow>();
        public readonly Dictionary<string, DqixInventoryRow> ById = new Dictionary<string, DqixInventoryRow>(StringComparer.Ordinal);

        public DqixInventoryRow Find(string resourceId)
        {
            if (String.IsNullOrEmpty(resourceId)) return null;
            DqixInventoryRow row;
            return ById.TryGetValue(resourceId, out row) ? row : null;
        }
    }

    /// <summary>
    /// Streaming reader for Agent 2's inventory JSON. It materialises only the header and the Entries
    /// array, one row at a time; the large Summary object is skipped without building a DOM.
    /// </summary>
    public sealed class DqixInventoryLoadOutcome
    {
        public DqixUniversalInventory Inventory;
        public string Path;
        public long Milliseconds;
        public Exception Error;
    }

    public static class DqixUniversalInventoryJson
    {
        sealed class CharReader
        {
            readonly TextReader input;
            readonly char[] buffer = new char[65536];
            int count, index;
            int peeked = -2;

            public CharReader(TextReader source) { input = source; }

            int Fill()
            {
                if (index < count) return buffer[index];
                count = input.Read(buffer, 0, buffer.Length);
                index = 0;
                return count <= 0 ? -1 : buffer[index];
            }

            public int Peek()
            {
                if (peeked != -2) return peeked;
                peeked = Fill();
                return peeked;
            }

            public int Read()
            {
                int value;
                if (peeked != -2) { value = peeked; peeked = -2; if (value >= 0) index++; return value; }
                value = Fill();
                if (value >= 0) index++;
                return value;
            }

            public void Expect(char wanted)
            {
                SkipWhitespace();
                int value = Read();
                if (value != wanted)
                    throw new InvalidDataException("Inventory JSON: expected '" + wanted + "'" + (value < 0 ? " at end of file" : " but found '" + (char)value + "'") + ".");
            }

            public void SkipWhitespace()
            {
                while (true)
                {
                    int value = Peek();
                    if (value == ' ' || value == '\t' || value == '\r' || value == '\n' || value == '\uFEFF') { Read(); continue; }
                    break;
                }
            }

            public string ReadString()
            {
                SkipWhitespace();
                int first = Read();
                if (first != '"') throw new InvalidDataException("Inventory JSON: expected a string.");
                StringBuilder text = new StringBuilder();
                while (true)
                {
                    int value = Read();
                    if (value < 0) throw new InvalidDataException("Inventory JSON: string ended at end of file.");
                    if (value == '"') return text.ToString();
                    if (value != '\\') { text.Append((char)value); continue; }
                    int escaped = Read();
                    if (escaped < 0) throw new InvalidDataException("Inventory JSON: escape ended at end of file.");
                    switch ((char)escaped)
                    {
                        case '"': text.Append('"'); break;
                        case '\\': text.Append('\\'); break;
                        case '/': text.Append('/'); break;
                        case 'b': text.Append('\b'); break;
                        case 'f': text.Append('\f'); break;
                        case 'n': text.Append('\n'); break;
                        case 'r': text.Append('\r'); break;
                        case 't': text.Append('\t'); break;
                        case 'u':
                            {
                                int valueCode = 0;
                                for (int i = 0; i < 4; i++)
                                {
                                    int digit = Read();
                                    if (digit < 0) throw new InvalidDataException("Inventory JSON: short unicode escape.");
                                    valueCode <<= 4;
                                    if (digit >= '0' && digit <= '9') valueCode |= digit - '0';
                                    else if (digit >= 'a' && digit <= 'f') valueCode |= digit - 'a' + 10;
                                    else if (digit >= 'A' && digit <= 'F') valueCode |= digit - 'A' + 10;
                                    else throw new InvalidDataException("Inventory JSON: invalid unicode escape.");
                                }
                                text.Append((char)valueCode);
                                break;
                            }
                        default: throw new InvalidDataException("Inventory JSON: unsupported escape.");
                    }
                }
            }

            public string ReadPrimitiveText()
            {
                SkipWhitespace();
                if (Peek() == '"') return ReadString();
                StringBuilder text = new StringBuilder();
                while (true)
                {
                    int value = Peek();
                    if (value < 0 || value == ',' || value == '}' || value == ']' || value == ' ' || value == '\t' || value == '\r' || value == '\n') break;
                    text.Append((char)Read());
                }
                return text.ToString();
            }

            public void SkipValue()
            {
                SkipWhitespace();
                int value = Peek();
                if (value == '"') { ReadString(); return; }
                if (value == '{')
                {
                    Read(); SkipWhitespace();
                    if (Peek() == '}') { Read(); return; }
                    while (true)
                    {
                        ReadString(); Expect(':'); SkipValue(); SkipWhitespace();
                        int next = Read();
                        if (next == ',') continue;
                        if (next == '}') return;
                        throw new InvalidDataException("Inventory JSON: malformed object.");
                    }
                }
                if (value == '[')
                {
                    Read(); SkipWhitespace();
                    if (Peek() == ']') { Read(); return; }
                    while (true)
                    {
                        SkipValue(); SkipWhitespace();
                        int next = Read();
                        if (next == ',') continue;
                        if (next == ']') return;
                        throw new InvalidDataException("Inventory JSON: malformed array.");
                    }
                }
                if (value < 0) throw new InvalidDataException("Inventory JSON: missing value.");
                ReadPrimitiveText();
            }
        }

        public static DqixUniversalInventory Load(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("An inventory JSON path is required.", "path");
            string full = Path.GetFullPath(path);
            if (!File.Exists(full)) throw new FileNotFoundException("Universal inventory JSON not found: " + full, full);
            using (FileStream stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan))
            using (StreamReader reader = new StreamReader(stream, new UTF8Encoding(false, true), true, 65536))
            {
                DqixUniversalInventory inventory = Read(new CharReader(reader));
                inventory.ById.Clear();
                foreach (DqixInventoryRow row in inventory.Entries)
                {
                    if (String.IsNullOrEmpty(row.ResourceId)) throw new InvalidDataException("Inventory row has no ResourceId.");
                    if (inventory.ById.ContainsKey(row.ResourceId))
                        throw new InvalidDataException("Inventory contains a duplicate ResourceId: " + row.ResourceId);
                    inventory.ById.Add(row.ResourceId, row);
                }
                return inventory;
            }
        }

        static DqixUniversalInventory Read(CharReader reader)
        {
            DqixUniversalInventory inventory = new DqixUniversalInventory();
            bool sawSchema = false;
            reader.SkipWhitespace();
            reader.Expect('{');
            reader.SkipWhitespace();
            if (reader.Peek() == '}') { reader.Read(); return inventory; }
            while (true)
            {
                string key = reader.ReadString();
                reader.Expect(':');
                if (key == "Entries")
                {
                    reader.SkipWhitespace();
                    reader.Expect('[');
                    reader.SkipWhitespace();
                    if (reader.Peek() == ']') reader.Read();
                    else
                    {
                        while (true)
                        {
                            inventory.Entries.Add(ReadRow(reader));
                            reader.SkipWhitespace();
                            int next = reader.Read();
                            if (next == ',') continue;
                            if (next == ']') break;
                            throw new InvalidDataException("Inventory JSON: malformed Entries array.");
                        }
                    }
                }
                else if (key == "SchemaVersion")
                {
                    string value = reader.ReadPrimitiveText();
                    int version;
                    if (!Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out version))
                        throw new InvalidDataException("Inventory JSON: SchemaVersion is not an integer.");
                    if (version != 1) throw new InvalidDataException("Unsupported universal inventory schema version " + version.ToString(CultureInfo.InvariantCulture) + "; expected 1.");
                    inventory.SchemaVersion = version;
                    sawSchema = true;
                }
                else if (key == "Kind") inventory.Kind = reader.ReadPrimitiveText();
                else if (key == "Method") inventory.Method = reader.ReadPrimitiveText();
                else if (key == "Rom")
                {
                    reader.SkipWhitespace();
                    reader.Expect('{');
                    reader.SkipWhitespace();
                    if (reader.Peek() == '}') reader.Read();
                    else
                    {
                        while (true)
                        {
                            string romKey = reader.ReadString();
                            reader.Expect(':');
                            string romValue = reader.ReadPrimitiveText();
                            if (romKey == "SHA256") inventory.RomSHA256 = romValue;
                            else if (romKey == "Bytes") Int64.TryParse(romValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out inventory.RomBytes);
                            else if (romKey == "GameCode") inventory.GameCode = romValue;
                            else if (romKey == "Title") inventory.Title = romValue;
                            else if (romKey == "MakerCode") inventory.MakerCode = romValue;
                            reader.SkipWhitespace();
                            int next = reader.Read();
                            if (next == ',') continue;
                            if (next == '}') break;
                            throw new InvalidDataException("Inventory JSON: malformed Rom object.");
                        }
                    }
                }
                else reader.SkipValue();
                reader.SkipWhitespace();
                int separator = reader.Read();
                if (separator == ',') continue;
                if (separator == '}') break;
                throw new InvalidDataException("Inventory JSON: malformed top-level object.");
            }
            if (sawSchema && inventory.SchemaVersion != 1) throw new InvalidDataException("Unsupported universal inventory schema version.");
            if (!String.IsNullOrEmpty(inventory.Kind) && inventory.Kind != "dqix-universal-resource-inventory")
                throw new InvalidDataException("The JSON is not a universal resource inventory (Kind: " + inventory.Kind + ").");
            return inventory;
        }

        static DqixInventoryRow ReadRow(CharReader reader)
        {
            DqixInventoryRow row = new DqixInventoryRow();
            reader.SkipWhitespace();
            reader.Expect('{');
            reader.SkipWhitespace();
            if (reader.Peek() == '}') { reader.Read(); return row; }
            while (true)
            {
                string key = reader.ReadString();
                reader.Expect(':');
                string text = reader.ReadPrimitiveText();
                switch (key)
                {
                    case "OriginalFilename": row.OriginalFilename = NullToEmpty(text); break;
                    case "ResourceId": row.ResourceId = NullToEmpty(text); break;
                    case "SourceContainer": row.SourceContainer = NullToEmpty(text); break;
                    case "OriginalPath": row.OriginalPath = NullToEmpty(text); break;
                    case "Offset": row.Offset = ParseLong(text, row.Offset); break;
                    case "CompressedSize": row.CompressedSize = ParseLong(text, 0); break;
                    case "DecompressedSize": row.DecompressedSize = ParseLong(text, -1); break;
                    case "DetectedFormat": row.DetectedFormat = NullToEmpty(text); break;
                    case "DetectionConfidence": row.DetectionConfidence = NullToEmpty(text); break;
                    case "ResourceCategory": row.ResourceCategory = NullToEmpty(text); break;
                    case "ParentResourceId": row.ParentResourceId = NullToEmpty(text); break;
                    case "ChildCount": row.ChildCount = ParseInt(text, 0); break;
                    case "ExtractionAvailability": row.ExtractionAvailability = NullToEmpty(text); break;
                    case "ParsingStatus": row.ParsingStatus = NullToEmpty(text); break;
                    case "IdentificationStatus": row.IdentificationStatus = NullToEmpty(text); break;
                    case "WorkspacePath": row.WorkspacePath = NullToEmpty(text); break;
                    case "Size": row.Size = ParseLong(text, 0); break;
                    case "SHA256": row.SHA256 = NullToEmpty(text); break;
                    case "Signature": row.Signature = NullToEmpty(text); break;
                    case "ParseMessage": row.ParseMessage = NullToEmpty(text); break;
                    case "DuplicateOf": row.DuplicateOf = NullToEmpty(text); break;
                    case "Depth": row.Depth = ParseInt(text, 0); break;
                    case "Layer": row.Layer = NullToEmpty(text); break;
                    case "Note": row.Note = NullToEmpty(text); break;
                    default: break;
                }
                reader.SkipWhitespace();
                int separator = reader.Read();
                if (separator == ',') continue;
                if (separator == '}') break;
                throw new InvalidDataException("Inventory JSON: malformed entry object.");
            }
            return row;
        }

        static string NullToEmpty(string value) { return value == null || value == "null" ? "" : value; }

        static long ParseLong(string text, long fallback)
        {
            long value;
            return Int64.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : fallback;
        }

        static int ParseInt(string text, int fallback)
        {
            int value;
            return Int32.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ? value : fallback;
        }

        public static DqixInventoryLoadOutcome LoadOnWorker(string path)
        {
            DqixInventoryLoadOutcome outcome = new DqixInventoryLoadOutcome();
            outcome.Path = path;
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            try { outcome.Inventory = Load(path); }
            catch (Exception error) { outcome.Error = error; }
            outcome.Milliseconds = watch.ElapsedMilliseconds;
            return outcome;
        }
    }

    /// <summary>Result of a single or batch extraction from inventory rows.</summary>
    public sealed class DqixExtractionResult
    {
        public string Destination = "";
        public int Written;
        public readonly List<string> Manifest = new List<string>();
        public readonly List<string> Failures = new List<string>();

        public string Summary
        {
            get
            {
                string text = "Extraction: wrote " + Written.ToString(CultureInfo.InvariantCulture) + " file(s) to " + Destination;
                if (Failures.Count > 0)
                {
                    text += "; " + Failures.Count.ToString(CultureInfo.InvariantCulture) + " failure(s): " + Failures[0];
                    if (Failures.Count > 1) text += " (+" + (Failures.Count - 1).ToString(CultureInfo.InvariantCulture) + " more)";
                }
                return text;
            }
        }
    }

    /// <summary>
    /// Resolves the exact bytes of an inventory row from the verified prepared workspace or from the
    /// ROM and the existing container readers, and extracts them without ever writing into either input.
    /// </summary>
    public static class DqixUniversalResourceAccess
    {
        public const int MaxHexBytes = 4096;
        public const int MaxBatchFiles = 500;

        public static string DefaultInventoryPath()
        {
            return Path.Combine(Path.Combine(Path.GetTempPath(), "dqix-universal-inventory"), "universal-inventory.json");
        }

        public static string ResolveInventoryPath(string explicitPath)
        {
            if (!String.IsNullOrWhiteSpace(explicitPath)) return Path.GetFullPath(explicitPath);
            string environment = Environment.GetEnvironmentVariable("DQIX_UNIVERSAL_INVENTORY");
            if (!String.IsNullOrWhiteSpace(environment)) return Path.GetFullPath(environment);
            return DefaultInventoryPath();
        }

        static bool IsInside(string path, string root)
        {
            if (String.IsNullOrEmpty(path) || String.IsNullOrEmpty(root)) return false;
            string full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (String.Equals(full, fullRoot, StringComparison.OrdinalIgnoreCase)) return true;
            return full.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                || full.StartsWith(fullRoot + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        public static string WorkspaceFile(DqixInventoryRow row, string workspace)
        {
            if (row == null) throw new ArgumentNullException("row");
            if (String.IsNullOrWhiteSpace(workspace)) throw new InvalidOperationException("No prepared workspace is attached.");
            if (String.IsNullOrEmpty(row.WorkspacePath)) throw new InvalidOperationException("The row has no workspace path: " + row.ResourceId);
            string relative = row.WorkspacePath.Replace('\\', '/');
            if (Path.IsPathRooted(relative) || relative.StartsWith("/", StringComparison.Ordinal))
                throw new InvalidOperationException("Workspace path must be relative: " + row.WorkspacePath);
            foreach (string segment in relative.Split('/'))
                if (segment == ".." || segment == ".") throw new InvalidOperationException("Workspace path may not escape the workspace: " + row.WorkspacePath);
            string root = Path.GetFullPath(workspace);
            string full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!IsInside(full, root) || String.Equals(full, root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Workspace path escapes the workspace: " + row.WorkspacePath);
            if (!File.Exists(full)) throw new FileNotFoundException("Workspace file is missing: " + row.WorkspacePath, full);
            return full;
        }

        static string HashOf(byte[] bytes) { return DqixAllFiles.Sha256(bytes); }

        static void VerifyHash(DqixInventoryRow row, byte[] bytes)
        {
            if (String.IsNullOrEmpty(row.SHA256)) return;
            string actual = HashOf(bytes);
            if (!String.Equals(actual, row.SHA256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Resource bytes do not match the inventory SHA-256 for " + row.ResourceId + ".");
        }

        /// <summary>Full exact bytes of one row.</summary>
        public static byte[] ReadRowBytes(DqixInventoryRow row, DqixUniversalInventory inventory, string workspace, string romPath)
        {
            if (row == null) throw new ArgumentNullException("row");
            if (inventory == null) throw new InvalidOperationException("The universal inventory is not loaded.");
            if (String.Equals(row.ExtractionAvailability, "workspace", StringComparison.OrdinalIgnoreCase) && !String.IsNullOrWhiteSpace(workspace))
            {
                try
                {
                    string file = WorkspaceFile(row, workspace);
                    byte[] bytes = File.ReadAllBytes(file);
                    VerifyHash(row, bytes);
                    return bytes;
                }
                catch (FileNotFoundException) { if (String.IsNullOrWhiteSpace(romPath)) throw; }
            }
            if (String.IsNullOrEmpty(row.ParentResourceId))
            {
                if (String.IsNullOrWhiteSpace(romPath)) throw new InvalidOperationException("The ROM path is needed to read on-demand entry " + row.ResourceId + ".");
                if (!File.Exists(romPath)) throw new FileNotFoundException("ROM not found: " + romPath, romPath);
                if (row.Offset < 0 || row.Size < 0) throw new InvalidDataException("Entry has no readable byte range: " + row.ResourceId);
                if (row.Size > Int32.MaxValue) throw new InvalidDataException("Entry is too large for a full in-memory read: " + row.ResourceId);
                byte[] bytes = DqixAllFiles.ReadRange(romPath, row.Offset, (int)row.Size);
                VerifyHash(row, bytes);
                return bytes;
            }
            DqixInventoryRow parent = inventory.Find(row.ParentResourceId);
            if (parent == null) throw new InvalidDataException("Parent resource is missing from the inventory: " + row.ParentResourceId);
            byte[] parentBytes = ReadRowBytes(parent, inventory, workspace, romPath);
            byte[] member = ReadMemberBytes(parent, parentBytes, row);
            VerifyHash(row, member);
            return member;
        }

        static byte[] UnwrapLz(byte[] bytes)
        {
            if (bytes == null || bytes.Length <= 4) return bytes;
            if (bytes[0] != 0x10 && bytes[0] != 0x11) return bytes;
            try
            {
                byte[] decoded = DqixLzDecompressor.Decompress(bytes);
                if (decoded != null && decoded.Length > 0) return decoded;
            }
            catch (Exception) { }
            return bytes;
        }

        static int MemberIndexOf(DqixInventoryRow child)
        {
            string id = child.ResourceId ?? "";
            int mark = id.LastIndexOf('!');
            if (mark < 0 || mark + 1 >= id.Length) throw new InvalidDataException("Member ResourceId has no member index: " + id);
            int index;
            if (!Int32.TryParse(id.Substring(mark + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out index) || index < 0)
                throw new InvalidDataException("Member ResourceId has an invalid member index: " + id);
            return index;
        }

        static byte[] ReadMemberBytes(DqixInventoryRow parent, byte[] parentStored, DqixInventoryRow child)
        {
            if (parentStored == null) throw new InvalidDataException("Parent bytes are unavailable.");
            int index = MemberIndexOf(child);
            byte[] payload = UnwrapLz(parentStored);
            if (payload.Length >= 4 && payload[0] == 'N' && payload[1] == 'A' && payload[2] == 'R' && payload[3] == 'C')
            {
                NarcFile narc = NarcReader.Read(payload);
                if (narc.Error != null) throw new InvalidDataException("NARC refused: " + narc.Error);
                if (index >= narc.Members.Count) throw new InvalidDataException("Member index " + index.ToString(CultureInfo.InvariantCulture) + " is outside NARC " + parent.ResourceId + ".");
                return narc.Members[index].Data ?? new byte[0];
            }
            if (payload.Length >= 4 && payload[0] == 'G' && payload[1] == 'P' && payload[2] == 'C' && (payload[3] == '1' || payload[3] == '2'))
            {
                DqixGpcVerifier.Archive archive = DqixGpcVerifier.Read(payload);
                return GpcMember(archive, index, parent);
            }
            if (String.Equals(parent.DetectedFormat, "PAC", StringComparison.OrdinalIgnoreCase))
            {
                List<DqixGraphics.PacEntry> entries = DqixGraphics.ReadPac(payload);
                for (int i = 0; i < entries.Count; i++)
                    if (entries[i].Index == index) return entries[i].Data ?? new byte[0];
                if (index < entries.Count) return entries[index].Data ?? new byte[0];
                throw new InvalidDataException("Member index " + index.ToString(CultureInfo.InvariantCulture) + " is outside PAC " + parent.ResourceId + ".");
            }
            string parentName = parent.OriginalFilename ?? "";
            if (parentName.EndsWith(".gp1", StringComparison.OrdinalIgnoreCase))
            {
                DqixGpcVerifier.Decoded decoded = DqixGpcVerifier.Decode(payload);
                if (decoded.Data.Length < 4 || decoded.Data[0] != 'G' || decoded.Data[1] != 'P' || decoded.Data[2] != 'C'
                    || (decoded.Data[3] != '1' && decoded.Data[3] != '2'))
                    throw new InvalidDataException("Packed .gp1 did not decode to GPC1/GPC2: " + parent.ResourceId);
                DqixGpcVerifier.Archive archive = DqixGpcVerifier.Read(decoded.Data);
                return GpcMember(archive, index, parent);
            }
            throw new InvalidDataException("No container reader can resolve a member of " + parent.ResourceId + " (" + parent.DetectedFormat + ").");
        }

        static byte[] GpcMember(DqixGpcVerifier.Archive archive, int index, DqixInventoryRow parent)
        {
            for (int i = 0; i < archive.Members.Count; i++)
                if (archive.Members[i].Index == index) return archive.Members[i].Data ?? new byte[0];
            if (index < archive.Members.Count) return archive.Members[index].Data ?? new byte[0];
            throw new InvalidDataException("Member index " + index.ToString(CultureInfo.InvariantCulture) + " is outside " + parent.DetectedFormat + " " + parent.ResourceId + ".");
        }

        /// <summary>Bounded slice of one row's exact bytes, with resource-relative offsets.</summary>
        public static byte[] ReadRowRange(DqixInventoryRow row, DqixUniversalInventory inventory, string workspace, string romPath, long offset, int length)
        {
            if (row == null) throw new ArgumentNullException("row");
            if (inventory == null) throw new InvalidOperationException("The universal inventory is not loaded.");
            if (offset < 0) throw new ArgumentOutOfRangeException("offset", "The byte offset cannot be negative.");
            if (row.Size >= 0 && offset > row.Size) throw new ArgumentOutOfRangeException("offset", "The byte offset is past the end of the resource.");
            int wanted = length > 0 ? length : MaxHexBytes;
            if (wanted > MaxHexBytes) wanted = MaxHexBytes;
            long available = row.Size >= 0 ? row.Size - offset : wanted;
            if (available <= 0) return new byte[0];
            int take = (int)Math.Min((long)wanted, available);
            if (String.Equals(row.ExtractionAvailability, "workspace", StringComparison.OrdinalIgnoreCase) && !String.IsNullOrWhiteSpace(workspace))
            {
                try
                {
                    string file = WorkspaceFile(row, workspace);
                    return DqixAllFiles.ReadRange(file, offset, take);
                }
                catch (FileNotFoundException) { if (String.IsNullOrWhiteSpace(romPath)) throw; }
            }
            if (String.IsNullOrEmpty(row.ParentResourceId))
            {
                if (String.IsNullOrWhiteSpace(romPath)) throw new InvalidOperationException("The ROM path is needed to read on-demand entry " + row.ResourceId + ".");
                if (!File.Exists(romPath)) throw new FileNotFoundException("ROM not found: " + romPath, romPath);
                if (row.Offset < 0) throw new InvalidDataException("Entry has no ROM offset: " + row.ResourceId);
                return DqixAllFiles.ReadRange(romPath, row.Offset + offset, take);
            }
            byte[] all = ReadRowBytes(row, inventory, workspace, romPath);
            int start = (int)Math.Min(offset, all.Length);
            int count = Math.Min(take, all.Length - start);
            byte[] slice = new byte[count];
            if (count > 0) Buffer.BlockCopy(all, start, slice, 0, count);
            return slice;
        }

        public static string SafeFileName(DqixInventoryRow row)
        {
            if (row == null) throw new ArgumentNullException("row");
            string name = row.OriginalFilename ?? "";
            if (String.IsNullOrEmpty(name)) name = "resource.bin";
            name = SanitizeSegment(name);
            if (name.Length == 0) name = "resource.bin";
            return name;
        }

        static string SanitizeSegment(string segment)
        {
            if (String.IsNullOrEmpty(segment)) return "";
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder text = new StringBuilder(segment.Length);
            foreach (char character in segment)
            {
                bool bad = character < 32 || character == '/' || character == '\\' || character == ':' || character == '*'
                    || character == '?' || character == '"' || character == '<' || character == '>' || character == '|';
                if (!bad)
                    foreach (char blocked in invalid) if (character == blocked) { bad = true; break; }
                text.Append(bad ? '_' : character);
            }
            string clean = text.ToString().Trim();
            while (clean.EndsWith(".", StringComparison.Ordinal)) clean = clean.Substring(0, clean.Length - 1);
            if (clean.Length == 0 || clean == "." || clean == "..") return "_";
            string upper = clean.ToUpperInvariant();
            string[] reserved = { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
                "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };
            foreach (string word in reserved) if (upper == word || upper.StartsWith(word + ".", StringComparison.Ordinal)) clean = "_" + clean;
            if (clean.Length > 110)
            {
                string extension = Path.GetExtension(clean);
                if (extension.Length > 16) extension = "";
                clean = clean.Substring(0, 110 - extension.Length) + extension;
            }
            return clean;
        }

        /// <summary>Relative extraction path for a row, safe on Windows and unique by OriginalPath.</summary>
        public static string SafeRelativePath(DqixInventoryRow row)
        {
            if (row == null) throw new ArgumentNullException("row");
            string source = row.OriginalPath ?? "";
            source = source.Replace('\\', '/');
            List<string> segments = new List<string>();
            foreach (string part in source.Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string clean = SanitizeSegment(part);
                if (clean.Length > 0) segments.Add(clean);
            }
            if (segments.Count == 0) segments.Add(SanitizeSegment(SafeFileName(row)));
            return String.Join("\\", segments.ToArray());
        }

        public static string MaterializeRow(DqixInventoryRow row, DqixUniversalInventory inventory, string workspace, string romPath, string directory)
        {
            if (row == null) throw new ArgumentNullException("row");
            if (String.IsNullOrWhiteSpace(directory)) throw new ArgumentException("A staging directory is required.", "directory");
            string fullDirectory = Path.GetFullPath(directory);
            Directory.CreateDirectory(fullDirectory);
            string target = Path.Combine(fullDirectory, SafeFileName(row));
            if (File.Exists(target)) target = Path.Combine(fullDirectory, Guid.NewGuid().ToString("N") + "_" + SafeFileName(row));
            byte[] bytes = ReadRowBytes(row, inventory, workspace, romPath);
            using (FileStream output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                output.Write(bytes, 0, bytes.Length);
            return target;
        }

        static void EnsureDestinationOutsideWorkspace(string destination, string workspace)
        {
            if (String.IsNullOrWhiteSpace(destination)) throw new ArgumentException("A destination folder is required.", "destination");
            if (String.IsNullOrWhiteSpace(workspace)) return;
            if (IsInside(destination, workspace))
                throw new InvalidOperationException("Extraction refused: the destination is inside the prepared workspace: " + destination);
        }

        static string WriteVerifiedBytes(string destination, byte[] bytes, DqixInventoryRow row)
        {
            string target = DqixExportRules.RequireNewFile(destination, "export file name");
            string directory = Path.GetDirectoryName(target);
            if (!String.IsNullOrEmpty(directory) && !Directory.Exists(directory)) Directory.CreateDirectory(directory);
            string hash;
            try
            {
                using (FileStream output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    output.Write(bytes, 0, bytes.Length);
                hash = HashOf(bytes);
                if (!String.IsNullOrEmpty(row.SHA256) && !String.Equals(hash, row.SHA256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Extracted SHA-256 differs from the inventory for " + row.ResourceId + ".");
                return hash;
            }
            catch
            {
                try { if (File.Exists(target)) File.Delete(target); }
                catch (Exception) { }
                throw;
            }
        }

        static string ExtractOneToFile(DqixInventoryRow row, DqixUniversalInventory inventory, string workspace, string romPath, string targetFile)
        {
            bool workspaceBacked = String.Equals(row.ExtractionAvailability, "workspace", StringComparison.OrdinalIgnoreCase)
                && !String.IsNullOrWhiteSpace(workspace) && !String.IsNullOrEmpty(row.WorkspacePath);
            if (workspaceBacked)
            {
                string source;
                try { source = WorkspaceFile(row, workspace); }
                catch (FileNotFoundException) { source = null; }
                if (source != null)
                {
                    DqixExportRules.RequireNewFile(targetFile, "export file name");
                    string target = DqixAllFiles.CopyVerified(source, targetFile);
                    if (!String.IsNullOrEmpty(row.SHA256) && !String.Equals(target, row.SHA256, StringComparison.OrdinalIgnoreCase))
                    {
                        try { if (File.Exists(targetFile)) File.Delete(targetFile); }
                        catch (Exception) { }
                        throw new InvalidDataException("Extracted SHA-256 differs from the inventory for " + row.ResourceId + ".");
                    }
                    return target;
                }
            }
            byte[] bytes = ReadRowBytes(row, inventory, workspace, romPath);
            return WriteVerifiedBytes(targetFile, bytes, row);
        }

        /// <summary>Extract one row into a chosen folder under its sanitized filename.</summary>
        public static DqixExtractionResult ExtractSingle(DqixInventoryRow row, DqixUniversalInventory inventory, string workspace, string romPath, string destinationFolder)
        {
            if (row == null) throw new ArgumentNullException("row");
            DqixExtractionResult result = new DqixExtractionResult();
            if (String.IsNullOrWhiteSpace(destinationFolder)) throw new ArgumentException("A destination folder is required.", "destinationFolder");
            string destination = Path.GetFullPath(destinationFolder);
            EnsureDestinationOutsideWorkspace(destination, workspace);
            DqixExportRules.RequireLocal(destination, "destination folder");
            result.Destination = destination;
            try
            {
                if (File.Exists(destination)) throw new IOException("The destination is a file, not a folder: " + destination);
                Directory.CreateDirectory(destination);
                string target = Path.Combine(destination, SafeFileName(row));
                string hash = ExtractOneToFile(row, inventory, workspace, romPath, target);
                result.Written = 1;
                result.Manifest.Add(hash + "  " + SafeFileName(row) + "  " + new FileInfo(target).Length.ToString(CultureInfo.InvariantCulture) + "  " + row.ResourceId);
            }
            catch (Exception error)
            {
                result.Failures.Add(row.ResourceId + ": " + error.Message);
            }
            return result;
        }

        /// <summary>
        /// Extract several rows under OriginalPath relative names, never overwriting any existing file
        /// and reporting every refused or failed row. The destination is never inside the workspace.
        /// </summary>
        public static DqixExtractionResult ExtractBatch(IEnumerable<DqixInventoryRow> rows, DqixUniversalInventory inventory, string workspace, string romPath, string destinationFolder, int maxFiles)
        {
            if (rows == null) throw new ArgumentNullException("rows");
            if (String.IsNullOrWhiteSpace(destinationFolder)) throw new ArgumentException("A destination folder is required.", "destinationFolder");
            int limit = maxFiles > 0 ? maxFiles : MaxBatchFiles;
            List<DqixInventoryRow> list = new List<DqixInventoryRow>();
            foreach (DqixInventoryRow row in rows) { if (row == null) throw new ArgumentException("Every batch row must be an inventory row.", "rows"); list.Add(row); }
            if (list.Count == 0) throw new InvalidOperationException("Batch refused: no rows are selected.");
            if (list.Count > limit) throw new InvalidOperationException("Batch refused: " + list.Count + " rows exceeds the limit of " + limit + ".");
            string destination = Path.GetFullPath(destinationFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            EnsureDestinationOutsideWorkspace(destination, workspace);
            DqixExportRules.RequireLocal(destination, "destination folder");
            if (File.Exists(destination)) throw new IOException("The destination is a file, not a folder: " + destination);
            Directory.CreateDirectory(destination);
            string manifestPath = Path.Combine(destination, "extraction-manifest.txt");
            if (File.Exists(manifestPath)) throw new IOException("Batch refused: destination already holds extraction-manifest.txt.");
            DqixExtractionResult result = new DqixExtractionResult();
            result.Destination = destination;
            HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DqixInventoryRow row in list)
            {
                string relative = SafeRelativePath(row);
                string target = Path.GetFullPath(Path.Combine(destination, relative));
                if (!IsInside(target, destination) || String.Equals(target, destination, StringComparison.OrdinalIgnoreCase))
                {
                    result.Failures.Add(row.ResourceId + ": target escapes the destination folder.");
                    continue;
                }
                if (!used.Add(relative))
                {
                    result.Failures.Add(row.ResourceId + ": duplicate relative path " + relative + " in this batch.");
                    continue;
                }
                if (File.Exists(target))
                {
                    result.Failures.Add(row.ResourceId + ": destination already exists for " + relative + ".");
                    continue;
                }
                try
                {
                    string hash = ExtractOneToFile(row, inventory, workspace, romPath, target);
                    result.Written++;
                    result.Manifest.Add(hash + "  " + relative.Replace('\\', '/') + "  " + new FileInfo(target).Length.ToString(CultureInfo.InvariantCulture) + "  " + row.ResourceId);
                }
                catch (Exception error)
                {
                    result.Failures.Add(row.ResourceId + ": " + error.Message);
                }
            }
            if (result.Manifest.Count > 0)
            {
                string targetManifest = DqixExportRules.RequireNewFile(manifestPath, "manifest file name");
                using (StreamWriter writer = new StreamWriter(new FileStream(targetManifest, FileMode.CreateNew, FileAccess.Write, FileShare.None), new UTF8Encoding(false)))
                {
                    foreach (string line in result.Manifest) writer.WriteLine(line);
                }
            }
            return result;
        }
    }

    /// <summary>
    /// Universal All Files page: every inventory entry, including unknown, wrapper-only and refused
    /// rows; parent/child browsing with breadcrumbs; search and filters; full metadata, bounded hex
    /// inspection and extraction; and viewer opening through the shell's existing OpenMember dispatch.
    /// </summary>
    public sealed class AllFilesPage : UserControl
    {
        public const int PageSize = 500;
        public const int MaxHexBytes = DqixUniversalResourceAccess.MaxHexBytes;
        public const int MaxBatchFiles = DqixUniversalResourceAccess.MaxBatchFiles;
        const string AllCategories = "(all categories)";
        const string AllFormats = "(all formats)";
        const string AllExtensions = "(all extensions)";
        const string AllContainers = "(all containers)";
        const string AllStatuses = "(all identification statuses)";
        const string AllExtractions = "(all availability)";
        const string NoExtension = "(none)";

        readonly TextBox searchBox = new TextBox { Name = "AllFilesSearch", Width = 190 };
        readonly ComboBox categoryFilter = new ComboBox { Name = "AllFilesCategoryFilter", DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
        readonly ComboBox formatFilter = new ComboBox { Name = "AllFilesFormatFilter", DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
        readonly ComboBox extensionFilter = new ComboBox { Name = "AllFilesExtensionFilter", DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
        readonly ComboBox containerFilter = new ComboBox { Name = "AllFilesContainerFilter", DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
        readonly ComboBox statusFilter = new ComboBox { Name = "AllFilesStatusFilter", DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
        readonly ComboBox extractionFilter = new ComboBox { Name = "AllFilesExtractionFilter", DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
        readonly CheckBox unknownsOnly = new CheckBox { Name = "AllFilesUnknownsOnly", Text = "Unknowns only", AutoSize = true, Margin = new Padding(4, 8, 4, 0) };
        readonly Button resetFilters = new Button { Name = "AllFilesResetFilters", Text = "Reset filters", AutoSize = true };
        // Two rows so every filter, the Unknowns only box and Reset filters fit at the 1350 px window width.
        readonly FlowLayoutPanel tools = new FlowLayoutPanel { Name = "AllFilesTools", Dock = DockStyle.Top, Height = 68, WrapContents = true, AutoScroll = false };
        readonly FlowLayoutPanel navBar = new FlowLayoutPanel { Name = "AllFilesNavBar", Dock = DockStyle.Top, Height = 36, WrapContents = false, AutoScroll = true };
        readonly FlowLayoutPanel breadcrumbs = new FlowLayoutPanel { Name = "AllFilesBreadcrumbs", Dock = DockStyle.Top, Height = 32, WrapContents = false, AutoScroll = true };
        readonly ListBox list = new ListBox { Name = "AllFilesList", Dock = DockStyle.Fill, IntegralHeight = false, HorizontalScrollbar = true, SelectionMode = SelectionMode.MultiExtended };
        readonly TextBox details = new TextBox
        {
            Name = "AllFilesDetails", Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
            ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 9f)
        };
        readonly TextBox offsetBox = new TextBox { Name = "AllFileOffset", Width = 90, Text = "0" };
        readonly TextBox lengthBox = new TextBox { Name = "AllFileLength", Width = 70, Text = "256" };
        readonly Button showBytes = new Button { Name = "ShowByteRange", Text = "Show bytes", AutoSize = true };
        readonly Label hexLabel = new Label { Name = "AllFilesHexLabel", Text = "Hex bytes", AutoSize = true, Margin = new Padding(4, 8, 4, 0) };
        readonly TextBox hexBox = new TextBox
        {
            Name = "AllFileHex", Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
            ScrollBars = ScrollBars.Both, WordWrap = false, Font = new Font("Consolas", 9f)
        };
        readonly Button pageFirst = new Button { Name = "AllFilesPageFirst", Text = "|<", AutoSize = true };
        readonly Button pagePrevious = new Button { Name = "AllFilesPagePrev", Text = "<", AutoSize = true };
        readonly Button pageNext = new Button { Name = "AllFilesPageNext", Text = ">", AutoSize = true };
        readonly Button pageLast = new Button { Name = "AllFilesPageLast", Text = ">|", AutoSize = true };
        readonly Label pageLabel = new Label { Name = "AllFilesPageLabel", Text = "no rows", AutoSize = true, Margin = new Padding(6, 8, 6, 0) };
        readonly Button openChildren = new Button { Name = "AllFilesOpenChildren", Text = "Open children", AutoSize = true, Enabled = false };
        readonly Button openViewer = new Button { Name = "OpenInViewer", Text = "Open in viewer", AutoSize = true, Enabled = false };
        readonly Button extractSelected = new Button { Name = "ExtractSelectedFiles", Text = "Extract selected...", AutoSize = true, Enabled = false };
        readonly Label status = new Label { Name = "AllFilesStatus", Dock = DockStyle.Bottom, AutoSize = false, Height = 44, TextAlign = ContentAlignment.MiddleLeft };
        readonly SplitContainer split;
        readonly List<int> view = new List<int>();
        DqixUniversalInventory inventory;
        DqixInventoryRow currentRow;
        DqixInventoryRow scope;
        DqixExtractionResult lastExtraction;
        string inventoryPath = "";
        string workspace = "";
        string romPath = "";
        string lastOpenMessage = "";
        bool loaded, loading, loadStarted, populating;
        int pageIndex, totalCount, unknownCount, refusedCount, wrapperOnlyCount;
        long loadMilliseconds;
        readonly ManualResetEventSlim loadDone = new ManualResetEventSlim(false);

        /// <summary>Set by the shell to the one existing OpenMember dispatch. Returns the panel message.</summary>
        public Func<DqixInventoryRow, string> OpenHandler { get; set; }

        /// <summary>Raised when the visible count changes, so the shell status line follows this page.</summary>
        public event Action SummaryChanged;

        public AllFilesPage()
        {
            Name = "AllFilesPage";
            Dock = DockStyle.Fill;

            searchBox.AccessibleName = "Search original path, container path and filename";
            categoryFilter.AccessibleName = "Category filter";
            formatFilter.AccessibleName = "Detected format filter";
            extensionFilter.AccessibleName = "Extension filter";
            containerFilter.AccessibleName = "Source container filter";
            statusFilter.AccessibleName = "Identification status filter";
            extractionFilter.AccessibleName = "Extraction availability filter";
            unknownsOnly.AccessibleName = "Unknowns only";
            list.AccessibleName = "Inventory entries";

            tools.Margin = new Padding(4);
            tools.Controls.Add(new Label { Text = "Search", AutoSize = true, Margin = new Padding(2, 8, 2, 0) });
            tools.Controls.Add(searchBox);
            tools.Controls.Add(categoryFilter);
            tools.Controls.Add(formatFilter);
            tools.Controls.Add(extensionFilter);
            tools.Controls.Add(containerFilter);
            tools.Controls.Add(statusFilter);
            tools.Controls.Add(extractionFilter);
            tools.Controls.Add(unknownsOnly);
            tools.Controls.Add(resetFilters);

            navBar.Controls.Add(pageFirst);
            navBar.Controls.Add(pagePrevious);
            navBar.Controls.Add(pageNext);
            navBar.Controls.Add(pageLast);
            navBar.Controls.Add(pageLabel);
            navBar.Controls.Add(openChildren);
            navBar.Controls.Add(openViewer);
            navBar.Controls.Add(extractSelected);

            TableLayoutPanel right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(4) };
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 46));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 54));
            FlowLayoutPanel hexTools = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false, Name = "AllFilesHexTools" };
            hexTools.Controls.Add(new Label { Text = "Offset", AutoSize = true, Margin = new Padding(2, 8, 2, 0) });
            hexTools.Controls.Add(offsetBox);
            hexTools.Controls.Add(new Label { Text = "Length", AutoSize = true, Margin = new Padding(6, 8, 2, 0) });
            hexTools.Controls.Add(lengthBox);
            hexTools.Controls.Add(showBytes);
            hexTools.Controls.Add(hexLabel);
            right.Controls.Add(details, 0, 0);
            right.Controls.Add(hexTools, 0, 1);
            right.Controls.Add(new Label { Text = "Bound: max " + MaxHexBytes.ToString(CultureInfo.InvariantCulture) + " bytes per read; offsets are resource-relative.", AutoSize = true, Name = "AllFilesHexNote" }, 0, 2);
            right.Controls.Add(hexBox, 0, 3);

            split = new DqixThemedSplit { Name = "AllFilesSplit", Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
            split.Panel1.Controls.Add(list);
            split.Panel2.Controls.Add(right);
            split.SizeChanged += delegate
            {
                try { if (split.Width > 760) split.SplitterDistance = Math.Max(320, split.Width - 520); }
                catch (InvalidOperationException) { }
                catch (ArgumentException) { }
            };
            Controls.Add(split);
            Controls.Add(breadcrumbs);
            Controls.Add(navBar);
            Controls.Add(tools);
            Controls.Add(status);

            searchBox.TextChanged += delegate { if (!populating) ApplyFilters(); };
            categoryFilter.SelectedIndexChanged += delegate { if (!populating) ApplyFilters(); };
            formatFilter.SelectedIndexChanged += delegate { if (!populating) ApplyFilters(); };
            extensionFilter.SelectedIndexChanged += delegate { if (!populating) ApplyFilters(); };
            containerFilter.SelectedIndexChanged += delegate { if (!populating) ApplyFilters(); };
            statusFilter.SelectedIndexChanged += delegate { if (!populating) ApplyFilters(); };
            extractionFilter.SelectedIndexChanged += delegate { if (!populating) ApplyFilters(); };
            unknownsOnly.CheckedChanged += delegate { if (!populating) ApplyFilters(); };
            resetFilters.Click += delegate { ResetFilters(); };
            pageFirst.Click += delegate { GoToPage(0); };
            pagePrevious.Click += delegate { GoToPage(pageIndex - 1); };
            pageNext.Click += delegate { GoToPage(pageIndex + 1); };
            pageLast.Click += delegate { GoToPage(PageCount - 1); };
            openChildren.Click += delegate { DqixInventoryRow row = currentRow; if (row != null) DrillInto(row); };
            openViewer.Click += delegate { OpenSelected(); };
            extractSelected.Click += delegate { PromptExtractSelected(); };
            showBytes.Click += delegate { ShowSelectedRange(); };
            list.SelectedIndexChanged += delegate { HandleSelectionChanged(); };
            list.DoubleClick += delegate
            {
                DqixInventoryRow row = currentRow;
                if (row == null) return;
                if (row.ChildCount > 0) DrillInto(row);
                else OpenSelected();
            };
            list.KeyDown += delegate(object sender, KeyEventArgs args)
            {
                if (args.KeyCode == Keys.Enter) { args.Handled = true; OpenSelected(); }
            };

            PopulateCombo(categoryFilter, new string[] { AllCategories });
            PopulateCombo(formatFilter, new string[] { AllFormats });
            PopulateCombo(extensionFilter, new string[] { AllExtensions });
            PopulateCombo(containerFilter, new string[] { AllContainers });
            PopulateCombo(statusFilter, new string[] { AllStatuses });
            PopulateCombo(extractionFilter, new string[] { AllExtractions });
            RebuildBreadcrumbs();
            UpdateNavigationState();
            status.Text = "All Files: open this tab to load universal-inventory.json. Every entry stays visible, including unknown and refused rows.";
        }

        public string ControlReport()
        {
            List<string> names = new List<string>();
            foreach (Control control in new Control[] { tools, searchBox, categoryFilter, formatFilter, extensionFilter, containerFilter,
                statusFilter, extractionFilter, unknownsOnly, resetFilters, navBar, breadcrumbs, list, details, offsetBox, lengthBox,
                showBytes, hexBox, pageFirst, pagePrevious, pageNext, pageLast, pageLabel, openChildren, openViewer, extractSelected,
                status, split })
                if (control != null && !String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
            names.Sort(StringComparer.Ordinal);
            return String.Join(",", names.ToArray()) + "; RowsPerPage=" + PageSize.ToString(CultureInfo.InvariantCulture)
                + "; OpenDispatch=OpenMember";
        }

        public static readonly string[] RequiredControls = new string[]
        {
            "AllFilesSearch", "AllFilesCategoryFilter", "AllFilesFormatFilter", "AllFilesExtensionFilter",
            "AllFilesContainerFilter", "AllFilesStatusFilter", "AllFilesExtractionFilter", "AllFilesUnknownsOnly",
            "AllFilesResetFilters", "AllFilesList", "AllFilesDetails", "AllFileOffset", "AllFileLength",
            "ShowByteRange", "AllFileHex", "AllFilesOpenChildren", "OpenInViewer", "ExtractSelectedFiles",
            "AllFilesBreadcrumbs", "AllFilesPageFirst", "AllFilesPagePrev", "AllFilesPageNext", "AllFilesPageLast",
            "AllFilesPageLabel", "AllFilesStatus", "AllFilesSplit"
        };

        public static List<string> MissingControls(string report)
        {
            List<string> missing = new List<string>();
            foreach (string token in RequiredControls)
                if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
            return missing;
        }

        public DqixUniversalInventory Inventory { get { return inventory; } }
        public bool IsLoaded { get { return loaded; } }
        public bool IsLoading { get { return loading; } }
        public string InventoryPath
        {
            get { return String.IsNullOrEmpty(inventoryPath) ? DqixUniversalResourceAccess.ResolveInventoryPath("") : inventoryPath; }
            set { inventoryPath = value ?? ""; loaded = false; loadStarted = false; }
        }
        public string WorkspacePath { get { return workspace; } }
        public string RomPath { get { return romPath; } }
        public long LoadMilliseconds { get { return loadMilliseconds; } }
        public int TotalCount { get { return totalCount; } }
        public int UnknownCount { get { return unknownCount; } }
        public int RefusedCount { get { return refusedCount; } }
        public int WrapperOnlyCount { get { return wrapperOnlyCount; } }
        public int VisibleCount { get { return view.Count; } }
        public int PageIndex { get { return pageIndex; } }
        public int PageCount { get { return DqixCatalogPaging.Count(view.Count, PageSize); } }
        public int PageSizeValue { get { return PageSize; } }
        public string PageLabel { get { return pageLabel.Text; } }
        public string StatusText { get { return status.Text; } }
        public string DetailsText { get { return details.Text; } }
        public string HexText { get { return hexBox.Text; } }
        public string HexLabelText { get { return hexLabel.Text; } }
        public string LastOpenMessage { get { return lastOpenMessage; } }
        public DqixInventoryRow CurrentRow { get { return currentRow; } }
        public DqixInventoryRow Scope { get { return scope; } }
        public DqixExtractionResult LastExtraction { get { return lastExtraction; } }
        public string BreadcrumbText
        {
            get
            {
                List<string> parts = new List<string>();
                DqixInventoryRow cursor = scope;
                while (cursor != null)
                {
                    parts.Insert(0, cursor.OriginalFilename + " [" + cursor.ResourceId + "]");
                    cursor = inventory == null ? null : inventory.Find(cursor.ParentResourceId);
                }
                parts.Insert(0, "All entries");
                return String.Join(" > ", parts.ToArray());
            }
        }
        public string CatalogSummary
        {
            get
            {
                if (inventory == null) return "universal inventory not loaded";
                return totalCount.ToString("N0", CultureInfo.InvariantCulture) + " entries: "
                    + "unknown " + unknownCount.ToString("N0", CultureInfo.InvariantCulture)
                    + ", wrapper-only " + wrapperOnlyCount.ToString("N0", CultureInfo.InvariantCulture)
                    + ", refused " + refusedCount.ToString("N0", CultureInfo.InvariantCulture)
                    + "; showing " + view.Count.ToString("N0", CultureInfo.InvariantCulture);
            }
        }

        public void SetWorkspace(string root)
        {
            workspace = root ?? "";
            loaded = false;
            loadStarted = false;
        }

        public void SetRomPath(string path) { romPath = path ?? ""; }
        public void SetInventoryPath(string path) { InventoryPath = path ?? ""; }

        public string SearchText
        {
            get { return searchBox.Text; }
            set
            {
                string wanted = value ?? "";
                if (searchBox.Text == wanted) return;
                searchBox.Text = wanted;
            }
        }
        public bool UnknownsOnly
        {
            get { return unknownsOnly.Checked; }
            set { if (unknownsOnly.Checked != value) unknownsOnly.Checked = value; }
        }

        public string CategoryFilterValue { get { return SelectedFilter(categoryFilter, AllCategories); } }
        public string FormatFilterValue { get { return SelectedFilter(formatFilter, AllFormats); } }
        public string ExtensionFilterValue { get { return SelectedFilter(extensionFilter, AllExtensions); } }
        public string ContainerFilterValue { get { return SelectedFilter(containerFilter, AllContainers); } }
        public string StatusFilterValue { get { return SelectedFilter(statusFilter, AllStatuses); } }
        public string ExtractionFilterValue { get { return SelectedFilter(extractionFilter, AllExtractions); } }

        public void SetCategory(string value) { SetCombo(categoryFilter, value, AllCategories); }
        public void SetFormat(string value) { SetCombo(formatFilter, value, AllFormats); }
        public void SetExtension(string value)
        {
            string wanted = value ?? "";
            if (wanted == "" || wanted == "(all)" || wanted.Equals(AllExtensions, StringComparison.OrdinalIgnoreCase)) wanted = AllExtensions;
            else if (wanted.Equals("(none)", StringComparison.OrdinalIgnoreCase) || wanted == "none") wanted = NoExtension;
            else if (!wanted.StartsWith(".", StringComparison.Ordinal)) wanted = "." + wanted;
            SetCombo(extensionFilter, wanted, AllExtensions);
        }
        public void SetContainer(string value) { SetCombo(containerFilter, value, AllContainers); }
        public void SetStatus(string value) { SetCombo(statusFilter, value, AllStatuses); }
        public void SetExtraction(string value) { SetCombo(extractionFilter, value, AllExtractions); }

        public void SetUnknownsOnly(bool value) { UnknownsOnly = value; }

        public void ResetFilters()
        {
            populating = true;
            try
            {
                searchBox.Text = "";
                unknownsOnly.Checked = false;
                if (categoryFilter.Items.Count > 0) categoryFilter.SelectedIndex = 0;
                if (formatFilter.Items.Count > 0) formatFilter.SelectedIndex = 0;
                if (extensionFilter.Items.Count > 0) extensionFilter.SelectedIndex = 0;
                if (containerFilter.Items.Count > 0) containerFilter.SelectedIndex = 0;
                if (statusFilter.Items.Count > 0) statusFilter.SelectedIndex = 0;
                if (extractionFilter.Items.Count > 0) extractionFilter.SelectedIndex = 0;
            }
            finally { populating = false; }
            if (inventory != null) ApplyFilters();
        }

        static string SelectedFilter(ComboBox combo, string allLabel)
        {
            if (combo == null || combo.SelectedIndex <= 0 || combo.SelectedItem == null) return "";
            string value = Convert.ToString(combo.SelectedItem, CultureInfo.InvariantCulture) ?? "";
            return value == allLabel ? "" : value;
        }

        static void PopulateCombo(ComboBox combo, IEnumerable<string> values)
        {
            combo.BeginUpdate();
            try
            {
                combo.Items.Clear();
                foreach (string value in values) combo.Items.Add(value);
                if (combo.Items.Count > 0) combo.SelectedIndex = 0;
            }
            finally { combo.EndUpdate(); }
        }

        void SetCombo(ComboBox combo, string value, string allLabel)
        {
            string wanted = value ?? "";
            bool all = wanted == "" || wanted == "(all)" || wanted.Equals(allLabel, StringComparison.OrdinalIgnoreCase);
            if (all) wanted = allLabel;
            int found = -1;
            for (int i = 0; i < combo.Items.Count; i++)
                if (String.Equals(Convert.ToString(combo.Items[i], CultureInfo.InvariantCulture), wanted, StringComparison.OrdinalIgnoreCase)) { found = i; break; }
            if (found < 0 && !all) throw new ArgumentException("Unknown filter value: " + value, "value");
            if (found >= 0)
            {
                if (combo.SelectedIndex != found) combo.SelectedIndex = found;
                else if (inventory != null) ApplyFilters();
            }
        }

        public bool WaitForLoad(int millisecondsTimeout)
        {
            if (!loadStarted && !loading) return loaded;
            return loadDone.Wait(millisecondsTimeout) && loaded;
        }

        public void EnsureLoaded()
        {
            if (loaded || loading || loadStarted) return;
            string path = InventoryPath;
            loadStarted = true;
            if (String.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                loadStarted = false;
                status.Text = "All Files unavailable: universal inventory JSON not found at " + path + ". Run tests/census/Invoke-DqixUniversalInventory.ps1 first or set InventoryPath.";
                return;
            }
            if (!IsHandleCreated)
            {
                LoadInventory(path);
                return;
            }
            loading = true;
            loadDone.Reset();
            status.Text = "All Files: loading " + path + " on a worker...";
            Task.Run(delegate { return DqixUniversalInventoryJson.LoadOnWorker(path); }).ContinueWith(delegate(Task<DqixInventoryLoadOutcome> task)
            {
                DqixInventoryLoadOutcome outcome = task.Status == TaskStatus.RanToCompletion ? task.Result
                    : new DqixInventoryLoadOutcome { Path = path, Error = task.Exception == null ? new InvalidOperationException("Load cancelled.") : task.Exception.GetBaseException() };
                if (IsDisposed) { loading = false; loadDone.Set(); return; }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        loading = false;
                        if (outcome.Error != null)
                        {
                            loaded = false;
                            status.Text = "All Files unavailable: inventory load failed: " + outcome.Error.Message;
                        }
                        else ApplyInventory(outcome.Inventory, outcome.Path, outcome.Milliseconds);
                        loadDone.Set();
                    });
                }
                catch (InvalidOperationException) { loading = false; loadDone.Set(); }
            });
        }

        /// <summary>Loads the inventory synchronously. This is the headless entry point and the worker's shared apply path.</summary>
        public bool LoadInventory(string path)
        {
            loadDone.Reset();
            if (String.IsNullOrWhiteSpace(path)) path = InventoryPath;
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                DqixUniversalInventory loadedInventory = DqixUniversalInventoryJson.Load(path);
                loadStarted = true;
                loading = false;
                ApplyInventory(loadedInventory, Path.GetFullPath(path), watch.ElapsedMilliseconds);
                loadDone.Set();
                return true;
            }
            catch (Exception error)
            {
                loaded = false;
                loading = false;
                loadStarted = false;
                status.Text = "All Files unavailable: " + error.Message;
                details.Text = "Inventory not readable: " + error.Message;
                hexBox.Text = "";
                loadDone.Set();
                return false;
            }
        }

        void ApplyInventory(DqixUniversalInventory value, string path, long milliseconds)
        {
            inventory = value;
            inventoryPath = path;
            loadMilliseconds = milliseconds;
            loaded = true;
            loadStarted = true;
            loading = false;
            scope = null;
            currentRow = null;
            totalCount = inventory.Entries.Count;
            unknownCount = 0; refusedCount = 0; wrapperOnlyCount = 0;
            SortedSet<string> categories = new SortedSet<string>(StringComparer.Ordinal);
            SortedSet<string> formats = new SortedSet<string>(StringComparer.Ordinal);
            SortedSet<string> extensions = new SortedSet<string>(StringComparer.Ordinal);
            SortedSet<string> containers = new SortedSet<string>(StringComparer.Ordinal);
            SortedSet<string> statuses = new SortedSet<string>(StringComparer.Ordinal);
            SortedSet<string> extractions = new SortedSet<string>(StringComparer.Ordinal);
            foreach (DqixInventoryRow row in inventory.Entries)
            {
                if (row.IsUnknown) unknownCount++;
                if (row.IsRefused) refusedCount++;
                if (row.IsWrapperOnly) wrapperOnlyCount++;
                if (!String.IsNullOrEmpty(row.ResourceCategory)) categories.Add(row.ResourceCategory);
                if (!String.IsNullOrEmpty(row.DetectedFormat)) formats.Add(row.DetectedFormat);
                string extension = row.Extension;
                extensions.Add(extension.Length == 0 ? NoExtension : extension);
                if (!String.IsNullOrEmpty(row.SourceContainer)) containers.Add(row.SourceContainer);
                if (!String.IsNullOrEmpty(row.IdentificationStatus)) statuses.Add(row.IdentificationStatus);
                if (!String.IsNullOrEmpty(row.ExtractionAvailability)) extractions.Add(row.ExtractionAvailability);
            }
            populating = true;
            try
            {
                PopulateCombo(categoryFilter, Prepend(AllCategories, categories));
                PopulateCombo(formatFilter, Prepend(AllFormats, formats));
                PopulateCombo(extensionFilter, Prepend(AllExtensions, extensions));
                PopulateCombo(containerFilter, Prepend(AllContainers, containers));
                PopulateCombo(statusFilter, Prepend(AllStatuses, statuses));
                PopulateCombo(extractionFilter, Prepend(AllExtractions, extractions));
            }
            finally { populating = false; }
            RebuildBreadcrumbs();
            ApplyFilters();
            status.Text = "All Files: loaded " + totalCount.ToString("N0", CultureInfo.InvariantCulture) + " entries from " + Path.GetFileName(path)
                + " in " + milliseconds.ToString(CultureInfo.InvariantCulture) + " ms; unknown " + unknownCount.ToString("N0", CultureInfo.InvariantCulture)
                + ", wrapper-only " + wrapperOnlyCount.ToString("N0", CultureInfo.InvariantCulture)
                + ", refused " + refusedCount.ToString("N0", CultureInfo.InvariantCulture) + ".";
        }

        static IEnumerable<string> Prepend(string first, IEnumerable<string> rest)
        {
            yield return first;
            foreach (string item in rest) yield return item;
        }

        void ApplyFilters()
        {
            if (inventory == null) return;
            string scopeId = scope == null ? null : scope.ResourceId;
            string query = (searchBox.Text ?? "").Trim();
            string category = CategoryFilterValue;
            string format = FormatFilterValue;
            string extension = ExtensionFilterValue;
            string container = ContainerFilterValue;
            string statusValue = StatusFilterValue;
            string extraction = ExtractionFilterValue;
            bool onlyUnknown = unknownsOnly.Checked;
            List<int> next = new List<int>();
            for (int index = 0; index < inventory.Entries.Count; index++)
            {
                DqixInventoryRow row = inventory.Entries[index];
                if (scopeId != null && !String.Equals(row.ParentResourceId, scopeId, StringComparison.Ordinal)) continue;
                if (onlyUnknown && !row.IsUnknown) continue;
                if (category.Length > 0 && !String.Equals(row.ResourceCategory, category, StringComparison.OrdinalIgnoreCase)) continue;
                if (format.Length > 0 && !String.Equals(row.DetectedFormat, format, StringComparison.OrdinalIgnoreCase)) continue;
                if (extension.Length > 0)
                {
                    string rowExtension = row.Extension;
                    if (rowExtension.Length == 0) rowExtension = NoExtension;
                    if (!String.Equals(rowExtension, extension, StringComparison.OrdinalIgnoreCase)) continue;
                }
                if (container.Length > 0 && !String.Equals(row.SourceContainer, container, StringComparison.OrdinalIgnoreCase)) continue;
                if (statusValue.Length > 0 && !String.Equals(row.IdentificationStatus, statusValue, StringComparison.OrdinalIgnoreCase)) continue;
                if (extraction.Length > 0 && !String.Equals(row.ExtractionAvailability, extraction, StringComparison.OrdinalIgnoreCase)) continue;
                if (query.Length > 0)
                {
                    bool hit = Contains(row.OriginalPath, query) || Contains(row.SourceContainer, query) || Contains(row.OriginalFilename, query);
                    // The container path includes every parent OriginalPath; SourceContainer already
                    // carries the parent path, and OriginalPath carries the full member path.
                    if (!hit) continue;
                }
                next.Add(index);
            }
            view.Clear();
            view.AddRange(next);
            pageIndex = 0;
            RenderPage();
            RaiseSummaryChanged();
        }

        void RaiseSummaryChanged()
        {
            Action handler = SummaryChanged;
            if (handler != null) handler();
        }

        static bool Contains(string text, string query)
        {
            return !String.IsNullOrEmpty(text) && text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        void RenderPage()
        {
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                if (inventory != null && view.Count > 0)
                {
                    int start = DqixCatalogPaging.Start(pageIndex, view.Count, PageSize);
                    int length = DqixCatalogPaging.Length(pageIndex, view.Count, PageSize);
                    for (int offset = 0; offset < length; offset++)
                        list.Items.Add(inventory.Entries[view[start + offset]]);
                }
            }
            finally { list.EndUpdate(); }
            currentRow = null;
            details.Text = view.Count == 0 && inventory != null ? "No entry matches the current scope and filters." : "";
            hexBox.Text = "";
            hexLabel.Text = "Hex bytes";
            UpdateNavigationState();
            UpdateStatusLine();
        }

        void UpdateNavigationState()
        {
            int pages = PageCount;
            pageFirst.Enabled = view.Count > 0 && pageIndex > 0;
            pagePrevious.Enabled = view.Count > 0 && pageIndex > 0;
            pageNext.Enabled = view.Count > 0 && pageIndex + 1 < pages;
            pageLast.Enabled = view.Count > 0 && pageIndex + 1 < pages;
            pageLabel.Text = view.Count == 0 ? "no rows" : DqixCatalogPaging.Describe(pageIndex, view.Count, PageSize);
            bool hasRow = currentRow != null;
            openChildren.Enabled = hasRow && currentRow.ChildCount > 0;
            openViewer.Enabled = hasRow;
            extractSelected.Enabled = hasRow || list.SelectedItems.Count > 0;
            pageLabel.AccessibleName = "Page " + (pageIndex + 1).ToString(CultureInfo.InvariantCulture) + " of " + pages.ToString(CultureInfo.InvariantCulture);
        }

        void UpdateStatusLine()
        {
            if (inventory == null) return;
            string text = "All Files: " + view.Count.ToString("N0", CultureInfo.InvariantCulture) + " of "
                + totalCount.ToString("N0", CultureInfo.InvariantCulture) + " entries";
            if (scope != null) text += " under " + scope.OriginalFilename + " (" + scope.ResourceId + ")";
            text += " | page " + pageLabel.Text
                + " | unknown " + unknownCount.ToString("N0", CultureInfo.InvariantCulture)
                + " | refused " + refusedCount.ToString("N0", CultureInfo.InvariantCulture);
            status.Text = text;
        }

        void RebuildBreadcrumbs()
        {
            breadcrumbs.SuspendLayout();
            try
            {
                while (breadcrumbs.Controls.Count > 0) breadcrumbs.Controls[0].Dispose();
                AddBreadcrumb("All entries", null, scope == null);
                if (scope != null && inventory != null)
                {
                    List<DqixInventoryRow> chain = new List<DqixInventoryRow>();
                    DqixInventoryRow cursor = scope;
                    HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
                    while (cursor != null && seen.Add(cursor.ResourceId))
                    {
                        chain.Insert(0, cursor);
                        cursor = inventory.Find(cursor.ParentResourceId);
                    }
                    foreach (DqixInventoryRow node in chain)
                    {
                        breadcrumbs.Controls.Add(new Label { Text = ">", AutoSize = true, Margin = new Padding(2, 8, 2, 0) });
                        AddBreadcrumb(node.OriginalFilename + " [" + node.ResourceId + "]", node, Object.ReferenceEquals(node, scope));
                    }
                }
                if (scope != null)
                {
                    breadcrumbs.Controls.Add(new Label { Text = "|", AutoSize = true, Margin = new Padding(4, 8, 2, 0) });
                    Button up = new Button { Name = "AllFilesUp", Text = "Parent folder", AutoSize = true };
                    DqixInventoryRow parent = inventory.Find(scope.ParentResourceId);
                    up.Enabled = parent != null;
                    up.Click += delegate { if (parent != null) DrillInto(parent); };
                    breadcrumbs.Controls.Add(up);
                }
            }
            finally { breadcrumbs.ResumeLayout(); }
        }

        void AddBreadcrumb(string text, DqixInventoryRow node, bool current)
        {
            Button button = new Button { Text = text, AutoSize = true, Name = node == null ? "AllFilesCrumbAll" : "AllFilesCrumb_" + node.ResourceId.Replace('!', '_').Replace(':', '_') };
            button.Enabled = !current;
            if (node == null) button.Click += delegate { ShowAllEntries(); };
            else button.Click += delegate { DrillInto(node); };
            breadcrumbs.Controls.Add(button);
        }

        public void ShowAllEntries()
        {
            if (inventory == null) return;
            scope = null;
            RebuildBreadcrumbs();
            ApplyFilters();
        }

        public bool DrillInto(DqixInventoryRow row)
        {
            if (inventory == null || row == null) return false;
            if (row.ChildCount <= 0)
            {
                status.Text = "All Files: " + row.OriginalFilename + " is not a container (ChildCount 0); its raw bytes and hex are available.";
                return false;
            }
            scope = row;
            RebuildBreadcrumbs();
            ApplyFilters();
            status.Text = "All Files: " + row.ChildCount.ToString("N0", CultureInfo.InvariantCulture)
                + " child entries under " + row.OriginalPath + "; " + view.Count.ToString("N0", CultureInfo.InvariantCulture) + " visible with current filters.";
            return true;
        }

        void HandleSelectionChanged()
        {
            DqixInventoryRow row = list.SelectedItem as DqixInventoryRow;
            if (row == null && list.SelectedItems.Count > 0) row = list.SelectedItems[0] as DqixInventoryRow;
            if (row == null) return;
            SelectRow(row);
        }

        void SelectRow(DqixInventoryRow row)
        {
            if (row == null) return;
            currentRow = row;
            RenderDetails(row);
            offsetBox.Text = "0";
            lengthBox.Text = "256";
            ShowBytes(row, 0, 256);
            UpdateNavigationState();
            UpdateStatusLine();
            status.Text = "All Files: selected " + row.ResourceId + " | " + row.DetectedFormat + " | " + row.ResourceCategory
                + " | " + row.IdentificationStatus + "/" + row.DetectionConfidence
                + (row.IsRefused ? " | REFUSED: " + row.ParseMessage : "");
        }

        void RenderDetails(DqixInventoryRow row)
        {
            StringBuilder text = new StringBuilder();
            string markers = row.Markers;
            text.AppendLine("Selection: " + (markers.Length == 0 ? "[known]" : markers) + " | " + row.ExtractionAvailability);
            if (row.IsRefused) text.AppendLine("REFUSED: " + row.ParseMessage);
            if (row.IsWrapperOnly) text.AppendLine("WRAPPER-ONLY: decoded to unknown payload; bytes remain available.");
            Field(text, "OriginalFilename", row.OriginalFilename);
            Field(text, "ResourceId", row.ResourceId);
            Field(text, "SourceContainer", row.SourceContainer);
            Field(text, "OriginalPath", row.OriginalPath);
            Field(text, "Offset", row.Offset.ToString(CultureInfo.InvariantCulture));
            Field(text, "CompressedSize", row.CompressedSize.ToString(CultureInfo.InvariantCulture));
            Field(text, "DecompressedSize", row.DecompressedSize.ToString(CultureInfo.InvariantCulture));
            Field(text, "DetectedFormat", row.DetectedFormat);
            Field(text, "DetectionConfidence", row.DetectionConfidence);
            Field(text, "ResourceCategory", row.ResourceCategory);
            Field(text, "ParentResourceId", row.ParentResourceId);
            Field(text, "ChildCount", row.ChildCount.ToString(CultureInfo.InvariantCulture));
            Field(text, "ExtractionAvailability", row.ExtractionAvailability);
            Field(text, "ParsingStatus", row.ParsingStatus);
            Field(text, "IdentificationStatus", row.IdentificationStatus);
            Field(text, "WorkspacePath", row.WorkspacePath);
            Field(text, "Size", row.Size.ToString(CultureInfo.InvariantCulture));
            Field(text, "SHA256", row.SHA256);
            Field(text, "Signature", row.Signature);
            Field(text, "ParseMessage", row.ParseMessage);
            Field(text, "DuplicateOf", row.DuplicateOf);
            Field(text, "Depth", row.Depth.ToString(CultureInfo.InvariantCulture));
            Field(text, "Layer", row.Layer);
            Field(text, "Note", row.Note);
            text.AppendLine("Extension: " + (row.Extension.Length == 0 ? NoExtension : row.Extension));
            text.AppendLine("Open panel: " + (String.IsNullOrEmpty(lastOpenMessage) ? "(not requested yet)" : lastOpenMessage));
            details.Text = text.ToString();
        }

        static void Field(StringBuilder text, string name, string value)
        {
            text.Append(name).Append(": ").AppendLine(value ?? "");
        }

        public void GoToPage(int page)
        {
            if (inventory == null) return;
            pageIndex = DqixCatalogPaging.Clamp(page, view.Count, PageSize);
            RenderPage();
        }

        public DqixInventoryRow[] CurrentPageRows()
        {
            List<DqixInventoryRow> rows = new List<DqixInventoryRow>();
            foreach (object item in list.Items) { DqixInventoryRow row = item as DqixInventoryRow; if (row != null) rows.Add(row); }
            return rows.ToArray();
        }

        public bool SelectRowById(string resourceId)
        {
            if (inventory == null || String.IsNullOrEmpty(resourceId)) return false;
            int at = -1;
            for (int i = 0; i < view.Count; i++)
                if (String.Equals(inventory.Entries[view[i]].ResourceId, resourceId, StringComparison.Ordinal)) { at = i; break; }
            if (at < 0) return false;
            int wantedPage = at / PageSize;
            if (wantedPage != pageIndex) { pageIndex = wantedPage; RenderPage(); }
            DqixInventoryRow row = inventory.Entries[view[at]];
            int rowIndex = at % PageSize;
            if (rowIndex >= 0 && rowIndex < list.Items.Count) list.SelectedIndex = rowIndex;
            SelectRow(row);
            return true;
        }

        public bool RevealRow(string resourceId)
        {
            if (inventory == null || inventory.Find(resourceId) == null) return false;
            if (!SelectRowById(resourceId))
            {
                scope = null;
                ResetFilters();
                if (!SelectRowById(resourceId))
                {
                    status.Text = "All Files: entry not found in the filtered view: " + resourceId;
                    return false;
                }
            }
            return true;
        }

        public List<DqixInventoryRow> SelectedRows()
        {
            List<DqixInventoryRow> rows = new List<DqixInventoryRow>();
            foreach (object item in list.SelectedItems)
            {
                DqixInventoryRow row = item as DqixInventoryRow;
                if (row != null) rows.Add(row);
            }
            if (rows.Count == 0 && currentRow != null && !list.Items.Contains(currentRow)) rows.Add(currentRow);
            return rows;
        }

        static bool TryParseOffset(string text, out long value)
        {
            string trimmed = (text ?? "").Trim();
            if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return Int64.TryParse(trimmed.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
            return Int64.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        public void ShowBytes(DqixInventoryRow row, long offset, int length)
        {
            if (row == null) { hexBox.Text = ""; hexLabel.Text = "Hex bytes"; return; }
            try
            {
                byte[] bytes = DqixUniversalResourceAccess.ReadRowRange(row, inventory, workspace, romPath, offset, length);
                if (bytes.Length == 0)
                {
                    hexBox.Text = "(no bytes at the requested offset)";
                    hexLabel.Text = "Bytes at 0x" + offset.ToString("X8", CultureInfo.InvariantCulture) + ": empty (resource size 0x" + row.Size.ToString("X8", CultureInfo.InvariantCulture) + ")";
                    return;
                }
                hexBox.Text = DqixAllFiles.RenderHexSlice(bytes, offset);
                hexLabel.Text = "Bytes 0x" + offset.ToString("X8", CultureInfo.InvariantCulture) + "-0x"
                    + (offset + bytes.Length - 1).ToString("X8", CultureInfo.InvariantCulture) + " ("
                    + bytes.Length.ToString(CultureInfo.InvariantCulture) + " bytes) of 0x"
                    + row.Size.ToString("X8", CultureInfo.InvariantCulture);
            }
            catch (Exception error)
            {
                hexBox.Text = "Hex unavailable: " + error.Message;
                hexLabel.Text = "No bytes read";
                status.Text = "All Files: hex unavailable for " + row.ResourceId + ": " + error.Message;
            }
        }

        public void ShowSelectedRange()
        {
            DqixInventoryRow row = currentRow;
            if (row == null) { status.Text = "All Files: select a row before showing bytes."; return; }
            long offset;
            if (!TryParseOffset(offsetBox.Text, out offset) || offset < 0)
            {
                status.Text = "All Files: offset must be a non-negative decimal or 0x-hex integer.";
                return;
            }
            int length;
            if (!Int32.TryParse((lengthBox.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out length) || length <= 0)
            {
                status.Text = "All Files: length must be a positive integer.";
                return;
            }
            if (length > MaxHexBytes) status.Text = "All Files: length limited to " + MaxHexBytes.ToString(CultureInfo.InvariantCulture) + " bytes per read.";
            ShowBytes(row, offset, length);
            if (hexBox.Text.StartsWith("Hex unavailable", StringComparison.Ordinal)) return;
            status.Text = "All Files: " + row.ResourceId + " | " + hexLabel.Text;
        }

        public string OpenSelected()
        {
            return OpenRow(currentRow);
        }

        public string OpenRow(DqixInventoryRow row)
        {
            if (row == null)
            {
                status.Text = "All Files: select a row first.";
                return "Select a row first.";
            }
            string message;
            if (OpenHandler != null)
            {
                try { message = OpenHandler(row); }
                catch (Exception error) { message = "Open failed: " + error.Message; }
            }
            else
            {
                string family = String.IsNullOrEmpty(row.ResourceCategory) ? DqixResourceCatalog.FamilyOf(row.OriginalFilename) : row.ResourceCategory;
                message = "No panel for this format yet (" + family + "): " + row.OriginalFilename;
            }
            if (String.IsNullOrEmpty(message)) message = "Opened " + row.OriginalFilename;
            lastOpenMessage = message;
            status.Text = "All Files: " + message;
            RenderDetails(row);
            return message;
        }

        public string MaterializeRow(DqixInventoryRow row, string directory)
        {
            if (row == null) throw new ArgumentNullException("row");
            return DqixUniversalResourceAccess.MaterializeRow(row, inventory, workspace, romPath, directory);
        }

        public DqixExtractionResult ExtractSelected(string destinationFolder)
        {
            List<DqixInventoryRow> rows = SelectedRows();
            if (rows.Count == 0)
            {
                status.Text = "All Files: select one or more rows before extracting.";
                return new DqixExtractionResult { Destination = destinationFolder ?? "", Failures = { "No rows were selected." } };
            }
            if (rows.Count == 1) return ExtractSingle(rows[0], destinationFolder);
            return ExtractBatch(rows, destinationFolder);
        }

        public DqixExtractionResult ExtractSingle(DqixInventoryRow row, string destinationFolder)
        {
            try { lastExtraction = DqixUniversalResourceAccess.ExtractSingle(row, inventory, workspace, romPath, destinationFolder); }
            catch (Exception error) { lastExtraction = new DqixExtractionResult { Destination = destinationFolder ?? "", Failures = { error.Message } }; }
            status.Text = "All Files: " + lastExtraction.Summary;
            return lastExtraction;
        }

        public DqixExtractionResult ExtractBatch(IEnumerable<DqixInventoryRow> rows, string destinationFolder)
        {
            return ExtractBatch(rows, destinationFolder, MaxBatchFiles);
        }

        public DqixExtractionResult ExtractBatch(IEnumerable<DqixInventoryRow> rows, string destinationFolder, int maxFiles)
        {
            try { lastExtraction = DqixUniversalResourceAccess.ExtractBatch(rows, inventory, workspace, romPath, destinationFolder, maxFiles); }
            catch (Exception error) { lastExtraction = new DqixExtractionResult { Destination = destinationFolder ?? "", Failures = { error.Message } }; }
            status.Text = "All Files: " + lastExtraction.Summary;
            return lastExtraction;
        }

        void PromptExtractSelected()
        {
            List<DqixInventoryRow> rows = SelectedRows();
            if (rows.Count == 0) { status.Text = "All Files: select one or more rows before extracting."; return; }
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = rows.Count == 1 ? "Choose a folder for the extracted file" : "Choose a folder for the batch (no existing file is overwritten)";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (rows.Count == 1) ExtractSingle(rows[0], dialog.SelectedPath);
                else ExtractBatch(rows, dialog.SelectedPath);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) loadDone.Dispose();
            base.Dispose(disposing);
        }
    }
}
