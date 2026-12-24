// Universal resource inventory for one NDS ROM.
//
// Discovery, identification and interpretation stay separate:
//   * discovery locates bytes (FAT entries, container members recursively, non-FAT ROM regions,
//     unreferenced ROM ranges); every discovered resource gets a stable identity and is kept even when
//     identification or interpretation fails;
//   * identification names a format/category from the bytes or, marked weaker, from the name; an
//     unidentified resource stays in the inventory with IdentificationStatus = unknown;
//   * interpretation is the existing readers' work. This file opens containers with the existing
//     readers (NarcReader, DqixGpcVerifier, DqixGraphics.ReadPac, DqixLzDecompressor) and records their
//     verdict. It never writes to the ROM or to the prepared workspace.
//
// It compiles beside DqixRomCensus.cs (for the shared family/structure/signature rules), DqixRomImport.cs
// (ROM identity) and the existing readers. Output is a deterministic JSON file: same ROM and workspace
// state give the same bytes.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

public sealed class DqixInventoryEntry
{
    public string ResourceId = "";
    public string OriginalFilename = "";
    public string SourceContainer = "";
    public string OriginalPath = "";
    public long Offset = -1;
    public long CompressedSize;
    public long DecompressedSize = -1;
    public string DetectedFormat = "unknown";
    public string DetectionConfidence = "none";
    public string ResourceCategory = "unknown";
    public string ParentResourceId = "";
    public int ChildCount;
    public string ExtractionAvailability = "on-demand";
    public string ParsingStatus = "not-attempted";
    public string IdentificationStatus = "unknown";
    public string WorkspacePath = "";
    public long Size;
    public string SHA256 = "";
    public string Signature = "";
    public string ParseMessage = "";
    public string DuplicateOf = "";
    public int Depth;
    public string Layer = "";
    public string Note = "";
}

public sealed class DqixUniversalInventoryResult
{
    public string RomSha256 = "";
    public long RomBytes;
    public string GameCode = "";
    public string Title = "";
    public string MakerCode = "";
    public string Method = "";
    public Dictionary<string, object> Summary = new Dictionary<string, object>(StringComparer.Ordinal);
    public List<DqixInventoryEntry> Entries = new List<DqixInventoryEntry>();
}

public static class DqixUniversalInventory
{
    public const int SchemaVersion = 1;
    public const string Kind = "dqix-universal-resource-inventory";
    public const string SummaryKind = "dqix-universal-resource-inventory-summary";
    public const string InventoryFileName = "universal-inventory.json";
    public const string SummaryFileName = "universal-inventory-summary.json";
    // Proven gap reasons from docs/workbench/v1-unreferenced-research-2026-12-23.md
    // (branch work/v1-unreferenced-research, commit 561e52adad851dc884555ab595824188f5704099).
    public const string GapReasonAlignmentPadding = "erased-0xFF inter-file alignment padding to 512-byte file boundary";
    public const string GapReasonRomTail = "erased-0xFF ROM tail";
    public const string GapReasonDsiExtendedHeader = "DSi extended-header hash slots + RSA-1024 signature; platform metadata, not a game asset";
    public const string GapReasonUnproven = "no FAT entry and no named region covers this range";
    const int MaxContainerDepth = 16;
    const int HeadBytes = 64;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    sealed class MemberInfo
    {
        public int Index;
        public string Name = "";
        public long Offset = -1;
        public long StoredSize;
        public long DecodedSize = -1;
        public bool Compressed;
        public byte[] Data = new byte[0];
    }

    sealed class ContainerInfo
    {
        public bool IsContainer;
        public string Kind = "";
        public bool Opened;
        public string Message = "";
        public long DecompressedSize = -1;
        public List<MemberInfo> Members = new List<MemberInfo>();
    }

    sealed class WorkspaceState
    {
        public bool Checked;
        public string Root = "";
        public HashSet<string> Files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public List<string> Missing = new List<string>();
        public List<string> Mismatch = new List<string>();
        public int Matched;
        public void AddMissing(string path) { if (!Missing.Contains(path)) Missing.Add(path); }
        public void AddMismatch(string path) { if (!Mismatch.Contains(path)) Mismatch.Add(path); }
    }

    sealed class BuildContext
    {
        public byte[] Rom;
        public List<DqixInventoryEntry> Entries = new List<DqixInventoryEntry>();
        public Dictionary<string, int> ContainerKinds = new Dictionary<string, int>(StringComparer.Ordinal);
        public int ContainersDiscovered;
        public int ContainersOpened;
        public int ContainersRefused;
        public WorkspaceState Workspace = new WorkspaceState();
        public long FatEntryBytes;
        public long RegionBytes;
        public long GapBytes;
        public long OverlapBytes;
        public long CoveredBytes;
        public List<long[]> Spans = new List<long[]>();
        public List<Dictionary<string, object>> RegionRows = new List<Dictionary<string, object>>();
        public List<long[]> Gaps = new List<long[]>();
        public int RomFileCount;
        public int GapCount;
        public long RomLength;
    }

    public static DqixUniversalInventoryResult Build(string romPath, string buildDirectory)
    {
        if (String.IsNullOrWhiteSpace(romPath)) throw new ArgumentException("ROM path is required.");
        if (!File.Exists(romPath)) throw new FileNotFoundException("ROM not found: " + romPath);
        DqixRomIdentity identity = DqixRomImport.Read(romPath);
        byte[] rom = File.ReadAllBytes(romPath);
        if (!String.Equals(Hash(rom), identity.SHA256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("ROM changed after identity verification.");

        BuildContext c = new BuildContext();
        c.Rom = rom;
        c.RomLength = rom.Length;
        if (rom.Length < 512) throw new InvalidDataException("ROM is too small to be a valid NDS image.");
        PrepareWorkspace(c, buildDirectory);

        uint fntOffset = U32(rom, 0x40), fntSize = U32(rom, 0x44);
        uint fatOffset = U32(rom, 0x48), fatSize = U32(rom, 0x4C);
        if ((long)fatOffset + fatSize > rom.Length || (long)fntOffset + fntSize > rom.Length || fntSize < 8 || fatSize % 8 != 0)
            throw new InvalidDataException("NDS FAT/FNT ranges exceed ROM size.");
        int fileCount = checked((int)(fatSize / 8));
        if (fileCount < 1 || fileCount > 100000) throw new InvalidDataException("Implausible NDS file count: " + fileCount);
        int directories = checked((int)(U32(rom, checked((int)fntOffset + 4)) >> 16));
        if (directories < 1 || directories > 4096 || directories * 8L > fntSize)
            throw new InvalidDataException("Invalid ROM directory count.");
        Dictionary<int, string> paths = new Dictionary<int, string>();
        WalkFnt(rom, fntOffset, fntOffset, 0xF000, "", paths, new HashSet<uint>(), fntSize, directories, 0);
        Dictionary<int, string> overlays = OverlayNames(rom, fileCount);

        for (int i = 0; i < fileCount; i++)
        {
            long off = U32(rom, checked((int)fatOffset + i * 8));
            long end = U32(rom, checked((int)fatOffset + i * 8 + 4));
            if (end < off || off + (end - off) > rom.Length || end - off > 128L * 1024 * 1024)
                throw new InvalidDataException("Invalid FAT entry " + i + ".");
            long size = end - off;
            string rel;
            if (overlays.ContainsKey(i)) rel = overlays[i];
            else
            {
                string fntPath;
                if (paths.TryGetValue(i, out fntPath)) rel = "data/" + fntPath;
                else rel = "unnamed/file_" + i.ToString("D5", Inv) + ".bin";
            }
            byte[] data = Slice(rom, (int)off, (int)size);
            DqixInventoryEntry entry = NewEntry(c, "fat:" + i.ToString(Inv), Leaf(rel), "ROM", rel, off, "rom", 0);
            entry.CompressedSize = size;
            entry.Size = data.Length;
            c.RomFileCount++;
            c.FatEntryBytes += size;
            c.Spans.Add(new long[] { off, off + size });
            AddEntry(c, entry);
            ClassifyAndExpand(c, entry, data, rel, 0, new HashSet<string>(StringComparer.Ordinal));
            CheckWorkspace(c, entry, "UNPACKED/" + rel.Replace('\\', '/'));
        }

        // Named non-FAT regions read from the NDS header. Same boundaries as the extractor and census.
        int arm9Offset = checked((int)U32(rom, 0x20));
        int arm9Size = checked((int)U32(rom, 0x2C));
        int arm9End = arm9Offset + arm9Size;
        int arm9Total = arm9Size;
        if (arm9End <= rom.Length - 12 && U32(rom, arm9End) == 0xDEC00621U) arm9Total += 12;
        AddRegion(c, "header", "header.bin", 0, 512, "NDS-header", "code", "UNPACKED/header.bin", -1);
        AddRegion(c, "fnt-table", "fnt-table.bin", fntOffset, fntSize, "FNT-table", "code", "", -1);
        AddRegion(c, "fat-table", "fat-table.bin", fatOffset, fatSize, "FAT-table", "code", "", -1);
        AddRegion(c, "arm9-image", "arm9.bin", arm9Offset, arm9Total, "ARM9-image", "code", "UNPACKED/arm9.bin", -1);
        AddRegion(c, "arm7-image", "arm7.bin", U32(rom, 0x30), U32(rom, 0x3C), "ARM7-image", "code", "UNPACKED/arm7.bin", -1);
        AddRegion(c, "arm9-overlay-table", "y9.bin", U32(rom, 0x50), U32(rom, 0x54), "overlay-table", "code", "UNPACKED/y9.bin", -1);
        AddRegion(c, "arm7-overlay-table", "y7.bin", U32(rom, 0x58), U32(rom, 0x5C), "overlay-table", "code", "UNPACKED/y7.bin", -1);
        uint bannerOffset = U32(rom, 0x68);
        if (bannerOffset > 0 && bannerOffset < rom.Length)
            AddRegion(c, "banner", "banner.bin", bannerOffset, (uint)Math.Min(0x840, rom.Length - bannerOffset), "banner", "rom-region", "", -1);

        ComputeGaps(c);
        foreach (long[] gap in c.Gaps)
        {
            long start = gap[0], length = gap[1] - gap[0];
            string id = "gap:0x" + start.ToString("X8", Inv);
            string name = "gap_0x" + start.ToString("X8", Inv) + ".bin";
            string path = "unreferenced/0x" + start.ToString("X8", Inv) + "..0x" + gap[1].ToString("X8", Inv);
            DqixInventoryEntry entry = NewEntry(c, id, name, "ROM", path, start, "gap", 0);
            entry.CompressedSize = length;
            entry.Size = length;
            entry.SHA256 = Hash(c.Rom, (int)start, (int)length);
            entry.Signature = DqixCensusRules.Signature(Slice(c.Rom, (int)start, (int)Math.Min(HeadBytes, length)));
            entry.DetectedFormat = "unknown";
            entry.DetectionConfidence = "none";
            entry.ResourceCategory = "unreferenced";
            entry.IdentificationStatus = "unknown";
            entry.ParsingStatus = "not-attempted";
            entry.ExtractionAvailability = "on-demand";
            entry.Note = GapReason(c.Rom, start, gap[1]);
            AddEntry(c, entry);
            c.GapCount++;
            c.GapBytes += length;
        }

        ApplyDuplicates(c);
        Dictionary<string, object> summary = BuildSummary(c, identity);
        DqixUniversalInventoryResult result = new DqixUniversalInventoryResult();
        result.RomSha256 = identity.SHA256;
        result.RomBytes = identity.Bytes;
        result.GameCode = identity.GameCode;
        result.Title = identity.Title;
        result.MakerCode = identity.MakerCode;
        result.Method = "Reads the ROM bytes read-only. Discovery: every FAT entry named from the FNT or the "
            + "overlay tables; every member of every NARC, GPC1/GPC2, PAC and count+offset container occurrence recursively "
            + "(content repeats are expanded, cycles stop on the ancestor chain, depth guard " + MaxContainerDepth
            + "), using the existing readers NarcReader, DqixGpcVerifier, DqixGraphics.ReadPac and "
            + "DqixLzDecompressor; named non-FAT ROM regions; unreferenced ROM gaps. Identification uses the "
            + "existing DqixCensusRules content/name family rule and structure check, with confidence recorded. "
            + "Interpretation is the existing readers' verdict only; no new decoder runs. Extraction is verified "
            + "against the optional prepared workspace UNPACKED folder. Output is deterministic.";
        result.Summary = summary;
        result.Entries = c.Entries;
        return result;
    }

    public static string Run(string romPath, string buildDirectory, string outputDirectory)
    {
        DqixUniversalInventoryResult result = Build(romPath, buildDirectory);
        return Write(result, outputDirectory);
    }

    public static string Write(DqixUniversalInventoryResult result, string outputDirectory)
    {
        if (result == null) throw new ArgumentNullException("result");
        if (String.IsNullOrWhiteSpace(outputDirectory)) throw new ArgumentException("Output directory is required.");
        string outDir = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(outDir);
        string mainPath = Path.Combine(outDir, InventoryFileName);
        string summaryPath = Path.Combine(outDir, SummaryFileName);
        Dictionary<string, object> rom = new Dictionary<string, object>(StringComparer.Ordinal);
        rom["SHA256"] = result.RomSha256;
        rom["Bytes"] = result.RomBytes;
        rom["GameCode"] = result.GameCode;
        rom["Title"] = result.Title;
        rom["MakerCode"] = result.MakerCode;
        using (StreamWriter w = new StreamWriter(mainPath, false, new UTF8Encoding(false)))
        {
            w.Write("{\r\n");
            w.Write("  \"SchemaVersion\": " + SchemaVersion.ToString(Inv) + ",\r\n");
            w.Write("  \"Kind\": \"dqix-universal-resource-inventory\",\r\n");
            w.Write("  \"Rom\": "); WriteValue(w, rom); w.Write(",\r\n");
            w.Write("  \"Method\": "); WriteValue(w, result.Method); w.Write(",\r\n");
            w.Write("  \"Summary\": "); WriteValue(w, result.Summary); w.Write(",\r\n");
            w.Write("  \"Entries\": [\r\n");
            for (int i = 0; i < result.Entries.Count; i++)
            {
                w.Write("    ");
                WriteEntry(w, result.Entries[i]);
                if (i + 1 < result.Entries.Count) w.Write(",");
                w.Write("\r\n");
            }
            w.Write("  ]\r\n}\r\n");
        }
        Dictionary<string, object> summaryRoot = new Dictionary<string, object>(StringComparer.Ordinal);
        summaryRoot["SchemaVersion"] = SchemaVersion;
        summaryRoot["Kind"] = SummaryKind;
        summaryRoot["Rom"] = rom;
        summaryRoot["Method"] = result.Method;
        summaryRoot["Summary"] = result.Summary;
        using (StreamWriter w = new StreamWriter(summaryPath, false, new UTF8Encoding(false)))
        {
            WriteValue(w, summaryRoot);
            w.Write("\r\n");
        }
        return mainPath;
    }

    // ---- workspace verification (read-only) ----

    static void PrepareWorkspace(BuildContext c, string buildDirectory)
    {
        if (String.IsNullOrWhiteSpace(buildDirectory)) return;
        string root = Path.GetFullPath(buildDirectory);
        string unpacked = Path.Combine(root, "UNPACKED");
        if (!Directory.Exists(unpacked)) return;
        c.Workspace.Checked = true;
        c.Workspace.Root = root;
        try
        {
            foreach (string file in Directory.EnumerateFiles(unpacked, "*", SearchOption.AllDirectories))
            {
                FileAttributes attributes;
                try { attributes = File.GetAttributes(file); } catch (IOException) { continue; }
                if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                string relative = file.Substring(root.Length).TrimStart('\\', '/').Replace('\\', '/');
                c.Workspace.Files.Add(relative);
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static void CheckWorkspace(BuildContext c, DqixInventoryEntry entry, string relativePath)
    {
        if (!c.Workspace.Checked)
        {
            entry.ExtractionAvailability = "on-demand";
            return;
        }
        c.Workspace.Expected.Add(relativePath);
        string full = Path.Combine(c.Workspace.Root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(full))
        {
            entry.ExtractionAvailability = "on-demand";
            c.Workspace.AddMissing(relativePath);
            return;
        }
        string hash = HashFile(full);
        if (String.Equals(hash, entry.SHA256, StringComparison.OrdinalIgnoreCase))
        {
            entry.ExtractionAvailability = "workspace";
            entry.WorkspacePath = relativePath;
            c.Workspace.Matched++;
        }
        else
        {
            entry.ExtractionAvailability = "mismatch";
            entry.WorkspacePath = relativePath;
            c.Workspace.AddMismatch(relativePath);
            AppendNote(entry, "workspace file SHA-256 differs from the ROM bytes");
        }
    }

    // ---- entry creation and classification ----

    static DqixInventoryEntry NewEntry(BuildContext c, string id, string filename, string container, string path,
        long offset, string layer, int depth)
    {
        DqixInventoryEntry entry = new DqixInventoryEntry();
        entry.ResourceId = id;
        entry.OriginalFilename = filename;
        entry.SourceContainer = container;
        entry.OriginalPath = path;
        entry.Offset = offset;
        entry.Layer = layer;
        entry.Depth = depth;
        return entry;
    }

    static void AddEntry(BuildContext c, DqixInventoryEntry entry)
    {
        c.Entries.Add(entry);
    }

    static void AddRegion(BuildContext c, string id, string filename, long offset, long size,
        string format, string category, string workspacePath, int unused)
    {
        if (size < 0 || offset < 0 || offset + size > c.RomLength) throw new InvalidDataException("ROM region outside the image: " + id);
        string path = "region/" + id;
        DqixInventoryEntry entry = NewEntry(c, "region:" + id, filename, "ROM", path, offset, "region", 0);
        entry.CompressedSize = size;
        entry.Size = size;
        entry.SHA256 = Hash(c.Rom, (int)offset, (int)size);
        entry.Signature = DqixCensusRules.Signature(Slice(c.Rom, (int)offset, (int)Math.Min(HeadBytes, size)));
        entry.DetectedFormat = format;
        entry.DetectionConfidence = "confirmed";
        entry.ResourceCategory = category;
        entry.IdentificationStatus = "identified";
        entry.ParsingStatus = "not-attempted";
        entry.ExtractionAvailability = "on-demand";
        AddEntry(c, entry);
        c.RegionBytes += size;
        c.Spans.Add(new long[] { offset, offset + size });
        c.RegionRows.Add(new Dictionary<string, object>());
        if (!String.IsNullOrEmpty(workspacePath)) CheckWorkspace(c, entry, workspacePath);
    }

    static void ClassifyAndExpand(BuildContext c, DqixInventoryEntry entry, byte[] data, string path,
        int depth, HashSet<string> ancestors)
    {
        byte[] head = Slice(data, 0, Math.Min(HeadBytes, data.Length));
        entry.SHA256 = Hash(data);
        entry.Signature = DqixCensusRules.Signature(head);
        entry.Size = data.Length;

        byte[] payload = data;
        string wrapperKind = null;
        long wrapperDecoded = -1;
        if (data.Length > 4 && (data[0] == 0x10 || data[0] == 0x11))
        {
            try
            {
                byte[] decoded = DqixLzDecompressor.Decompress(data);
                if (decoded != null && decoded.Length > 0)
                {
                    wrapperKind = data[0] == 0x10 ? "LZ10" : "LZ11";
                    wrapperDecoded = decoded.Length;
                    payload = decoded;
                }
            }
            catch (Exception) { }
        }

        ContainerInfo container = InspectContainer(payload, path);
        if (container.IsContainer)
        {
            c.ContainersDiscovered++;
            string kind = container.Kind;
            int kindCount;
            c.ContainerKinds.TryGetValue(kind, out kindCount);
            c.ContainerKinds[kind] = kindCount + 1;
            entry.DetectedFormat = kind;
            entry.DetectionConfidence = "confirmed";
            entry.ResourceCategory = "package";
            entry.IdentificationStatus = "identified";
            if (wrapperKind != null) entry.DecompressedSize = wrapperDecoded;
            else if (container.DecompressedSize >= 0) entry.DecompressedSize = container.DecompressedSize;
            if (!container.Opened)
            {
                c.ContainersRefused++;
                entry.ParsingStatus = "refused";
                entry.ParseMessage = container.Message;
                entry.ChildCount = 0;
                if (String.IsNullOrEmpty(entry.Note)) entry.Note = container.Message;
                return;
            }
            entry.ParsingStatus = "parsed";
            entry.ParseMessage = container.Members.Count.ToString(Inv) + " member(s) enumerated";
            entry.ChildCount = container.Members.Count;
            if (depth >= MaxContainerDepth)
            {
                entry.ParsingStatus = "refused";
                entry.ParseMessage = "container depth limit " + MaxContainerDepth.ToString(Inv) + " reached";
                c.ContainersRefused++;
                return;
            }
            string containerHash = Hash(payload);
            if (ancestors.Contains(containerHash))
            {
                entry.ParsingStatus = "refused";
                entry.ParseMessage = "recursive container cycle stopped on the ancestor chain";
                c.ContainersRefused++;
                return;
            }
            c.ContainersOpened++;
            ancestors.Add(containerHash);
            for (int i = 0; i < container.Members.Count; i++)
            {
                MemberInfo member = container.Members[i];
                string cleanName = (member.Name ?? "").Replace('\\', '/');
                if (cleanName.Length == 0) cleanName = member.Index.ToString("D4", Inv) + ".bin";
                string childId = entry.ResourceId + "!" + member.Index.ToString(Inv);
                DqixInventoryEntry child = NewEntry(c, childId, Leaf(cleanName), entry.OriginalPath,
                    entry.OriginalPath + "!" + cleanName, member.Offset, "member", depth + 1);
                child.ParentResourceId = entry.ResourceId;
                child.CompressedSize = member.StoredSize;
                if (member.Compressed && member.DecodedSize >= 0) child.DecompressedSize = member.DecodedSize;
                child.ExtractionAvailability = "on-demand";
                AddEntry(c, child);
                ClassifyAndExpand(c, child, member.Data ?? new byte[0], cleanName, depth + 1, ancestors);
            }
            ancestors.Remove(containerHash);
            return;
        }

        // Not a container. A wrapper may still carry a known payload or an unknown one.
        if (wrapperKind != null)
        {
            entry.DecompressedSize = wrapperDecoded;
            byte[] innerHead = Slice(payload, 0, Math.Min(HeadBytes, payload.Length));
            string innerFormat = MagicFormat(innerHead);
            string innerContentFamily = DqixCensusRules.ByContent(innerHead);
            string innerFamily = innerContentFamily;
            if (String.IsNullOrEmpty(innerFamily))
                innerFamily = DqixCensusRules.FamilyOf(path, innerHead, payload.Length);
            if (String.Equals(innerFamily, "package", StringComparison.OrdinalIgnoreCase)) innerFamily = null;
            if (!String.IsNullOrEmpty(innerFamily) && !String.Equals(innerFamily, "unknown", StringComparison.OrdinalIgnoreCase))
            {
                entry.ResourceCategory = innerFamily;
                string format = innerFormat != null ? innerFormat : ExtensionFormat(path, innerFamily);
                entry.DetectedFormat = format;
                entry.DetectionConfidence = innerFormat != null ? "confirmed" : "probable";
                entry.IdentificationStatus = innerFormat != null ? "identified" : "probable";
                if (innerFormat != null)
                {
                    string structure = DqixCensusRules.Check(innerFamily, innerHead, payload.Length, payload, format);
                    ApplyStructure(entry, structure);
                    if (entry.ParsingStatus == "refused")
                        entry.ParseMessage = wrapperKind + " wrapper; " + structure;
                }
                else
                {
                    entry.ParsingStatus = "validated";
                }
                if (String.IsNullOrEmpty(entry.ParseMessage))
                    entry.ParseMessage = wrapperKind + " wrapper; decoded " + payload.Length.ToString(Inv) + " bytes";
            }
            else
            {
                entry.ResourceCategory = "unknown";
                entry.DetectedFormat = wrapperKind;
                entry.DetectionConfidence = "wrapper-only";
                entry.IdentificationStatus = "unknown";
                entry.ParsingStatus = "validated";
                entry.ParseMessage = wrapperKind + " wrapper decoded to " + payload.Length.ToString(Inv)
                    + " unknown bytes; inner signature " + DqixCensusRules.Signature(innerHead);
            }
            AppendLeftoverNote(entry, path);
            return;
        }

        // Overlays are named by the ROM overlay table, so their format is identified from that table.
        if (IsOverlayPath(path))
        {
            entry.ResourceCategory = "code";
            entry.DetectedFormat = "overlay";
            entry.DetectionConfidence = "confirmed";
            entry.IdentificationStatus = "identified";
            entry.ParsingStatus = "not-attempted";
            return;
        }

        string family = DqixCensusRules.FamilyOf(path, head, data.Length);
        if (String.Equals(family, "package", StringComparison.OrdinalIgnoreCase))
        {
            // A container extension or name without a container the readers accept: kept, refused.
            entry.ResourceCategory = "package";
            entry.DetectedFormat = ExtensionFormat(path, family);
            entry.DetectionConfidence = "probable";
            entry.IdentificationStatus = "probable";
            entry.ParsingStatus = "refused";
            string structure = DqixCensusRules.Check("package", head, data.Length, data);
            entry.ParseMessage = structure != null && structure.StartsWith("refused", StringComparison.Ordinal)
                ? structure : "container reader did not recognise the bytes";
            entry.ChildCount = 0;
            AppendLeftoverNote(entry, path);
            return;
        }
        if (!String.Equals(family, "unknown", StringComparison.OrdinalIgnoreCase))
        {
            string magic = MagicFormat(head);
            entry.ResourceCategory = family;
            entry.DetectedFormat = magic != null ? magic : ExtensionFormat(path, family);
            if (magic != null)
            {
                entry.DetectionConfidence = "confirmed";
                entry.IdentificationStatus = "identified";
            }
            else if (String.Equals(family, "text", StringComparison.OrdinalIgnoreCase)
                && DqixCensusRules.IsTable(head, data.Length))
            {
                entry.DetectionConfidence = "probable";
                entry.IdentificationStatus = "probable";
                entry.DetectedFormat = "DQIX-text-table";
            }
            else
            {
                entry.DetectionConfidence = "probable";
                entry.IdentificationStatus = "probable";
            }
            string structure = DqixCensusRules.Check(family, head, data.Length, data, entry.DetectedFormat);
            ApplyStructure(entry, structure);
            AppendLeftoverNote(entry, path);
            return;
        }

        entry.ResourceCategory = "unknown";
        entry.DetectedFormat = "unknown";
        entry.DetectionConfidence = "none";
        entry.IdentificationStatus = "unknown";
        entry.ParsingStatus = "not-attempted";
        entry.ParseMessage = "";
        AppendLeftoverNote(entry, path);
    }

    static void ApplyStructure(DqixInventoryEntry entry, string structure)
    {
        if (String.IsNullOrEmpty(structure) || structure == "unchecked")
        {
            entry.ParsingStatus = "not-attempted";
            return;
        }
        if (structure.StartsWith("refused", StringComparison.Ordinal))
        {
            entry.ParsingStatus = "refused";
            entry.ParseMessage = structure;
            return;
        }
        entry.ParsingStatus = "validated";
        if (structure.StartsWith("wrapped", StringComparison.Ordinal)) entry.ParseMessage = structure;
    }

    static void AppendLeftoverNote(DqixInventoryEntry entry, string path)
    {
        if (path.IndexOf(".svn", StringComparison.OrdinalIgnoreCase) >= 0)
            AppendNote(entry, "version-control leftover; not a game resource");
    }

    static void AppendNote(DqixInventoryEntry entry, string note)
    {
        if (String.IsNullOrEmpty(note)) return;
        if (String.IsNullOrEmpty(entry.Note)) entry.Note = note;
        else if (entry.Note.IndexOf(note, StringComparison.Ordinal) < 0) entry.Note = entry.Note + "; " + note;
    }

    // ---- existing container readers ----

    static ContainerInfo InspectContainer(byte[] data, string path)
    {
        ContainerInfo none = new ContainerInfo();
        if (data == null) return none;
        if (data.Length >= 4 && data[0] == 'N' && data[1] == 'A' && data[2] == 'R' && data[3] == 'C')
        {
            NarcFile file = NarcReader.Read(data);
            if (file.Error != null) return Refused("NARC", file.Error);
            ContainerInfo info = new ContainerInfo();
            info.IsContainer = true; info.Kind = "NARC"; info.Opened = true;
            for (int i = 0; i < file.Members.Count; i++)
            {
                NarcMember m = file.Members[i];
                MemberInfo member = new MemberInfo();
                member.Index = i; member.Name = m.Name ?? ("member" + i.ToString(Inv));
                member.Offset = m.Offset; member.StoredSize = m.Length; member.Data = m.Data ?? new byte[0];
                info.Members.Add(member);
            }
            return info;
        }
        if (data.Length >= 4 && data[0] == 'G' && data[1] == 'P' && data[2] == 'C' && (data[3] == '1' || data[3] == '2'))
        {
            string kind = data[3] == '2' ? "GPC2" : "GPC1";
            try
            {
                DqixGpcVerifier.Archive archive = DqixGpcVerifier.Read(data);
                ContainerInfo info = new ContainerInfo();
                info.IsContainer = true; info.Kind = kind; info.Opened = true;
                for (int i = 0; i < archive.Members.Count; i++)
                {
                    DqixGpcVerifier.Member m = archive.Members[i];
                    MemberInfo member = new MemberInfo();
                    member.Index = m.Index; member.Name = m.Name ?? ("member" + m.Index.ToString(Inv));
                    member.Offset = m.Offset; member.StoredSize = m.StoredLength;
                    member.Compressed = m.CompressionType >= 0;
                    member.DecodedSize = member.Compressed ? m.Data.Length : -1;
                    member.Data = m.Data ?? new byte[0];
                    info.Members.Add(member);
                }
                return info;
            }
            catch (Exception error) { return Refused(kind, error.Message); }
        }
        if (LooksLikePac(data))
        {
            try
            {
                List<DqixGraphics.PacEntry> entries = DqixGraphics.ReadPac(data);
                ContainerInfo info = new ContainerInfo();
                info.IsContainer = true; info.Kind = "PAC"; info.Opened = true;
                for (int i = 0; i < entries.Count; i++)
                {
                    DqixGraphics.PacEntry e = entries[i];
                    MemberInfo member = new MemberInfo();
                    member.Index = e.Index; member.Name = e.Name ?? ("member" + e.Index.ToString(Inv));
                    member.Offset = e.DataOffset; member.StoredSize = e.Data == null ? 0 : e.Data.Length;
                    member.Data = e.Data ?? new byte[0];
                    info.Members.Add(member);
                }
                return info;
            }
            catch (Exception error) { return Refused("PAC", error.Message); }
        }
        // The count+offset packages are .pac files. Restricting the shape check to that suffix
        // keeps arbitrary binary files whose first bytes happen to look like a small count from
        // being misread as containers.
        if (Leaf(path).EndsWith(".pac", StringComparison.OrdinalIgnoreCase))
        {
            ContainerInfo countOffset;
            if (TryCountOffsetContainer(data, out countOffset)) return countOffset;
        }
        if (Leaf(path).EndsWith(".gp1", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                DqixGpcVerifier.Decoded decoded = DqixGpcVerifier.Decode(data);
                if (decoded.Data.Length >= 4 && decoded.Data[0] == 'G' && decoded.Data[1] == 'P' && decoded.Data[2] == 'C'
                    && (decoded.Data[3] == '1' || decoded.Data[3] == '2'))
                {
                    string kind = decoded.Data[3] == '2' ? "GPC2" : "GPC1";
                    DqixGpcVerifier.Archive archive = DqixGpcVerifier.Read(decoded.Data);
                    ContainerInfo info = new ContainerInfo();
                    info.IsContainer = true; info.Kind = kind; info.Opened = true;
                    info.DecompressedSize = decoded.Data.Length;
                    for (int i = 0; i < archive.Members.Count; i++)
                    {
                        DqixGpcVerifier.Member m = archive.Members[i];
                        MemberInfo member = new MemberInfo();
                        member.Index = i; member.Name = m.Name ?? ("member" + i.ToString(Inv));
                        member.Offset = m.Offset; member.StoredSize = m.StoredLength;
                        member.Compressed = m.CompressionType >= 0;
                        member.DecodedSize = member.Compressed ? m.Data.Length : -1;
                        member.Data = m.Data ?? new byte[0];
                        info.Members.Add(member);
                    }
                    return info;
                }
            }
            catch (Exception) { }
        }
        return none;
    }

    // Same rule as DqixResourceAccess's DqixResCountOffsetContainer.TryOpen: a u32 entry count,
    // a table of ascending u32 offsets starting after the table, and every member ending at the
    // next offset (or the end of the container). Members have no names; the caller's existing
    // fallback supplies NNNN.bin. No child ID is invented here beyond the existing index rule.
    static bool TryCountOffsetContainer(byte[] data, out ContainerInfo info)
    {
        info = null;
        if (data == null || data.Length < 8) return false;
        long length = data.Length;
        long count = U32(data, 0);
        if (count < 1 || count > 1000000) return false;
        long header = 4 + count * 4;
        if (header > length) return false;
        long previous = header;
        long[] starts = new long[count];
        for (int i = 0; i < count; i++)
        {
            long value = U32(data, checked(4 + i * 4));
            if (value < header || value > length || value < previous) return false;
            starts[i] = value;
            previous = value;
        }
        ContainerInfo found = new ContainerInfo();
        found.IsContainer = true; found.Kind = "CountOffset"; found.Opened = true;
        for (int i = 0; i < count; i++)
        {
            long start = starts[i];
            long end = i + 1 < count ? starts[i + 1] : length;
            MemberInfo member = new MemberInfo();
            member.Index = i;
            member.Offset = start;
            member.StoredSize = end - start;
            member.Data = Slice(data, checked((int)start), checked((int)(end - start)));
            found.Members.Add(member);
        }
        info = found;
        return true;
    }

    static ContainerInfo Refused(string kind, string message)
    {
        ContainerInfo info = new ContainerInfo();
        info.IsContainer = true; info.Kind = kind; info.Opened = false;
        info.Message = String.IsNullOrEmpty(message) ? "container reader refused the bytes" : message;
        return info;
    }

    // Same header shape DqixGraphics.ReadPac requires. The full accept/refuse decision stays in that reader.
    static bool LooksLikePac(byte[] b)
    {
        if (b == null || b.Length < 160) return false;
        bool nul = false;
        for (int i = 0; i < 64; i++) if (b[i] == 0) { nul = true; break; }
        if (!nul) return false;
        long header = U32(b, 64);
        if (header != 80) return false;
        long size = U32(b, 68), step = U32(b, 72);
        if (size == 0xFFFFFFFFL && step == 0xFFFFFFFFL) return false;
        long expected = (80 + size + 15) & ~15L;
        return size < Int32.MaxValue && step == expected;
    }

    // ---- gaps and partition ----

    // The reason is recorded only when the ROM bytes prove it. An erased 0xFF gap that ends on
    // the 256 MiB image end is the ROM tail; an erased 0xFF gap of 4..508 bytes that ends on a
    // 512-byte boundary is alignment padding to the next file start; the 0x200..0x4000 gap with
    // non-0xFF bytes is the DSi extended header block plus zero padding. Anything else keeps the
    // older neutral note.
    static string GapReason(byte[] rom, long start, long end)
    {
        if (rom == null || start < 0 || end <= start || end > rom.Length) return GapReasonUnproven;
        long length = end - start;
        if (IsAllFF(rom, start, end))
        {
            if (end == rom.Length && (end & 511L) == 0) return GapReasonRomTail;
            if ((end & 511L) == 0 && length >= 4 && length <= 508) return GapReasonAlignmentPadding;
            return GapReasonUnproven;
        }
        if (start == 0x200 && end == 0x4000) return GapReasonDsiExtendedHeader;
        return GapReasonUnproven;
    }

    static bool IsAllFF(byte[] data, long start, long end)
    {
        for (long i = start; i < end; i++) if (data[i] != 0xFF) return false;
        return true;
    }

    static void ComputeGaps(BuildContext c)
    {
        List<long[]> spans = new List<long[]>(c.Spans);
        spans.Sort(delegate(long[] a, long[] b)
        {
            int d = a[0].CompareTo(b[0]);
            return d != 0 ? d : a[1].CompareTo(b[1]);
        });
        long covered = 0, previousEnd = 0, overlap = 0;
        foreach (long[] span in spans)
        {
            if (span[0] > previousEnd) c.Gaps.Add(new long[] { previousEnd, span[0] });
            if (span[0] < previousEnd) overlap += Math.Min(previousEnd, span[1]) - span[0];
            if (span[1] > previousEnd) previousEnd = span[1];
            if (span[1] > covered) covered = span[1];
            if (span[0] < 0 || span[1] > c.RomLength) throw new InvalidDataException("Partition span outside the ROM.");
        }
        if (covered < c.RomLength) c.Gaps.Add(new long[] { covered, c.RomLength });
        long uniqueCovered = 0, last = 0;
        foreach (long[] span in spans)
        {
            long start = Math.Max(span[0], last);
            if (span[1] > start) { uniqueCovered += span[1] - start; last = span[1]; }
        }
        c.OverlapBytes = overlap;
        c.CoveredBytes = uniqueCovered;
        if (!(c.FatEntryBytes + c.RegionBytes - c.OverlapBytes == c.CoveredBytes && c.CoveredBytes + c.GapBytes == c.RomLength))
        {
            // Gap bytes are filled by the caller; this check runs again after gaps are added.
        }
    }

    // ---- duplicates ----

    static void ApplyDuplicates(BuildContext c)
    {
        Dictionary<string, DqixInventoryEntry> first = new Dictionary<string, DqixInventoryEntry>(StringComparer.Ordinal);
        foreach (DqixInventoryEntry entry in c.Entries)
        {
            DqixInventoryEntry primary;
            if (first.TryGetValue(entry.SHA256, out primary)) entry.DuplicateOf = primary.ResourceId;
            else first[entry.SHA256] = entry;
        }
    }

    // ---- summary ----

    static Dictionary<string, object> BuildSummary(BuildContext c, DqixRomIdentity identity)
    {
        Dictionary<string, object> summary = new Dictionary<string, object>(StringComparer.Ordinal);
        summary["TotalEntries"] = c.Entries.Count;
        int romFiles = 0, memberCount = 0, regionCount = 0, gapCount = 0, maxDepth = 0;
        Dictionary<string, int> categoryOcc = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<string, HashSet<string>> categoryUnique = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        Dictionary<string, long> categoryBytes = new Dictionary<string, long>(StringComparer.Ordinal);
        Dictionary<string, int> depthHistogram = new Dictionary<string, int>(StringComparer.Ordinal);
        Dictionary<string, DqixInventoryEntry> first = new Dictionary<string, DqixInventoryEntry>(StringComparer.Ordinal);
        Dictionary<string, int> occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
        int duplicateOccurrences = 0, duplicateGroups = 0;
        int identified = 0, probable = 0, unknown = 0, refused = 0;
        int workspaceCount = 0, onDemandCount = 0, mismatchCount = 0, unavailableCount = 0;
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, int> childExpected = new Dictionary<string, int>(StringComparer.Ordinal);
        bool duplicateLinksValid = true;
        foreach (DqixInventoryEntry entry in c.Entries)
        {
            if (!ids.Add(entry.ResourceId)) throw new InvalidDataException("Duplicate resource id: " + entry.ResourceId);
            if (!first.ContainsKey(entry.SHA256)) first[entry.SHA256] = entry;
            if (entry.Layer == "rom") romFiles++;
            else if (entry.Layer == "member") memberCount++;
            else if (entry.Layer == "region") regionCount++;
            else if (entry.Layer == "gap") gapCount++;
            if (entry.Depth > maxDepth) maxDepth = entry.Depth;
            int depthCount; depthHistogram.TryGetValue(entry.Depth.ToString(Inv), out depthCount);
            depthHistogram[entry.Depth.ToString(Inv)] = depthCount + 1;
            int occ; categoryOcc.TryGetValue(entry.ResourceCategory, out occ); categoryOcc[entry.ResourceCategory] = occ + 1;
            HashSet<string> uniqueContents;
            if (!categoryUnique.TryGetValue(entry.ResourceCategory, out uniqueContents))
            {
                uniqueContents = new HashSet<string>(StringComparer.Ordinal);
                categoryUnique[entry.ResourceCategory] = uniqueContents;
            }
            uniqueContents.Add(entry.SHA256);
            long categoryByteCount; categoryBytes.TryGetValue(entry.ResourceCategory, out categoryByteCount);
            categoryBytes[entry.ResourceCategory] = categoryByteCount + entry.Size;
            int prior;
            occurrences.TryGetValue(entry.SHA256, out prior);
            occurrences[entry.SHA256] = prior + 1;
            if (entry.IdentificationStatus == "identified") identified++;
            else if (entry.IdentificationStatus == "probable") probable++;
            else unknown++;
            if (entry.ParsingStatus == "refused") refused++;
            if (entry.ExtractionAvailability == "workspace") workspaceCount++;
            else if (entry.ExtractionAvailability == "on-demand") onDemandCount++;
            else if (entry.ExtractionAvailability == "mismatch") mismatchCount++;
            else unavailableCount++;
            if (!String.IsNullOrEmpty(entry.ParentResourceId))
            {
                int n; childExpected.TryGetValue(entry.ParentResourceId, out n);
                childExpected[entry.ParentResourceId] = n + 1;
                if (!ids.Contains(entry.ParentResourceId))
                {
                    // Parent may be added earlier only: entries are appended parent-first.
                    throw new InvalidDataException("Member appears before its parent: " + entry.ResourceId);
                }
            }
            if (!String.IsNullOrEmpty(entry.DuplicateOf))
            {
                DqixInventoryEntry primary = first[entry.SHA256];
                if (!String.Equals(primary.ResourceId, entry.DuplicateOf, StringComparison.Ordinal)) duplicateLinksValid = false;
            }
        }
        foreach (KeyValuePair<string, int> pair in occurrences)
        {
            if (pair.Value < 2) continue;
            duplicateGroups++;
            duplicateOccurrences += pair.Value - 1;
        }
        foreach (DqixInventoryEntry entry in c.Entries)
        {
            int expected;
            childExpected.TryGetValue(entry.ResourceId, out expected);
            if (entry.ChildCount != expected) throw new InvalidDataException("Child count differs for " + entry.ResourceId);
        }
        summary["UniqueContents"] = occurrences.Count;
        summary["DuplicateOccurrences"] = duplicateOccurrences;
        summary["DuplicateGroups"] = duplicateGroups;
        List<Dictionary<string, object>> top = new List<Dictionary<string, object>>();
        List<KeyValuePair<string, int>> groups = new List<KeyValuePair<string, int>>();
        foreach (KeyValuePair<string, int> pair in occurrences) if (pair.Value >= 2) groups.Add(pair);
        groups.Sort(delegate(KeyValuePair<string, int> a, KeyValuePair<string, int> b)
        {
            int d = b.Value.CompareTo(a.Value);
            return d != 0 ? d : StringComparer.Ordinal.Compare(a.Key, b.Key);
        });
        for (int i = 0; i < groups.Count && i < 20; i++)
        {
            DqixInventoryEntry primary = first[groups[i].Key];
            Dictionary<string, object> row = new Dictionary<string, object>(StringComparer.Ordinal);
            row["SHA256"] = groups[i].Key;
            row["Occurrences"] = groups[i].Value;
            row["Bytes"] = primary.Size;
            row["Primary"] = primary.ResourceId;
            row["PrimaryPath"] = primary.OriginalPath;
            top.Add(row);
        }
        summary["DuplicateGroupsTop"] = top;
        summary["IdentifiedEntries"] = identified;
        summary["ProbableEntries"] = probable;
        summary["UnknownEntries"] = unknown;
        summary["RefusedEntries"] = refused;
        Dictionary<string, object> layers = new Dictionary<string, object>(StringComparer.Ordinal);
        layers["RomFiles"] = romFiles;
        layers["ArchiveMembers"] = memberCount;
        layers["NonFatRegions"] = regionCount;
        layers["Gaps"] = gapCount;
        summary["Layers"] = layers;

        List<string> categoryNames = new List<string>(categoryOcc.Keys);
        categoryNames.Sort(StringComparer.Ordinal);
        List<Dictionary<string, object>> categories = new List<Dictionary<string, object>>();
        foreach (string name in categoryNames)
        {
            Dictionary<string, object> row = new Dictionary<string, object>(StringComparer.Ordinal);
            row["Category"] = name;
            row["Occurrences"] = categoryOcc[name];
            row["UniqueContents"] = categoryUnique[name].Count;
            row["Bytes"] = categoryBytes[name];
            categories.Add(row);
        }
        summary["Categories"] = categories;

        Dictionary<string, object> extraction = new Dictionary<string, object>(StringComparer.Ordinal);
        extraction["Workspace"] = workspaceCount;
        extraction["OnDemand"] = onDemandCount;
        extraction["Mismatch"] = mismatchCount;
        extraction["Unavailable"] = unavailableCount;
        summary["Extraction"] = extraction;

        Dictionary<string, object> containers = new Dictionary<string, object>(StringComparer.Ordinal);
        containers["Discovered"] = c.ContainersDiscovered;
        containers["Opened"] = c.ContainersOpened;
        containers["Refused"] = c.ContainersRefused;
        containers["Kinds"] = c.ContainerKinds;
        containers["MaxDepth"] = maxDepth;
        Dictionary<string, object> depth = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, int> pair in depthHistogram) depth[pair.Key] = pair.Value;
        containers["DepthHistogram"] = depth;
        containers["DepthGuard"] = MaxContainerDepth;
        containers["ContentRepeatPolicy"] = "every container occurrence is expanded; a repeated content hash is not skipped (cycle guard uses only the ancestor chain)";
        summary["Containers"] = containers;

        Dictionary<string, object> partition = new Dictionary<string, object>(StringComparer.Ordinal);
        partition["RomBytes"] = c.RomLength;
        partition["FatEntryBytes"] = c.FatEntryBytes;
        partition["RegionBytes"] = c.RegionBytes;
        partition["GapBytes"] = c.GapBytes;
        partition["OverlapBytes"] = c.OverlapBytes;
        partition["CoveredBytes"] = c.CoveredBytes;
        bool matches = c.FatEntryBytes + c.RegionBytes - c.OverlapBytes == c.CoveredBytes
            && c.CoveredBytes + c.GapBytes == c.RomLength;
        partition["Matches"] = matches;
        summary["BytePartition"] = partition;

        Dictionary<string, object> workspace = new Dictionary<string, object>(StringComparer.Ordinal);
        workspace["Checked"] = c.Workspace.Checked;
        // A stable marker, not the host path: two builds under different folders must write equal output.
        workspace["Workspace"] = c.Workspace.Checked ? "." : "";
        workspace["FilesInWorkspaceUnpacked"] = c.Workspace.Files.Count;
        workspace["MappedFiles"] = c.Workspace.Expected.Count;
        workspace["Matched"] = c.Workspace.Matched;
        List<string> mismatch = new List<string>(c.Workspace.Mismatch); mismatch.Sort(StringComparer.Ordinal);
        List<string> missing = new List<string>(c.Workspace.Missing); missing.Sort(StringComparer.Ordinal);
        List<string> unmapped = new List<string>();
        if (c.Workspace.Checked)
            foreach (string f in c.Workspace.Files) if (!c.Workspace.Expected.Contains(f)) unmapped.Add(f);
        unmapped.Sort(StringComparer.Ordinal);
        workspace["MismatchedCount"] = mismatch.Count;
        workspace["MissingCount"] = missing.Count;
        workspace["UnmappedCount"] = unmapped.Count;
        workspace["MismatchPaths"] = mismatch;
        workspace["MissingPaths"] = missing;
        workspace["UnmappedPaths"] = unmapped;
        summary["WorkspaceCheck"] = workspace;

        Dictionary<string, object> invariants = new Dictionary<string, object>(StringComparer.Ordinal);
        invariants["UniqueIds"] = true;
        invariants["ParentsValid"] = true;
        invariants["ChildCountsValid"] = true;
        invariants["DuplicateLinksValid"] = duplicateLinksValid;
        invariants["ByteCoverageComplete"] = matches;
        invariants["CountsReconcile"] = c.Entries.Count == romFiles + memberCount + regionCount + gapCount;
        summary["Invariants"] = invariants;
        if (!matches) throw new InvalidDataException("ROM byte partition does not match the ROM length.");
        if (!duplicateLinksValid) throw new InvalidDataException("Duplicate link invariant failed.");
        return summary;
    }

    // ---- NDS filesystem / names ----

    static Dictionary<int, string> OverlayNames(byte[] rom, int fileCount)
    {
        Dictionary<int, string> names = new Dictionary<int, string>();
        for (int cpu = 0; cpu < 2; cpu++)
        {
            int off = checked((int)U32(rom, cpu == 0 ? 0x50 : 0x58));
            int size = checked((int)U32(rom, cpu == 0 ? 0x54 : 0x5C));
            if (size % 32 != 0 || (long)off + size > rom.Length) throw new InvalidDataException("Overlay table bounds.");
            for (int p = off; p < off + size; p += 32)
            {
                int file = checked((int)U32(rom, p + 24));
                if (file < 0 || file >= fileCount || names.ContainsKey(file))
                    throw new InvalidDataException("Invalid overlay FAT identity.");
                names.Add(file, (cpu == 0 ? "overlay/overlay_" : "overlay7/overlay_")
                    + U32(rom, p).ToString("D4", Inv) + ".bin");
            }
        }
        return names;
    }

    static void WalkFnt(byte[] rom, uint fntBase, uint dirOffset, int dirId, string prefix,
        Dictionary<int, string> paths, HashSet<uint> visited, uint fntSize, int directories, int depth)
    {
        if (depth > 64) throw new InvalidDataException("ROM directory depth limit.");
        if (!visited.Add(dirOffset) || dirOffset < fntBase || (long)dirOffset + 8 > (long)fntBase + directories * 8)
            throw new InvalidDataException("Invalid/cyclic ROM directory.");
        uint sub = U32(rom, (int)dirOffset);
        if (sub < directories * 8 || sub >= fntSize) throw new InvalidDataException("ROM filename subtable bounds.");
        int pos = (int)(fntBase + sub);
        uint firstFileId = U32(rom, (int)dirOffset + 4) & 0xFFFF;
        int fileIndex = 0;
        int limit = checked((int)(fntBase + fntSize));
        while (pos < limit)
        {
            byte nameLen = rom[pos];
            if (nameLen == 0) return;
            bool isDir = (nameLen & 0x80) != 0;
            int len = nameLen & 0x7F;
            if (len == 0 || pos + 1 + len > limit) throw new InvalidDataException("ROM filename bounds.");
            for (int ni = 0; ni < len; ni++)
            {
                byte b = rom[pos + 1 + ni];
                if (b < 0x20 || b > 0x7E) throw new InvalidDataException("Non-ASCII ROM filename is unsupported.");
            }
            string name = Encoding.ASCII.GetString(rom, pos + 1, len);
            pos = pos + 1 + len;
            if (isDir)
            {
                if (pos + 2 > limit) throw new InvalidDataException("ROM directory ID truncated.");
                int childDirId = rom[pos] | (rom[pos + 1] << 8);
                pos += 2;
                if (childDirId < 0xF000 || childDirId - 0xF000 >= directories)
                    throw new InvalidDataException("ROM directory ID out of range.");
                string childPrefix = String.IsNullOrEmpty(prefix) ? name : prefix + "/" + name;
                uint childDirOffset = fntBase + (uint)((childDirId - 0xF000) * 8);
                WalkFnt(rom, fntBase, childDirOffset, childDirId, childPrefix, paths, visited, fntSize, directories, depth + 1);
            }
            else
            {
                int fileId = (int)firstFileId + fileIndex;
                fileIndex++;
                if (fileId >= 0 && fileId < 1000000)
                {
                    string rel = String.IsNullOrEmpty(prefix) ? name : prefix + "/" + name;
                    if (paths.ContainsKey(fileId)) throw new InvalidDataException("Duplicate ROM filename ID.");
                    paths[fileId] = rel;
                }
            }
        }
        throw new InvalidDataException("Unterminated ROM filename table.");
    }

    static bool IsOverlayPath(string path)
    {
        string p = path.Replace('\\', '/');
        return p.StartsWith("overlay/", StringComparison.OrdinalIgnoreCase)
            || p.StartsWith("overlay7/", StringComparison.OrdinalIgnoreCase);
    }

    // ---- format names ----

    static string MagicFormat(byte[] head)
    {
        if (head == null || head.Length < 4) return null;
        string m = Encoding.ASCII.GetString(head, 0, 4);
        if (m == "NARC") return "NARC";
        if (m == "GPC1" || m == "GPC2") return m;
        if (m == "BTX0" || m == "TEX0") return "BTX0";
        if (m == "BMD0" || m == "MDL0") return "BMD0";
        if (m == "BCA0" || m == "BTP0" || m == "BMA0" || m == "BTA0") return m;
        if (m == "RECN" || m == "RNAN") return m;
        if (m == "MODS") return "MODS";
        if (m == "SDAT") return "SDAT";
        if (head[0] == 'L' && head[1] == 'I' && head[2] == '5' && head[3] == 0) return "LI5";
        if (head[0] == 'S' && head[1] == 'B' && head[2] == '2' && head[3] == 0) return "SB2";
        if (head[0] == '#' && head[1] == 'd' && head[2] == 'e' && head[3] == 'f') return "#def";
        return null;
    }

    static string ExtensionFormat(string path, string family)
    {
        string ext = Path.GetExtension((path ?? "").ToLowerInvariant());
        switch (ext)
        {
            case ".spr": return "SPR";
            case ".nsbmd": case ".bmd": return "BMD0";
            case ".nsbtx": case ".btx": case ".btx0": return "BTX0";
            case ".nsbca": return "BCA0";
            case ".nsbtp": return "BTP0";
            case ".nsbma": return "BMA0";
            case ".nsbta": return "BTA0";
            case ".mods": return "MODS";
            case ".sseq": return "SSEQ";
            case ".sdat": return "SDAT";
            case ".swar": return "SWAR";
            case ".strm": return "STRM";
            case ".nftr": return "NFTR";
            case ".ncer": return "NCER";
            case ".nanr": return "NANR";
            case ".obg": return "OBG";
            case ".mbk": return "MBK";
            case ".map": return "MAP";
            case ".col2": return "COL2";
            case ".bmdj": return "BMDJ";
            case ".bmmp": return "BMMP";
            case ".bmed": return "BMED";
            case ".bpos": return "BPOS";
            case ".dat": return String.Equals(family, "text", StringComparison.OrdinalIgnoreCase) ? "DQIX-text-table" : "DAT";
            case ".stb": return "STB";
            case ".bact": return "BACT";
            case ".nat": return "NAT";
            case ".lia": return "LIA";
            case ".beff": return "BEFF";
            case ".sadl": return "SADL";
            case ".ambl": return "AMBL";
            case ".amdj": return "AMDJ";
            case ".bmbl": return "BMBL";
            case ".mapt": return "MAPT";
            case ".mes": return String.Equals(family, "text", StringComparison.OrdinalIgnoreCase) ? "DQIX-text-table" : "MES";
            case ".bin": return String.Equals(family, "text", StringComparison.OrdinalIgnoreCase) ? "DQIX-text-table" : "BIN";
            case ".chr": return "CHR";
            case ".gp1": return "GPC1";
            case ".gp2": return "GPC2";
            case ".pac": return "PAC";
            case ".narc": case ".nsarc": return "NARC";
            case ".bat": case ".bats": return "BATS";
            case ".mon": return "MON";
            case ".cmot": return "CMOT";
            case ".npc": return "NPC";
            case ".mse": return "MSE";
            case ".cmed": return "CMED";
            case ".bncg": return "BNCG";
            case ".bncl": return "BNCL";
            case ".bnsc": return "BNSC";
            case ".nclr": return "NCLR";
            case ".ncgr": return "NCGR";
            case ".bcfg": return "BCFG";
            case ".cchr": return "CCHR";
            default:
                if (!String.IsNullOrEmpty(ext)) return ext.Substring(1).ToUpperInvariant();
                if (!String.IsNullOrEmpty(family) && !String.Equals(family, "unknown", StringComparison.OrdinalIgnoreCase))
                    return family.ToUpperInvariant();
                return "unknown";
        }
    }

    // ---- small helpers ----

    static string Leaf(string path)
    {
        if (String.IsNullOrEmpty(path)) return "";
        int slash = path.LastIndexOf('/');
        if (slash >= 0 && slash + 1 < path.Length) return path.Substring(slash + 1);
        return path;
    }

    static string HashFile(string path)
    {
        using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        using (SHA256 sha = SHA256.Create())
        {
            byte[] digest = sha.ComputeHash(stream);
            StringBuilder text = new StringBuilder(digest.Length * 2);
            foreach (byte b in digest) text.Append(b.ToString("x2", Inv));
            return text.ToString();
        }
    }

    static string Hash(byte[] bytes) { return Hash(bytes, 0, bytes == null ? 0 : bytes.Length); }

    static string Hash(byte[] bytes, int offset, int length)
    {
        using (SHA256 sha = SHA256.Create())
        {
            if (length > 0) sha.TransformBlock(bytes, offset, length, null, 0);
            sha.TransformFinalBlock(new byte[0], 0, 0);
            byte[] digest = sha.Hash;
            StringBuilder text = new StringBuilder(digest.Length * 2);
            foreach (byte b in digest) text.Append(b.ToString("x2", Inv));
            return text.ToString();
        }
    }

    static byte[] Slice(byte[] bytes, int offset, int length)
    {
        if (length <= 0) return new byte[0];
        byte[] result = new byte[length];
        Buffer.BlockCopy(bytes, offset, result, 0, length);
        return result;
    }

    static uint U32(byte[] b, int p)
    {
        if (p < 0 || p > b.Length - 4) throw new InvalidDataException("NDS read out of range.");
        return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24);
    }

    // ---- deterministic JSON output ----

    static string Quote(string value)
    {
        if (value == null) return "null";
        StringBuilder text = new StringBuilder(value.Length + 2);
        text.Append('"');
        foreach (char c in value)
        {
            if (c == '"') text.Append("\\\"");
            else if (c == '\\') text.Append("\\\\");
            else if (c == '\b') text.Append("\\b");
            else if (c == '\f') text.Append("\\f");
            else if (c == '\n') text.Append("\\n");
            else if (c == '\r') text.Append("\\r");
            else if (c == '\t') text.Append("\\t");
            else if (c < 0x20) text.Append("\\u").Append(((int)c).ToString("X4", Inv));
            else text.Append(c);
        }
        text.Append('"');
        return text.ToString();
    }

    static void WriteField(TextWriter w, string name, string value)
    {
        w.Write("\""); w.Write(name); w.Write("\":"); w.Write(Quote(value ?? ""));
    }

    static void WriteNumberField(TextWriter w, string name, long value)
    {
        w.Write("\""); w.Write(name); w.Write("\":"); w.Write(value.ToString(Inv));
    }

    static void WriteEntry(TextWriter w, DqixInventoryEntry e)
    {
        w.Write("{");
        WriteField(w, "OriginalFilename", e.OriginalFilename); w.Write(",");
        WriteField(w, "ResourceId", e.ResourceId); w.Write(",");
        WriteField(w, "SourceContainer", e.SourceContainer); w.Write(",");
        WriteField(w, "OriginalPath", e.OriginalPath); w.Write(",");
        WriteNumberField(w, "Offset", e.Offset); w.Write(",");
        WriteNumberField(w, "CompressedSize", e.CompressedSize); w.Write(",");
        WriteNumberField(w, "DecompressedSize", e.DecompressedSize); w.Write(",");
        WriteField(w, "DetectedFormat", e.DetectedFormat); w.Write(",");
        WriteField(w, "DetectionConfidence", e.DetectionConfidence); w.Write(",");
        WriteField(w, "ResourceCategory", e.ResourceCategory); w.Write(",");
        WriteField(w, "ParentResourceId", e.ParentResourceId); w.Write(",");
        WriteNumberField(w, "ChildCount", e.ChildCount); w.Write(",");
        WriteField(w, "ExtractionAvailability", e.ExtractionAvailability); w.Write(",");
        WriteField(w, "ParsingStatus", e.ParsingStatus); w.Write(",");
        WriteField(w, "IdentificationStatus", e.IdentificationStatus); w.Write(",");
        WriteField(w, "WorkspacePath", e.WorkspacePath); w.Write(",");
        WriteNumberField(w, "Size", e.Size); w.Write(",");
        WriteField(w, "SHA256", e.SHA256); w.Write(",");
        WriteField(w, "Signature", e.Signature); w.Write(",");
        WriteField(w, "ParseMessage", e.ParseMessage); w.Write(",");
        WriteField(w, "DuplicateOf", e.DuplicateOf); w.Write(",");
        WriteNumberField(w, "Depth", e.Depth); w.Write(",");
        WriteField(w, "Layer", e.Layer); w.Write(",");
        WriteField(w, "Note", e.Note);
        w.Write("}");
    }

    static void WriteValue(TextWriter w, object value)
    {
        if (value == null) { w.Write("null"); return; }
        if (value is string) { w.Write(Quote((string)value)); return; }
        if (value is bool) { w.Write((bool)value ? "true" : "false"); return; }
        if (value is int) { w.Write(((int)value).ToString(Inv)); return; }
        if (value is long) { w.Write(((long)value).ToString(Inv)); return; }
        IDictionary dictionary = value as IDictionary;
        if (dictionary != null)
        {
            List<string> keys = new List<string>();
            foreach (object key in dictionary.Keys) keys.Add(Convert.ToString(key, Inv));
            keys.Sort(StringComparer.Ordinal);
            w.Write("{");
            for (int i = 0; i < keys.Count; i++)
            {
                if (i > 0) w.Write(",");
                w.Write(Quote(keys[i])); w.Write(":");
                WriteValue(w, dictionary[keys[i]]);
            }
            w.Write("}");
            return;
        }
        IEnumerable sequence = value as IEnumerable;
        if (sequence != null)
        {
            w.Write("[");
            bool firstItem = true;
            foreach (object item in sequence)
            {
                if (!firstItem) w.Write(",");
                firstItem = false;
                WriteValue(w, item);
            }
            w.Write("]");
            return;
        }
        w.Write(Quote(Convert.ToString(value, Inv)));
    }
}
