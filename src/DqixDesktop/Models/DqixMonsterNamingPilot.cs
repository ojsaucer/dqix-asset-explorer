using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

// Local, read-only observation adapter. Never grants ResearchStore Verified status.
// Source layout: ZevyaDev/dqix-decomp (Unlicense), exact revision below.
// Native material/texture parsing remains owned by DqixTextureEvidence (apicula/0BSD).
public static class DqixMonsterNamingPilot
{
    public const string Commit = "e40c44b35bc9583a8a0afaca2e8751f8da294533";
    public const string Repository = "https://github.com/ZevyaDev/dqix-decomp";
    // Recomputed when the reviewed, authored source manifest changes; not a ROM hash.
    public const string SourceIndexSHA256 = "5f20e69d42b9e70040b5965b4088b7106fbc566709c9f8daead090dfef407d37";
    const int ArchiveLimit = 64 * 1024 * 1024;
    static readonly Encoding StrictAscii = Encoding.GetEncoding(20127, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    static readonly MethodInfo BindingReader = typeof(DqixTextureEvidence).GetMethod("ReadStaticMaterialBindings", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, new Type[] { typeof(byte[]) }, null);
    static readonly MethodInfo TextureReader = typeof(DqixTextureEvidence).GetMethod("ReadCore", BindingFlags.NonPublic | BindingFlags.Static, null, new Type[] { typeof(byte[]), typeof(bool) }, null);

    public sealed class Inputs
    {
        public string DataWorkspace, UnpackedRoot, SourceIndexPath;
        public string Region = "USA", Language = "en";
        public short MonsterId;
    }
    public sealed class Definition
    {
        public int RecordIndex, RecordOffset, StringPoolOffset;
        public short MonsterId;
        public uint NameOffset, ModelNameOffset, LocalizedTextOffset;
        public string DisplayName, ModelName, LocalizedText, RecordSHA256;
    }
    public sealed class Hop
    {
        public string Id, Kind, ParentId, Name, ContainerSHA256, StoredSHA256, DecodedSHA256, SourceReferenceKey;
        public int Index, Offset, StoredLength, DecodedLength;
    }
    public sealed class SourceReference
    {
        public string Key, Module, Symbol, BinaryStart, BinaryEndExclusive, SourcePath, SourceSHA256;
        public int SourceStartLine, SourceEndLine, SymbolsLine, DelinksLine;
        public string Id, ImmutableUrl, SymbolsUrl, DelinksUrl;
    }
    public sealed class Material
    {
        public string Id, ParentHopId, SourceReferenceKey;
        public int ModelBlockOffset, ModelIndex, MaterialIndex, TextureBlockOffset, TextureEntryIndex, PaletteEntryIndex;
        public int PixelOffset, PixelLength, ExtraOffset, ExtraLength, PaletteOffset, Width, Height, DSFormat;
        public uint TextureParameters;
        public byte[] ModelNameBytes, TextureNameBytes, PaletteNameBytes;
        public string TextureLabel, PaletteLabel;
    }
    public sealed class AssetMatch
    {
        public string MaterialId, AssetId, Status;
        public List<string> CandidateAssetIds = new List<string>();
        public List<string> Reasons = new List<string>();
    }
    public sealed class Result
    {
        public string ProofId, ContextId, Region, Language, SourceIndexSHA256, SourceCommit;
        public string ClaimScope = "Read-only source-bound data observation; not a semantic naming certification or runtime execution observation.";
        public Definition Monster;
        public List<Hop> Chain = new List<Hop>();
        public List<Material> Materials = new List<Material>();
        public List<SourceReference> SourceReferences = new List<SourceReference>();
        public List<string> Limitations = new List<string>();
        public List<string> UnverifiedReasons = new List<string>();
        public List<AssetMatch> AssetMatches = new List<AssetMatch>();
        internal string Workspace, LeafHash, Seal;
        internal byte[] Leaf;
        internal readonly Dictionary<string, string> Files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string NativeLeafSHA256 { get { return LeafHash; } }
        public bool DataChainComplete { get { return Monster != null && Materials.Count > 0 && UnverifiedReasons.Count == 0; } }
        public string[] ResolvedAssetIds()
        {
            var ids = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var m in AssetMatches) if (m.Status == "Exact") ids.Add(m.AssetId);
            var a = new string[ids.Count]; ids.CopyTo(a); return a;
        }
    }
    public sealed class NamedMember
    {
        public string Name;
        public int Index, Offset, Length;
        public byte[] Data;
    }
    public sealed class OverlayString { public uint Address; public string Value; }
    public sealed class OverlayCheck { public int Id, InitializedBytes; public uint Origin; public OverlayString[] Strings; }
    public sealed class SourceIndex
    {
        public int SchemaVersion;
        public string Repository, Commit, Region, License, ReviewScope;
        public SourceReference[] References;
        public OverlayCheck[] OverlayChecks;
    }
    static void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
    static void Range(byte[] b, int p, int n) { Need(b != null && p >= 0 && n >= 0 && p <= b.Length - n, "Binary range outside resource."); }
    static uint U32(byte[] b, int p) { Range(b, p, 4); return BitConverter.ToUInt32(b, p); }
    static int U16(byte[] b, int p) { Range(b, p, 2); return BitConverter.ToUInt16(b, p); }
    static string Hash(byte[] b) { return DqixGpcVerifier.Hash(b); }
    static string Identity(string s) { return Hash(Encoding.UTF8.GetBytes(s)); }
    static string SourceTextHash(byte[] b) { return Identity(new UTF8Encoding(false, true).GetString(b).Replace("\r\n", "\n")); }
    static string Hex(uint n) { return "0x" + n.ToString("x8"); }
    static byte[] Slice(byte[] b, int p, int n) { Range(b, p, n); var a = new byte[n]; Buffer.BlockCopy(b, p, a, 0, n); return a; }
    static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = 2 * 1024 * 1024, RecursionLimit = 64 }; }
    static string SafeLocal(string root, string relative)
    {
        Need(!String.IsNullOrEmpty(root) && !String.IsNullOrEmpty(relative) && !Path.IsPathRooted(relative), "Expected workspace-relative path.");
        foreach (var part in relative.Replace('/', '\\').Split('\\')) Need(part != "" && part != "." && part != ".." && part.IndexOf(':') < 0, "Unsafe relative path.");
        string full = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        Need(full.StartsWith(Path.GetFullPath(root).TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase), "Path escapes root.");
        for (string p = full; !String.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
            if (File.Exists(p) || Directory.Exists(p)) Need((File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0, "Reparse paths unsupported.");
        return full;
    }
    static byte[] Read(string path, int limit, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Need(f.Length > 0 && f.Length <= limit, "Input size exceeds bound or is empty.");
            var b = new byte[(int)f.Length]; int p = 0;
            while (p < b.Length) { token.ThrowIfCancellationRequested(); int n = f.Read(b, p, Math.Min(65536, b.Length - p)); Need(n > 0, "Input truncated during read."); p += n; }
            return b;
        }
    }
    static byte[] ReadTracked(Result result, string path, int limit, CancellationToken token)
    {
        byte[] b = Read(path, limit, token); string h = Hash(b), old;
        if (result.Files.TryGetValue(path, out old)) Need(old == h, "Input changed during investigation.");
        result.Files[path] = h; return b;
    }
    public static SourceIndex LoadReviewedSourceIndex(string path, CancellationToken token)
    {
        byte[] b = Read(path, 128 * 1024, token);
        Need(SourceTextHash(b) == SourceIndexSHA256, "Source index differs from bundled reviewed manifest; unsupported source revision.");
        var index = Json().Deserialize<SourceIndex>(new UTF8Encoding(false, true).GetString(b).TrimStart('\ufeff'));
        Need(index != null && index.SchemaVersion == 1 && index.Commit == Commit && index.Repository == Repository && index.Region == "USA", "Unsupported source index.");
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in index.References)
        {
            Need(keys.Add(r.Key) && r.SourceStartLine > 0 && r.SourceEndLine >= r.SourceStartLine, "Invalid reviewed source range.");
            r.Id = "source:" + Identity(Commit + "|" + r.Key + "|" + r.Module + "|" + r.Symbol + "|" + r.BinaryStart + "|" + r.SourceSHA256);
            r.ImmutableUrl = Repository + "/blob/" + Commit + "/" + r.SourcePath + "#L" + r.SourceStartLine + "-L" + r.SourceEndLine;
            string modulePath = "config/usa/arm9/" + (r.Module == "arm9" ? "" : "overlays/" + r.Module + "/");
            r.SymbolsUrl = r.SymbolsLine > 0 ? Repository + "/blob/" + Commit + "/" + modulePath + "symbols.txt#L" + r.SymbolsLine : "";
            r.DelinksUrl = r.DelinksLine > 0 ? Repository + "/blob/" + Commit + "/" + modulePath + "delinks.txt#L" + r.DelinksLine : "";
        }
        return index;
    }
    // Optional CLI audit: checkout not needed for normal offline operation.
    public static void ValidateSourceFiles(string indexPath, string checkout, CancellationToken token)
    {
        foreach (var r in LoadReviewedSourceIndex(indexPath, token).References)
        {
            Need(SourceTextHash(Read(SafeLocal(checkout, r.SourcePath), 2 * 1024 * 1024, token)) == r.SourceSHA256, "Checkout source differs: " + r.SourcePath);
            if (String.IsNullOrEmpty(r.Symbol)) continue;
            string module = "config/usa/arm9/" + (r.Module == "arm9" ? "" : "overlays/" + r.Module + "/");
            string symbols = Encoding.UTF8.GetString(Read(SafeLocal(checkout, module + "symbols.txt"), 8 * 1024 * 1024, token));
            var matches = Regex.Matches(symbols, "(?m)^" + Regex.Escape(r.Symbol) + @" kind:function\(arm,size=0x([0-9a-fA-F]+)\) addr:0x([0-9a-fA-F]+)\r?$");
            Need(matches.Count == 1, "Exact reviewed symbol absent/ambiguous: " + r.Symbol);
            uint start = Convert.ToUInt32(r.BinaryStart.Substring(2), 16), end = Convert.ToUInt32(r.BinaryEndExclusive.Substring(2), 16);
            Need(Convert.ToUInt32(matches[0].Groups[2].Value, 16) == start && Convert.ToUInt32(matches[0].Groups[1].Value, 16) == end - start, "Reviewed symbol address/size differs.");
            string delinks = Encoding.UTF8.GetString(Read(SafeLocal(checkout, module + "delinks.txt"), 8 * 1024 * 1024, token));
            var section = Regex.Match(delinks, "(?m)^" + Regex.Escape(r.SourcePath) + @":\r?\n[ \t]+complete\r?\n[ \t]+\.text start:0x([0-9a-fA-F]+) end:0x([0-9a-fA-F]+)");
            Need(section.Success && Convert.ToUInt32(section.Groups[1].Value, 16) <= start && Convert.ToUInt32(section.Groups[2].Value, 16) >= end, "Reviewed source delink does not contain symbol.");
        }
    }
    static string StringAt(byte[] b, int pool, int length, uint offset)
    {
        if (offset == UInt32.MaxValue) return null;
        Need(offset < length, "String offset outside pool.");
        int start = checked(pool + (int)offset), end = start;
        while (end < pool + length && b[end] != 0) end++;
        Need(end < pool + length && end - start <= 4096, "Unterminated or oversized table string.");
        return Encoding.GetEncoding(932, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(b, start, end - start);
    }
    public static List<Definition> ReadDefinitions(byte[] b, string region, CancellationToken token)
    {
        Need(region == "USA", "Only the reviewed USA record layout is supported.");
        uint header = U32(b, 0); int count = (int)(header & 4095), strings = (int)((header >> 12) & 0x7ffff);
        Need((header >> 31) == 0 && count > 0, "Relocated or empty monster definition table unsupported.");
        int pool = checked(4 + count * 28);
        Need(pool + strings == b.Length && strings > 0, "Monster table stride/string-pool length mismatch.");
        var rows = new List<Definition>(); var ids = new HashSet<short>(); short previous = -1;
        for (int i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested(); int p = 4 + i * 28;
            short id = BitConverter.ToInt16(b, p + 8);
            Need(id >= 0 && ids.Add(id) && id > previous, "Duplicate, negative, or unordered numeric monster IDs."); previous = id;
            uint name = U32(b, p), model = U32(b, p + 4), localized = U32(b, p + 20);
            rows.Add(new Definition { RecordIndex = i, RecordOffset = p, MonsterId = id, StringPoolOffset = pool,
                NameOffset = name, ModelNameOffset = model, LocalizedTextOffset = localized,
                DisplayName = StringAt(b, pool, strings, name), ModelName = StringAt(b, pool, strings, model), LocalizedText = StringAt(b, pool, strings, localized),
                RecordSHA256 = Hash(Slice(b, p, 28)) });
        }
        return rows;
    }
    public static List<NamedMember> ReadNamedNarc(byte[] b, CancellationToken token)
    {
        Need(b != null && b.Length <= 16 * 1024 * 1024 && U16(b, 6) == 0x100 && U16(b, 12) == 16 && U16(b, 14) <= 8, "Unsupported named NARC layout.");
        var parts = DqixAssetContainers.ReadNarc(b); Need(parts.Count <= 4096, "NARC member count limit.");
        int p = 16, names = -1, end = -1;
        for (int i = 0; i < U16(b, 14); i++)
        {
            int size = checked((int)U32(b, p + 4)); Range(b, p, size);
            if (Encoding.ASCII.GetString(b, p, 4) == "BTNF") { Need(names < 0, "Duplicate NARC filename block."); names = p + 8; end = p + size; }
            p += size;
        }
        Need(names >= 0 && names <= end - 8 && U16(b, names + 6) == 1 && U16(b, names + 4) == 0, "Only flat, explicitly named NARCs supported.");
        p = checked(names + (int)U32(b, names)); Need(p >= names + 8 && p < end, "NARC filename table range.");
        var used = new HashSet<string>(StringComparer.Ordinal); var result = new List<NamedMember>();
        foreach (var m in parts)
        {
            token.ThrowIfCancellationRequested(); Need(p < end, "Truncated NARC names."); int n = b[p++];
            Need(n > 0 && n < 128 && p <= end - n, "Directory/empty/truncated NARC filename unsupported.");
            string name = StrictAscii.GetString(b, p, n); p += n;
            Need(name.IndexOfAny(new char[] { '/', '\\', ':', '\0' }) < 0 && name != "." && name != ".." && used.Add(name), "Unsafe or duplicate NARC filename.");
            result.Add(new NamedMember { Name = name, Index = m.Index, Offset = m.Offset, Length = m.Length, Data = m.Data });
        }
        Need(p < end && b[p] == 0, "NARC name/member count mismatch."); return result;
    }
    static Hop AddHop(Result result, string kind, string parent, string name, byte[] container, byte[] stored, byte[] decoded, int index, int offset, string source)
    {
        var h = new Hop { Kind = kind, ParentId = parent, Name = name, ContainerSHA256 = container == null ? "" : Hash(container),
            StoredSHA256 = Hash(stored), DecodedSHA256 = Hash(decoded), Index = index, Offset = offset, StoredLength = stored.Length, DecodedLength = decoded.Length, SourceReferenceKey = source };
        h.Id = "hop:" + Identity(kind + "|" + parent + "|" + name + "|" + h.ContainerSHA256 + "|" + index + "|" + offset + "|" + h.StoredSHA256 + "|" + h.DecodedSHA256);
        result.Chain.Add(h); return h;
    }
    static DqixGpcVerifier.Member GpcMember(byte[] b, string name, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); var archive = DqixGpcVerifier.Read(b); token.ThrowIfCancellationRequested();
        Need(archive.Signature == "GPC2", "Expected reviewed GPC2 archive.");
        DqixGpcVerifier.Member match = null;
        foreach (var m in archive.Members) if (m.Name == name) { Need(match == null, "Ambiguous exact GPC member."); match = m; }
        Need(match != null, "Exact GPC member missing: " + name); return match;
    }
    static NamedMember UniqueKind(List<NamedMember> members, string suffix)
    {
        NamedMember selected = null;
        foreach (var m in members) if (m.Name.EndsWith(suffix, StringComparison.Ordinal)) { Need(selected == null, "Ambiguous named resource kind: " + suffix); selected = m; }
        Need(selected != null, "Named resource missing: " + suffix); return selected;
    }
    static void CheckOverlays(Result result, Inputs input, SourceIndex index, CancellationToken token)
    {
        byte[] header = ReadTracked(result, SafeLocal(input.UnpackedRoot, "header.bin"), 4096, token);
        Range(header, 0, 32); Need(Encoding.ASCII.GetString(header, 12, 4) == "YDQE" && header[30] == 0, "Unsupported ROM game code/revision; USA revision-zero layout required.");
        var headerHop = AddHop(result, "ROM-header-layout", "", "header.bin", null, header, header, -1, 0, "");
        byte[] table = ReadTracked(result, SafeLocal(input.UnpackedRoot, "y9.bin"), 1024 * 1024, token);
        Need(table.Length % 32 == 0, "Incomplete overlay table.");
        foreach (var check in index.OverlayChecks)
        {
            int record = -1;
            for (int p = 0; p < table.Length; p += 32) if (U32(table, p) == check.Id) { Need(record < 0, "Duplicate overlay ID."); record = p; }
            Need(record >= 0 && U32(table, record + 4) == check.Origin && U32(table, record + 8) == check.InitializedBytes, "Unsupported overlay runtime mapping.");
            uint packed = U32(table, record + 28);
            byte[] stored = ReadTracked(result, SafeLocal(input.UnpackedRoot, "overlay/overlay_" + check.Id.ToString("D4") + ".bin"), 2 * 1024 * 1024, token);
            Need((packed >> 24) == 1 && (packed & 0xffffff) == stored.Length, "Unsupported overlay compression mapping.");
            token.ThrowIfCancellationRequested(); byte[] image = DqixOverlayEvidence.DecodeBlz(stored, check.InitializedBytes); token.ThrowIfCancellationRequested();
            var hop = AddHop(result, "overlay-BLZ", headerHop.Id, check.Id.ToString(), table, stored, image, check.Id, record, check.Id == 25 ? "combat-table-loader" : "combat-model-loader");
            foreach (var str in check.Strings)
            {
                int p = checked((int)(str.Address - check.Origin)); byte[] expected = StrictAscii.GetBytes(str.Value + "\0"); Range(image, p, expected.Length);
                for (int j = 0; j < expected.Length; j++) Need(image[p + j] == expected[j], "Unsupported overlay selector at " + Hex(str.Address));
                AddHop(result, "overlay-selector", hop.Id, Hex(str.Address), image, expected, expected, -1, p, hop.SourceReferenceKey);
            }
        }
    }
    static List<DqixTextureEvidence.StaticMaterialBinding> Bindings(byte[] b)
    {
        Need(BindingReader != null && TextureReader != null, "Required native in-memory parser API unavailable.");
        return (List<DqixTextureEvidence.StaticMaterialBinding>)BindingReader.Invoke(null, new object[] { b });
    }
    static void ReadMaterials(Result result, CancellationToken token)
    {
        var resource = (DqixTextureEvidence.Resource)TextureReader.Invoke(null, new object[] { result.Leaf, true });
        foreach (var binding in Bindings(result.Leaf))
        {
            token.ThrowIfCancellationRequested();
            if (binding.Reason != "") { result.UnverifiedReasons.Add("material:" + binding.MaterialIndex + ":" + binding.Reason); continue; }
            DqixTextureEvidence.Texture texture = null; DqixTextureEvidence.Palette palette = null; int nt = 0, np = 0;
            foreach (var t in resource.Textures) if (DqixTextureEvidence.RawNameEquals(t.NameBytes, binding.TextureNameBytes)) { texture = t; nt++; }
            foreach (var p in resource.Palettes) if (DqixTextureEvidence.RawNameEquals(p.NameBytes, binding.PaletteNameBytes)) { palette = p; np++; }
            if (nt != 1 || np != 1 || texture.BlockOffset != palette.BlockOffset) { result.UnverifiedReasons.Add("absent-or-ambiguous-native-texture-palette:" + binding.MaterialIndex); continue; }
            var m = new Material { ParentHopId = result.Chain[result.Chain.Count - 1].Id, SourceReferenceKey = "material-link",
                ModelBlockOffset = binding.BlockOffset, ModelIndex = binding.ModelIndex, MaterialIndex = binding.MaterialIndex,
                ModelNameBytes = binding.ModelNameBytes, TextureNameBytes = texture.NameBytes, PaletteNameBytes = palette.NameBytes,
                TextureBlockOffset = texture.BlockOffset, TextureEntryIndex = texture.EntryIndex, PaletteEntryIndex = palette.EntryIndex,
                PixelOffset = texture.DataOffset, PixelLength = texture.Data.Length, ExtraOffset = texture.ExtraOffset, ExtraLength = texture.Extra == null ? 0 : texture.Extra.Length,
                PaletteOffset = palette.DataOffset, Width = texture.Width, Height = texture.Height, DSFormat = texture.Format, TextureParameters = texture.Params,
                TextureLabel = DqixTextureEvidence.DisplayName(texture.NameBytes), PaletteLabel = DqixTextureEvidence.DisplayName(palette.NameBytes) };
            m.Id = "material:" + Identity(result.LeafHash + "|" + binding.BlockOffset + "|" + binding.ModelIndex + "|" + binding.MaterialIndex + "|" + Convert.ToBase64String(m.TextureNameBytes) + "|" + Convert.ToBase64String(m.PaletteNameBytes));
            result.Materials.Add(m);
        }
        Need(result.Materials.Count > 0, "No exact native material texture/palette bindings.");
    }
    public static Result Investigate(Inputs input, CancellationToken token)
    {
        Need(input != null && input.Region == "USA" && input.Language == "en" && input.MonsterId >= 0, "Only USA/en nonnegative numeric IDs are supported; not bestiary display indices.");
        Need(!String.IsNullOrEmpty(input.DataWorkspace), "DataWorkspace required.");
        var result = new Result { Workspace = Path.GetFullPath(input.DataWorkspace), Region = input.Region, Language = input.Language, SourceCommit = Commit, SourceIndexSHA256 = SourceIndexSHA256 };
        string root = String.IsNullOrEmpty(input.UnpackedRoot) ? SafeLocal(input.DataWorkspace, "UNPACKED") : Path.GetFullPath(input.UnpackedRoot);
        var effective = new Inputs { UnpackedRoot = root };
        var index = LoadReviewedSourceIndex(input.SourceIndexPath, token);
        Need(SourceTextHash(ReadTracked(result, Path.GetFullPath(input.SourceIndexPath), 128 * 1024, token)) == SourceIndexSHA256, "Source index changed during investigation.");
        result.SourceReferences.AddRange(index.References);
        result.Limitations.Add("USA/en only; monster ID is not a bestiary display number. Bestiary list population untraced.");
        result.Limitations.Add("Combat loader candidates are source/symbol/delink reviewed. ROM header/mapping/selectors checked, not full ROM identity or ARM code binary equivalence; patched ROMs may share this layout.");
        result.Limitations.Add("No runtime execution, animation assignment, field variant, shared-texture, human proposal verification, or upstream acceptance claim.");
        CheckOverlays(result, effective, index, token);
        byte[] tableArchive = ReadTracked(result, SafeLocal(root, "data/data/prm/mon_data.gp2"), ArchiveLimit, token);
        var table = GpcMember(tableArchive, "mon_data_en.nat", token);
        var tableHop = AddHop(result, "GPC2-member", "", table.Name, tableArchive, Slice(tableArchive, table.Offset, table.StoredLength), table.Data, table.Index, table.Offset, "combat-table-loader");
        Definition selected = null;
        foreach (var row in ReadDefinitions(table.Data, input.Region, token)) if (row.MonsterId == input.MonsterId) selected = row;
        Need(selected != null && !String.IsNullOrEmpty(selected.DisplayName) && !String.IsNullOrEmpty(selected.ModelName), "Numeric monster record/name/model missing.");
        foreach (char c in selected.ModelName) Need(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '_', "Unsafe model stem.");
        Need(selected.ModelName.Length <= 64, "Model stem size limit."); result.Monster = selected;
        var record = Slice(table.Data, selected.RecordOffset, 28);
        var recordHop = AddHop(result, "numeric-record", tableHop.Id, input.MonsterId.ToString(CultureInfo.InvariantCulture), table.Data, record, record, selected.RecordIndex, selected.RecordOffset, "definition");
        byte[] enemy = ReadTracked(result, SafeLocal(root, "data/data/pack_lv5/enemy.gp2"), ArchiveLimit, token);
        var mon = GpcMember(enemy, selected.ModelName + ".mon", token);
        var monHop = AddHop(result, "GPC2-member", recordHop.Id, mon.Name, enemy, Slice(enemy, mon.Offset, mon.StoredLength), mon.Data, mon.Index, mon.Offset, "combat-model-loader");
        var character = UniqueKind(ReadNamedNarc(mon.Data, token), ".cchr");
        Need(character.Data.Length >= 4 && character.Data[0] == 16, "Expected LZ10 CCHR.");
        int decodedLength = character.Data[1] | character.Data[2] << 8 | character.Data[3] << 16;
        Need(decodedLength > 0 && decodedLength <= 8 * 1024 * 1024, "CCHR decoded size limit.");
        token.ThrowIfCancellationRequested(); byte[] decoded = DqixAssetContainers.DecodeLz10(character.Data); token.ThrowIfCancellationRequested();
        var chrHop = AddHop(result, "named-NARC/LZ10", monHop.Id, character.Name, mon.Data, character.Data, decoded, character.Index, character.Offset, "combat-model-loader");
        var model = UniqueKind(ReadNamedNarc(decoded, token), ".nsbmd");
        Need(model.Data.Length <= 8 * 1024 * 1024 && DqixAssetContainers.Signature(model.Data) == "BMD0", "Expected bounded native BMD0.");
        AddHop(result, "named-NARC-model", chrHop.Id, model.Name, decoded, model.Data, model.Data, model.Index, model.Offset, "object-model-loader");
        result.Leaf = model.Data; result.LeafHash = Hash(model.Data); ReadMaterials(result, token);
        result.ContextId = "context:" + Identity("USA|en|combat|numeric-monster:" + input.MonsterId + "|" + table.SHA256);
        var identity = new StringBuilder(result.ContextId + "|" + Commit + "|" + SourceIndexSHA256);
        foreach (var h in result.Chain) identity.Append('|').Append(h.Id);
        foreach (var m in result.Materials) identity.Append('|').Append(m.Id);
        result.ProofId = "proof:" + Identity(identity.ToString());
        result.Seal = Seal(result); Revalidate(result, token); return result;
    }
    static string Seal(Result r)
    {
        return Identity(Json().Serialize(new object[] { r.ProofId, r.ContextId, r.Monster, r.Chain, r.Materials, r.SourceReferences, r.SourceCommit, r.SourceIndexSHA256, r.LeafHash }));
    }
    public static void Revalidate(Result result, CancellationToken token)
    {
        Need(result != null && result.Seal != null && result.Seal == Seal(result) && result.Leaf != null && Hash(result.Leaf) == result.LeafHash, "Stale or modified proof; rerun investigation.");
        foreach (var f in result.Files) Need(Hash(Read(f.Key, ArchiveLimit, token)) == f.Value, "Original input changed; rerun investigation: " + Path.GetFileName(f.Key));
    }
    static string Text(IDictionary<string, object> d, string key) { object o; return d.TryGetValue(key, out o) && o != null ? Convert.ToString(o, CultureInfo.InvariantCulture) : ""; }
    static int Number(IDictionary<string, object> d, string key) { int n; Need(Int32.TryParse(Text(d, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out n), "Missing native coordinate: " + key); return n; }
    static bool HashEqual(string a, string b) { return !String.IsNullOrEmpty(a) && String.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    static bool RawEqual(string encoded, byte[] name) { return DqixTextureEvidence.RawNameEquals(Convert.FromBase64String(encoded), name); }
    // T can be a viewer catalog row; supply (row, field) => row.Field(field).
    // The adapter does not inspect display Source/SourceTexture/Palette strings.
    public static List<AssetMatch> ResolveAssets<T>(Result result, IEnumerable<T> rows, Func<T, string, string> field, CancellationToken token)
    {
        Revalidate(result, token); Need(rows != null && field != null, "Occurrence rows/field adapter required.");
        var matches = new List<AssetMatch>();
        foreach (var m in result.Materials) matches.Add(new AssetMatch { MaterialId = m.Id, Status = "Unresolved" });
        var checkedFiles = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested(); string raw = field(row, "ReplacementMetadata");
            if (String.IsNullOrEmpty(raw)) continue;
            IDictionary<string, object> md;
            try { Need(raw.Length <= 1024 * 1024, "Occurrence metadata size limit."); md = Json().DeserializeObject(raw) as IDictionary<string, object>; }
            catch (ArgumentException) { continue; } catch (InvalidOperationException) { continue; }
            if (md == null || !HashEqual(Text(md, "DecodedSHA256"), result.LeafHash)) continue;
            for (int i = 0; i < result.Materials.Count; i++)
            {
                var m = result.Materials[i]; var match = matches[i];
                try
                {
                    Need(Number(md, "SchemaVersion") == 1 && Text(md, "Kind") == "nitro-texture", "Unsupported occurrence metadata.");
                    if (Number(md, "TextureEntryIndex") != m.TextureEntryIndex || Number(md, "PaletteEntryIndex") != m.PaletteEntryIndex) continue;
                    int materialIndexUses = 0;
                    foreach (var other in result.Materials) if (other.MaterialIndex == m.MaterialIndex) materialIndexUses++;
                    Need(materialIndexUses == 1, "Occurrence lacks a unique model/material index context.");
                    Need(RawEqual(Text(md, "TextureNameBytes"), m.TextureNameBytes) && RawEqual(Text(md, "PaletteNameBytes"), m.PaletteNameBytes), "Full sixteen-byte native names differ.");
                    Need(Number(md, "TextureBlockOffset") == m.TextureBlockOffset && Number(md, "PixelOffset") == m.PixelOffset && Number(md, "PixelLength") == m.PixelLength && Number(md, "ExtraOffset") == m.ExtraOffset && Number(md, "ExtraLength") == m.ExtraLength && Number(md, "PaletteOffset") == m.PaletteOffset && Number(md, "Width") == m.Width && Number(md, "Height") == m.Height && Number(md, "DSFormat") == m.DSFormat && Text(md, "TextureParameters") == m.TextureParameters.ToString(CultureInfo.InvariantCulture), "Native texture/palette coordinates differ.");
                    string local = SafeLocal(result.Workspace, Text(md, "DecodedRelativePath"));
                    string palette = SafeLocal(result.Workspace, Text(md, "PaletteDecodedRelativePath"));
                    Need(String.Equals(local, palette, StringComparison.OrdinalIgnoreCase), "External palette donor not proven by this pilot.");
                    bool valid;
                    if (!checkedFiles.TryGetValue(local, out valid))
                    {
                        byte[] leaf = Read(local, 8 * 1024 * 1024, token); valid = HashEqual(Hash(leaf), result.LeafHash);
                        checkedFiles[local] = valid;
                    }
                    Need(valid, "Catalog native leaf is stale.");
                    result.Files[local] = result.LeafHash;
                    string binding = Text(md, "Bindings"), suffix = " #material:" + m.MaterialIndex;
                    Need(binding.EndsWith(suffix, StringComparison.Ordinal), "Exact material index binding missing.");
                    string bindingPath = SafeLocal(result.Workspace, binding.Substring(0, binding.Length - suffix.Length));
                    Need(String.Equals(local, bindingPath, StringComparison.OrdinalIgnoreCase), "Binding native resource differs.");
                    // SourceSHA may identify either the CCHR or the leaf; require an actual chain hash, not a name join.
                    string sourceHash = field(row, "SourceSHA256"); bool chainHash = HashEqual(sourceHash, result.LeafHash);
                    foreach (var h in result.Chain) if (HashEqual(sourceHash, h.StoredSHA256) || HashEqual(sourceHash, h.DecodedSHA256)) chainHash = true;
                    Need(chainHash && HashEqual(sourceHash, Text(md, "SourceSHA256")), "Occurrence source identity is not a proven chain resource.");
                    string id = field(row, "AssetId"); Need(!String.IsNullOrWhiteSpace(id), "Browser asset ID missing."); match.CandidateAssetIds.Add(id);
                }
                catch (Exception ex)
                {
                    if (ex is OperationCanceledException) throw;
                    if (!(ex is InvalidDataException || ex is IOException || ex is ArgumentException || ex is FormatException || ex is OverflowException)) throw;
                    match.Reasons.Add(ex.Message);
                }
            }
        }
        foreach (var m in matches)
        {
            // Even duplicate occurrences with the same ID require explicit resolution; no order-dependent winner.
            if (m.CandidateAssetIds.Count == 1) { m.AssetId = m.CandidateAssetIds[0]; m.Status = "Exact"; }
            else { m.Status = m.CandidateAssetIds.Count > 1 ? "Ambiguous" : "Unresolved"; m.Reasons.Add(m.Status == "Ambiguous" ? "Multiple exact occurrences; no automatic winner." : "No exact source-bound native occurrence."); }
        }
        Revalidate(result, token); result.AssetMatches = matches; return matches;
    }
}
