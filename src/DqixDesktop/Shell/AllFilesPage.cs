using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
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
        /// <summary>Verified in-game monster name(s) for this resource, or empty when none exists.</summary>
        public string SemanticFriendlyName { get; set; }
        /// <summary>Monster entities linked to this resource as "Name [monster:0001]", for the details pane.</summary>
        public string SemanticEntitySummary { get; set; }
        /// <summary>Display mode chosen on the All Files page; Technical keeps the plain technical row text.</summary>
        public DqixSemanticNameMode SemanticNameMode { get; set; }

        public DqixInventoryRow()
        {
            SemanticFriendlyName = "";
            SemanticEntitySummary = "";
            SemanticNameMode = DqixSemanticNameMode.Both;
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
            string technical = marks + " " + (String.IsNullOrEmpty(OriginalFilename) ? "(unnamed)" : OriginalFilename)
                + "  | " + DetectedFormat + " | " + ResourceCategory + " | " + IdentificationStatus + "/" + DetectionConfidence
                + " | " + ExtractionAvailability + " | " + OriginalPath + children;
            // Only a verified in-game name is shown. Without one the technical row text is kept as is.
            string friendly = SemanticFriendlyName ?? "";
            if (friendly.Length == 0 || SemanticNameMode == DqixSemanticNameMode.Technical) return technical;
            if (SemanticNameMode == DqixSemanticNameMode.InGame) return friendly;
            return friendly + " \u2014 " + technical;
        }
    }

    /// <summary>The viewer an All Files row routes to, or a short reason when no viewer exists.</summary>
    public sealed class DqixAllFilesRouteResult
    {
        public string Viewer { get; set; }
        public string Reason { get; set; }
        public bool HasViewer { get { return !String.IsNullOrEmpty(Viewer); } }
        /// <summary>True when the destination is the generic inspector rather than a specialized viewer.</summary>
        public bool IsGenericInspector { get { return String.Equals(Viewer, DqixAllFilesRoute.GenericInspectorViewer, StringComparison.Ordinal); } }
    }

    /// <summary>
    /// One pure classifier for every inventory kind. It never opens a panel and never reads bytes:
    /// All Files stays a list, search, filter and router. A row with no matching viewer gets a short
    /// reason instead of a wrong panel.
    /// </summary>
    public static class DqixAllFilesRoute
    {
        public const string GenericInspectorViewer = "Generic inspector";
        public const string UnknownEntryGenericReason = "Unknown entry: no specialized viewer can be chosen for it; generic inspector shows metadata, bounded hex and raw export.";
        public const string TdataSectionReason = "No viewer for treasure-map tdata CountOffset section (.bin member of tdata_*.pac) yet; the 17 sections are mixed tables, not one confirmed viewer format.";
        static DqixAllFilesRouteResult Viewer(string viewer) { return new DqixAllFilesRouteResult { Viewer = viewer, Reason = "" }; }
        static DqixAllFilesRouteResult GenericInspector(string reason)
        {
            return new DqixAllFilesRouteResult { Viewer = GenericInspectorViewer, Reason = reason ?? "No specialized viewer; generic inspector shows metadata, bounded hex and raw export." };
        }
        static DqixAllFilesRouteResult None(string reason) { return new DqixAllFilesRouteResult { Viewer = "", Reason = reason ?? "No viewer for this entry." }; }
        static bool IsGapRow(DqixInventoryRow row)
        {
            if (row == null) return false;
            string category = (row.ResourceCategory ?? "").Trim();
            string layer = (row.Layer ?? "").Trim();
            return String.Equals(category, "unreferenced", StringComparison.OrdinalIgnoreCase)
                || String.Equals(layer, "gap", StringComparison.OrdinalIgnoreCase);
        }
        static string Short(string value)
        {
            if (String.IsNullOrEmpty(value)) return "";
            value = value.Replace('\r', ' ').Replace('\n', ' ').Trim();
            return value.Length <= 120 ? value : value.Substring(0, 117) + "...";
        }

        // The four prepared fi/fd font bank files under pack_lv5 are read by the existing
        // Game fonts panel. The inventory leaves them as unknown .bin rows, so the leaf name and
        // folder must both match; no other .bin row goes to that panel.
        public static string GameFontBank(DqixInventoryRow row)
        {
            if (row == null) return "";
            string fileName = (row.OriginalFilename ?? "").Replace('\\', '/');
            int slash = fileName.LastIndexOf('/');
            if (slash >= 0) fileName = fileName.Substring(slash + 1);
            fileName = fileName.ToLowerInvariant();
            string bank = fileName == "fi_s7.bin" || fileName == "fd_s7.bin" ? "s7"
                : fileName == "fi_me.bin" || fileName == "fd_me.bin" ? "me" : "";
            if (bank.Length == 0) return "";
            string path = (row.OriginalPath ?? "").Replace('\\', '/').ToLowerInvariant();
            return path.IndexOf("pack_lv5/", StringComparison.Ordinal) >= 0 ? bank : "";
        }

        // The five tdata_*.pac CountOffset containers hold 17 unnamed sections each. The references
        // describe sections 4, 11, 13 and 16 as text-bearing and section 16 as boss rows, but no
        // reference names one viewer format for all 17 mixed sections, so those 85 .bin rows get
        // this named refusal instead of the generic unknown-entry message.
        static bool IsTdataCountOffsetSection(DqixInventoryRow row)
        {
            if (row == null) return false;
            string path = (row.OriginalPath ?? "").Replace('\\', '/').ToLowerInvariant();
            string name = (row.OriginalFilename ?? "").Replace('\\', '/').ToLowerInvariant();
            if (!name.EndsWith(".bin", StringComparison.Ordinal)) return false;
            int start = path.IndexOf("data/data/tmap/tdata.gp2!tdata_", StringComparison.Ordinal);
            if (start < 0) return false;
            int pac = path.IndexOf(".pac!", start, StringComparison.Ordinal);
            if (pac < 0) return false;
            string member = path.Substring(pac + 5);
            if (member.Length != 8 || !member.EndsWith(".bin", StringComparison.Ordinal)) return false;
            for (int i = 0; i < 4; i++)
                if (member[i] < '0' || member[i] > '9') return false;
            return true;
        }

        public static DqixAllFilesRouteResult Route(DqixInventoryRow row)
        {
            return Route(row, null);
        }

        public static DqixAllFilesRouteResult Route(DqixInventoryRow row, string workspace)
        {
            if (row == null) return None("No row selected.");
            string category = (row.ResourceCategory ?? "").Trim().ToLowerInvariant();
            string format = (row.DetectedFormat ?? "").Trim().ToUpperInvariant();
            string extension = row.Extension;
            // Script rows route to the script panel on their member bytes. The inventory refused
            // BMMP/BMED only because it expected an LZ10 wrapper; the panel reads them at once.
            // The 13 p_50x.dat rows are raw 2,417-byte legacy-boss tables; the inventory's
            // "type byte is not LZ10" refusal is the old LZ10 probe, so DAT rows route to the
            // Script DAT panel before the generic refused-row check.
            if (category == "script")
            {
                if (format == "DAT" || extension == ".dat") return Viewer("Script DAT");
                return Viewer("Scripts");
            }
            // The three proved loose .bin layouts route to Loose BIN only on the exact paths the
            // reader claims. Every other unresolved .bin row, including the 250 event-localization
            // placeholders, stays on the unknown/refused path below.
            if (DqixLooseBinPreview.Claimed(row.OriginalPath)) return Viewer("Loose BIN");
            // Sound defines has one refused real row (sound_data.sadl) that still belongs in the
            // Sound defines panel so it shows the exact reader refusal.
            if (category == "sound-defines") return Viewer("Sound defines");
            // Screen layers are validated LI5 files, but the route is decided before the generic
            // refused-row check so a refused LI5 row still reaches the Screen layers panel.
            if (category == "screen-layer") return Viewer("Screen layers");
            // Independently verified empty placeholders get the generic inspector's informational
            // preview (structure and empty payload, no visual preview); merely unresolved rows stay
            // on their current refused path below.
            DqixCoverageClassification coverage = DqixCoverageClassificationRules.Classify(row, workspace);
            if (coverage.IsVerifiedEmptyPlaceholder) return GenericInspector(DqixCoverageClassificationRules.EmptyPlaceholderReason);
            if (row.IsRefused)
                return None("Refused entry" + (String.IsNullOrEmpty(row.ParseMessage) ? ": the parser refused it." : ": " + Short(row.ParseMessage)));
            if (!String.IsNullOrEmpty(GameFontBank(row))) return Viewer("Game fonts");
            // Non-gap rows without a specialized viewer open the generic inspector instead of a dead end.
            // The 7,463 unreferenced gap rows keep their named no-panel reason below.
            if (category == "code" || category == "minimap-manifest" || category == "rom-region")
                return GenericInspector("No viewer for " + category + " entries yet.");
            if (row.IsUnknown)
            {
                if (extension == ".bats") return Viewer("Scripts");
                if (IsGapRow(row)) return None("Unknown entry: no viewer can be chosen for it.");
                if (IsTdataCountOffsetSection(row)) return GenericInspector(TdataSectionReason);
                return GenericInspector(UnknownEntryGenericReason);
            }

            switch (category)
            {
                case "model": return Viewer("Models");
                case "animation": return Viewer("Animations");
                case "audio":
                case "sequence": return Viewer("Audio");
                case "text": return Viewer("Text");
                case "minimap": return Viewer("Maps");
                case "map":
                case "collision": return Viewer("Maps");
                case "sprite": return Viewer("Sprites");
                case "texture":
                case "texture-member": return Viewer("Textures");
                case "movie": return Viewer("Movies");
                case "cell":
                case "cell-animation": return Viewer("Cell");
                case "font": return Viewer("Fonts");
                case "package":
                    if (format == "NARC" || format == "PAC" || format == "COUNTOFFSET" || format == "GPC1") return Viewer("Packages");
                    if ((extension == ".gp2" || extension == ".gpc") && (row.OriginalPath ?? "").IndexOf('!') < 0) return Viewer("Packages");
                    if (extension == ".gp2" || extension == ".gpc") return None("No viewer for nested package " + extension + " yet; the Packages panel lists top-level .gp2 and .gpc files.");
                    return None("No viewer for package format " + (String.IsNullOrEmpty(format) ? "unknown" : format) + " yet.");
                case "data-table": return Viewer("Data tables");
                case "event-script": return Viewer("Event scripts");
                case "battle-action": return Viewer("Battle actions");
                case "effect-table": return Viewer("Effect tables");
                case "code":
                case "minimap-manifest":
                case "rom-region":
                    return GenericInspector("No viewer for " + category + " entries yet.");
                case "unreferenced":
                    return None("Unknown entry: no viewer can be chosen for it.");
                case "unknown":
                    if (extension == ".bats") return Viewer("Scripts");
                    return GenericInspector(UnknownEntryGenericReason);
            }

            switch (format)
            {
                case "BMD0": return Viewer("Models");
                case "BCA0":
                case "BMA0":
                case "BTA0":
                case "BTP0": return Viewer("Animations");
                case "BTX0":
                case "BNCG":
                case "BNCL":
                case "BNSC":
                case "BCFG":
                case "NCGR":
                case "NCLR": return Viewer("Textures");
                case "SPR": return Viewer("Sprites");
                case "OBG": return Viewer("Maps");
                case "BMBL":
                case "COL2": return Viewer("Maps");
                case "MODS": return Viewer("Movies");
                case "NARC":
                case "PAC":
                case "GPC1":
                case "COUNTOFFSET": return Viewer("Packages");
                case "MES": return Viewer("Fonts");
                case "SDAT":
                case "SSEQ":
                case "SWAV":
                case "SWAR":
                case "STRM":
                case "SSAR":
                case "SBNK": return Viewer("Audio");
            }
            return None("No viewer for " + (String.IsNullOrEmpty(format) ? "unknown" : format) + " (" + (String.IsNullOrEmpty(category) ? "unknown" : category) + ") yet.");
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
            return Load(path, CancellationToken.None, null);
        }

        /// <summary>Reads the inventory on the calling worker; reports entries read and stops when the token is cancelled.</summary>
        public static DqixUniversalInventory Load(string path, CancellationToken token, Action<int> progress)
        {
            if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("An inventory JSON path is required.", "path");
            string full = Path.GetFullPath(path);
            if (!File.Exists(full)) throw new FileNotFoundException("Universal inventory JSON not found: " + full, full);
            token.ThrowIfCancellationRequested();
            using (FileStream stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan))
            using (StreamReader reader = new StreamReader(stream, new UTF8Encoding(false, true), true, 65536))
            {
                DqixUniversalInventory inventory = Read(new CharReader(reader), token, progress);
                inventory.ById.Clear();
                int index = 0;
                foreach (DqixInventoryRow row in inventory.Entries)
                {
                    if ((index++ & 1023) == 0) token.ThrowIfCancellationRequested();
                    if (String.IsNullOrEmpty(row.ResourceId)) throw new InvalidDataException("Inventory row has no ResourceId.");
                    if (inventory.ById.ContainsKey(row.ResourceId))
                        throw new InvalidDataException("Inventory contains a duplicate ResourceId: " + row.ResourceId);
                    inventory.ById.Add(row.ResourceId, row);
                }
                if (progress != null) progress(inventory.Entries.Count);
                return inventory;
            }
        }

        static DqixUniversalInventory Read(CharReader reader, CancellationToken token, Action<int> progress)
        {
            DqixUniversalInventory inventory = new DqixUniversalInventory();
            bool sawSchema = false;
            reader.SkipWhitespace();
            reader.Expect('{');
            reader.SkipWhitespace();
            if (reader.Peek() == '}') { reader.Read(); throw new InvalidDataException("Inventory JSON lacks SchemaVersion."); }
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
                            int count = inventory.Entries.Count;
                            if ((count & 511) == 0)
                            {
                                token.ThrowIfCancellationRequested();
                                if (progress != null) progress(count);
                            }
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
                else if (key == "RomSHA256") inventory.RomSHA256 = reader.ReadPrimitiveText();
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
            if (!sawSchema) throw new InvalidDataException("Inventory JSON lacks SchemaVersion.");
            if (inventory.SchemaVersion != 1) throw new InvalidDataException("Unsupported universal inventory schema version " + inventory.SchemaVersion.ToString(CultureInfo.InvariantCulture) + "; expected 1.");
            if (!String.Equals(inventory.Kind, "dqix-universal-resource-inventory", StringComparison.Ordinal))
                throw new InvalidDataException("The JSON is not a universal resource inventory (Kind: " + (inventory.Kind ?? "") + ").");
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
            return LoadOnWorker(path, CancellationToken.None, null);
        }

        public static DqixInventoryLoadOutcome LoadOnWorker(string path, CancellationToken token, Action<int> progress)
        {
            DqixInventoryLoadOutcome outcome = new DqixInventoryLoadOutcome();
            outcome.Path = path;
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            try { outcome.Inventory = Load(path, token, progress); }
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
        public int Total;
        public bool Cancelled;
        public readonly List<string> Manifest = new List<string>();
        public readonly List<string> Failures = new List<string>();

        public string Summary
        {
            get
            {
                string text = "Extraction: wrote " + Written.ToString(CultureInfo.InvariantCulture) + " file(s) to " + Destination;
                if (Cancelled)
                    text += "; cancelled after " + Written.ToString(CultureInfo.InvariantCulture) + " of " + Total.ToString(CultureInfo.InvariantCulture) + " file(s)";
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
    /// The All Files byte path: one shared DqixResourceSession over DqixResourceAccess, plus the
    /// destination naming and manifest rules the page needs. This class holds no container reader
    /// and never reads resource bytes from the prepared workspace.
    /// </summary>
    public static class DqixAllFilesStore
    {
        public const int MaxHexBytes = DqixResourceAccess.MaxRangeBytes;
        public const int MaxBatchFiles = 500;
        public const string InventoryDirectoryName = "UNIVERSAL_INVENTORY";
        public const string InventoryFileName = "universal-inventory.json";

        public static string DefaultInventoryPath(string workspace)
        {
            if (String.IsNullOrWhiteSpace(workspace)) return "";
            return Path.Combine(Path.GetFullPath(workspace), InventoryDirectoryName, InventoryFileName);
        }

        public static string ResolveInventoryPath(string explicitPath, string workspace)
        {
            if (!String.IsNullOrWhiteSpace(explicitPath)) return Path.GetFullPath(explicitPath);
            return DefaultInventoryPath(workspace);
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

        static string HashFile(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
            {
                byte[] hash = sha.ComputeHash(input);
                return DqixResourceAccess.Hex(hash);
            }
        }

        static long ValidateRowSize(DqixResourceSession session, DqixInventoryRow row)
        {
            long actual = session.Size(row.ResourceId);
            if (actual != row.Size)
                throw new InvalidDataException("Resource size " + actual.ToString(CultureInfo.InvariantCulture)
                    + " differs from the inventory Size " + row.Size.ToString(CultureInfo.InvariantCulture) + " for " + row.ResourceId + ".");
            return actual;
        }

        static string ExtractOne(DqixResourceSession session, DqixInventoryRow row, string workspace, string destinationFile, string stageFolder)
        {
            if (session == null) throw new ArgumentNullException("session");
            if (row == null) throw new ArgumentNullException("row");
            ValidateRowSize(session, row);
            string hash = String.IsNullOrEmpty(stageFolder)
                ? session.Extract(row.ResourceId, destinationFile, workspace)
                : session.ExtractStaged(row.ResourceId, destinationFile, workspace, stageFolder);
            string saved = HashFile(destinationFile);
            if (!String.Equals(hash, saved, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(destinationFile); } catch (IOException) { }
                throw new InvalidDataException("Saved file SHA-256 differs from the extracted bytes for " + row.ResourceId + ".");
            }
            if (!String.IsNullOrEmpty(row.SHA256) && !String.Equals(saved, row.SHA256, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(destinationFile); } catch (IOException) { }
                throw new InvalidDataException("Extracted SHA-256 differs from the inventory for " + row.ResourceId + ".");
            }
            return saved;
        }

        /// <summary>Extract one row directly to one verified destination file; every destination rule stays in force.</summary>
        public static string ExtractRowToFile(DqixResourceSession session, DqixInventoryRow row, string workspace, string destinationFile)
        {
            if (row == null) throw new ArgumentNullException("row");
            if (String.IsNullOrWhiteSpace(destinationFile)) throw new ArgumentException("A destination file is required.", "destinationFile");
            return ExtractOne(session, row, workspace, destinationFile, null);
        }

        /// <summary>Extract one row into a chosen folder under its sanitized filename.</summary>
        public static DqixExtractionResult ExtractSingle(DqixResourceSession session, DqixInventoryRow row, string workspace, string destinationFolder)
        {
            if (row == null) throw new ArgumentNullException("row");
            DqixExtractionResult result = new DqixExtractionResult();
            if (String.IsNullOrWhiteSpace(destinationFolder)) throw new ArgumentException("A destination folder is required.", "destinationFolder");
            string destination = Path.GetFullPath(destinationFolder);
            DqixExportRules.RequireLocal(destination, "destination folder");
            result.Destination = destination;
            try
            {
                if (File.Exists(destination)) throw new IOException("The destination is a file, not a folder: " + destination);
                string target = Path.Combine(destination, SafeFileName(row));
                string hash = ExtractOne(session, row, workspace, target, null);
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
        /// and reporting every refused or failed row. The session refuses a destination inside the workspace.
        /// </summary>
        public static DqixExtractionResult ExtractBatch(DqixResourceSession session, IEnumerable<DqixInventoryRow> rows, string workspace, string destinationFolder, int maxFiles)
        {
            return ExtractBatch(session, rows, workspace, destinationFolder, maxFiles, CancellationToken.None, null);
        }

        /// <summary>
        /// Same batch rules as the synchronous overload, with a cancellation check between rows and a
        /// per-row progress callback (processed rows, total rows). A cancelled batch keeps the files it
        /// already wrote and writes their manifest.
        /// </summary>
        public static DqixExtractionResult ExtractBatch(DqixResourceSession session, IEnumerable<DqixInventoryRow> rows, string workspace, string destinationFolder, int maxFiles, CancellationToken cancellationToken, Action<int, int> progress)
        {
            if (rows == null) throw new ArgumentNullException("rows");
            if (String.IsNullOrWhiteSpace(destinationFolder)) throw new ArgumentException("A destination folder is required.", "destinationFolder");
            int limit = maxFiles > 0 ? maxFiles : MaxBatchFiles;
            List<DqixInventoryRow> list = new List<DqixInventoryRow>();
            foreach (DqixInventoryRow row in rows)
            {
                if (row == null) throw new ArgumentException("Every batch row must be an inventory row.", "rows");
                list.Add(row);
            }
            if (list.Count == 0) throw new InvalidOperationException("Batch refused: no rows are selected.");
            if (list.Count > limit) throw new InvalidOperationException("Batch refused: " + list.Count + " rows exceeds the limit of " + limit + ".");
            string destination = Path.GetFullPath(destinationFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            DqixExportRules.RequireLocal(destination, "destination folder");
            if (File.Exists(destination)) throw new IOException("The destination is a file, not a folder: " + destination);
            string manifestPath = Path.Combine(destination, "extraction-manifest.txt");
            if (File.Exists(manifestPath)) throw new IOException("Batch refused: destination already holds extraction-manifest.txt.");
            DqixExtractionResult result = new DqixExtractionResult();
            result.Destination = destination;
            result.Total = list.Count;
            HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < list.Count; index++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    result.Cancelled = true;
                    break;
                }
                DqixInventoryRow row = list[index];
                string relative = SafeRelativePath(row);
                string target = Path.GetFullPath(Path.Combine(destination, relative));
                if (!IsInside(target, destination) || String.Equals(target, destination, StringComparison.OrdinalIgnoreCase))
                {
                    result.Failures.Add(row.ResourceId + ": target escapes the destination folder.");
                    ReportProgress(progress, index + 1, list.Count);
                    continue;
                }
                if (!used.Add(relative))
                {
                    result.Failures.Add(row.ResourceId + ": duplicate relative path " + relative + " in this batch.");
                    ReportProgress(progress, index + 1, list.Count);
                    continue;
                }
                if (File.Exists(target))
                {
                    result.Failures.Add(row.ResourceId + ": destination already exists for " + relative + ".");
                    ReportProgress(progress, index + 1, list.Count);
                    continue;
                }
                try
                {
                    string hash = ExtractOne(session, row, workspace, target, null);
                    result.Written++;
                    result.Manifest.Add(hash + "  " + relative.Replace('\\', '/') + "  " + new FileInfo(target).Length.ToString(CultureInfo.InvariantCulture) + "  " + row.ResourceId);
                }
                catch (Exception error)
                {
                    result.Failures.Add(row.ResourceId + ": " + error.Message);
                }
                ReportProgress(progress, index + 1, list.Count);
            }
            if (result.Manifest.Count > 0)
            {
                Directory.CreateDirectory(destination);
                string targetManifest = DqixExportRules.RequireNewFile(manifestPath, "manifest file name");
                using (StreamWriter writer = new StreamWriter(new FileStream(targetManifest, FileMode.CreateNew, FileAccess.Write, FileShare.None), new UTF8Encoding(false)))
                {
                    foreach (string line in result.Manifest) writer.WriteLine(line);
                }
            }
            return result;
        }

        static void ReportProgress(Action<int, int> progress, int processed, int total)
        {
            if (progress == null) return;
            try { progress(processed, total); }
            catch (Exception) { }
        }

        // The viewer prepares stage folders under the runtime workspace (<root>\Staging\members\<guid>),
        // which can be the parent of the prepared data workspace that holds the inventory. Find the
        // protected workspace root that owns this stage folder, so the exact folder is checked against
        // its own root and every other path inside a workspace stays refused.
        static string StageWorkspace(string directory)
        {
            string folder = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string members = Path.GetDirectoryName(folder);
            if (String.IsNullOrEmpty(members) || !String.Equals(Path.GetFileName(members), "members", StringComparison.OrdinalIgnoreCase)) return null;
            string staging = Path.GetDirectoryName(members);
            if (String.IsNullOrEmpty(staging) || !String.Equals(Path.GetFileName(staging), "Staging", StringComparison.OrdinalIgnoreCase)) return null;
            string root = Path.GetDirectoryName(staging);
            if (String.IsNullOrEmpty(root)) return null;
            string trimmed = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            foreach (string guard in DqixExportRules.ProtectedRoots())
                if (String.Equals(guard.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), trimmed, StringComparison.OrdinalIgnoreCase)) return root;
            return null;
        }

        /// <summary>Write one row outside the workspace for a viewer panel, through the shared session.</summary>
        public static string MaterializeRow(DqixResourceSession session, DqixInventoryRow row, string workspace, string directory)
        {
            if (row == null) throw new ArgumentNullException("row");
            if (String.IsNullOrWhiteSpace(directory)) throw new ArgumentException("A staging directory is required.", "directory");
            string fullDirectory = Path.GetFullPath(directory);
            string name = SafeFileName(row);
            string target = Path.Combine(fullDirectory, name);
            if (File.Exists(target) || Directory.Exists(target)) target = Path.Combine(fullDirectory, Guid.NewGuid().ToString("N") + "_" + name);
            // A stage folder lives inside the protected runtime workspace. The store sends that
            // destination through the dedicated stage rule; a folder inside the given workspace that is
            // not a stage folder is still refused by that rule, and a folder outside every workspace
            // keeps the export rule.
            string stageRoot = StageWorkspace(fullDirectory);
            bool insideWorkspace = !String.IsNullOrWhiteSpace(workspace)
                && IsInside(target, Path.GetFullPath(workspace).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            bool stage = stageRoot != null || insideWorkspace;
            ExtractOne(session, row, stageRoot ?? workspace, target, stage ? fullDirectory : null);
            return target;
        }
    }

    /// <summary>One row of the coverage ledger's classification columns (schema 3 or later).</summary>
    public sealed class DqixCoverageLedgerRow
    {
        public string ResourceIdentity = "resource";
        public string ResourceIdentification = "";
        public string ResourceUnderstanding = "";
        public string VisualPreview = "";
        public string ApplicableConvertedExport = "";
        public string CoverageExclusion = "";
        public string RangeOffset = "";
    }

    /// <summary>
    /// Read-only reader for the canonical coverage ledger. It reads the new classification columns
    /// when the ledger has them and reports schema 2 ledgers without scanning rows. No ledger file is
    /// ever written or modified.
    /// </summary>
    public sealed class DqixCoverageLedger
    {
        public string Path = "";
        public int SchemaVersion = 0;
        public bool HasClassificationColumns = false;
        public string Status = "missing";
        public string Message = "";
        readonly Dictionary<string, DqixCoverageLedgerRow> rows = new Dictionary<string, DqixCoverageLedgerRow>(StringComparer.Ordinal);

        public DqixCoverageLedgerRow Find(string resourceId)
        {
            if (String.IsNullOrEmpty(resourceId)) return null;
            DqixCoverageLedgerRow row;
            return rows.TryGetValue(resourceId, out row) ? row : null;
        }

        static string UnquoteHeader(string value)
        {
            if (value == null) return "";
            value = value.Trim();
            if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"') value = value.Substring(1, value.Length - 2).Replace("\"\"", "\"");
            return value;
        }

        static bool ReadCsvHeader(StreamReader reader, List<string> fields)
        {
            int c = reader.Read();
            if (c < 0) return false;
            StringBuilder field = new StringBuilder();
            bool quoted = false;
            bool any = false;
            while (c >= 0)
            {
                if (quoted)
                {
                    if (c == '"')
                    {
                        int next = reader.Peek();
                        if (next == '"') { field.Append('"'); reader.Read(); }
                        else quoted = false;
                    }
                    else field.Append((char)c);
                }
                else if (c == '"' && field.Length == 0)
                {
                    quoted = true;
                    any = true;
                }
                else if (c == ',')
                {
                    fields.Add(field.ToString());
                    field.Length = 0;
                    any = true;
                }
                else if (c == '\r' || c == '\n')
                {
                    if (c == '\r' && reader.Peek() == '\n') reader.Read();
                    break;
                }
                else field.Append((char)c);
                any = true;
                c = reader.Read();
            }
            if (any || field.Length > 0) fields.Add(field.ToString());
            return true;
        }

        // Reads one CSV record while keeping only the requested field indexes. Quoted commas and
        // doubled quotes are handled, so failure-reason text never shifts the classification columns.
        static bool ReadCsvSelected(StreamReader reader, int[] indexes, string[] values)
        {
            int first = reader.Read();
            if (first < 0) return false;
            int c = first;
            int fieldIndex = 0;
            int slot = 0;
            bool quoted = false;
            bool any = false;
            bool want = indexes.Length > 0 && indexes[0] == 0;
            StringBuilder field = new StringBuilder();
            while (true)
            {
                if (quoted)
                {
                    if (c == '"')
                    {
                        int next = reader.Peek();
                        if (next == '"') { if (want) field.Append('"'); reader.Read(); }
                        else quoted = false;
                    }
                    else if (want) field.Append((char)c);
                }
                else if (c == '"' && field.Length == 0 && !any)
                {
                    quoted = true;
                    any = true;
                }
                else if (c == ',')
                {
                    if (want) { values[slot] = field.ToString(); slot++; }
                    field.Length = 0;
                    fieldIndex++;
                    any = false;
                    want = slot < indexes.Length && indexes[slot] == fieldIndex;
                }
                else if (c == '\r' || c == '\n')
                {
                    if (c == '\r' && reader.Peek() == '\n') reader.Read();
                    if (want) values[slot] = field.ToString();
                    return true;
                }
                else
                {
                    if (want) field.Append((char)c);
                    any = true;
                }
                c = reader.Read();
                if (c < 0)
                {
                    if (want && slot < values.Length) values[slot] = field.ToString();
                    return true;
                }
            }
        }

        public static DqixCoverageLedger Load(string path)
        {
            DqixCoverageLedger ledger = new DqixCoverageLedger();
            if (String.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                ledger.Status = "missing";
                ledger.Message = String.IsNullOrWhiteSpace(path) ? "No coverage ledger path was found." : "Coverage ledger not found: " + path;
                return ledger;
            }
            ledger.Path = System.IO.Path.GetFullPath(path);
            try
            {
                using (FileStream stream = new FileStream(ledger.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, FileOptions.SequentialScan))
                using (StreamReader reader = new StreamReader(stream, Encoding.UTF8, true, 65536))
                {
                    List<string> header = new List<string>();
                    if (!ReadCsvHeader(reader, header) || header.Count == 0)
                        throw new InvalidDataException("Coverage ledger has no header row.");
                    Dictionary<string, int> columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                    for (int i = 0; i < header.Count; i++)
                    {
                        string name = UnquoteHeader(header[i]);
                        if (name.Length > 0 && !columns.ContainsKey(name)) columns.Add(name, i);
                    }
                    int schemaColumn, idColumn;
                    if (!columns.TryGetValue("schema_version", out schemaColumn) || !columns.TryGetValue("resource_id", out idColumn))
                        throw new InvalidDataException("Coverage ledger header lacks schema_version or resource_id.");
                    string[] required = new string[] { "resource_identity", "resource_identification", "resource_understanding", "visual_preview", "applicable_converted_export", "coverage_exclusion", "range_offset" };
                    int[] requiredIndexes = new int[required.Length];
                    bool hasAll = true;
                    for (int i = 0; i < required.Length; i++)
                        if (!columns.TryGetValue(required[i], out requiredIndexes[i])) { hasAll = false; break; }
                    ledger.HasClassificationColumns = hasAll;

                    if (!hasAll)
                    {
                        // Schema 2: read only the first data row's schema number, then stop. The
                        // caller falls back to the local evidence check for placeholder identity.
                        string[] probe = new string[1];
                        if (ReadCsvSelected(reader, new int[] { schemaColumn }, probe))
                            Int32.TryParse((probe[0] ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out ledger.SchemaVersion);
                        if (ledger.SchemaVersion == 0) ledger.SchemaVersion = 2;
                        ledger.Status = "loaded";
                        ledger.Message = "Coverage ledger schema " + ledger.SchemaVersion.ToString(CultureInfo.InvariantCulture) + " has no coverage classification columns; local placeholder evidence check is used.";
                        return ledger;
                    }

                    // Build one sorted capture list for the fields we need: schema, id and the seven
                    // classification columns. Duplicate indexes are impossible because columns are unique.
                    int[] wanted = new int[9];
                    wanted[0] = schemaColumn;
                    wanted[1] = idColumn;
                    for (int i = 0; i < required.Length; i++) wanted[i + 2] = requiredIndexes[i];
                    Array.Sort(wanted);
                    string[] values = new string[wanted.Length];
                    bool firstRow = true;
                    while (ReadCsvSelected(reader, wanted, values))
                    {
                        if (firstRow && ledger.SchemaVersion == 0)
                            Int32.TryParse((values[Array.BinarySearch(wanted, schemaColumn)] ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out ledger.SchemaVersion);
                        string id = values[Array.BinarySearch(wanted, idColumn)];
                        if (String.IsNullOrEmpty(id)) { firstRow = false; continue; }
                        DqixCoverageLedgerRow row = new DqixCoverageLedgerRow();
                        row.ResourceIdentity = (values[Array.BinarySearch(wanted, columns["resource_identity"])] ?? "").Trim();
                        if (row.ResourceIdentity.Length == 0) row.ResourceIdentity = "resource";
                        row.ResourceIdentification = (values[Array.BinarySearch(wanted, columns["resource_identification"])] ?? "").Trim();
                        row.ResourceUnderstanding = (values[Array.BinarySearch(wanted, columns["resource_understanding"])] ?? "").Trim();
                        row.VisualPreview = (values[Array.BinarySearch(wanted, columns["visual_preview"])] ?? "").Trim();
                        row.ApplicableConvertedExport = (values[Array.BinarySearch(wanted, columns["applicable_converted_export"])] ?? "").Trim();
                        row.CoverageExclusion = (values[Array.BinarySearch(wanted, columns["coverage_exclusion"])] ?? "").Trim();
                        row.RangeOffset = (values[Array.BinarySearch(wanted, columns["range_offset"])] ?? "").Trim();
                        if (!ledger.rows.ContainsKey(id)) ledger.rows.Add(id, row);
                        firstRow = false;
                        for (int i = 0; i < values.Length; i++) values[i] = null;
                    }
                    if (ledger.SchemaVersion == 0) ledger.SchemaVersion = 3;
                    ledger.Status = "loaded";
                    ledger.Message = "Coverage ledger schema " + ledger.SchemaVersion.ToString(CultureInfo.InvariantCulture) + " loaded with " + ledger.rows.Count.ToString(CultureInfo.InvariantCulture) + " classified rows.";
                }
            }
            catch (Exception error)
            {
                ledger.Status = "incomplete";
                ledger.Message = "Coverage ledger not read: " + error.Message;
                ledger.rows.Clear();
            }
            return ledger;
        }
    }

    /// <summary>Resolved coverage classification for one inventory row.</summary>
    public sealed class DqixCoverageClassification
    {
        public bool IsVerifiedEmptyPlaceholder = false;
        public bool HasCategories = false;
        public string Source = "none";
        public string Identity = "";
        public string Identification = "";
        public string Understanding = "";
        public string VisualPreview = "";
        public string ApplicableConvertedExport = "";
        public string CoverageExclusion = "";
        public string RangeOffset = "";
        public string LedgerPath = "";
        public int LedgerSchemaVersion = 0;
        public bool LedgerHadClassificationColumns = false;
        public string LedgerStatus = "missing";

        public string SourceDescription
        {
            get
            {
                if (Source == "ledger") return "coverage ledger schema " + LedgerSchemaVersion.ToString(CultureInfo.InvariantCulture) + ": " + LedgerPath;
                if (LedgerStatus == "missing") return "local evidence check (no coverage ledger found)";
                if (!LedgerHadClassificationColumns) return "local evidence check (ledger schema " + LedgerSchemaVersion.ToString(CultureInfo.InvariantCulture) + " has no coverage classification columns)";
                return "local evidence check (row not found in ledger " + LedgerPath + ")";
            }
        }
    }

    /// <summary>
    /// Coverage classification lookup for the app: reads the new ledger categories when the ledger
    /// has them, and falls back to the exact local evidence check for verified payload-free
    /// event-localization placeholders. Unresolved resources stay on their current state.
    /// </summary>
    public static class DqixCoverageClassificationRules
    {
        public const string PlaceholderSize = "16";
        public const string PlaceholderSha256 = "a02c7a228ec02a8b994a3d4d34df006dfa47f8f70c8c496f1ed833030d7d2966";
        public const string PlaceholderHex = "00 00 00 00 10 00 00 00 00 00 00 00 00 00 00 00";
        public const string PlaceholderIdentity = "empty_placeholder";
        public const string PlaceholderExclusion = "independently_verified_payload_free";
        public const string EmptyPlaceholderReason = "Empty placeholder: independently verified payload-free 16-byte event-localization placeholder (no header, no payload; u32 values 0, 16, 0, 0); visual preview and converted export are not applicable; original bytes, bounded hex and raw export stay available.";

        static readonly Regex PlaceholderPath = new Regex(@"(?:^|/)data/data/event/(ev[0-9]{5})\.gp2!\1_(de|en|es|fr|it)\.bin$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        static readonly object CacheGate = new object();
        static DqixCoverageLedger cachedLedger;
        static string cachedPath = "";
        static long cachedLength = -1;
        static long cachedTicks = -1;

        public static bool IsPlaceholderPath(string path)
        {
            if (String.IsNullOrEmpty(path)) return false;
            return PlaceholderPath.IsMatch(path.Replace('\\', '/'));
        }

        public static bool MatchesLocalPlaceholder(DqixInventoryRow row)
        {
            if (row == null) return false;
            if (!IsPlaceholderPath(row.OriginalPath) && !IsPlaceholderPath(row.OriginalFilename)) return false;
            if (row.Size != 16) return false;
            return String.Equals((row.SHA256 ?? "").Trim(), PlaceholderSha256, StringComparison.OrdinalIgnoreCase);
        }

        public static bool MatchesLocalPlaceholderBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length != 16) return false;
            using (SHA256 sha = SHA256.Create())
            {
                StringBuilder text = new StringBuilder(64);
                foreach (byte b in sha.ComputeHash(bytes)) text.Append(b.ToString("x2", CultureInfo.InvariantCulture));
                return String.Equals(text.ToString(), PlaceholderSha256, StringComparison.OrdinalIgnoreCase);
            }
        }

        static DqixCoverageLedger LoadCached(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return null;
            string full = Path.GetFullPath(path);
            if (!File.Exists(full)) return null;
            FileInfo info = new FileInfo(full);
            long length = info.Length;
            long ticks = info.LastWriteTimeUtc.Ticks;
            lock (CacheGate)
            {
                if (cachedLedger != null && String.Equals(cachedPath, full, StringComparison.OrdinalIgnoreCase) && cachedLength == length && cachedTicks == ticks)
                    return cachedLedger;
                DqixCoverageLedger loaded = DqixCoverageLedger.Load(full);
                cachedLedger = loaded;
                cachedPath = full;
                cachedLength = length;
                cachedTicks = ticks;
                return loaded;
            }
        }

        public static string DiscoverLedgerPath(string workspace)
        {
            string env = Environment.GetEnvironmentVariable("DQIX_COVERAGE_LEDGER");
            if (!String.IsNullOrWhiteSpace(env) && File.Exists(env)) return Path.GetFullPath(env);
            if (!String.IsNullOrWhiteSpace(workspace))
            {
                string ws = Path.GetFullPath(workspace);
                string[] local = new string[]
                {
                    Path.Combine(ws, "docs", "workbench", "coverage-ledger.csv"),
                    Path.Combine(ws, "coverage-ledger.csv"),
                    Path.Combine(ws, "docs", "coverage-ledger.csv")
                };
                foreach (string candidate in local) if (File.Exists(candidate)) return candidate;
            }
            string[] starts = new string[] { AppDomain.CurrentDomain.BaseDirectory, Environment.CurrentDirectory };
            foreach (string start in starts)
            {
                if (String.IsNullOrWhiteSpace(start)) continue;
                DirectoryInfo dir = new DirectoryInfo(Path.GetFullPath(start));
                for (int depth = 0; depth < 8 && dir != null; depth++, dir = dir.Parent)
                {
                    string candidate = Path.Combine(dir.FullName, "docs", "workbench", "coverage-ledger.csv");
                    if (File.Exists(candidate)) return candidate;
                }
            }
            return "";
        }

        public static DqixCoverageLedger LoadLedger(string workspace)
        {
            string path = DiscoverLedgerPath(workspace);
            DqixCoverageLedger ledger = LoadCached(path);
            if (ledger != null) return ledger;
            return new DqixCoverageLedger { Status = "missing", Message = "No coverage ledger found; local placeholder evidence check in use." };
        }

        public static DqixCoverageClassification Classify(DqixInventoryRow row, string workspace)
        {
            DqixCoverageClassification result = new DqixCoverageClassification();
            if (row == null) return result;
            DqixCoverageLedger ledger = LoadLedger(workspace);
            result.LedgerStatus = ledger.Status;
            result.LedgerPath = ledger.Path;
            result.LedgerSchemaVersion = ledger.SchemaVersion;
            result.LedgerHadClassificationColumns = ledger.HasClassificationColumns;
            DqixCoverageLedgerRow record = ledger.HasClassificationColumns ? ledger.Find(row.ResourceId) : null;
            if (record != null)
            {
                result.Source = "ledger";
                result.HasCategories = true;
                result.Identity = String.IsNullOrEmpty(record.ResourceIdentity) ? "resource" : record.ResourceIdentity;
                result.Identification = record.ResourceIdentification;
                result.Understanding = record.ResourceUnderstanding;
                result.VisualPreview = record.VisualPreview;
                result.ApplicableConvertedExport = record.ApplicableConvertedExport;
                result.CoverageExclusion = record.CoverageExclusion;
                result.RangeOffset = record.RangeOffset;
                result.IsVerifiedEmptyPlaceholder = String.Equals(result.Identity, PlaceholderIdentity, StringComparison.OrdinalIgnoreCase)
                    && String.Equals(result.CoverageExclusion, PlaceholderExclusion, StringComparison.OrdinalIgnoreCase);
                return result;
            }
            result.Source = "local";
            if (MatchesLocalPlaceholder(row))
            {
                result.HasCategories = true;
                result.Identity = PlaceholderIdentity;
                result.Identification = "yes";
                result.Understanding = "yes";
                result.VisualPreview = "not_applicable";
                result.ApplicableConvertedExport = "not_applicable";
                result.CoverageExclusion = PlaceholderExclusion;
                result.RangeOffset = "";
                result.IsVerifiedEmptyPlaceholder = true;
            }
            return result;
        }

        public static string InformationalPreview(DqixCoverageClassification coverage)
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("Informational preview (visual preview: not applicable)");
            text.AppendLine();
            text.AppendLine("This resource is an independently verified empty placeholder.");
            text.AppendLine("Structure: 16 bytes total; little-endian u32 values 0, 16, 0, 0.");
            text.AppendLine("Exact bytes: " + PlaceholderHex);
            text.AppendLine("Payload: empty; no header, no payload; no count, terminator, or reference layout is proved.");
            text.AppendLine("Visual preview: not applicable.");
            text.AppendLine("Converted export: not applicable.");
            text.AppendLine("Raw export: available; the original 16 bytes remain untouched and can be inspected as hex or extracted as raw original bytes.");
            if (coverage != null) text.AppendLine("Classification source: " + coverage.SourceDescription);
            return text.ToString();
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
        public const int MaxHexBytes = DqixAllFilesStore.MaxHexBytes;
        public const int MaxBatchFiles = DqixAllFilesStore.MaxBatchFiles;
        const string AllCategories = "(all categories)";
        const string AllFormats = "(all formats)";
        const string AllExtensions = "(all extensions)";
        const string AllContainers = "(all containers)";
        const string AllStatuses = "(all identification statuses)";
        const string AllExtractions = "(all availability)";
        const string NoExtension = "(none)";
        const string SortInventory = "Inventory order";
        const string SortName = "Name A-Z";
        const string SortPath = "Path A-Z";
        const string SortSizeAsc = "Size small to large";
        const string SortSizeDesc = "Size large to small";
        static readonly string[] SortOrders = new string[] { SortInventory, SortName, SortPath, SortSizeAsc, SortSizeDesc };

        readonly TextBox searchBox = new TextBox { Name = "AllFilesSearch", Width = 190 };
        readonly ComboBox nameDisplay = new ComboBox { Name = "AllFilesNameDisplay", DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
        static readonly string[] NameDisplayOptions = new string[] { "Both names", "In-game name", "Technical filename" };
        readonly ComboBox categoryFilter = new ComboBox { Name = "AllFilesCategoryFilter", DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
        readonly ComboBox formatFilter = new ComboBox { Name = "AllFilesFormatFilter", DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
        readonly ComboBox extensionFilter = new ComboBox { Name = "AllFilesExtensionFilter", DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
        readonly ComboBox containerFilter = new ComboBox { Name = "AllFilesContainerFilter", DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
        readonly ComboBox statusFilter = new ComboBox { Name = "AllFilesStatusFilter", DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
        readonly ComboBox extractionFilter = new ComboBox { Name = "AllFilesExtractionFilter", DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
        readonly CheckBox unknownsOnly = new CheckBox { Name = "AllFilesUnknownsOnly", Text = "Unknowns only", AutoSize = true, Margin = new Padding(4, 8, 4, 0) };
        readonly Button resetFilters = new Button { Name = "AllFilesResetFilters", Text = "Reset filters", AutoSize = true };
        readonly ComboBox sortOrder = new ComboBox { Name = "AllFilesSortOrder", DropDownStyle = ComboBoxStyle.DropDownList, Width = 155 };
        // Two rows so every filter, the Unknowns only box and Reset filters fit at the 1350 px window width.
        readonly FlowLayoutPanel tools = new FlowLayoutPanel { Name = "AllFilesTools", Dock = DockStyle.Top, Height = 68, WrapContents = true, AutoScroll = false };
        // The navigation row wraps instead of scrolling: a horizontal scrollbar sat on top of the
        // Sort/page buttons at the minimum window size and high scaling.
        readonly FlowLayoutPanel navBar = new FlowLayoutPanel { Name = "AllFilesNavBar", Dock = DockStyle.Top, Height = 38, WrapContents = true, AutoScroll = false };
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
        readonly Label hexNote = new Label { Text = "Bound: max " + MaxHexBytes.ToString(CultureInfo.InvariantCulture) + " bytes per read; offsets are resource-relative.", AutoSize = true, Name = "AllFilesHexNote" };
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
        readonly Button exportTexturePng = new Button { Name = "ExportTextureMemberPng", Text = "Export PNG...", AutoSize = true, Enabled = false };
        readonly Button exportTextureClips = new Button { Name = "ExportTextureMemberClips", Text = "Export clips...", AutoSize = true, Enabled = false };
        readonly Button exportPackageZip = new Button { Name = "ExportPackageZip", Text = "Export ZIP...", AutoSize = true, Enabled = false };
        readonly Button exportConverted = new Button { Name = "ExportConverted", Text = "Export converted...", AutoSize = true, Enabled = false };
        readonly Button buildInventory = new Button { Name = "AllFilesBuildInventory", Text = "Build inventory...", AutoSize = true, Visible = false };
        readonly ProgressBar extractProgress = new ProgressBar { Name = "AllFilesExtractProgress", Width = 120, Height = 16, Style = ProgressBarStyle.Continuous, Visible = false, Margin = new Padding(4, 5, 4, 0) };
        readonly Button cancelExtract = new Button { Name = "AllFilesCancelExtract", Text = "Cancel", AutoSize = true, Visible = false };
        readonly ProgressBar loadProgress = new ProgressBar { Name = "AllFilesLoadProgress", Width = 140, Height = 16, Style = ProgressBarStyle.Marquee, Visible = false, Margin = new Padding(4, 5, 4, 0) };
        readonly Button cancelLoad = new Button { Name = "AllFilesCancelLoad", Text = "Cancel load", AutoSize = true, Visible = false };
        readonly Label status = new Label { Name = "AllFilesStatus", Dock = DockStyle.Bottom, AutoSize = false, Height = 44, TextAlign = ContentAlignment.MiddleLeft };
        readonly Panel rightHost = new Panel { Name = "AllFilesRightHost", Dock = DockStyle.Fill, AutoScroll = true };
        readonly TableLayoutPanel rightPanel = new TableLayoutPanel { Name = "AllFilesRight", ColumnCount = 1, RowCount = 4, Padding = new Padding(4), Anchor = AnchorStyles.Top | AnchorStyles.Left };
        readonly FlowLayoutPanel hexTools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Name = "AllFilesHexTools" };
        readonly SplitContainer split;
        readonly List<int> view = new List<int>();
        DqixUniversalInventory inventory;
        DqixSemanticIndex semanticIndex;
        bool semanticIndexTried;
        DqixInventoryRow currentRow;
        DqixInventoryRow scope;
        DqixExtractionResult lastExtraction;
        string inventoryPath = "";
        string workspace = "";
        string romPath = "";
        string romHashPath = "";
        string romHashValue = "";
        DqixResourceSession resourceSession;
        string resourceSessionRom = "";
        Dictionary<string, List<DqixInventoryRow>> siblingIndex;
        DqixUniversalInventory siblingIndexInventory;
        Dictionary<string, byte[]> siblingByteCache = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        readonly List<string> lastSiblingProblems = new List<string>();
        const int MaxSiblingCacheEntries = 64;
        public IList<string> LastSiblingProblems { get { return lastSiblingProblems.AsReadOnly(); } }
        string lastOpenMessage = "";
        bool loaded, loading, loadStarted, populating;
        int loadAttempts;
        bool extracting, converting, buildingInventory, buildInventoryOffered, fittingRight, fittingNav, disposingPage;
        bool loadOperationActive;
        int loadVersion;
        CancellationTokenSource extractCancellation;
        CancellationTokenSource convertCancellation;
        DqixCovGapExports.DqixConvertedBatchResult lastConvertedBatch;
        readonly ManualResetEventSlim convertDone = new ManualResetEventSlim(true);
        CancellationTokenSource loadCancellation;
        int pageIndex, totalCount, unknownCount, refusedCount, wrapperOnlyCount;
        // One combined searchable string per inventory entry (path, container, filename). Built on
        // the first search and dropped when a new inventory is applied, so a search reads one
        // string per row instead of three properties and three IndexOf calls.
        string[] searchKeys;
        long loadMilliseconds;
        readonly ManualResetEventSlim loadDone = new ManualResetEventSlim(false);
        readonly ManualResetEventSlim extractDone = new ManualResetEventSlim(true);

        /// <summary>Set by the shell to the one existing OpenMember dispatch. Returns the panel message.</summary>
        public Func<DqixInventoryRow, string> OpenHandler { get; set; }

        /// <summary>Optional shell hook that builds the universal inventory for a workspace from the ROM in this session.</summary>
        public Func<string, CancellationToken, Action<string>, string> InventoryBuilder { get; set; }

        /// <summary>Optional loader hook for a worker load, so a slow load can name its own progress and stop on the token.</summary>
        public Func<string, CancellationToken, Action<int>, DqixInventoryLoadOutcome> InventoryLoader { get; set; }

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
            sortOrder.AccessibleName = "Sort order";
            nameDisplay.AccessibleName = "Monster name display: both names, in-game name or technical filename";
            unknownsOnly.AccessibleName = "Unknowns only";
            list.AccessibleName = "Inventory entries";

            tools.Margin = new Padding(4);
            tools.Controls.Add(new Label { Text = "Search", AutoSize = true, Margin = new Padding(2, 8, 2, 0) });
            tools.Controls.Add(searchBox);
            tools.Controls.Add(new Label { Text = "Names", AutoSize = true, Margin = new Padding(4, 8, 2, 0) });
            tools.Controls.Add(nameDisplay);
            tools.Controls.Add(categoryFilter);
            tools.Controls.Add(formatFilter);
            tools.Controls.Add(extensionFilter);
            tools.Controls.Add(containerFilter);
            tools.Controls.Add(statusFilter);
            tools.Controls.Add(extractionFilter);
            tools.Controls.Add(unknownsOnly);
            tools.Controls.Add(resetFilters);

            navBar.Controls.Add(new Label { Text = "Sort", AutoSize = true, Margin = new Padding(6, 8, 2, 0) });
            navBar.Controls.Add(sortOrder);
            navBar.Controls.Add(pageFirst);
            navBar.Controls.Add(pagePrevious);
            navBar.Controls.Add(pageNext);
            navBar.Controls.Add(pageLast);
            navBar.Controls.Add(pageLabel);
            navBar.Controls.Add(openChildren);
            navBar.Controls.Add(openViewer);
            navBar.Controls.Add(extractSelected);
            navBar.Controls.Add(exportTexturePng);
            navBar.Controls.Add(exportTextureClips);
            navBar.Controls.Add(exportPackageZip);
            navBar.Controls.Add(exportConverted);
            navBar.Controls.Add(buildInventory);
            navBar.Controls.Add(extractProgress);
            navBar.Controls.Add(cancelExtract);
            navBar.Controls.Add(loadProgress);
            navBar.Controls.Add(cancelLoad);

            TableLayoutPanel right = rightPanel;
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 140));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 140));
            hexTools.Controls.Add(new Label { Text = "Offset", AutoSize = true, Margin = new Padding(2, 8, 2, 0) });
            hexTools.Controls.Add(offsetBox);
            hexTools.Controls.Add(new Label { Text = "Length", AutoSize = true, Margin = new Padding(6, 8, 2, 0) });
            hexTools.Controls.Add(lengthBox);
            hexTools.Controls.Add(showBytes);
            hexTools.Controls.Add(hexLabel);
            right.Controls.Add(details, 0, 0);
            right.Controls.Add(hexTools, 0, 1);
            right.Controls.Add(hexNote, 0, 2);
            right.Controls.Add(hexBox, 0, 3);
            right.SizeChanged += delegate { FitHexNote(); };
            rightHost.Controls.Add(right);
            rightHost.SizeChanged += delegate { FitRightPanel(); };

            split = new DqixThemedSplit { Name = "AllFilesSplit", Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
            split.Panel1.Controls.Add(list);
            split.Panel2.Controls.Add(rightHost);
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
            nameDisplay.SelectedIndexChanged += delegate { if (!populating) { ApplySemanticLabels(); if (inventory != null) ApplyFilters(); } };
            categoryFilter.SelectedIndexChanged += delegate { FilterChoiceChanged(categoryFilter); };
            formatFilter.SelectedIndexChanged += delegate { FilterChoiceChanged(formatFilter); };
            extensionFilter.SelectedIndexChanged += delegate { FilterChoiceChanged(extensionFilter); };
            containerFilter.SelectedIndexChanged += delegate { FilterChoiceChanged(containerFilter); };
            statusFilter.SelectedIndexChanged += delegate { FilterChoiceChanged(statusFilter); };
            extractionFilter.SelectedIndexChanged += delegate { FilterChoiceChanged(extractionFilter); };
            sortOrder.SelectedIndexChanged += delegate { FilterChoiceChanged(sortOrder); };
            unknownsOnly.CheckedChanged += delegate { if (!populating) ApplyFilters(); };
            resetFilters.Click += delegate { ResetFilters(); };
            pageFirst.Click += delegate { GoToPage(0); };
            pagePrevious.Click += delegate { GoToPage(pageIndex - 1); };
            pageNext.Click += delegate { GoToPage(pageIndex + 1); };
            pageLast.Click += delegate { GoToPage(PageCount - 1); };
            openChildren.Click += delegate { DqixInventoryRow row = currentRow; if (row != null) DrillInto(row); };
            openViewer.Click += delegate { OpenSelected(); };
            extractSelected.Click += delegate { PromptExtractSelected(); };
            exportTexturePng.Click += delegate { PromptExportTexturePng(); };
            exportTextureClips.Click += delegate { PromptExportTextureClips(); };
            exportPackageZip.Click += delegate { PromptExportPackageZip(); };
            exportConverted.Click += delegate { PromptExportConverted(); };
            buildInventory.Click += delegate { StartBuildInventory(); };
            cancelExtract.Click += delegate { CancelExtractBatch(); };
            cancelLoad.Click += delegate { CancelLoad(); };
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
            PopulateCombo(sortOrder, SortOrders);
            PopulateCombo(nameDisplay, NameDisplayOptions);
            foreach (ComboBox combo in new ComboBox[] { categoryFilter, formatFilter, extensionFilter, containerFilter, statusFilter, extractionFilter, sortOrder, nameDisplay })
                combo.FontChanged += delegate(object sender, EventArgs args) { FitFilterCombo((ComboBox)sender); FitFilterRows(); };
            status.FontChanged += delegate { FitStatusHeight(); };
            hexNote.FontChanged += delegate { FitHexNote(); };
            FitFilterCombos();
            tools.SizeChanged += delegate { FitFilterRows(); FitNavRows(); FitRightPanel(); };
            navBar.SizeChanged += delegate { FitNavRows(); };
            navBar.Layout += delegate { FitNavRows(); };
            hexTools.SizeChanged += delegate { FitRightPanel(); };
            hexNote.SizeChanged += delegate { FitRightPanel(); };
            status.TextChanged += delegate { FitStatusHeight(); };
            RebuildBreadcrumbs();
            UpdateNavigationState();
            status.Text = "All Files: open this tab to load universal-inventory.json. Every entry stays visible, including unknown and refused rows.";
        }

        public string ControlReport()
        {
            List<string> names = new List<string>();
            foreach (Control control in new Control[] { tools, searchBox, nameDisplay, categoryFilter, formatFilter, extensionFilter, containerFilter,
                statusFilter, extractionFilter, unknownsOnly, resetFilters, sortOrder, navBar, breadcrumbs, list, details, offsetBox, lengthBox,
                showBytes, hexBox, pageFirst, pagePrevious, pageNext, pageLast, pageLabel, openChildren, openViewer, extractSelected,
                exportTexturePng, exportTextureClips, exportPackageZip, exportConverted, buildInventory, extractProgress, cancelExtract, loadProgress, cancelLoad, status, split })
                if (control != null && !String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
            names.Sort(StringComparer.Ordinal);
            return String.Join(",", names.ToArray()) + "; RowsPerPage=" + PageSize.ToString(CultureInfo.InvariantCulture)
                + "; OpenDispatch=OpenMember";
        }

        public static readonly string[] RequiredControls = new string[]
        {
            "AllFilesSearch", "AllFilesNameDisplay", "AllFilesCategoryFilter", "AllFilesFormatFilter", "AllFilesExtensionFilter",
            "AllFilesContainerFilter", "AllFilesStatusFilter", "AllFilesExtractionFilter", "AllFilesUnknownsOnly",
            "AllFilesResetFilters", "AllFilesSortOrder", "AllFilesList", "AllFilesDetails", "AllFileOffset", "AllFileLength",
            "ShowByteRange", "AllFileHex", "AllFilesOpenChildren", "OpenInViewer", "ExtractSelectedFiles", "ExportTextureMemberPng", "ExportTextureMemberClips", "ExportPackageZip", "ExportConverted",
            "AllFilesBreadcrumbs", "AllFilesPageFirst", "AllFilesPagePrev", "AllFilesPageNext", "AllFilesPageLast",
            "AllFilesPageLabel",             "AllFilesStatus", "AllFilesSplit", "AllFilesBuildInventory", "AllFilesExtractProgress",
            "AllFilesCancelExtract", "AllFilesLoadProgress", "AllFilesCancelLoad"
        };

        public static List<string> MissingControls(string report)
        {
            List<string> missing = new List<string>();
            foreach (string token in RequiredControls)
                if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
            return missing;
        }

        public DqixUniversalInventory Inventory { get { return inventory; } }
        public DqixSemanticIndex SemanticIndex { get { return semanticIndex; } }
        public string SemanticStatus { get { return semanticIndex == null ? "missing" : semanticIndex.Status; } }
        public DqixSemanticNameMode NameDisplayMode
        {
            get
            {
                int at = nameDisplay.SelectedIndex;
                if (at < 0 || at > 2) at = 0;
                return (DqixSemanticNameMode)at;
            }
            set
            {
                int at = Math.Max(0, Math.Min(2, (int)value));
                if (nameDisplay.SelectedIndex != at) nameDisplay.SelectedIndex = at;
            }
        }
        public bool IsLoaded { get { return loaded; } }
        public int LoadAttempts { get { return loadAttempts; } }
        public bool IsLoading { get { return loading; } }
        public string InventoryPath
        {
            get { return DqixAllFilesStore.ResolveInventoryPath(inventoryPath, workspace); }
            set { inventoryPath = value ?? ""; loaded = false; loadStarted = false; InvalidatePendingLoad(); }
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
        public bool IsExtracting { get { return extracting; } }
        public bool ExtractProgressVisible { get { return extracting; } }
        public bool CancelExtractVisible { get { return extracting; } }
        public int ExtractProgressValue { get { return extractProgress.Value; } }
        public int ExtractProgressMaximum { get { return extractProgress.Maximum; } }
        public bool BuildInventoryVisible { get { return buildInventoryOffered; } }
        public bool IsBuildingInventory { get { return buildingInventory; } }
        public bool LoadProgressVisible { get { return loadOperationActive; } }
        public bool CancelLoadVisible { get { return loadOperationActive; } }
        public int LoadVersion { get { return loadVersion; } }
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
            InvalidatePendingLoad();
            UpdateInventoryOffer();
        }

        public void SetRomPath(string path)
        {
            string next = path ?? "";
            if (!String.Equals(romPath, next, StringComparison.OrdinalIgnoreCase)) DisposeSession();
            romPath = next;
            // The page knows the ROM it will read. Register it so the shared export rule refuses the
            // ROM folder and the folders above it even when no command-line ROM argument was given.
            if (!String.IsNullOrEmpty(next) && File.Exists(next)) { try { DqixExportRules.ProtectRom(next); } catch (Exception) { } }
            UpdateInventoryOffer();
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); FitPageLayout(); }
        protected override void OnResize(EventArgs e) { base.OnResize(e); FitPageLayout(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); FitFilterCombos(); FitPageLayout(); }

        /// <summary>Attaches a verified semantic index; labels and search terms update at once.</summary>
        public void SetSemanticIndex(DqixSemanticIndex index)
        {
            semanticIndex = index;
            semanticIndexTried = true;
            ApplySemanticLabels();
            if (inventory != null) ApplyFilters();
        }

        void ApplySemanticLabels()
        {
            if (inventory == null) return;
            DqixSemanticNameMode mode = NameDisplayMode;
            bool loadedIndex = semanticIndex != null && semanticIndex.IsLoaded;
            foreach (DqixInventoryRow row in inventory.Entries)
            {
                if (row == null) continue;
                row.SemanticNameMode = mode;
                if (!loadedIndex || String.IsNullOrEmpty(row.ResourceId))
                {
                    row.SemanticFriendlyName = "";
                    row.SemanticEntitySummary = "";
                    continue;
                }
                row.SemanticFriendlyName = semanticIndex.ResourceDisplayName(row.ResourceId, "en");
                row.SemanticEntitySummary = semanticIndex.RelatedEntitySummary(row.ResourceId, "en", mode);
            }
            searchKeys = null;
        }

        void FilterChoiceChanged(ComboBox combo)
        {
            if (populating) return;
            FitFilterCombo(combo);
            ApplyFilters();
        }

        // Every filter label and the hex toolbar, bound note and status line must stay readable at
        // 100%, 125% and 150% font scaling and at the minimum window size.
        void FitPageLayout()
        {
            FitFilterRows();
            FitNavRows();
            FitHexNote();
            FitRightPanel();
            FitStatusHeight();
        }

        // The flow layout places wrapped children below the visible area when the panel is too
        // short, so a tall probe height lays out every row and the lowest child gives the height.
        // GetPreferredSize reported one row while the flow laid out two (QA Q4-2H-02).
        void FitNavRows()
        {
            if (navBar == null || fittingNav) return;
            int width = navBar.ClientSize.Width > 0 ? navBar.ClientSize.Width : navBar.Width;
            if (width <= 0) return;
            fittingNav = true;
            try
            {
                if (navBar.Height < 300) navBar.Height = 300;
                int bottom = navBar.Padding.Top;
                foreach (Control child in navBar.Controls)
                {
                    // Only three optional buttons hide; Control.Visible reports false for every child
                    // while the page itself is hidden, so the optional ones are named here.
                    if (child == buildInventory && !buildInventoryOffered) continue;
                    if ((child == extractProgress || child == cancelExtract) && !extracting) continue;
                    if ((child == loadProgress || child == cancelLoad) && !loadOperationActive) continue;
                    int b = child.Bottom + child.Margin.Bottom;
                    if (b > bottom) bottom = b;
                }
                int wanted = Math.Max(1, bottom + navBar.Padding.Bottom);
                if (navBar.Height != wanted) navBar.Height = wanted;
            }
            finally { fittingNav = false; }
        }

        // The two detail panes keep a usable minimum height. When the window is too short for the
        // minimums the right pane scrolls instead of leaving an 18 px details box and a 23 px hex box.
        void FitRightPanel()
        {
            if (rightHost == null || rightPanel == null || fittingRight) return;
            int hostW = rightHost.ClientSize.Width;
            int hostH = rightHost.ClientSize.Height;
            if (hostW < 80 || hostH < 40) return;
            fittingRight = true;
            try
            {
                int padH = rightPanel.Padding.Vertical;
                int detailsCell = Math.Max(54, details.Font.Height * 3 + 8) + details.Margin.Vertical;
                int hexCell = Math.Max(54, hexBox.Font.Height * 3 + 8) + hexBox.Margin.Vertical;
                int bar = SystemInformation.VerticalScrollBarWidth;
                int toolsMargin = hexTools.Margin.Vertical, noteMargin = hexNote.Margin.Vertical;
                int innerW = hostW;
                int toolsH, noteH;
                MeasureRightRows(innerW, out toolsH, out noteH);
                int fixedH = padH + toolsH + noteH + toolsMargin + noteMargin;
                if (hostH < fixedH + detailsCell + hexCell)
                {
                    innerW = Math.Max(80, hostW - bar - 2);
                    MeasureRightRows(innerW, out toolsH, out noteH);
                    fixedH = padH + toolsH + noteH + toolsMargin + noteMargin;
                }
                int minTotal = fixedH + detailsCell + hexCell;
                int useH = Math.Max(hostH, minTotal);
                int extra = useH - minTotal;
                int detailsCellH = detailsCell + (int)(extra * 0.46);
                int hexCellH = hexCell + (extra - (int)(extra * 0.46));
                if (rightPanel.Width != innerW) rightPanel.Width = innerW;
                if (rightPanel.Height != useH) rightPanel.Height = useH;
                rightPanel.RowStyles[0] = new RowStyle(SizeType.Absolute, detailsCellH);
                rightPanel.RowStyles[1] = new RowStyle(SizeType.AutoSize);
                rightPanel.RowStyles[2] = new RowStyle(SizeType.AutoSize);
                rightPanel.RowStyles[3] = new RowStyle(SizeType.Absolute, hexCellH);
                Point scroll = rightHost.AutoScrollPosition;
                rightPanel.Location = new Point(scroll.X, scroll.Y);
                Size minSize = new Size(0, minTotal);
                if (rightHost.AutoScrollMinSize != minSize) rightHost.AutoScrollMinSize = minSize;
            }
            finally { fittingRight = false; }
        }

        void MeasureRightRows(int innerW, out int toolsH, out int noteH)
        {
            int padW = rightPanel.Padding.Horizontal;
            int noteWidth = Math.Max(80, innerW - padW - 8);
            Size noteMax = new Size(noteWidth, 0);
            if (hexNote.MaximumSize != noteMax) hexNote.MaximumSize = noteMax;
            toolsH = hexTools.GetPreferredSize(new Size(Math.Max(80, innerW - padW), 0)).Height;
            noteH = hexNote.GetPreferredSize(new Size(noteWidth, 0)).Height;
        }

        void FitFilterCombos()
        {
            foreach (ComboBox combo in new ComboBox[] { categoryFilter, formatFilter, extensionFilter, containerFilter, statusFilter, extractionFilter, sortOrder, nameDisplay })
                FitFilterCombo(combo);
        }

        static int MeasureFilterText(string text, Font font)
        {
            if (String.IsNullOrEmpty(text)) return 0;
            return TextRenderer.MeasureText(text, font, new Size(0, 0), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
        }

        static void FitFilterCombo(ComboBox combo)
        {
            if (combo == null) return;
            int widest = 0;
            for (int i = 0; i < combo.Items.Count && i < 64; i++)
                widest = Math.Max(widest, MeasureFilterText(Convert.ToString(combo.Items[i], CultureInfo.InvariantCulture), combo.Font));
            if (combo.SelectedItem != null)
                widest = Math.Max(widest, MeasureFilterText(Convert.ToString(combo.SelectedItem, CultureInfo.InvariantCulture), combo.Font));
            int width = Math.Min(360, Math.Max(80, widest + SystemInformation.VerticalScrollBarWidth + 14));
            if (combo.Width != width) combo.Width = width;
        }

        void FitFilterRows()
        {
            if (tools == null) return;
            int width = tools.ClientSize.Width > 0 ? tools.ClientSize.Width : tools.Width;
            if (width <= 0) return;
            int wanted = tools.GetPreferredSize(new Size(width, 0)).Height;
            if (wanted < 1) return;
            if (tools.Height != wanted) tools.Height = wanted;
        }

        void FitHexNote()
        {
            if (hexNote == null) return;
            Control parent = hexNote.Parent;
            int width = parent != null ? parent.ClientSize.Width - parent.Padding.Horizontal - 8 : ClientSize.Width - 16;
            if (width < 80) width = 80;
            Size wanted = new Size(width, 0);
            if (hexNote.MaximumSize != wanted) hexNote.MaximumSize = wanted;
        }

        void FitStatusHeight()
        {
            if (status == null) return;
            int width = ClientSize.Width > 0 ? ClientSize.Width : Width;
            if (width < 120) return;
            Size measured = TextRenderer.MeasureText(status.Text ?? "", status.Font, new Size(Math.Max(80, width - 12), 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            int wanted = Math.Max(status.Font.Height + 10, measured.Height + 8);
            if (status.Height != wanted) status.Height = wanted;
        }
        public void SetInventoryPath(string path) { inventoryPath = path ?? ""; loaded = false; loadStarted = false; InvalidatePendingLoad(); }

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
        public string SortValue { get { return sortOrder.SelectedItem == null ? SortInventory : Convert.ToString(sortOrder.SelectedItem, CultureInfo.InvariantCulture); } }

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
        public void SetSort(string value) { SetCombo(sortOrder, value, SortInventory); }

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
                if (nameDisplay.Items.Count > 0) nameDisplay.SelectedIndex = 0;
            }
            finally { populating = false; }
            ApplySemanticLabels();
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

        string MissingInventoryMessage()
        {
            string path = InventoryPath;
            string expected = String.IsNullOrWhiteSpace(path) ? "(no prepared workspace UNIVERSAL_INVENTORY set)" : path;
            string workspaceText = String.IsNullOrWhiteSpace(workspace) ? "(no prepared workspace set)" : Path.GetFullPath(workspace);
            string text = "All Files unavailable: universal inventory JSON not found at " + expected + ". Workspace used: " + workspaceText + ".";
            if (InventoryBuilder != null && !String.IsNullOrWhiteSpace(workspace) && !String.IsNullOrEmpty(romPath) && File.Exists(romPath))
                text += " The ROM is in this session: click Build inventory to generate it.";
            else
                text += " Run preparation to generate the workspace inventory, or set a prepared workspace.";
            return text;
        }

        void UpdateInventoryOffer()
        {
            string path = InventoryPath;
            bool missing = !loaded && !loading && !loadStarted && (String.IsNullOrWhiteSpace(path) || !File.Exists(path));
            buildInventoryOffered = missing && InventoryBuilder != null && !String.IsNullOrWhiteSpace(workspace) && !String.IsNullOrEmpty(romPath) && File.Exists(romPath);
            buildInventory.Visible = buildInventoryOffered;
            buildInventory.Enabled = buildInventoryOffered && !buildingInventory;
            buildInventory.Text = buildingInventory ? "Building inventory..." : "Build inventory...";
            buildInventory.AccessibleName = "Build the universal inventory from the ROM in this session";
        }

        /// <summary>
        /// Startup check: when the inventory file is missing, show the workspace and exact expected path
        /// at once instead of an empty page. A valid workspace keeps the lazy placeholder and loads on tab open.
        /// </summary>
        public void CheckInventoryAtStartup()
        {
            if (loaded || loading) return;
            string path = InventoryPath;
            if (String.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                loadStarted = false;
                status.Text = MissingInventoryMessage();
                details.Text = "";
                hexBox.Text = "";
                hexLabel.Text = "Hex bytes";
                UpdateInventoryOffer();
                return;
            }
            UpdateInventoryOffer();
        }

        /// <summary>Builds the missing inventory off the UI thread through the shell's InventoryBuilder hook, then loads it.</summary>
        public bool StartBuildInventory()
        {
            if (buildingInventory || loading) return false;
            if (InventoryBuilder == null || String.IsNullOrWhiteSpace(workspace) || String.IsNullOrEmpty(romPath) || !File.Exists(romPath))
            {
                status.Text = "All Files: building the inventory needs a prepared workspace, the ROM in this session and a builder.";
                UpdateInventoryOffer();
                return false;
            }
            buildingInventory = true;
            CancellationTokenSource source = BeginLoadOperation();
            int version = loadVersion;
            CancellationToken token = source.Token;
            UpdateInventoryOffer();
            status.Text = "All Files: building universal inventory from " + romPath + " for workspace " + workspace + "...";
            string targetWorkspace = workspace;
            Func<string, CancellationToken, Action<string>, string> builder = InventoryBuilder;
            Action<string> progress = delegate(string message)
            {
                if (IsDisposed) return;
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (IsDisposed || version != loadVersion || !buildingInventory || token.IsCancellationRequested) return;
                        status.Text = "All Files: " + (message ?? "building universal inventory...");
                    });
                }
                catch (InvalidOperationException) { }
            };
            Task.Run(delegate
            {
                string outcome;
                try { outcome = builder(targetWorkspace, token, progress); }
                catch (OperationCanceledException) { outcome = "Build cancelled."; }
                catch (Exception error) { outcome = "Build failed: " + error.Message; }
                string expected = DqixAllFilesStore.DefaultInventoryPath(targetWorkspace);
                bool written = !String.IsNullOrEmpty(expected) && File.Exists(expected);
                Action apply = delegate
                {
                    if (IsDisposed || version != loadVersion) { DisposeSource(source); return; }
                    try
                    {
                        buildingInventory = false;
                        if (loadCancellation == source) loadCancellation = null;
                        SetLoadControls(false);
                        if (token.IsCancellationRequested)
                        {
                            loaded = false;
                            loadStarted = false;
                            loading = false;
                            status.Text = "All Files: inventory build cancelled. The page is ready to try again.";
                            UpdateInventoryOffer();
                        }
                        else if (written)
                        {
                            loaded = false;
                            loadStarted = false;
                            loading = false;
                            UpdateInventoryOffer();
                            status.Text = "All Files: universal inventory built (" + (outcome ?? "done") + "). Loading it...";
                            EnsureLoaded();
                        }
                        else
                        {
                            string workspaceText = String.IsNullOrWhiteSpace(workspace) ? "(no prepared workspace set)" : Path.GetFullPath(workspace);
                            status.Text = "All Files unavailable: inventory build did not write " + expected + ". Workspace used: " + workspaceText + ". " + (outcome ?? "");
                            UpdateInventoryOffer();
                        }
                    }
                    finally { DisposeSource(source); loadDone.Set(); }
                };
                try
                {
                    if (IsDisposed) { DisposeSource(source); return; }
                    if (IsHandleCreated) BeginInvoke(apply);
                    else { DisposeSource(source); buildingInventory = false; }
                }
                catch (InvalidOperationException) { DisposeSource(source); buildingInventory = false; }
            });
            return true;
        }

        public void EnsureLoaded()
        {
            if (loaded || loading || loadStarted) return;
            loadAttempts++;
            string path = InventoryPath;
            loadStarted = true;
            if (String.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                loadStarted = false;
                status.Text = MissingInventoryMessage();
                UpdateInventoryOffer();
                return;
            }
            // A tab switch can call EnsureLoaded before the first child handle exists, while the
            // host form is already on screen. Use the form as the UI marshal target then, so a
            // shown page still loads on the worker and the UI thread never parses the JSON. A
            // truly headless page (no shown host) keeps the synchronous entry path.
            Form host = FindForm();
            bool hostReady = host != null && !host.IsDisposed && host.IsHandleCreated;
            if (!IsHandleCreated && !hostReady)
            {
                LoadInventory(path);
                return;
            }
            loading = true;
            CancellationTokenSource source = BeginLoadOperation();
            int version = loadVersion;
            CancellationToken token = source.Token;
            status.Text = "All Files: loading " + path + " on a worker...";
            Func<string, CancellationToken, Action<int>, DqixInventoryLoadOutcome> loader = InventoryLoader;
            Action<int> progress = delegate(int count)
            {
                if (IsDisposed) return;
                try
                {
                    Action show = delegate
                    {
                        if (IsDisposed || version != loadVersion || !loading || token.IsCancellationRequested) return;
                        status.Text = "All Files: loading " + path + " on a worker... " + count.ToString(CultureInfo.InvariantCulture) + " entries read";
                    };
                    if (IsHandleCreated) BeginInvoke(show);
                    else if (host != null && !host.IsDisposed && host.IsHandleCreated) host.BeginInvoke(show);
                }
                catch (InvalidOperationException) { }
            };
            Task.Run(delegate
            {
                if (loader != null) return loader(path, token, progress);
                return DqixUniversalInventoryJson.LoadOnWorker(path, token, progress);
            }).ContinueWith(delegate(Task<DqixInventoryLoadOutcome> task)
            {
                DqixInventoryLoadOutcome outcome = task.Status == TaskStatus.RanToCompletion ? task.Result
                    : new DqixInventoryLoadOutcome { Path = path, Error = task.Exception == null ? new OperationCanceledException(token) : task.Exception.GetBaseException() };
                Action apply = delegate
                {
                    // The guard: a load whose generation is no longer the current one must never touch this page.
                    if (IsDisposed || version != loadVersion) { DisposeSource(source); return; }
                    try
                    {
                        if (task.IsFaulted && outcome.Error == null) outcome.Error = task.Exception.GetBaseException();
                        loading = false;
                        if (loadCancellation == source) loadCancellation = null;
                        SetLoadControls(false);
                        bool cancelled = token.IsCancellationRequested || outcome.Error is OperationCanceledException;
                        if (cancelled)
                        {
                            loaded = false;
                            loadStarted = false;
                            status.Text = "All Files: inventory load cancelled. The page is ready to load again.";
                            UpdateInventoryOffer();
                        }
                        else if (outcome.Error != null)
                        {
                            loaded = false;
                            loadStarted = false;
                            status.Text = "All Files unavailable: inventory load failed: " + outcome.Error.Message;
                            UpdateInventoryOffer();
                        }
                        else ApplyInventory(outcome.Inventory, outcome.Path, outcome.Milliseconds);
                    }
                    finally { DisposeSource(source); loadDone.Set(); }
                };
                try
                {
                    if (IsDisposed) { DisposeSource(source); return; }
                    if (IsHandleCreated) BeginInvoke(apply);
                    else if (host != null && !host.IsDisposed && host.IsHandleCreated) host.BeginInvoke(apply);
                    else { loading = false; DisposeSource(source); loadDone.Set(); }
                }
                catch (InvalidOperationException) { loading = false; DisposeSource(source); loadDone.Set(); }
            });
        }

        /// <summary>Starts a new load generation: cancels the previous worker and arms the progress bar and Cancel button.</summary>
        CancellationTokenSource BeginLoadOperation()
        {
            CancellationTokenSource source = new CancellationTokenSource();
            CancellationTokenSource previous = loadCancellation;
            loadCancellation = source;
            if (previous != null) { try { previous.Cancel(); } catch (ObjectDisposedException) { } }
            loadVersion++;
            loadDone.Reset();
            SetLoadControls(true);
            return source;
        }

        static void DisposeSource(CancellationTokenSource source)
        {
            if (source == null) return;
            try { source.Dispose(); } catch (ObjectDisposedException) { }
        }

        void SetLoadControls(bool active)
        {
            loadOperationActive = active;
            loadProgress.Visible = active;
            cancelLoad.Visible = active;
            cancelLoad.Enabled = active;
            cancelLoad.Text = "Cancel load";
            if (!IsDisposed) FitNavRows();
        }

        /// <summary>Stops a running inventory load or build without leaving the page stuck.</summary>
        public void CancelLoad()
        {
            if (!loading && !buildingInventory) return;
            CancellationTokenSource source = loadCancellation;
            if (source != null) { try { source.Cancel(); } catch (ObjectDisposedException) { } }
            cancelLoad.Enabled = false;
            cancelLoad.Text = "Cancelling...";
            status.Text = buildingInventory ? "All Files: cancelling the inventory build..." : "All Files: cancelling the inventory load...";
        }

        /// <summary>Drops any pending load or build result; a stale worker completion can no longer apply.</summary>
        void InvalidatePendingLoad()
        {
            loadVersion++;
            loading = false;
            buildingInventory = false;
            CancellationTokenSource pending = loadCancellation;
            loadCancellation = null;
            if (pending != null) { try { pending.Cancel(); } catch (ObjectDisposedException) { } }
            if (!IsDisposed) SetLoadControls(false);
            loadDone.Set();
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
                UpdateInventoryOffer();
                loadDone.Set();
                return false;
            }
        }

        static string SiblingGroupKey(DqixInventoryRow row)
        {
            if (row == null) return "";
            string parent = row.ParentResourceId ?? "";
            if (parent.Length > 0) return "P:" + parent;
            // Root rows with no parent id keep the old sibling behaviour only within the same
            // container and folder, instead of grouping every top-level row into one bucket.
            string path = (row.OriginalPath ?? "").Replace('\\', '/');
            int slash = path.LastIndexOf('/');
            string folder = slash > 0 ? path.Substring(0, slash) : "";
            return "E:" + (row.SourceContainer ?? "") + "|" + folder;
        }

        void ApplyInventory(DqixUniversalInventory value, string path, long milliseconds)
        {
            inventory = value;
            siblingIndex = new Dictionary<string, List<DqixInventoryRow>>(StringComparer.Ordinal);
            siblingIndexInventory = value;
            siblingByteCache.Clear();
            lastSiblingProblems.Clear();
            if (value != null)
            {
                foreach (DqixInventoryRow siblingRow in value.Entries)
                {
                    if (siblingRow == null) continue;
                    string groupKey = SiblingGroupKey(siblingRow);
                    List<DqixInventoryRow> group;
                    if (!siblingIndex.TryGetValue(groupKey, out group))
                    {
                        group = new List<DqixInventoryRow>();
                        siblingIndex[groupKey] = group;
                    }
                    group.Add(siblingRow);
                }
            }
            searchKeys = null;
            inventoryPath = path;
            loadMilliseconds = milliseconds;
            loaded = true;
            loadStarted = true;
            loading = false;
            SetLoadControls(false);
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
                FitFilterCombos();
                FitFilterRows();
            }
            finally { populating = false; }
            // The verified semantic index is optional: an absent, incomplete or stale index keeps
            // technical filenames in use and never blocks the inventory page.
            if (!semanticIndexTried)
            {
                semanticIndexTried = true;
                try { semanticIndex = DqixSemanticIndex.Load(workspace, inventory.RomSHA256); }
                catch (Exception) { semanticIndex = null; }
            }
            ApplySemanticLabels();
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
            string[] keys = query.Length > 0 ? SearchKeys() : null;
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
                if (keys != null && keys[index].IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                next.Add(index);
            }

            if (next.Count > 1 && !String.Equals(SortValue, SortInventory, StringComparison.Ordinal))
            {
                string mode = SortValue;
                next.Sort(delegate(int li, int ri)
                {
                    DqixInventoryRow left = inventory.Entries[li], right = inventory.Entries[ri];
                    int order;
                    if (String.Equals(mode, SortName, StringComparison.Ordinal))
                    {
                        order = StringComparer.OrdinalIgnoreCase.Compare(left.OriginalFilename ?? "", right.OriginalFilename ?? "");
                        if (order == 0) order = StringComparer.OrdinalIgnoreCase.Compare(left.OriginalPath ?? "", right.OriginalPath ?? "");
                    }
                    else if (String.Equals(mode, SortPath, StringComparison.Ordinal))
                    {
                        order = StringComparer.OrdinalIgnoreCase.Compare(left.OriginalPath ?? "", right.OriginalPath ?? "");
                        if (order == 0) order = StringComparer.OrdinalIgnoreCase.Compare(left.OriginalFilename ?? "", right.OriginalFilename ?? "");
                    }
                    else if (String.Equals(mode, SortSizeDesc, StringComparison.Ordinal))
                    {
                        order = right.Size.CompareTo(left.Size);
                        if (order == 0) order = StringComparer.OrdinalIgnoreCase.Compare(left.OriginalPath ?? "", right.OriginalPath ?? "");
                    }
                    else
                    {
                        order = left.Size.CompareTo(right.Size);
                        if (order == 0) order = StringComparer.OrdinalIgnoreCase.Compare(left.OriginalPath ?? "", right.OriginalPath ?? "");
                    }
                    if (order == 0) order = StringComparer.Ordinal.Compare(left.ResourceId ?? "", right.ResourceId ?? "");
                    return order;
                });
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

        string[] SearchKeys()
        {
            if (searchKeys != null) return searchKeys;
            string[] keys = new string[inventory.Entries.Count];
            for (int index = 0; index < keys.Length; index++)
            {
                DqixInventoryRow row = inventory.Entries[index];
                // The separator cannot arrive from the search box; it keeps a match from spanning
                // two fields, the same result as checking OriginalPath, SourceContainer and
                // OriginalFilename separately. SourceContainer carries every parent OriginalPath
                // and OriginalPath carries the full member path.
                keys[index] = (row.OriginalPath ?? String.Empty) + "\u0000" + (row.SourceContainer ?? String.Empty) + "\u0000" + (row.OriginalFilename ?? String.Empty);
                // Searching a verified monster name, internal id or model code also finds the
                // monster's model, embedded textures, animations and package rows.
                if (semanticIndex != null && semanticIndex.IsLoaded && !String.IsNullOrEmpty(row.ResourceId))
                {
                    string monsterText = semanticIndex.SearchTextForResource(row.ResourceId);
                    if (monsterText.Length > 0) keys[index] += "\u0000" + monsterText;
                }
            }
            searchKeys = keys;
            return keys;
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
                    // One AddRange call replaces 500 individual Add calls for the page.
                    object[] rows = new object[length];
                    for (int offset = 0; offset < length; offset++)
                        rows[offset] = inventory.Entries[view[start + offset]];
                    list.Items.AddRange(rows);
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
            bool busy = extracting || converting;
            openChildren.Enabled = !busy && hasRow && currentRow.ChildCount > 0;
            openViewer.Enabled = !busy && hasRow;
            extractSelected.Enabled = !busy && (hasRow || list.SelectedItems.Count > 0);
            exportTexturePng.Enabled = !busy && hasRow && DqixTextureMember.IsTextureMember(currentRow.OriginalFilename);
            exportTextureClips.Enabled = !busy && hasRow && String.Equals(DqixTextureMember.ExtensionOf(currentRow.OriginalFilename), ".bcfg", StringComparison.OrdinalIgnoreCase);
            exportPackageZip.Enabled = !busy && hasRow && IsPackageRow(currentRow);
            bool convertedPossible = hasRow && CanExportConverted(currentRow);
            if (!convertedPossible)
            {
                foreach (object item in list.SelectedItems)
                {
                    DqixInventoryRow chosen = item as DqixInventoryRow;
                    if (chosen != null && CanExportConverted(chosen)) { convertedPossible = true; break; }
                }
            }
            exportConverted.Enabled = !busy && convertedPossible;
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
            if (!Object.ReferenceEquals(currentRow, row)) lastOpenMessage = "";
            currentRow = row;
            RenderDetails(row);
            offsetBox.Text = "0";
            lengthBox.Text = "256";
            ShowBytes(row, 0, 256);
            UpdateNavigationState();
            UpdateStatusLine();
            string selection = "All Files: selected " + row.ResourceId + " | " + row.DetectedFormat + " | " + row.ResourceCategory
                + " | " + row.IdentificationStatus + "/" + row.DetectionConfidence
                + (row.IsRefused ? " | REFUSED: " + row.ParseMessage : "");
            if (hexBox.Text.StartsWith("Hex unavailable", StringComparison.Ordinal)) selection += " | " + hexBox.Text;
            status.Text = selection;
        }

        void RenderDetails(DqixInventoryRow row)
        {
            StringBuilder text = new StringBuilder();
            string markers = row.Markers;
            text.AppendLine("Selection: " + (markers.Length == 0 ? "[known]" : markers) + " | " + row.ExtractionAvailability);
            string friendlyName = row.SemanticFriendlyName ?? "";
            bool nonMonsterEntity = false;
            if (semanticIndex != null && semanticIndex.IsLoaded && !String.IsNullOrEmpty(row.ResourceId))
            {
                foreach (DqixSemanticEntity linked in semanticIndex.NameEntitiesForResource(row.ResourceId))
                    if (!String.Equals(linked.EntityType, "monster", StringComparison.OrdinalIgnoreCase)) { nonMonsterEntity = true; break; }
            }
            if (friendlyName.Length > 0)
            {
                Field(text, nonMonsterEntity ? "Verified name (en)" : "Monster name (verified, en)", friendlyName);
                if (!String.IsNullOrEmpty(row.SemanticEntitySummary)) Field(text, nonMonsterEntity ? "Linked entity" : "Monster entity", row.SemanticEntitySummary);
            }
            else if (!String.IsNullOrEmpty(row.SemanticEntitySummary))
            {
                Field(text, nonMonsterEntity ? "Linked entity" : "Monster entity", row.SemanticEntitySummary);
                text.AppendLine(nonMonsterEntity ? "Name: no verified name for this entity; the technical filename stays in use." : "Monster name: no verified name for this monster; the technical filename stays in use.");
            }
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
            DqixCoverageClassification coverage = DqixCoverageClassificationRules.Classify(row, workspace);
            if (coverage.IsVerifiedEmptyPlaceholder)
            {
                Field(text, "Coverage classification", "empty_placeholder [" + coverage.SourceDescription + "]");
                Field(text, "Resource identification", String.IsNullOrEmpty(coverage.Identification) ? "yes" : coverage.Identification);
                Field(text, "Resource understanding", String.IsNullOrEmpty(coverage.Understanding) ? "yes" : coverage.Understanding);
                Field(text, "Visual preview category", String.IsNullOrEmpty(coverage.VisualPreview) ? "not_applicable" : coverage.VisualPreview);
                Field(text, "Applicable converted export category", String.IsNullOrEmpty(coverage.ApplicableConvertedExport) ? "not_applicable" : coverage.ApplicableConvertedExport);
                Field(text, "Coverage exclusion", String.IsNullOrEmpty(coverage.CoverageExclusion) ? "independently_verified_payload_free" : coverage.CoverageExclusion);
                text.AppendLine("Visual preview: not applicable - visual preview does not apply to an independently verified payload-free 16-byte empty placeholder.");
                text.AppendLine("Converted export: not applicable - converted export does not apply to this payload-free placeholder; raw export remains available.");
                text.AppendLine("Informational preview: 16-byte event-localization placeholder; no header, no payload; little-endian u32 values 0, 16, 0, 0; exact bytes " + DqixCoverageClassificationRules.PlaceholderHex + "; no count, terminator, or reference layout is proved; original bytes remain untouched.");
            }
            else
            {
                if (coverage.Source == "ledger" && coverage.HasCategories)
                {
                    Field(text, "Coverage classification", coverage.Identity + " [" + coverage.SourceDescription + "]");
                    Field(text, "Resource identification", coverage.Identification);
                    Field(text, "Resource understanding", coverage.Understanding);
                    Field(text, "Visual preview category", coverage.VisualPreview);
                    Field(text, "Applicable converted export category", coverage.ApplicableConvertedExport);
                    Field(text, "Coverage exclusion", coverage.CoverageExclusion);
                    if (!String.IsNullOrEmpty(coverage.RangeOffset)) Field(text, "Range offset", coverage.RangeOffset);
                }
                DqixCovGapExports.DqixExportRoute converted = ConvertedExportRoute(row);
                text.AppendLine("Converted export: " + (converted.Supported ? converted.Description + " [" + converted.Converter + "]" : "none - " + converted.Reason));
            }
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
            HashSet<DqixInventoryRow> chosen = new HashSet<DqixInventoryRow>();
            foreach (object item in list.SelectedItems)
            {
                DqixInventoryRow row = item as DqixInventoryRow;
                if (row != null) chosen.Add(row);
            }
            // Export order follows the current filtered and sorted view, not the order rows were clicked.
            List<DqixInventoryRow> rows = new List<DqixInventoryRow>();
            foreach (object item in list.Items)
            {
                DqixInventoryRow row = item as DqixInventoryRow;
                if (row != null && chosen.Contains(row)) rows.Add(row);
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
                DqixResourceSession session = EnsureSession();
                VerifyInventoryRom(row);
                long size = session.Size(row.ResourceId);
                if (size != row.Size)
                    throw new InvalidDataException("Resource size " + size.ToString(CultureInfo.InvariantCulture) + " differs from the inventory Size "
                        + row.Size.ToString(CultureInfo.InvariantCulture) + " for " + row.ResourceId + ".");
                string hex = session.ReadHexRange(row.ResourceId, offset, length);
                if (hex == "(empty file)")
                {
                    hexBox.Text = hex;
                    hexLabel.Text = "Bytes at 0x" + offset.ToString("X8", CultureInfo.InvariantCulture) + ": empty (resource size 0x" + row.Size.ToString("X8", CultureInfo.InvariantCulture) + ")";
                    return;
                }
                int wanted = length > 0 ? length : DqixResourceAccess.MaxRangeBytes;
                long remaining = row.Size - offset;
                long count = Math.Min((long)wanted, remaining);
                if (count < 0) count = 0;
                hexBox.Text = hex;
                hexLabel.Text = "Bytes 0x" + offset.ToString("X8", CultureInfo.InvariantCulture) + "-0x"
                    + (offset + count - 1).ToString("X8", CultureInfo.InvariantCulture) + " ("
                    + count.ToString(CultureInfo.InvariantCulture) + " bytes) of 0x"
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
            DqixAllFilesRouteResult route = DqixAllFilesRoute.Route(row, workspace);
            if (!route.HasViewer)
            {
                string family = String.IsNullOrEmpty(row.ResourceCategory) ? "unknown" : row.ResourceCategory;
                message = "No panel for this format yet (" + family + "): " + row.OriginalFilename + " - " + route.Reason;
            }
            else if (OpenHandler != null)
            {
                try { message = OpenHandler(row); }
                catch (Exception error) { message = "Open failed: " + error.Message; }
            }
            else if (route.IsGenericInspector)
            {
                message = "Generic inspector: " + row.OriginalFilename + " - " + route.Reason;
            }
            else
            {
                message = "No panel for this format yet (" + route.Viewer + "): " + row.OriginalFilename;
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
            return DqixAllFilesStore.MaterializeRow(EnsureSession(), row, workspace, directory);
        }

        /// <summary>Extract one row directly to a verified destination file without a staged source copy.</summary>
        public string ExtractRowToFile(DqixInventoryRow row, string destinationFile)
        {
            if (row == null) throw new ArgumentNullException("row");
            return DqixAllFilesStore.ExtractRowToFile(EnsureSession(), row, workspace, destinationFile);
        }

        static string MemberPathForRow(DqixInventoryRow row)
        {
            if (row == null) return "";
            string path = (row.OriginalPath ?? "").Replace('\\', '/');
            int bang = path.LastIndexOf('!');
            if (bang >= 0 && bang + 1 < path.Length) return path.Substring(bang + 1);
            return row.OriginalFilename ?? "";
        }

        byte[] ReadResourceBytes(DqixResourceSession session, DqixInventoryRow row)
        {
            if (row == null) throw new ArgumentNullException("row");
            VerifyInventoryRom(row);
            long size = session.Size(row.ResourceId);
            if (row.Size > 0 && size != row.Size)
                throw new InvalidDataException("Resource size " + size.ToString(CultureInfo.InvariantCulture) + " differs from the inventory Size " + row.Size.ToString(CultureInfo.InvariantCulture) + " for " + row.ResourceId + ".");
            if (size > DqixTextureMember.MaxMemberBytes)
                throw new InvalidDataException("Resource length " + size + " exceeds the " + DqixTextureMember.MaxMemberBytes + "-byte texture-member limit.");
            List<byte> bytes = new List<byte>((int)size);
            long offset = 0;
            while (offset < size)
            {
                int wanted = (int)Math.Min((long)DqixResourceAccess.MaxRangeBytes, size - offset);
                byte[] chunk = session.ReadRange(row.ResourceId, offset, wanted);
                if (chunk.Length == 0) break;
                bytes.AddRange(chunk);
                offset += chunk.Length;
            }
            if (bytes.Count != size) throw new InvalidDataException("Read " + bytes.Count + " of " + size + " bytes for " + row.ResourceId + ".");
            return bytes.ToArray();
        }

        void EnsureSiblingIndex()
        {
            if (Object.ReferenceEquals(siblingIndexInventory, inventory) && siblingIndex != null) return;
            Dictionary<string, List<DqixInventoryRow>> built = new Dictionary<string, List<DqixInventoryRow>>(StringComparer.Ordinal);
            if (inventory != null)
            {
                foreach (DqixInventoryRow indexed in inventory.Entries)
                {
                    if (indexed == null) continue;
                    string indexedKey = SiblingGroupKey(indexed);
                    List<DqixInventoryRow> indexedGroup;
                    if (!built.TryGetValue(indexedKey, out indexedGroup))
                    {
                        indexedGroup = new List<DqixInventoryRow>();
                        built[indexedKey] = indexedGroup;
                    }
                    indexedGroup.Add(indexed);
                }
            }
            siblingIndex = built;
            siblingIndexInventory = inventory;
        }

        List<DqixTextureMemberSource> ReadSiblingSources(DqixResourceSession session, DqixInventoryRow row)
        {
            List<DqixTextureMemberSource> sources = new List<DqixTextureMemberSource>();
            if (inventory == null || row == null) return sources;
            EnsureSiblingIndex();
            List<DqixInventoryRow> group;
            if (!siblingIndex.TryGetValue(SiblingGroupKey(row), out group)) return sources;
            foreach (DqixInventoryRow sibling in group)
            {
                if (sibling == null || Object.ReferenceEquals(sibling, row)) continue;
                if (String.Equals(sibling.ResourceId, row.ResourceId, StringComparison.Ordinal)) continue;
                if (!DqixTextureMember.IsImageMember(sibling.OriginalFilename) && !String.Equals(DqixTextureMember.ExtensionOf(sibling.OriginalFilename), ".ncer", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    if (sibling.Size > DqixTextureMember.MaxMemberBytes) continue;
                    string key = sibling.ResourceId ?? ("path:" + MemberPathForRow(sibling));
                    byte[] bytes;
                    if (!siblingByteCache.TryGetValue(key, out bytes))
                    {
                        bytes = ReadResourceBytes(session, sibling);
                        if (siblingByteCache.Count >= MaxSiblingCacheEntries) siblingByteCache.Clear();
                        siblingByteCache[key] = bytes;
                    }
                    sources.Add(new DqixTextureMemberSource(MemberPathForRow(sibling), bytes));
                }
                catch (Exception error)
                {
                    lastSiblingProblems.Add(MemberPathForRow(sibling) + ": " + error.Message);
                }
            }
            return sources;
        }

        public DqixTextureMemberPreview ReadTextureMember(DqixInventoryRow row)
        {
            if (row == null) return DqixTextureMember.Refuse("", "no inventory row given.");
            if (!DqixTextureMember.IsTextureMember(row.OriginalFilename))
                return DqixTextureMember.Refuse(row.OriginalFilename, "All Files PNG export supports texture-member formats (BNCG, BNCL, BNSC, NCGR, NCLR, BCFG).");
            DqixResourceSession session = EnsureSession();
            byte[] targetBytes = ReadResourceBytes(session, row);
            List<DqixTextureMemberSource> sources = ReadSiblingSources(session, row);
            return DqixTextureMember.Read(targetBytes, MemberPathForRow(row), sources);
        }

        public DqixCovGapExports.DqixExportRoute ConvertedExportRoute(DqixInventoryRow row)
        {
            if (row == null) return DqixCovGapExports.ResolveExportRoute("", "", "", "");
            return DqixCovGapExports.ResolveExportRoute(row.ResourceCategory, row.DetectedFormat, row.OriginalFilename, row.OriginalPath);
        }

        public bool CanExportConverted(DqixInventoryRow row)
        {
            return row != null && ConvertedExportRoute(row).Supported;
        }

        static string Sha256HexFile(string path)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder text = new StringBuilder(hash.Length * 2);
                foreach (byte value in hash) text.Append(value.ToString("x2", CultureInfo.InvariantCulture));
                return text.ToString();
            }
        }

        string TryCheckpointRomSha()
        {
            if (String.IsNullOrEmpty(workspace)) return "";
            try
            {
                Dqix.Working.CheckpointLocator.Located located = Dqix.Working.CheckpointLocator.Find(workspace);
                if (located == null || String.IsNullOrEmpty(located.Checkpoint) || !File.Exists(located.Checkpoint)) return "";
                string text = File.ReadAllText(located.Checkpoint);
                int at = text.IndexOf("\"RomSHA256\"", StringComparison.Ordinal);
                if (at < 0) return "";
                int colon = text.IndexOf(':', at);
                int q1 = colon < 0 ? -1 : text.IndexOf('"', colon + 1);
                int q2 = q1 < 0 ? -1 : text.IndexOf('"', q1 + 1);
                if (q1 < 0 || q2 < 0) return "";
                string value = text.Substring(q1 + 1, q2 - q1 - 1).Trim();
                return value.Length == 64 ? value.ToLowerInvariant() : "";
            }
            catch (Exception) { return ""; }
        }

        void VerifyInventoryRom(DqixInventoryRow row)
        {
            string label = row == null ? "(no row)" : (row.ResourceId + " (" + (row.OriginalFilename ?? "") + ")");
            if (String.IsNullOrEmpty(romPath) || !File.Exists(romPath))
                throw new InvalidDataException("No ROM is bound to this session for " + label + ".");
            if (!String.Equals(romHashPath, romPath, StringComparison.OrdinalIgnoreCase))
            {
                romHashValue = Sha256HexFile(romPath);
                romHashPath = romPath;
            }
            string expectedInventory = inventory == null ? "" : (inventory.RomSHA256 ?? "");
            if (!String.IsNullOrEmpty(expectedInventory) && !String.Equals(romHashValue, expectedInventory, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("ROM SHA-256 hash mismatch reading " + label + ": inventory expects " + expectedInventory
                    + " but " + Path.GetFileName(romPath) + " hash is " + romHashValue + ".");
            string checkpointSha = TryCheckpointRomSha();
            if (!String.IsNullOrEmpty(checkpointSha) && !String.Equals(romHashValue, checkpointSha, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("ROM SHA-256 hash mismatch reading " + label + ": the active checkpoint expects " + checkpointSha
                    + " but " + Path.GetFileName(romPath) + " hash is " + romHashValue + ".");
        }

        byte[] ReadConvertedResourceBytes(DqixResourceSession session, DqixInventoryRow row)
        {
            if (row == null) throw new ArgumentNullException("row");
            VerifyInventoryRom(row);
            long size = session.Size(row.ResourceId);
            if (row.Size > 0 && size != row.Size)
                throw new InvalidDataException("Resource size " + size.ToString(CultureInfo.InvariantCulture) + " differs from the inventory Size " + row.Size.ToString(CultureInfo.InvariantCulture) + " for " + row.ResourceId + ".");
            if (size > DqixTextureMember.MaxMemberBytes)
                throw new InvalidDataException("Resource length " + size.ToString(CultureInfo.InvariantCulture) + " exceeds the " + DqixTextureMember.MaxMemberBytes.ToString(CultureInfo.InvariantCulture) + "-byte converted-export limit.");
            List<byte> bytes = new List<byte>((int)size);
            long offset = 0;
            while (offset < size)
            {
                int wanted = (int)Math.Min((long)DqixResourceAccess.MaxRangeBytes, size - offset);
                byte[] chunk = session.ReadRange(row.ResourceId, offset, wanted);
                if (chunk.Length == 0) break;
                bytes.AddRange(chunk);
                offset += chunk.Length;
            }
            if (bytes.Count != size) throw new InvalidDataException("Read " + bytes.Count.ToString(CultureInfo.InvariantCulture) + " of " + size.ToString(CultureInfo.InvariantCulture) + " bytes for " + row.ResourceId + ".");
            return bytes.ToArray();
        }

        public DqixCovGapExports.DqixConvertedExportResult ExportConverted(DqixInventoryRow row, string destinationFolder)
        {
            DqixCovGapExports.DqixConvertedExportResult result = new DqixCovGapExports.DqixConvertedExportResult();
            if (row == null)
            {
                result.Status = "refused"; result.Message = "No row selected.";
                status.Text = "All Files: select a row before exporting converted output.";
                return result;
            }
            result.ResourceId = row.ResourceId; result.OriginalPath = row.OriginalPath;
            try
            {
                DqixCovGapExports.DqixExportRoute route = ConvertedExportRoute(row);
                result.Family = route.Family; result.Format = route.Format; result.Converter = route.Converter; result.OutputKind = route.OutputKind;
                if (!route.Supported) { result.Status = "refused"; result.Message = route.Reason; }
                else
                {
                    DqixResourceSession session = EnsureSession();
                    byte[] bytes = ReadConvertedResourceBytes(session, row);
                    List<DqixTextureMemberSource> siblings = route.Family == "texture-member" ? ReadSiblingSources(session, row) : new List<DqixTextureMemberSource>();
                    result = DqixCovGapExports.ExportConvertedRow(row.ResourceId, row.OriginalPath, row.ResourceCategory, row.DetectedFormat, row.OriginalFilename, bytes, siblings, destinationFolder, CancellationToken.None, row.SHA256);
                }
            }
            catch (Exception error) { result.Status = "refused"; result.Message = error.Message; }
            if (result.Status == "pass")
            {
                lastOpenMessage = "Converted export: " + result.Converter + " in " + result.Folder;
                status.Text = "All Files: exported converted " + result.Converter + " for " + row.OriginalFilename + " to " + result.Folder + " (" + result.Message + ").";
            }
            else status.Text = "All Files: converted export refused for " + row.OriginalFilename + ": " + result.Message;
            return result;
        }

        public DqixCovGapExports.DqixConvertedBatchResult ExportConvertedBatch(System.Collections.IEnumerable rows, string destinationFolder)
        {
            List<DqixInventoryRow> list = new List<DqixInventoryRow>();
            if (rows != null) foreach (object item in rows) { DqixInventoryRow row = item as DqixInventoryRow; if (row != null) list.Add(row); }
            return ExportConvertedBatch(list, destinationFolder, CancellationToken.None, null);
        }

        public DqixCovGapExports.DqixConvertedBatchResult ExportConvertedBatch(IEnumerable<DqixInventoryRow> rows, string destinationFolder, CancellationToken token, Action<int, int> progress)
        {
            List<DqixInventoryRow> list = new List<DqixInventoryRow>();
            if (rows != null) foreach (DqixInventoryRow row in rows) if (row != null) list.Add(row);
            DqixCovGapExports.DqixConvertedBatchResult result = new DqixCovGapExports.DqixConvertedBatchResult();
            result.Destination = destinationFolder ?? ""; result.Total = list.Count;
            if (list.Count == 0)
            {
                result.Failures.Add("No rows were selected.");
                status.Text = "All Files: " + result.Summary;
                return result;
            }
            if (list.Count > MaxBatchFiles)
            {
                result.Failures.Add("Batch refused: " + list.Count.ToString(CultureInfo.InvariantCulture) + " rows exceeds the limit of " + MaxBatchFiles.ToString(CultureInfo.InvariantCulture) + ".");
                status.Text = "All Files: " + result.Summary;
                return result;
            }
            try
            {
                using (DqixResourceSession session = DqixResourceAccess.Open(romPath))
                {
                    result = RunConvertedBatch(session, list, destinationFolder, token, progress, result);
                    status.Text = "All Files: " + result.Summary;
                    return result;
                }
            }
            catch (Exception error)
            {
                result.Failed = 1; result.Failures.Add(error.Message);
                status.Text = "All Files: " + result.Summary;
                return result;
            }
        }

        // One publication routine for the synchronous and asynchronous batch paths. It records
        // whether this operation created the destination folder, removes only paths it owns on a
        // zero-write result, and never removes a folder the user chose.
        DqixCovGapExports.DqixConvertedBatchResult RunConvertedBatch(DqixResourceSession session, List<DqixInventoryRow> list, string destinationFolder, CancellationToken token, Action<int, int> progress, DqixCovGapExports.DqixConvertedBatchResult result)
        {
            DqixExportRules.RequireNewFolder(destinationFolder);
            string folder = Path.GetFullPath(destinationFolder).TrimEnd('\\', '/');
            result.Destination = folder;
            bool createdByOperation = !Directory.Exists(folder);
            if (createdByOperation) Directory.CreateDirectory(folder);
            try
            {
                result = ExportConvertedBatchCore(session, list, folder, token, progress, result);
                if (result.Written == 0 && result.Failed == 0) CleanupEmptyBatchFolder(folder, createdByOperation, result);
                return result;
            }
            catch
            {
                CleanupEmptyBatchFolder(folder, createdByOperation, result);
                throw;
            }
        }

        DqixCovGapExports.DqixConvertedBatchResult ExportConvertedBatchCore(DqixResourceSession session, List<DqixInventoryRow> list, string folder, CancellationToken token, Action<int, int> progress, DqixCovGapExports.DqixConvertedBatchResult result)
        {
            result.ManifestPath = Path.Combine(folder, "converted-export-manifest.txt");
            HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            StringBuilder manifest = new StringBuilder();
            for (int index = 0; index < list.Count; index++)
            {
                if (token.IsCancellationRequested) { result.Cancelled = true; break; }
                DqixInventoryRow row = list[index];
                DqixCovGapExports.DqixExportRoute route = ConvertedExportRoute(row);
                DqixCovGapExports.DqixConvertedExportResult rowResult;
                try
                {
                    string relative = DqixAllFilesStore.SafeRelativePath(row);
                    if (!used.Add(relative)) throw new IOException("duplicate relative path " + relative + " in this batch.");
                    string rowFolder = Path.GetFullPath(Path.Combine(folder, relative + ".converted"));
                    if (!DqixExportRules.IsAtOrUnder(rowFolder, folder) || String.Equals(rowFolder, folder, StringComparison.OrdinalIgnoreCase)) throw new IOException("target escapes the destination folder.");
                    if (!route.Supported)
                    {
                        rowResult = new DqixCovGapExports.DqixConvertedExportResult();
                        rowResult.Status = "refused"; rowResult.ResourceId = row.ResourceId; rowResult.OriginalPath = row.OriginalPath;
                        rowResult.Family = route.Family; rowResult.Format = route.Format; rowResult.Message = route.Reason; rowResult.Folder = rowFolder;
                    }
                    else
                    {
                        byte[] bytes = ReadConvertedResourceBytes(session, row);
                        List<DqixTextureMemberSource> siblings = route.Family == "texture-member" ? ReadSiblingSources(session, row) : new List<DqixTextureMemberSource>();
                        rowResult = DqixCovGapExports.ExportConvertedRow(row.ResourceId, row.OriginalPath, row.ResourceCategory, row.DetectedFormat, row.OriginalFilename, bytes, siblings, rowFolder, token, row.SHA256);
                    }
                }
                catch (Exception error)
                {
                    rowResult = new DqixCovGapExports.DqixConvertedExportResult();
                    rowResult.Status = "refused"; rowResult.ResourceId = row.ResourceId; rowResult.OriginalPath = row.OriginalPath;
                    rowResult.Family = route.Family; rowResult.Format = route.Format; rowResult.Converter = route.Converter; rowResult.Message = error.Message;
                }
                result.Rows.Add(rowResult);
                if (rowResult.Status == "cancelled") { result.Cancelled = true; break; }
                if (rowResult.Status == "pass")
                {
                    result.Written++;
                    manifest.Append("PASS\t").Append(row.ResourceId).Append('\t').Append(rowResult.Folder).Append('\t').Append(rowResult.Converter).Append("\t").Append(String.Join(";", rowResult.Files.ToArray())).Append("\r\n");
                }
                else
                {
                    result.Refused++;
                    result.Failures.Add(row.ResourceId + ": " + rowResult.Message);
                    manifest.Append("REFUSED\t").Append(row.ResourceId).Append('\t').Append(row.OriginalPath).Append('\t').Append((rowResult.Message ?? "").Replace('\r', ' ').Replace('\n', ' ')).Append("\r\n");
                }
                if (progress != null) progress(index + 1, list.Count);
            }
            if (token.IsCancellationRequested) result.Cancelled = true;
            StringBuilder header = new StringBuilder();
            header.Append("Kind=dqix-converted-export-batch\r\n");
            header.Append("Destination=").Append(folder).Append("\r\n");
            header.Append("Status=").Append(result.Cancelled ? "cancelled" : "complete").Append("\r\n");
            header.Append("Total=").Append(result.Total.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            header.Append("Written=").Append(result.Written.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            header.Append("Refused=").Append(result.Refused.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            header.Append("Failed=").Append(result.Failed.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            header.Append("Cancelled=").Append(result.Cancelled ? "yes" : "no").Append("\r\n\r\n");
            try
            {
                File.WriteAllText(result.ManifestPath, header.ToString() + manifest.ToString(), new UTF8Encoding(false));
            }
            catch (Exception manifestError)
            {
                result.Failed++;
                result.Failures.Add("Batch manifest could not be written: " + manifestError.Message);
                result.ManifestPath = "";
            }
            return result;
        }

        static void CleanupEmptyBatchFolder(string folder, bool createdByOperation, DqixCovGapExports.DqixConvertedBatchResult result)
        {
            try
            {
                if (result != null && !String.IsNullOrEmpty(result.ManifestPath) && File.Exists(result.ManifestPath)) File.Delete(result.ManifestPath);
                if (result != null) result.ManifestPath = "";
            }
            catch (Exception) { }
            if (!createdByOperation) return;
            try
            {
                if (!String.IsNullOrEmpty(folder) && Directory.Exists(folder) && Directory.GetFileSystemEntries(folder).Length == 0) Directory.Delete(folder);
            }
            catch (Exception) { }
        }

        public bool StartExportConvertedBatch(IEnumerable<DqixInventoryRow> rows, string destinationFolder)
        {
            if (extracting || converting) return false;
            List<DqixInventoryRow> list = new List<DqixInventoryRow>();
            if (rows != null) foreach (DqixInventoryRow row in rows) if (row != null) list.Add(row);
            string destination = destinationFolder ?? "";
            if (list.Count == 0)
            {
                lastConvertedBatch = new DqixCovGapExports.DqixConvertedBatchResult { Destination = destination, Failures = { "No rows were selected." } };
                status.Text = "All Files: " + lastConvertedBatch.Summary;
                return false;
            }
            if (list.Count > MaxBatchFiles)
            {
                lastConvertedBatch = new DqixCovGapExports.DqixConvertedBatchResult { Destination = destination, Total = list.Count };
                lastConvertedBatch.Failures.Add("Batch refused: " + list.Count.ToString(CultureInfo.InvariantCulture) + " rows exceeds the limit of " + MaxBatchFiles.ToString(CultureInfo.InvariantCulture) + ".");
                status.Text = "All Files: " + lastConvertedBatch.Summary;
                return false;
            }
            string targetRom = romPath ?? "";
            converting = true;
            convertDone.Reset();
            convertCancellation = new CancellationTokenSource();
            CancellationToken token = convertCancellation.Token;
            extractProgress.Minimum = 0;
            extractProgress.Maximum = Math.Max(1, list.Count);
            extractProgress.Value = 0;
            extractProgress.Visible = true;
            cancelExtract.Text = "Cancel";
            cancelExtract.Enabled = true;
            cancelExtract.Visible = true;
            UpdateNavigationState();
            status.Text = "All Files: converting " + list.Count.ToString(CultureInfo.InvariantCulture) + " file(s) on a worker...";
            Task.Run(delegate
            {
                DqixCovGapExports.DqixConvertedBatchResult result;
                try
                {
                    using (DqixResourceSession session = DqixResourceAccess.Open(targetRom))
                    {
                        result = new DqixCovGapExports.DqixConvertedBatchResult { Destination = destination, Total = list.Count };
                        result = RunConvertedBatch(session, list, destination, token, delegate(int done, int total)
                        {
                            if (IsDisposed) return;
                            try
                            {
                                BeginInvoke((Action)delegate
                                {
                                    if (IsDisposed || !converting) return;
                                    extractProgress.Maximum = Math.Max(1, total);
                                    extractProgress.Value = Math.Max(0, Math.Min(done, extractProgress.Maximum));
                                    status.Text = "All Files: converting " + done.ToString(CultureInfo.InvariantCulture) + " of " + total.ToString(CultureInfo.InvariantCulture) + " file(s)...";
                                });
                            }
                            catch (InvalidOperationException) { }
                        }, result);
                    }
                }
                catch (Exception error)
                {
                    result = new DqixCovGapExports.DqixConvertedBatchResult { Destination = destination, Total = list.Count, Failed = 1, Failures = { error.Message } };
                    if (token.IsCancellationRequested || IsDisposed) result.Cancelled = true;
                }
                if (token.IsCancellationRequested || IsDisposed) result.Cancelled = true;
                FinishConvertedBatch(result);
            });
            return true;
        }

        void FinishConvertedBatch(DqixCovGapExports.DqixConvertedBatchResult result)
        {
            if (IsDisposed || disposingPage)
            {
                converting = false;
                lastConvertedBatch = result;
                CancellationTokenSource disposedConversion = convertCancellation;
                convertCancellation = null;
                if (disposedConversion != null) { try { disposedConversion.Dispose(); } catch (Exception) { } }
                try { convertDone.Set(); } catch (ObjectDisposedException) { }
                return;
            }
            try
            {
                BeginInvoke((Action)delegate
                {
                    if (IsDisposed) { converting = false; try { convertDone.Set(); } catch (ObjectDisposedException) { } return; }
                    converting = false;
                    lastConvertedBatch = result;
                    extractProgress.Visible = false;
                    cancelExtract.Visible = false;
                    cancelExtract.Enabled = false;
                    CancellationTokenSource finished = convertCancellation;
                    convertCancellation = null;
                    if (finished != null) { try { finished.Dispose(); } catch (Exception) { } }
                    status.Text = "All Files: " + result.Summary;
                    UpdateNavigationState();
                    try { convertDone.Set(); } catch (ObjectDisposedException) { }
                });
            }
            catch (Exception)
            {
                converting = false;
                lastConvertedBatch = result;
                try { convertDone.Set(); } catch (ObjectDisposedException) { }
            }
        }

        public bool WaitForConvertedBatch(int millisecondsTimeout)
        {
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            while (converting && watch.ElapsedMilliseconds < millisecondsTimeout)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
            return !converting;
        }

        void PromptExportConverted()
        {
            if (extracting || converting) { status.Text = "All Files: another export or extraction is already running. Select Cancel to stop it first."; return; }
            List<DqixInventoryRow> rows = SelectedRows();
            if (rows.Count == 0) { status.Text = "All Files: select one or more rows before exporting converted output."; return; }
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = rows.Count == 1 ? "Choose a new or empty folder for the converted export" : "Choose a new or empty folder for the converted batch (one folder per row plus a manifest)";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (rows.Count == 1) ExportConverted(rows[0], dialog.SelectedPath);
                else StartExportConvertedBatch(rows, dialog.SelectedPath);
            }
        }

        public string ExportTexturePng(DqixInventoryRow row, string destinationPath)
        {
            using (DqixTextureMemberPreview preview = ReadTextureMember(row))
            {
                if (!preview.Ok) throw new InvalidDataException(preview.Describe());
                string hash = DqixTextureMember.ExportPng(preview, destinationPath);
                lastOpenMessage = "Texture member PNG: " + preview.Describe();
                status.Text = "All Files: exported " + preview.Width + "x" + preview.Height + " PNG for " + preview.SourceName + " (SHA256 " + hash + ").";
                return hash;
            }
        }

        public string ExportTextureClips(DqixInventoryRow row, string destinationPath)
        {
            if (row == null) throw new ArgumentNullException("row");
            if (!String.Equals(DqixTextureMember.ExtensionOf(row.OriginalFilename), ".bcfg", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Clip-list export applies only to BCFG texture members; this row is " + row.OriginalFilename + ".");
            DqixResourceSession session = EnsureSession();
            byte[] bytes = ReadResourceBytes(session, row);
            bool decoded;
            DqixBcfgPreview preview = DqixCovGapExports.ReadBcfgDecoded(bytes, MemberPathForRow(row), out decoded);
            if (preview.Status != "ok") throw new InvalidDataException(preview.Describe());
            string format = Path.GetExtension(destinationPath ?? "").TrimStart('.').ToLowerInvariant();
            if (format != "csv" && format != "json" && format != "txt") format = "csv";
            string hash = preview.ExportClipList(destinationPath, format);
            status.Text = "All Files: exported BCFG clip list " + Path.GetFileName(destinationPath) + " (SHA256 " + hash + ").";
            return hash;
        }

        public bool IsPackageRow(DqixInventoryRow row)
        {
            return row != null && DqixPackageZip.IsPackageRow(row.ResourceCategory, row.DetectedFormat);
        }

        byte[] ReadPackageBytes(DqixResourceSession session, DqixInventoryRow row)
        {
            if (row == null) throw new ArgumentNullException("row");
            long size = session.Size(row.ResourceId);
            if (size > DqixPackageZip.MaxPackageBytes)
                throw new InvalidDataException("Package length " + size + " exceeds the " + DqixPackageZip.MaxPackageBytes + "-byte package limit.");
            List<byte> bytes = new List<byte>((int)size);
            long offset = 0;
            while (offset < size)
            {
                int wanted = (int)Math.Min((long)DqixResourceAccess.MaxRangeBytes, size - offset);
                byte[] chunk = session.ReadRange(row.ResourceId, offset, wanted);
                if (chunk.Length == 0) break;
                bytes.AddRange(chunk);
                offset += chunk.Length;
            }
            if (bytes.Count != size) throw new InvalidDataException("Read " + bytes.Count + " of " + size + " bytes for " + row.ResourceId + ".");
            return bytes.ToArray();
        }

        public string ExportPackageZip(DqixInventoryRow row, string destinationPath)
        {
            if (row == null) throw new ArgumentNullException("row");
            if (!IsPackageRow(row))
                throw new InvalidDataException("Package ZIP export supports NARC, PAC, GPC1, GPC2 and CountOffset package rows; this row is " + row.DetectedFormat + ".");
            DqixResourceSession session = EnsureSession();
            byte[] bytes = ReadPackageBytes(session, row);
            DqixPackageZipSource source = new DqixPackageZipSource();
            source.ResourceId = row.ResourceId;
            source.OriginalPath = row.OriginalPath;
            source.Format = row.DetectedFormat;
            source.Layer = row.Layer;
            source.Offset = row.Offset;
            source.SizeBytes = row.Size;
            source.ExpectedSha256 = row.SHA256;
            DqixPackageZipResult result = DqixPackageZip.ReadAndWrite(bytes, MemberPathForRow(row), row.OriginalPath, source, destinationPath);
            lastOpenMessage = "Package ZIP: " + result.Describe();
            status.Text = "All Files: exported package ZIP " + Path.GetFileName(destinationPath) + " for " + row.ResourceId + " (" + result.MemberCount + " member file(s), SHA256 " + result.ZipSHA256 + ").";
            return result.ZipSHA256;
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
            try { lastExtraction = DqixAllFilesStore.ExtractSingle(EnsureSession(), row, workspace, destinationFolder); }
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
            try { lastExtraction = DqixAllFilesStore.ExtractBatch(EnsureSession(), rows, workspace, destinationFolder, maxFiles); }
            catch (Exception error) { lastExtraction = new DqixExtractionResult { Destination = destinationFolder ?? "", Failures = { error.Message } }; }
            status.Text = "All Files: " + lastExtraction.Summary;
            return lastExtraction;
        }

        /// <summary>
        /// Starts a multi-row extraction on a worker thread with a progress bar and a Cancel button.
        /// The worker opens its own ROM session and writes the same files, counts and manifest as the
        /// synchronous ExtractBatch path.
        /// </summary>
        public bool StartExtractBatch(IEnumerable<DqixInventoryRow> rows, string destinationFolder)
        {
            if (extracting || converting) return false;
            List<DqixInventoryRow> list = new List<DqixInventoryRow>();
            if (rows != null) foreach (DqixInventoryRow row in rows) if (row != null) list.Add(row);
            string destination = destinationFolder ?? "";
            if (list.Count == 0)
            {
                lastExtraction = new DqixExtractionResult { Destination = destination, Failures = { "No rows were selected." } };
                status.Text = "All Files: " + lastExtraction.Summary;
                return false;
            }
            string targetWorkspace = workspace;
            string targetRom = romPath ?? "";
            extracting = true;
            extractDone.Reset();
            extractCancellation = new CancellationTokenSource();
            CancellationToken token = extractCancellation.Token;
            extractProgress.Minimum = 0;
            extractProgress.Maximum = Math.Max(1, list.Count);
            extractProgress.Value = 0;
            extractProgress.Visible = true;
            cancelExtract.Text = "Cancel";
            cancelExtract.Enabled = true;
            cancelExtract.Visible = true;
            UpdateNavigationState();
            status.Text = "All Files: extracting " + list.Count.ToString(CultureInfo.InvariantCulture) + " file(s) on a worker...";
            Task.Run(delegate
            {
                DqixExtractionResult result;
                try
                {
                    using (DqixResourceSession session = DqixResourceAccess.Open(targetRom))
                    {
                        result = DqixAllFilesStore.ExtractBatch(session, list, targetWorkspace, destination, MaxBatchFiles, token, delegate(int done, int total)
                        {
                            if (IsDisposed) return;
                            try
                            {
                                BeginInvoke((Action)delegate
                                {
                                    if (IsDisposed || !extracting) return;
                                    extractProgress.Maximum = Math.Max(1, total);
                                    extractProgress.Value = Math.Max(0, Math.Min(done, extractProgress.Maximum));
                                    status.Text = "All Files: extracting " + done.ToString(CultureInfo.InvariantCulture) + " of " + total.ToString(CultureInfo.InvariantCulture) + " file(s)...";
                                });
                            }
                            catch (InvalidOperationException) { }
                        });
                    }
                }
                catch (Exception error)
                {
                    result = new DqixExtractionResult { Destination = destination, Total = list.Count, Failures = { error.Message } };
                }
                FinishExtraction(result);
            });
            return true;
        }

        void FinishExtraction(DqixExtractionResult result)
        {
            if (IsDisposed) { extracting = false; try { extractDone.Set(); } catch (ObjectDisposedException) { } return; }
            try
            {
                BeginInvoke((Action)delegate
                {
                    if (IsDisposed) { extracting = false; try { extractDone.Set(); } catch (ObjectDisposedException) { } return; }
                    extracting = false;
                    lastExtraction = result;
                    extractProgress.Visible = false;
                    cancelExtract.Visible = false;
                    cancelExtract.Enabled = false;
                    CancellationTokenSource finished = extractCancellation;
                    extractCancellation = null;
                    if (finished != null) { try { finished.Dispose(); } catch (Exception) { } }
                    status.Text = "All Files: " + result.Summary;
                    UpdateNavigationState();
                    try { extractDone.Set(); } catch (ObjectDisposedException) { }
                });
            }
            catch (InvalidOperationException) { extracting = false; try { extractDone.Set(); } catch (ObjectDisposedException) { } }
        }

        public void CancelExtractBatch()
        {
            if (converting && convertCancellation != null)
            {
                try { convertCancellation.Cancel(); } catch (ObjectDisposedException) { }
                cancelExtract.Enabled = false;
                cancelExtract.Text = "Cancelling...";
                status.Text = "All Files: cancelling converted export; completed row folders are kept and the partial folder is removed...";
                return;
            }
            if (!extracting || extractCancellation == null) return;
            try { extractCancellation.Cancel(); } catch (ObjectDisposedException) { }
            cancelExtract.Enabled = false;
            cancelExtract.Text = "Cancelling...";
            status.Text = "All Files: cancelling extraction; files already written are kept...";
        }

        /// <summary>Pumps the UI message loop until the worker batch finishes. Call on the UI thread only.</summary>
        public bool WaitForExtraction(int millisecondsTimeout)
        {
            System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
            while (extracting && watch.ElapsedMilliseconds < millisecondsTimeout)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
            return !extracting;
        }

        void PromptExportTexturePng()
        {
            DqixInventoryRow row = currentRow;
            if (row == null) { status.Text = "All Files: select a texture-member row before exporting PNG."; return; }
            if (!DqixTextureMember.IsImageMember(row.OriginalFilename)) { status.Text = "All Files: the selected row is not a texture image member (BNCG, BNCL, BNSC, NCGR, NCLR)."; return; }
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Export texture member as PNG";
                dialog.Filter = "PNG image (*.png)|*.png";
                dialog.FileName = DqixTextureMember.SafeStem(row.OriginalFilename) + ".png";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { ExportTexturePng(row, dialog.FileName); }
                catch (Exception error) { status.Text = "All Files: PNG export refused: " + error.Message; }
            }
        }

        void PromptExportTextureClips()
        {
            DqixInventoryRow row = currentRow;
            if (row == null) { status.Text = "All Files: select a BCFG row before exporting its clip list."; return; }
            if (!String.Equals(DqixTextureMember.ExtensionOf(row.OriginalFilename), ".bcfg", StringComparison.OrdinalIgnoreCase))
            { status.Text = "All Files: clip-list export applies only to BCFG rows."; return; }
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Export BCFG clip list (CSV, JSON or TXT)";
                dialog.Filter = "CSV clip list (*.csv)|*.csv|JSON clip list (*.json)|*.json|Text clip list (*.txt)|*.txt";
                dialog.FileName = DqixTextureMember.SafeStem(row.OriginalFilename) + "-clips.csv";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { ExportTextureClips(row, dialog.FileName); }
                catch (Exception error) { status.Text = "All Files: clip export refused: " + error.Message; }
            }
        }

        void PromptExportPackageZip()
        {
            DqixInventoryRow row = currentRow;
            if (row == null) { status.Text = "All Files: select a package row before exporting a ZIP."; return; }
            if (!IsPackageRow(row)) { status.Text = "All Files: the selected row is not a package (NARC, PAC, GPC1, GPC2 or CountOffset)."; return; }
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Export package as ZIP (members and manifest)";
                dialog.Filter = "ZIP archive (*.zip)|*.zip";
                dialog.FileName = DqixPackageZip.SafeStem(MemberPathForRow(row)) + ".zip";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { ExportPackageZip(row, dialog.FileName); }
                catch (Exception error) { status.Text = "All Files: package ZIP export refused: " + error.Message; }
            }
        }

        void PromptExtractSelected()
        {
            if (extracting || converting) { status.Text = "All Files: an export or extraction is already running. Select Cancel to stop it first."; return; }
            List<DqixInventoryRow> rows = SelectedRows();
            if (rows.Count == 0) { status.Text = "All Files: select one or more rows before extracting."; return; }
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = rows.Count == 1 ? "Choose a folder for the extracted file" : "Choose a folder for the batch (no existing file is overwritten)";
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (rows.Count == 1) ExtractSingle(rows[0], dialog.SelectedPath);
                else StartExtractBatch(rows, dialog.SelectedPath);
            }
        }

        DqixResourceSession EnsureSession()
        {
            if (resourceSession != null && !String.Equals(resourceSessionRom, romPath ?? "", StringComparison.OrdinalIgnoreCase)) DisposeSession();
            if (resourceSession != null) return resourceSession;
            resourceSession = DqixResourceAccess.Open(romPath);
            resourceSessionRom = romPath ?? "";
            return resourceSession;
        }

        void DisposeSession()
        {
            if (resourceSession == null) return;
            try { resourceSession.Dispose(); }
            catch (IOException) { }
            resourceSession = null;
            resourceSessionRom = "";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                disposingPage = true;
                if (extractCancellation != null)
                {
                    try { extractCancellation.Cancel(); } catch (Exception) { }
                    try { extractCancellation.Dispose(); } catch (Exception) { }
                    extractCancellation = null;
                }
                extracting = false;
                if (convertCancellation != null)
                {
                    try { convertCancellation.Cancel(); } catch (Exception) { }
                }
                converting = false;
                loadVersion++;
                loading = false;
                buildingInventory = false;
                CancellationTokenSource pendingLoad = loadCancellation;
                loadCancellation = null;
                if (pendingLoad != null)
                {
                    try { pendingLoad.Cancel(); } catch (Exception) { }
                    try { pendingLoad.Dispose(); } catch (Exception) { }
                }
                DisposeSession();
                loadDone.Dispose();
                extractDone.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>
    /// Generic inspector panel for rows without a specialized viewer: original inventory metadata,
    /// bounded hex from the shared resource access path, and raw original-byte extraction. It never
    /// decodes or re-encodes anything; every byte read stays read-only.
    /// </summary>
    public sealed class DqixGenericInspectorPanel : UserControl
    {
        public const int MaxHexBytes = DqixResourceAccess.MaxRangeBytes;
        public const int DefaultHexBytes = 256;

        readonly TextBox metadataBox = new TextBox
        {
            Name = "GenericInspectorMetadata", Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill, WordWrap = false
        };
        readonly TextBox hexBox = new TextBox
        {
            Name = "GenericInspectorHex", Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
            Dock = DockStyle.Fill, WordWrap = false, Font = new Font("Consolas", 9f)
        };
        readonly TextBox infoPreview = new TextBox
        {
            Name = "GenericInspectorInfoPreview", Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Top, Height = 136, WordWrap = true, Visible = false, Font = new Font("Consolas", 9f)
        };
        readonly Label hexLabel = new Label
        {
            Name = "GenericInspectorHexLabel", Dock = DockStyle.Top, Height = 24, AutoEllipsis = true,
            Text = "Hex bytes"
        };
        readonly TextBox offsetBox = new TextBox { Name = "GenericInspectorOffset", Text = "0", Width = 100 };
        readonly TextBox lengthBox = new TextBox { Name = "GenericInspectorLength", Text = DefaultHexBytes.ToString(CultureInfo.InvariantCulture), Width = 100 };
        readonly Button showBytesButton = new Button { Name = "GenericInspectorShowBytes", Text = "Show bytes", AutoSize = true };
        readonly Button extractButton = new Button { Name = "GenericInspectorExtract", Text = "Extract original bytes...", AutoSize = true };
        readonly Label status = new Label
        {
            Name = "GenericInspectorStatus", Dock = DockStyle.Top, Height = 40, AutoEllipsis = true,
            Text = "Generic inspector: select a row to inspect metadata, bounded hex and raw original bytes."
        };

        DqixInventoryRow currentRow;
        string namedReason = "";
        string romPath = "";
        string workspacePath = "";
        DqixResourceSession resourceSession;
        string resourceSessionRom = "";
        DqixExtractionResult lastExtraction;
        bool infoPreviewShown;

        public DqixGenericInspectorPanel()
        {
            Name = "GenericInspectorPanel";
            Dock = DockStyle.Fill;
            Panel toolbar = new Panel { Name = "GenericInspectorToolbar", Dock = DockStyle.Top, Height = 32 };
            Label offsetLabel = new Label { Text = "Offset", AutoSize = true, Location = new Point(8, 8) };
            offsetBox.Location = new Point(56, 5);
            Label lengthLabel = new Label { Text = "Length", AutoSize = true, Location = new Point(168, 8) };
            lengthBox.Location = new Point(222, 5);
            showBytesButton.Location = new Point(334, 2);
            extractButton.Location = new Point(454, 2);
            toolbar.Controls.Add(offsetLabel);
            toolbar.Controls.Add(offsetBox);
            toolbar.Controls.Add(lengthLabel);
            toolbar.Controls.Add(lengthBox);
            toolbar.Controls.Add(showBytesButton);
            toolbar.Controls.Add(extractButton);
            SplitContainer split = new SplitContainer
            {
                Name = "GenericInspectorSplit", Dock = DockStyle.Fill, Orientation = Orientation.Horizontal,
                Size = new Size(600, 400), SplitterDistance = 180
            };
            split.Panel1.Controls.Add(metadataBox);
            split.Panel2.Controls.Add(hexBox);
            Controls.Add(split);
            Controls.Add(hexLabel);
            Controls.Add(infoPreview);
            Controls.Add(toolbar);
            Controls.Add(status);
            showBytesButton.Click += delegate
            {
                long offset;
                int length;
                if (!TryParseOffset(offsetBox.Text, out offset))
                {
                    SetHexError("Offset is not a whole number.");
                    return;
                }
                if (!Int32.TryParse((lengthBox.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out length))
                {
                    SetHexError("Length is not a whole number.");
                    return;
                }
                ShowBytes(offset, length);
            };
            extractButton.Click += delegate { PromptExtract(); };
        }

        public DqixInventoryRow CurrentRow { get { return currentRow; } }
        public string NamedReason { get { return namedReason; } }
        public string MetadataText { get { return metadataBox.Text; } }
        public string InformationalPreviewText { get { return infoPreview.Text; } }
        public bool InformationalPreviewVisible { get { return infoPreviewShown; } }
        public string HexText { get { return hexBox.Text; } }
        public string HexLabelText { get { return hexLabel.Text; } }
        public string StatusText { get { return status.Text; } }
        public string OffsetText { get { return offsetBox.Text; } set { offsetBox.Text = value ?? ""; } }
        public string LengthText { get { return lengthBox.Text; } set { lengthBox.Text = value ?? ""; } }
        public DqixExtractionResult LastExtraction { get { return lastExtraction; } }

        /// <summary>Show one inventory row in the generic inspector and read its first bounded bytes.</summary>
        public string ShowRow(DqixInventoryRow row, string rom, string workspace, string reason)
        {
            if (row == null) throw new ArgumentNullException("row");
            currentRow = row;
            romPath = rom ?? "";
            workspacePath = workspace ?? "";
            namedReason = reason ?? "";
            offsetBox.Text = "0";
            lengthBox.Text = DefaultHexBytes.ToString(CultureInfo.InvariantCulture);
            DqixCoverageClassification coverage = DqixCoverageClassificationRules.Classify(row, workspacePath);
            metadataBox.Text = BuildMetadata(row, namedReason, coverage);
            if (coverage.IsVerifiedEmptyPlaceholder)
            {
                infoPreviewShown = true;
                infoPreview.Text = DqixCoverageClassificationRules.InformationalPreview(coverage);
                infoPreview.Visible = true;
            }
            else
            {
                infoPreviewShown = false;
                infoPreview.Text = "";
                infoPreview.Visible = false;
            }
            ShowBytes(0, DefaultHexBytes);
            return status.Text;
        }

        static string Field(string value) { return value ?? ""; }

        static string BuildMetadata(DqixInventoryRow row, string reason, DqixCoverageClassification coverage)
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine("Generic inspector (metadata, bounded hex and raw original-byte extract)");
            text.AppendLine("ResourceId: " + Field(row.ResourceId));
            text.AppendLine("OriginalFilename: " + Field(row.OriginalFilename));
            text.AppendLine("OriginalPath: " + Field(row.OriginalPath));
            text.AppendLine("ResourceCategory: " + Field(row.ResourceCategory));
            text.AppendLine("DetectedFormat: " + Field(row.DetectedFormat));
            text.AppendLine("DetectionConfidence: " + Field(row.DetectionConfidence));
            text.AppendLine("IdentificationStatus: " + Field(row.IdentificationStatus));
            text.AppendLine("ParsingStatus: " + Field(row.ParsingStatus));
            text.AppendLine("ExtractionAvailability: " + Field(row.ExtractionAvailability));
            text.AppendLine("Layer: " + Field(row.Layer));
            text.AppendLine("SourceContainer: " + Field(row.SourceContainer));
            text.AppendLine("ParentResourceId: " + Field(row.ParentResourceId));
            text.AppendLine("Offset: " + row.Offset.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("Size: " + row.Size.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("CompressedSize: " + row.CompressedSize.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("DecompressedSize: " + row.DecompressedSize.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("ChildCount: " + row.ChildCount.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("Depth: " + row.Depth.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("SHA256: " + Field(row.SHA256));
            text.AppendLine("Signature: " + Field(row.Signature));
            text.AppendLine("ParseMessage: " + Field(row.ParseMessage));
            text.AppendLine("DuplicateOf: " + Field(row.DuplicateOf));
            text.AppendLine("WorkspacePath: " + Field(row.WorkspacePath));
            text.AppendLine("Note: " + Field(row.Note));
            if (coverage.IsVerifiedEmptyPlaceholder)
            {
                text.AppendLine("Coverage classification: empty_placeholder [" + coverage.SourceDescription + "]");
                text.AppendLine("Resource identification: " + (String.IsNullOrEmpty(coverage.Identification) ? "yes" : coverage.Identification));
                text.AppendLine("Resource understanding: " + (String.IsNullOrEmpty(coverage.Understanding) ? "yes" : coverage.Understanding));
                text.AppendLine("Visual preview: not applicable (category " + (String.IsNullOrEmpty(coverage.VisualPreview) ? "not_applicable" : coverage.VisualPreview) + ")");
                text.AppendLine("Converted export: not applicable (category " + (String.IsNullOrEmpty(coverage.ApplicableConvertedExport) ? "not_applicable" : coverage.ApplicableConvertedExport) + ")");
                text.AppendLine("Coverage exclusion: " + (String.IsNullOrEmpty(coverage.CoverageExclusion) ? "independently_verified_payload_free" : coverage.CoverageExclusion));
                text.AppendLine("Raw export: available; original bytes remain untouched and extraction stays enabled.");
                text.AppendLine("Informational preview: 16-byte event-localization placeholder; no header, no payload; little-endian u32 values 0, 16, 0, 0; exact bytes " + DqixCoverageClassificationRules.PlaceholderHex + "; no count, terminator, or reference layout is proved.");
            }
            else if (coverage.Source == "ledger" && coverage.HasCategories)
            {
                text.AppendLine("Coverage classification: " + coverage.Identity + " [" + coverage.SourceDescription + "]");
                text.AppendLine("Resource identification: " + coverage.Identification);
                text.AppendLine("Resource understanding: " + coverage.Understanding);
                text.AppendLine("Visual preview category: " + coverage.VisualPreview);
                text.AppendLine("Applicable converted export category: " + coverage.ApplicableConvertedExport);
                text.AppendLine("Coverage exclusion: " + coverage.CoverageExclusion);
                if (!String.IsNullOrEmpty(coverage.RangeOffset)) text.AppendLine("Range offset: " + coverage.RangeOffset);
            }
            text.AppendLine("Named reason: " + Field(reason));
            return text.ToString();
        }

        static bool TryParseOffset(string text, out long value)
        {
            string trimmed = (text ?? "").Trim();
            if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return Int64.TryParse(trimmed.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
            return Int64.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        public void ShowBytes(long offset, int length)
        {
            if (currentRow == null)
            {
                SetHexError("Select a row first.");
                return;
            }
            if (offset < 0)
            {
                SetHexError("Offset must not be negative.");
                return;
            }
            if (length <= 0)
            {
                SetHexError("Length must be positive.");
                return;
            }
            if (length > MaxHexBytes)
            {
                SetHexError("Range read exceeds the per-call cap of " + MaxHexBytes.ToString(CultureInfo.InvariantCulture) + " bytes.");
                return;
            }
            try
            {
                DqixResourceSession session = EnsureSession();
                long size = session.Size(currentRow.ResourceId);
                if (size != currentRow.Size)
                    throw new InvalidDataException("Resource size " + size.ToString(CultureInfo.InvariantCulture) + " differs from the inventory Size "
                        + currentRow.Size.ToString(CultureInfo.InvariantCulture) + " for " + currentRow.ResourceId + ".");
                string hex = session.ReadHexRange(currentRow.ResourceId, offset, length);
                if (hex == "(empty file)")
                {
                    hexBox.Text = hex;
                    hexLabel.Text = "Bytes at 0x" + offset.ToString("X8", CultureInfo.InvariantCulture) + ": empty (resource size 0x" + currentRow.Size.ToString("X8", CultureInfo.InvariantCulture) + ")";
                    status.Text = "Generic inspector: " + currentRow.ResourceId + " | " + hexLabel.Text;
                    return;
                }
                long remaining = currentRow.Size - offset;
                long count = Math.Min((long)length, remaining);
                if (count < 0) count = 0;
                hexBox.Text = hex;
                hexLabel.Text = "Bytes 0x" + offset.ToString("X8", CultureInfo.InvariantCulture) + "-0x"
                    + (offset + count - 1).ToString("X8", CultureInfo.InvariantCulture) + " ("
                    + count.ToString(CultureInfo.InvariantCulture) + " bytes) of 0x"
                    + currentRow.Size.ToString("X8", CultureInfo.InvariantCulture);
                status.Text = "Generic inspector: " + currentRow.ResourceId + " | " + hexLabel.Text;
            }
            catch (Exception error)
            {
                SetHexError(error.Message);
            }
        }

        void SetHexError(string message)
        {
            hexBox.Text = "Hex unavailable: " + message;
            hexLabel.Text = "No bytes read";
            status.Text = "Generic inspector: hex unavailable" + (currentRow == null ? "" : " for " + currentRow.ResourceId) + ": " + message;
        }

        public DqixExtractionResult ExtractTo(string destinationFolder)
        {
            if (currentRow == null)
            {
                lastExtraction = new DqixExtractionResult { Destination = destinationFolder ?? "" };
                lastExtraction.Failures.Add("No row selected.");
                status.Text = "Generic inspector: select a row before extracting raw bytes.";
                return lastExtraction;
            }
            try
            {
                lastExtraction = DqixAllFilesStore.ExtractSingle(EnsureSession(), currentRow, workspacePath, destinationFolder);
            }
            catch (Exception error)
            {
                lastExtraction = new DqixExtractionResult { Destination = destinationFolder ?? "" };
                lastExtraction.Failures.Add(error.Message);
            }
            status.Text = "Generic inspector: " + lastExtraction.Summary;
            return lastExtraction;
        }

        void PromptExtract()
        {
            if (currentRow == null)
            {
                status.Text = "Generic inspector: select a row before extracting raw bytes.";
                return;
            }
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Choose a folder for the original bytes of " + Field(currentRow.OriginalFilename);
                if (dialog.ShowDialog(this) == DialogResult.OK) ExtractTo(dialog.SelectedPath);
            }
        }

        DqixResourceSession EnsureSession()
        {
            if (resourceSession != null && !String.Equals(resourceSessionRom, romPath ?? "", StringComparison.OrdinalIgnoreCase)) DisposeSession();
            if (resourceSession != null) return resourceSession;
            resourceSession = DqixResourceAccess.Open(romPath);
            resourceSessionRom = romPath ?? "";
            return resourceSession;
        }

        void DisposeSession()
        {
            if (resourceSession == null) return;
            try { resourceSession.Dispose(); }
            catch (IOException) { }
            resourceSession = null;
            resourceSessionRom = "";
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) DisposeSession();
            base.Dispose(disposing);
        }
    }
}

namespace Dqix
{
    /// <summary>Compatibility entry point for callers that still name the all-files extractor without its Working namespace.</summary>
    public static class AllFilesPage
    {
        public static Working.DqixExtractionResult ExtractSingle(global::DqixResourceSession session, Working.DqixInventoryRow row, string workspace, string destinationFolder)
        {
            return Working.DqixAllFilesStore.ExtractSingle(session, row, workspace, destinationFolder);
        }
    }
}
