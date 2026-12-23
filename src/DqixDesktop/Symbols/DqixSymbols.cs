using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

public sealed class DqixSymbolFile
{
    public string Id, Path, SHA256;
}
public sealed class DqixSymbolContext
{
    public string Id, Status, Png, SHA256, RgbaSHA256, PaletteFingerprint, PaletteEncoding, PaletteSourceId, IndexZero, AlphaRule, ConsumerProof, ProofPath, ProofSHA256;
    public string[] PaletteSourceIds, EvidenceIds;
    public int Bank, PaletteOffset, PaletteLength;
    public override string ToString() { return Id + " — " + Status; }
}
public sealed class DqixSymbolEntry
{
    public string Id, Family, LayoutFingerprint, UnresolvedReason;
    public int Index, Width, Height;
    public string[] SourceIds;
    public DqixSymbolContext[] Contexts;
    public override string ToString() { return Id +
        (Family == "obj_bt3-en" && (Index == 23 || Index == 28 || Index == 29 || Index >= 32 && Index <= 39) ? " — UNCATEGORIZED" : "") +
        (Contexts.Length == 0 ? " — palette unresolved" : ""); }
}
public sealed class DqixSymbolManifest
{
    public int SchemaVersion;
    public string Kind, Producer, Coverage;
    public bool SyntheticFixture;
    public DqixSymbolFile[] Sources, Evidence;
    public DqixSymbolEntry[] Entries;
}
public sealed class DqixSymbolProof
{
    public int SchemaVersion;
    public string Kind, EntryId, ContextId, BindingSHA256;
    public bool SyntheticFixture;
}
public sealed class DqixSymbolDiagnosticRecipe
{
    public string Kind, RootSourceId, PacName, NcgrName, NcerName, NcgrSHA256, NcerSHA256;
    public int Cell, Mapping, SelectorByteScale;
}
public sealed class DqixSymbolLibrary
{
    public const string GrayscaleContext = "user-authorized-grayscale-index-view";
    public const string UnresolvedMetadataContext = "__explicit-unresolved-metadata-only__";
    // Third palette class. A candidate context is source-bound and pixel-proved exactly like any
    // other context, but its palette was NOT admitted as the original game palette: it is the bank
    // the cell encodes in the NCER attr2 field, which evidence shows the consumer resolves only
    // when no positive signed palette override (+0x25) is written. A candidate is never a native
    // consumer binding and never a game-colour claim; it is always listed alongside the other
    // classes, is labelled as unadmitted wherever its pixels appear, and is never auto-selected over
    // a proven context.
    public const string CandidateStatus = "candidate-palette-unverified";
    public readonly DqixSymbolManifest Manifest;
    public readonly string ManifestSHA256;
    public readonly string SourceManifestJson;
    public readonly Dictionary<string, DqixSymbolEntry> ById = new Dictionary<string, DqixSymbolEntry>(StringComparer.Ordinal);
    private readonly Dictionary<string, DqixSymbolFile> files = new Dictionary<string, DqixSymbolFile>(StringComparer.Ordinal);
    private readonly Dictionary<string, object> rawEntries = new Dictionary<string, object>(StringComparer.Ordinal);
    private readonly string workspace, package;
    private readonly DqixViewerLibrary textures;
    private readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
    public static string Hash(byte[] bytes)
    {
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
    }
    public static string Hash(string path)
    {
        DqixViewerStartup.NoLinks(path);
        using (var input = File.OpenRead(path)) using (var sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");
    }
    private static bool Inside(string path, string root)
    {
        root = Path.GetFullPath(root).TrimEnd('\\');
        return String.Equals(path.TrimEnd('\\'), root, StringComparison.OrdinalIgnoreCase) || path.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase);
    }
    public static string RelativeFile(string root, string relative)
    {
        if (String.IsNullOrEmpty(relative) || Path.IsPathRooted(relative) || relative.Contains(":") || relative.Contains("/") ||
            relative.IndexOfAny(new char[] { '\0', '*', '?' }) >= 0)
            throw new InvalidDataException("Invalid symbol relative path.");
        foreach (string part in relative.Split('\\')) if (part == "" || part == "." || part == ".." || part.TrimEnd(' ', '.') != part) throw new InvalidDataException("Invalid symbol path component.");
        string path = Path.GetFullPath(Path.Combine(root, relative));
        if (path.StartsWith("\\\\") || !Inside(path, root)) throw new InvalidDataException("Symbol path escapes local workspace.");
        DqixViewerStartup.NoLinks(path); return path;
    }
    private static void Fingerprint(string value)
    {
        if (String.IsNullOrEmpty(value) || value.Length != 64) throw new InvalidDataException("Missing symbol fingerprint.");
        foreach (char c in value) if (!Uri.IsHexDigit(c)) throw new InvalidDataException("Invalid symbol fingerprint.");
    }
    private static void Verify(string path, string hash)
    {
        Fingerprint(hash);
        if (!String.Equals(Hash(path), hash, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Symbol hash changed: " + path);
    }
    public DqixSymbolLibrary(string workspace, string packageRelative, string expectedManifestSHA256, DqixViewerLibrary textures)
    {
        this.workspace = Path.GetFullPath(workspace); this.textures = textures;
        package = RelativeFile(this.workspace, packageRelative);
        if (File.Exists(RelativeFile(package, "INCOMPLETE.txt"))) throw new InvalidDataException("Symbols package is INCOMPLETE; not available.");
        if (Inside(package, Path.Combine(this.workspace, "UNPACKED")) || package.IndexOf("\\session-state\\", StringComparison.OrdinalIgnoreCase) >= 0)
            throw new InvalidDataException("Symbols package must be persistent and separate from original sources/session state.");
        string path = RelativeFile(package, "manifest.json");
        byte[] bytes = File.ReadAllBytes(path); ManifestSHA256 = Hash(bytes);
        if (!String.IsNullOrEmpty(expectedManifestSHA256) && !String.Equals(ManifestSHA256, expectedManifestSHA256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Symbol manifest hash changed.");
        SourceManifestJson = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
        Manifest = json.Deserialize<DqixSymbolManifest>(SourceManifestJson);
        if (Manifest == null || Manifest.SchemaVersion != 1 || Manifest.Kind != "source-bound-symbol-inspection" ||
            String.IsNullOrEmpty(Manifest.Producer) || String.IsNullOrEmpty(Manifest.Coverage) ||
            Manifest.Sources == null || Manifest.Evidence == null || Manifest.Entries == null || Manifest.Entries.Length == 0)
            throw new InvalidDataException("Invalid symbol manifest contract.");
        var raw = (Dictionary<string, object>)json.DeserializeObject(SourceManifestJson);
        foreach (object item in (object[])raw["Entries"])
        {
            var entry = (Dictionary<string, object>)item;
            rawEntries.Add((string)entry["Id"], entry);
        }
        foreach (DqixSymbolFile source in Manifest.Sources) AddFile(source);
        foreach (DqixSymbolFile evidence in Manifest.Evidence) AddFile(evidence);
        foreach (DqixSymbolEntry entry in Manifest.Entries)
        {
            if (entry == null || String.IsNullOrEmpty(entry.Id) || ById.ContainsKey(entry.Id) || entry.Index < 0 ||
                entry.Width <= 0 || entry.Height <= 0 || entry.Width > 4096 || entry.Height > 4096 ||
                String.IsNullOrEmpty(entry.Family) || entry.Contexts == null)
                throw new InvalidDataException("Invalid symbol identity/geometry.");
            Fingerprint(entry.LayoutFingerprint); References(entry.SourceIds, Manifest.Sources);
            if (entry.Contexts.Length == 0 && String.IsNullOrEmpty(entry.UnresolvedReason)) throw new InvalidDataException("Unresolved symbol requires an explicit blocker.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (DqixSymbolContext context in entry.Contexts)
            {
                if (!Manifest.SyntheticFixture && context.Status == "proven-game-colors" && String.IsNullOrEmpty(expectedManifestSHA256))
                    throw new InvalidDataException("Real game-color contexts require an explicitly approved manifest SHA256; checksum receipts alone are not native proof.");
                if (context == null || String.IsNullOrEmpty(context.Id) || !ids.Add(context.Id) ||
                    (context.Status != "proven-game-colors" && context.Status != "diagnostic-palette-unverified" && context.Status != CandidateStatus) ||
                    context.Bank < 0 || context.PaletteOffset < 0 || context.PaletteLength <= 0 || String.IsNullOrEmpty(context.PaletteEncoding) ||
                    String.IsNullOrEmpty(context.IndexZero) || String.IsNullOrEmpty(context.AlphaRule) || String.IsNullOrEmpty(context.ConsumerProof))
                    throw new InvalidDataException("Invalid symbol palette context.");
                Fingerprint(context.SHA256); Fingerprint(context.RgbaSHA256); Fingerprint(context.PaletteFingerprint);
                References(context.PaletteSourceIds, Manifest.Sources); References(context.EvidenceIds, Manifest.Evidence);
                if (Array.IndexOf(context.PaletteSourceIds, context.PaletteSourceId) < 0) throw new InvalidDataException("Palette slice source is not a bound palette input.");
                RelativeFile(package, context.Png); RelativeFile(this.workspace, context.ProofPath); Fingerprint(context.ProofSHA256);
            }
            ById.Add(entry.Id, entry);
        }
        VerifyInputs();
        foreach (DqixSymbolEntry entry in Manifest.Entries) foreach (DqixSymbolContext context in entry.Contexts) VerifyProof(entry, context);
    }
    private void AddFile(DqixSymbolFile file)
    {
        if (file == null || String.IsNullOrEmpty(file.Id) || files.ContainsKey(file.Id)) throw new InvalidDataException("Invalid/duplicate symbol input identity.");
        RelativeFile(workspace, file.Path); Fingerprint(file.SHA256); files.Add(file.Id, file);
    }
    private void References(string[] ids, DqixSymbolFile[] allowed)
    {
        if (ids == null || ids.Length == 0) throw new InvalidDataException("Missing symbol source/evidence references.");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string id in ids)
        {
            bool found = false; foreach (DqixSymbolFile file in allowed) if (id == file.Id) found = true;
            if (!found || !seen.Add(id)) throw new InvalidDataException("Unknown/duplicate symbol source/evidence reference.");
        }
    }
    public string BindingSHA256(DqixSymbolEntry entry, DqixSymbolContext context)
    {
        return ComputeBinding(Manifest, entry, context);
    }
    public static string ComputeBinding(DqixSymbolManifest manifest, DqixSymbolEntry entry, DqixSymbolContext context)
    {
        var files = new Dictionary<string, DqixSymbolFile>(StringComparer.Ordinal);
        foreach (DqixSymbolFile file in manifest.Sources) files.Add(file.Id, file);
        foreach (DqixSymbolFile file in manifest.Evidence) files.Add(file.Id, file);
        var bindings = new List<DqixSymbolFile>();
        foreach (string id in entry.SourceIds) bindings.Add(files[id]);
        foreach (string id in context.PaletteSourceIds) bindings.Add(files[id]);
        foreach (string id in context.EvidenceIds) bindings.Add(files[id]);
        return Hash(Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(new { EntryId = entry.Id, Family = entry.Family, Index = entry.Index,
            Width = entry.Width, Height = entry.Height, LayoutFingerprint = entry.LayoutFingerprint, ContextId = context.Id,
            Status = context.Status, SHA256 = context.SHA256, RgbaSHA256 = context.RgbaSHA256,
            PaletteFingerprint = context.PaletteFingerprint, PaletteSourceId = context.PaletteSourceId,
            PaletteOffset = context.PaletteOffset, PaletteLength = context.PaletteLength, PaletteEncoding = context.PaletteEncoding,
            Bank = context.Bank, IndexZero = context.IndexZero,
            AlphaRule = context.AlphaRule, ConsumerProof = context.ConsumerProof, Inputs = bindings })));
    }
    private void VerifyProof(DqixSymbolEntry entry, DqixSymbolContext context)
    {
        byte[] paletteSource = File.ReadAllBytes(RelativeFile(workspace, files[context.PaletteSourceId].Path));
        if ((long)context.PaletteOffset + context.PaletteLength > paletteSource.Length) throw new InvalidDataException("Palette slice exceeds its source.");
        byte[] palette = new byte[context.PaletteLength]; Buffer.BlockCopy(paletteSource, context.PaletteOffset, palette, 0, palette.Length);
        if (!String.Equals(Hash(palette), context.PaletteFingerprint, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Palette slice fingerprint differs from evidence.");
        string path = RelativeFile(workspace, context.ProofPath); Verify(path, context.ProofSHA256);
        var proof = json.Deserialize<DqixSymbolProof>(File.ReadAllText(path));
        if (proof == null || proof.SchemaVersion != 1 || proof.Kind != "independent-symbol-pixel-proof" ||
            proof.SyntheticFixture != Manifest.SyntheticFixture || proof.EntryId != entry.Id || proof.ContextId != context.Id ||
            !String.Equals(proof.BindingSHA256, BindingSHA256(entry, context), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Symbol evidence does not bind the exact source/palette/layout/context/pixels.");
    }
    public void VerifyInputs()
    {
        if (File.Exists(RelativeFile(package, "INCOMPLETE.txt"))) throw new InvalidDataException("Symbols package is INCOMPLETE; not available.");
        Verify(RelativeFile(package, "manifest.json"), ManifestSHA256);
        foreach (DqixSymbolFile file in files.Values) Verify(RelativeFile(workspace, file.Path), file.SHA256);
    }
    public IEnumerable<string> ProtectedDirectories
    {
        get
        {
            var roots = new List<string> { workspace, package };
            foreach (DqixSymbolFile file in files.Values) roots.Add(Path.GetDirectoryName(RelativeFile(workspace, file.Path)));
            foreach (DqixSymbolEntry entry in Manifest.Entries) foreach (DqixSymbolContext context in entry.Contexts)
                roots.Add(Path.GetDirectoryName(RelativeFile(workspace, context.ProofPath)));
            if (textures != null) { roots.AddRange(textures.PreviewProtectedDirectories); }
            return roots;
        }
    }
    private DqixSymbolContext Context(string id, string contextId, bool diagnostic, bool candidate)
    {
        DqixSymbolEntry entry;
        if (!ById.TryGetValue(id, out entry)) throw new ArgumentException("Unknown symbol identity.");
        foreach (DqixSymbolContext context in entry.Contexts) if (context.Id == contextId)
        {
            if (context.Status == "diagnostic-palette-unverified" && !diagnostic && !IsAuthorizedGrayscale(entry, context)) throw new InvalidOperationException("Diagnostic palette requires explicit opt-in.");
            if (context.Status == CandidateStatus && !candidate) throw new InvalidOperationException("Candidate palette requires explicit opt-in; it is not an admitted game palette.");
            return context;
        }
        throw new ArgumentException("Select an explicit available symbol palette context; no default/substitution.");
    }
    public static bool IsAuthorizedGrayscale(DqixSymbolEntry entry, DqixSymbolContext context)
    {
        return entry.Family == "obj_bt3-en" && entry.Index >= 32 && entry.Index <= 39 &&
            entry.Id == "obj-bt3-en-cell" + entry.Index.ToString("D3") &&
            context.Id == GrayscaleContext && context.Status == "diagnostic-palette-unverified" &&
            context.PaletteEncoding == "diagnostic-sRGB-index-ramp-v1";
    }
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
    private static int U16(byte[] bytes, int offset)
    {
        Require(offset >= 0 && offset <= bytes.Length - 2, "Diagnostic NCER range is invalid.");
        return bytes[offset] | bytes[offset + 1] << 8;
    }
    private static int U32(byte[] bytes, int offset)
    {
        Require(offset >= 0 && offset <= bytes.Length - 4, "Diagnostic NCER range is invalid.");
        return checked((int)BitConverter.ToUInt32(bytes, offset));
    }
    public static Bitmap RenderDiagnostic(byte[] root, DqixSymbolEntry entry, DqixSymbolDiagnosticRecipe recipe, string tint)
    {
        Require(recipe != null && recipe.Kind == "source-bound-native-index-diagnostic-v1" &&
            recipe.RootSourceId == "obj-bt3-root" && recipe.PacName == "obj_bt3_en.pac" &&
            recipe.NcgrName == "obj_bt.NCGR" && recipe.NcerName == "obj_bt.NCER" &&
            recipe.Cell == entry.Index && recipe.Mapping == 2 && recipe.SelectorByteScale == 128 &&
            entry.Family == "obj_bt3-en" && entry.Index >= 32 && entry.Index <= 39 &&
            entry.Id == "obj-bt3-en-cell" + entry.Index.ToString("D3"), "Diagnostic recipe is not an authorized source/cell/mapping.");
        Color color = ParseTint(tint);
        byte[] pac = null, ncgr = null, ncer = null;
        foreach (var member in DqixGpcVerifier.Read(root).Members) if (member.Name == recipe.PacName)
        { Require(pac == null, "Ambiguous diagnostic PAC."); pac = member.Data; }
        Require(pac != null, "Diagnostic PAC absent.");
        foreach (var member in DqixGraphics.ReadPac(pac))
        {
            if (member.Name == recipe.NcgrName) { Require(ncgr == null, "Ambiguous diagnostic NCGR."); ncgr = member.Data; }
            if (member.Name == recipe.NcerName) { Require(ncer == null, "Ambiguous diagnostic NCER."); ncer = member.Data; }
        }
        Require(ncgr != null && ncer != null && String.Equals(Hash(ncgr), recipe.NcgrSHA256, StringComparison.OrdinalIgnoreCase) &&
            String.Equals(Hash(ncer), recipe.NcerSHA256, StringComparison.OrdinalIgnoreCase), "Diagnostic native leaf hash differs.");
        var tiles = DqixGraphics.ReadNcgr(ncgr);
        Require(tiles.Bits == 4 && ncer.Length >= 16 && Encoding.ASCII.GetString(ncer, 0, 4) == "RECN", "Expected diagnostic 4bpp NCGR/NCER.");
        int block = U16(ncer, 12);
        Require(block <= ncer.Length - 8 && Encoding.ASCII.GetString(ncer, block, 4) == "KBEC", "Missing diagnostic CEBK.");
        int end = checked(block + U32(ncer, block + 4)), data = block + 8;
        int count = U16(ncer, data), table = checked(data + U32(ncer, data + 4));
        Require(end <= ncer.Length && U16(ncer, data + 2) == 0 && U32(ncer, data + 8) == 2 &&
            recipe.Cell < count && table >= data && table + count * 8 <= end, "Unsupported diagnostic cell table/mapping.");
        int descriptor = table + recipe.Cell * 8, oam = checked(table + count * 8 + U32(ncer, descriptor + 4));
        Require(U16(ncer, descriptor) == 1 && oam >= table + count * 8 && oam <= end - 6, "Expected one bounded diagnostic OAM object.");
        int a = U16(ncer, oam), b = U16(ncer, oam + 2), c = U16(ncer, oam + 4);
        Require(a == 0 && b == 0x4000 && c == 72 + entry.Index - 32 && entry.Width == 16 && entry.Height == 16,
            "Diagnostic native OAM geometry/selector/bank differs.");
        int offset = checked((c & 1023) * recipe.SelectorByteScale);
        Require(offset >= 0 && offset <= tiles.Pixels.Length - 128, "Diagnostic tile range exceeds NCGR.");
        var image = new Bitmap(16, 16, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        for (int y = 0; y < 16; y++) for (int x = 0; x < 16; x++)
        {
            int p = (y / 8 * 2 + x / 8) * 64 + y % 8 * 8 + x % 8;
            int index = (tiles.Pixels[offset + p / 2] >> ((p & 1) * 4)) & 15;
            image.SetPixel(x, y, index == 0 ? Color.FromArgb(0, 0, 0, 0) :
                Color.FromArgb(255, (index * color.R + 7) / 15, (index * color.G + 7) / 15, (index * color.B + 7) / 15));
        }
        return image;
    }
    private static Color ParseTint(string tint)
    {
        if (tint == null || tint == "grayscale") return Color.White;
        Require(tint.Length == 7 && tint[0] == '#', "Diagnostic tint must be grayscale or #RRGGBB.");
        for (int i = 1; i < 7; i++) Require(Uri.IsHexDigit(tint[i]), "Invalid diagnostic sRGB tint.");
        return Color.FromArgb(255, Convert.ToInt32(tint.Substring(1, 2), 16), Convert.ToInt32(tint.Substring(3, 2), 16), Convert.ToInt32(tint.Substring(5, 2), 16));
    }
    public static string RgbaHash(Bitmap image)
    {
        byte[] rgba = new byte[checked(image.Width * image.Height * 4)]; int offset = 0;
        for (int y = 0; y < image.Height; y++) for (int x = 0; x < image.Width; x++)
        {
            Color p = image.GetPixel(x, y); rgba[offset++] = p.R; rgba[offset++] = p.G; rgba[offset++] = p.B; rgba[offset++] = p.A;
        }
        return Hash(rgba);
    }
    private object CompositionMetadata(string id)
    {
        var entry = ById[id];
        var raw = (Dictionary<string, object>)rawEntries[id];
        object layout;
        raw.TryGetValue("Layout", out layout);
        var fields = layout as Dictionary<string, object>;
        object origin = null;
        string boundsRule = "Native context PNG bounds; source placement is retained in SourceLayout when available.";
        if (fields != null && fields.ContainsKey("Kind"))
        {
            if ((string)fields["Kind"] == "native-ncer-cell")
            {
                int x = Int32.MaxValue, y = Int32.MaxValue;
                foreach (object value in (object[])fields["Objects"])
                {
                    var part = (Dictionary<string, object>)value;
                    x = Math.Min(x, Convert.ToInt32(part["X"]));
                    y = Math.Min(y, Convert.ToInt32(part["Y"]));
                }
                if (x != Int32.MaxValue) origin = new { X = x, Y = y };
                boundsRule = "Native object-union crop; original signed NCER origin retained. No new trimming or padding.";
            }
            else if ((string)fields["Kind"] == "native-tile-group")
            {
                origin = new { X = 0, Y = 0 };
                boundsRule = "Native tile-group composition in declared tile order; no new trimming or padding.";
            }
        }
        return new { Kind = "native-assembled-context-png", RasterBounds = new { X = 0, Y = 0, Width = entry.Width, Height = entry.Height },
            SourceOrigin = origin, SourceLayout = layout, BoundsRule = boundsRule, DisplayBackgroundIncluded = false, DisplayZoomIncluded = false };
    }
    private byte[] ReadBytes(string id, string contextId, bool diagnostic, bool candidate = false)
    {
        DqixSymbolContext context = Context(id, contextId, diagnostic, candidate); DqixSymbolEntry entry = ById[id];
        VerifyInputs(); VerifyProof(entry, context);
        byte[] bytes = File.ReadAllBytes(RelativeFile(package, context.Png));
        if (!String.Equals(Hash(bytes), context.SHA256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Symbol PNG hash changed.");
        using (var stream = new MemoryStream(bytes)) using (var image = new Bitmap(stream))
        {
            if (image.Width != entry.Width || image.Height != entry.Height || !String.Equals(RgbaHash(image), context.RgbaSHA256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Symbol RGBA/geometry differs from independent pixel proof.");
            if (IsAuthorizedGrayscale(entry, context))
                using (var native = ReadDiagnostic(entry, context, "grayscale"))
                    Require(RgbaHash(native) == RgbaHash(image), "Diagnostic PNG differs from original native index composition.");
        }
        VerifyInputs(); VerifyProof(entry, context); return bytes;
    }
    public Bitmap ReadNative(string id, string contextId, bool diagnostic, bool candidate = false)
    {
        byte[] bytes = ReadBytes(id, contextId, diagnostic, candidate);
        using (var stream = new MemoryStream(bytes)) using (var image = new Bitmap(stream)) return new Bitmap(image);
    }
    private Bitmap ReadDiagnostic(DqixSymbolEntry entry, DqixSymbolContext context, string tint)
    {
        var recipe = json.Deserialize<DqixSymbolDiagnosticRecipe>(context.ConsumerProof);
        Require(Array.IndexOf(entry.SourceIds, recipe.RootSourceId) >= 0, "Diagnostic root is not an identity input.");
        return RenderDiagnostic(File.ReadAllBytes(RelativeFile(workspace, files[recipe.RootSourceId].Path)), entry, recipe, tint);
    }
    public Bitmap ReadNative(string id, string contextId, bool diagnostic, string tint, bool candidate = false)
    {
        byte[] bytes = ReadBytes(id, contextId, diagnostic, candidate);
        var context = Context(id, contextId, diagnostic, candidate);
        if (IsAuthorizedGrayscale(ById[id], context))
        {
            Bitmap result = ReadDiagnostic(ById[id], context, tint);
            try { VerifyInputs(); VerifyProof(ById[id], context); return result; } catch { result.Dispose(); throw; }
        }
        Require(tint == null || tint == "grayscale", "Tint is available only for authorized diagnostic cells32..39.");
        using (var stream = new MemoryStream(bytes)) using (var image = new Bitmap(stream)) return new Bitmap(image);
    }
    // Display-only read used by the list thumbnails and the interactive preview. The package and every
    // source/evidence input were hash-verified when the library loaded, so this avoids re-hashing the
    // large original sources (including the 256 MB owner ROM) for each visible row or reselection.
    // It still resolves the explicit context, re-verifies the palette slice/proof binding, and re-reads
    // and checks the exact packaged PNG bytes, geometry and RGBA pixel proof, so a changed context,
    // palette slice, proof receipt or package PNG is still rejected. Picks and exports keep using the
    // full ReadNative/ReadBytes path, which additionally re-hashes every source and evidence input.
    public Bitmap ReadDisplay(string id, string contextId, bool diagnostic, string tint, bool candidate = false)
    {
        DqixSymbolContext context = Context(id, contextId, diagnostic, candidate);
        DqixSymbolEntry entry = ById[id];
        VerifyProof(entry, context);
        if (IsAuthorizedGrayscale(entry, context)) return ReadDiagnostic(entry, context, tint);
        Require(tint == null || tint == "grayscale", "Tint is available only for authorized diagnostic cells32..39.");
        byte[] bytes = File.ReadAllBytes(RelativeFile(package, context.Png));
        if (!String.Equals(Hash(bytes), context.SHA256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Symbol PNG hash changed.");
        using (var stream = new MemoryStream(bytes)) using (var image = new Bitmap(stream))
        {
            if (image.Width != entry.Width || image.Height != entry.Height || !String.Equals(RgbaHash(image), context.RgbaSHA256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Symbol RGBA/geometry differs from independent pixel proof.");
            return new Bitmap(image);
        }
    }
    public Bitmap ReadDisplay(string id, string contextId, bool diagnostic) { return ReadDisplay(id, contextId, diagnostic, "grayscale"); }
    public string Details(string id)
    {
        if (!ById.ContainsKey(id)) throw new ArgumentException("Unknown symbol identity.");
        return json.Serialize(rawEntries[id]) + Environment.NewLine + Manifest.Coverage + "\r\nVerified colors do not establish native replacement readiness.";
    }
    public string Export(Dictionary<string, string> picks, string parent, bool diagnostic, bool candidate = false)
    {
        return Export(picks, parent, diagnostic, new Dictionary<string, string>(StringComparer.Ordinal), candidate);
    }
    public string Export(Dictionary<string, string> picks, string parent, bool diagnostic, Dictionary<string, string> tints, bool candidate = false)
    {
        if (picks == null || picks.Count == 0) throw new InvalidOperationException("Select symbol identities and explicit contexts first.");
        parent = Path.GetFullPath(parent);
        if (parent.StartsWith("\\\\") || !Directory.Exists(parent)) throw new IOException("Symbol export requires an existing local destination.");
        DqixViewerStartup.NoLinks(parent);
        var protectedRoots = new List<string> { package, Path.Combine(workspace, "UNPACKED"), Path.Combine(workspace, "FONT_MASK_LIBRARY"),
            Path.Combine(workspace, "TEXTURE_LIBRARY"), Path.Combine(workspace, "TEXTURE_LIBRARY_V2.work"), Path.Combine(workspace, "VIEWER_USER_DATA") };
        foreach (DqixSymbolFile file in files.Values)
        {
            string directory = Path.GetDirectoryName(RelativeFile(workspace, file.Path));
            if (!String.Equals(directory.TrimEnd('\\'), workspace.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) protectedRoots.Add(directory);
        }
        foreach (DqixSymbolEntry entry in Manifest.Entries) foreach (DqixSymbolContext context in entry.Contexts) protectedRoots.Add(Path.GetDirectoryName(RelativeFile(workspace, context.ProofPath)));
        if (textures != null) { protectedRoots.Add(textures.ManifestDirectory); protectedRoots.AddRange(textures.ProtectedDirectories); }
        foreach (string root in protectedRoots) if (Inside(parent, root) || Inside(root, parent)) throw new IOException("Symbol export overlaps protected inputs/owner state/helpers.");
        if (Inside(workspace, parent)) throw new IOException("Symbol export overlaps workspace/helpers.");
        foreach (string name in new[] { "manifest.json", "assets.csv", "symbol-export.json", "verification.json", "INCOMPLETE.txt" })
            if (File.Exists(Path.Combine(parent, name))) throw new IOException("Existing export/manifest destination is not allowed.");
        foreach (string path in Directory.GetFiles(parent))
            if (String.Equals(Path.GetExtension(path), ".cs", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(Path.GetExtension(path), ".ps1", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(Path.GetExtension(path), ".nds", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Symbol export destination contains protected helpers/original ROM.");
        VerifyInputs();
        var payloads = new Dictionary<string, byte[]>(StringComparer.Ordinal); var metadata = new List<object>();
        int metadataOnly = 0;
        var ids = new List<string>(picks.Keys); ids.Sort(StringComparer.Ordinal);
        for (int i = 0; i < ids.Count; i++)
        {
            string id = ids[i];
            if (picks[id] == UnresolvedMetadataContext)
            {
                DqixSymbolEntry unresolved;
                if (!ById.TryGetValue(id, out unresolved) || String.IsNullOrEmpty(unresolved.UnresolvedReason))
                    throw new ArgumentException("Metadata-only picks require an explicitly unresolved source identity.");
                metadataOnly++;
                metadata.Add(new { Entry = unresolved, SelectedContext = (string)null, OutputPng = (string)null,
                    MetadataOnly = true, Status = "palette-unresolved-metadata-only", Reason = unresolved.UnresolvedReason });
                continue;
            }
            DqixSymbolContext context = Context(id, picks[id], diagnostic, candidate);
            string name = "symbol-" + i.ToString("D3") + ".png";
            byte[] payload = ReadBytes(id, context.Id, diagnostic, candidate);
            string tint = "grayscale";
            if (tints.ContainsKey(id)) tint = tints[id];
            bool custom = IsAuthorizedGrayscale(ById[id], context);
            if (custom)
                using (Bitmap native = ReadNative(id, context.Id, diagnostic, tint, candidate))
                using (var stream = new MemoryStream())
                { native.Save(stream, System.Drawing.Imaging.ImageFormat.Png); payload = stream.ToArray(); }
            else Require(tint == "grayscale", "Non-diagnostic export cannot apply tint.");
            payloads.Add(name, payload);
            string outputRgba;
            using (var stream = new MemoryStream(payload)) using (var image = new Bitmap(stream)) outputRgba = RgbaHash(image);
            metadata.Add(new { Entry = ById[id], SelectedContext = context.Id, OutputPng = name, MetadataOnly = false,
                Status = context.Status, BindingSHA256 = BindingSHA256(ById[id], context), Composition = CompositionMetadata(id),
                OutputSHA256 = Hash(payload), OutputRgbaSHA256 = outputRgba, SelectedTint = custom ? tint : null,
                DiagnosticStatus = custom ? "USER DIAGNOSTIC COLORS — NOT GAME PALETTE PROOF" : null,
                CandidateStatus = context.Status == CandidateStatus ? "CANDIDATE — NOT ADMITTED GAME PALETTE; source-bound palette recipe, not a native consumer binding" : null,
                Transformation = custom ? "4bpp index0=(0,0,0,0); index1..15 opaque; sRGB channel=(index*tintChannel+7)/15 integer division; grayscale tint=(255,255,255); native NCER mapping2 selector*128, tile order TL,TR,BL,BR" : null,
                NativeIndexContext = custom ? json.DeserializeObject(context.ConsumerProof) : (context.Status == CandidateStatus ? json.DeserializeObject(context.ConsumerProof) : null) });
        }
        string output = Path.Combine(parent, "symbols-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(output, "INCOMPLETE.txt"), "Export incomplete; do not use.");
        foreach (var item in payloads) { File.WriteAllBytes(Path.Combine(output, item.Key), item.Value); Verify(Path.Combine(output, item.Key), Hash(item.Value)); }
        foreach (string id in ids) if (picks[id] != UnresolvedMetadataContext) ReadBytes(id, picks[id], diagnostic, candidate);
        VerifyInputs();
        string metadataPath = Path.Combine(output, "symbol-export.json");
        File.WriteAllText(metadataPath, json.Serialize(new { SchemaVersion = 1, Kind = Manifest.Kind, SyntheticFixture = Manifest.SyntheticFixture,
            ManifestSHA256 = ManifestSHA256, Coverage = Manifest.Coverage, NativeReplacementReady = false, Entries = metadata,
            Sources = Manifest.Sources, Evidence = Manifest.Evidence, SourceManifest = json.DeserializeObject(SourceManifestJson) }), new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(output, "verification.json"), json.Serialize(new { Status = "verified-exact-png-and-bound-source-metadata",
            Entries = ids.Count, Pngs = payloads.Count, MetadataOnlyEntries = metadataOnly, MetadataSHA256 = Hash(metadataPath) }), new UTF8Encoding(false));
        File.Delete(Path.Combine(output, "INCOMPLETE.txt")); return output;
    }
}

public sealed class DqixSymbolBrowser : UserControl
{
    public readonly DqixSymbolLibrary Library;
    private readonly ListBox entries = new ListBox { Dock = DockStyle.Fill, Name = "SymbolEntries", HorizontalScrollbar = true };
    private readonly DqixThumbnailStore thumbnails;
    private readonly DqixTileGallery grid = new DqixTileGallery { Name = "SymbolTiles", Dock = DockStyle.Fill, Visible = false };
    private bool gridLayout;
    private readonly ComboBox contexts = new ComboBox { Name = "SymbolContext", DropDownStyle = ComboBoxStyle.DropDownList, Width = 280 };
    private readonly DqixPixelCanvas canvas = new DqixPixelCanvas { Dock = DockStyle.Fill, Name = "SymbolPreview", Zoom = 4 };
    private readonly Label status = new Label { Name = "SymbolStatus", Dock = DockStyle.Top, AutoSize = true };
    private readonly TextBox details = new TextBox { Name = "SymbolDetails", Dock = DockStyle.Bottom, Height = 180, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, Visible = false };
    private readonly Dictionary<string, string> selected = new Dictionary<string, string>(StringComparer.Ordinal);
    private readonly Dictionary<string, string> selectedTints = new Dictionary<string, string>(StringComparer.Ordinal);
    private readonly Button tintButton = new Button { Name = "SymbolDiagnosticTint", Text = "Diagnostic tint...", AutoSize = true, Enabled = false };
    private readonly Button grayButton = new Button { Name = "SymbolDiagnosticGrayscale", Text = "Reset grayscale", AutoSize = true, Enabled = false };
    public string CurrentDiagnosticTint { get; private set; }
    private readonly Button currentPng = new Button { Name = "ExportCurrentSymbolPng", Text = "Export current PNG...", AutoSize = true, Enabled = false };
    private string query = ""; private bool filtering;
    public string CurrentEntryId { get; private set; }
    public string CurrentContextId { get; private set; }
    public string LastError { get; private set; }
    public string LastExportDirectory { get; private set; }
    public string CurrentPngExportParent { get; set; }
    public bool PreviewReady { get; private set; }
    public int SelectionCount { get { return selected.Count; } }
    public int VisibleEntryCount { get { return entries.Items.Count; } }
    public DqixPixelCanvas Canvas { get { return canvas; } }
    public string StatusText { get { return status.Text; } }
    public bool DetailsShown { get; private set; }
    public DqixSymbolBrowser(string workspace, string packageRelative, string expectedHash, DqixViewerLibrary textures)
    {
        Dock = DockStyle.Fill; Name = "SymbolsBrowser";
        entries.DrawMode = DrawMode.OwnerDrawFixed; entries.ItemHeight = DqixThumbnailList.RowHeight;
        entries.DrawItem += DrawEntry;
        thumbnails = new DqixThumbnailStore(entries, DqixThumbnailList.ImageSize.Width, DqixThumbnailList.ImageSize.Height);
        thumbnails.Changed += RefreshGrid;
        // Taller tiles with a second caption line, so every tile states its evidence class
        // (proven game colours / candidate not admitted / diagnostic grayscale) at a glance.
        grid.TileHeight = 150; grid.ShowSubtitles = true;
        grid.ItemActivated += delegate(DqixTileItem item) { DqixSymbolEntry entry = item.Tag as DqixSymbolEntry; if (entry != null) SelectEntry(entry.Id); };
        grid.TilePainted += OnTilePainted;
        var split = new SplitContainer { Dock = DockStyle.Fill, Width = 1000, SplitterDistance = 430 };
        var tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        tools.Controls.Add(contexts); tools.Controls.Add(tintButton); tools.Controls.Add(grayButton);
        tintButton.Click += delegate {
            using (var dialog = new ColorDialog { FullOpen = true, Color = Color.White })
                if (dialog.ShowDialog(this) == DialogResult.OK) Run(delegate { SetDiagnosticTint("#" + dialog.Color.R.ToString("X2") + dialog.Color.G.ToString("X2") + dialog.Color.B.ToString("X2")); });
        };
        grayButton.Click += delegate { Run(delegate { SetDiagnosticTint("grayscale"); }); };
        var zoom = new ComboBox { Name = "SymbolZoom", DropDownStyle = ComboBoxStyle.DropDownList };
        zoom.Items.AddRange(new object[] { 1, 2, 4, 8 }); zoom.SelectedItem = 4;
        zoom.SelectedIndexChanged += delegate { canvas.Zoom = (int)zoom.SelectedItem; };
        tools.Controls.Add(new Label { Text = "Display zoom only", AutoSize = true }); tools.Controls.Add(zoom);
        var pick = new Button { Name = "PickSymbol", Text = "Pick selected context", AutoSize = true };
        pick.Click += delegate { Run(delegate { SetSelected(CurrentEntryId, CurrentContextId, true); }); }; tools.Controls.Add(pick);
        var metadataPick = new Button { Name = "PickUnresolvedSymbolMetadata", Text = "Pick unresolved metadata only", AutoSize = true };
        metadataPick.Click += delegate { Run(delegate { SetSelected(CurrentEntryId, DqixSymbolLibrary.UnresolvedMetadataContext, true); }); };
        tools.Controls.Add(metadataPick);
        var clear = new Button { Name = "ClearSymbols", Text = "Clear symbol picks", AutoSize = true };
        clear.Click += delegate { selected.Clear(); selectedTints.Clear(); UpdateStatus(); }; tools.Controls.Add(clear);
        var export = new Button { Name = "ExportSymbols", Text = "Export selected PNGs + metadata", AutoSize = true };
        export.Click += delegate { using (var dialog = new FolderBrowserDialog { Description = "Choose a separate export parent, not source/package/owner inputs." })
            if (dialog.ShowDialog(this) == DialogResult.OK) Run(delegate { ExportSelected(dialog.SelectedPath); }); };
        tools.Controls.Add(export);
        var exportPreview = new Button { Name = "ExportSymbolPreview", Text = "Export preview...", AutoSize = true };
        exportPreview.Click += delegate { using (var dialog = new FolderBrowserDialog { Description = "Choose a destination for the preview export." })
            if (dialog.ShowDialog(this) == DialogResult.OK) Run(delegate { var r = ExportSymbolPreview(dialog.SelectedPath, new System.Collections.Generic.List<string>(), 0, 0); status.Text = "Preview exported: " + r.PngPath; }); };
        tools.Controls.Add(exportPreview);
        currentPng.Click += delegate {
            if (!String.IsNullOrEmpty(CurrentPngExportParent)) { Run(delegate { ExportCurrentPng(CurrentPngExportParent); }); return; }
            using (var dialog = new FolderBrowserDialog { Description = "Export the current native-size assembled PNG and bound metadata; no picks required." })
                if (dialog.ShowDialog(this) == DialogResult.OK) Run(delegate { ExportCurrentPng(dialog.SelectedPath); });
        };
        tools.Controls.Add(currentPng);
        split.Panel1.Controls.Add(entries); split.Panel1.Controls.Add(grid); split.Panel2.Controls.Add(canvas); split.Panel2.Controls.Add(details); split.Panel2.Controls.Add(status);
        Controls.Add(split); Controls.Add(tools);
        if (String.IsNullOrWhiteSpace(packageRelative)) {
            LastError = "No optional symbol evidence package is configured.";
            status.Text = "Symbols unavailable: " + LastError;
            tools.Enabled = false;
            return;
        }
        try { Library = new DqixSymbolLibrary(workspace, packageRelative, expectedHash, textures); }
        catch (Exception error) { LastError = error.Message; status.Text = "Symbols unavailable: " + error.Message; tools.Enabled = false; return; }
        entries.SelectedIndexChanged += delegate { if (!filtering && entries.SelectedItem != null) SelectEntry(((DqixSymbolEntry)entries.SelectedItem).Id); };
        contexts.SelectedIndexChanged += delegate { if (!filtering && contexts.SelectedItem != null) SelectContext(((DqixSymbolContext)contexts.SelectedItem).Id); };
        Filter();
    }
    private void Run(Action action)
    {
        try { action(); LastError = null; } catch (Exception error) { canvas.SetImage(null); PreviewReady = false; currentPng.Enabled = false; LastError = error.Message; status.Text = "Symbols unavailable: " + error.Message; }
    }
    private void UpdateStatus()
    {
        currentPng.Enabled = CurrentContextId != null && PreviewReady && canvas.Image != null;
        var current = contexts.SelectedItem as DqixSymbolContext;
        bool custom = CurrentEntryId != null && current != null && DqixSymbolLibrary.IsAuthorizedGrayscale(Library.ById[CurrentEntryId], current);
        bool isCandidate = current != null && current.Status == DqixSymbolLibrary.CandidateStatus;
        tintButton.Enabled = grayButton.Enabled = custom && currentPng.Enabled;
        string contextStatus = "Choose an explicit palette context; unresolved sources have no preview. ";
        if (CurrentEntryId != null && Library.ById[CurrentEntryId].Contexts.Length == 0)
            contextStatus = "Palette unresolved: " + Library.ById[CurrentEntryId].UnresolvedReason + " ";
        else if (CurrentEntryId != null && contexts.Items.Count == 0)
            contextStatus = "No palette context is available for this identity; it has no preview. ";
        else if (CurrentEntryId != null && current == null && contexts.Items.Count > 1)
            contextStatus = contexts.Items.Count + " explicit palette contexts are available; none is selected and none is a default. ";
        status.Text = (Library.Manifest.SyntheticFixture ? "SYNTHETIC FIXTURE — NOT GAME PALETTE PROOF. " : "") +
            (CurrentContextId == null ? contextStatus :
            ((DqixSymbolContext)contexts.SelectedItem).Status + " — " + CurrentContextId + ". ") +
            (custom ? "UNCATEGORIZED — USER DIAGNOSTIC COLORS — NOT GAME PALETTE PROOF. Tint: " + CurrentDiagnosticTint + ". " : "") +
            (isCandidate ? "CANDIDATE — NOT AN ADMITTED GAME PALETTE AND NOT A NATIVE CONSUMER BINDING. " : "") +
            selected.Count + " separate symbol picks. Not native replacement ready.";
    }
    public void ShowDetails(bool value) { DetailsShown = value; details.Visible = value; }
    public void SetSharedQuery(string value) { if (query != value) { query = value; Filter(); } }
    private void Filter()
    {
        if (Library == null) return;
        string old = CurrentEntryId, oldContext = CurrentContextId; filtering = true; entries.BeginUpdate();
        try
        {
            entries.Items.Clear();
            foreach (DqixSymbolEntry entry in Library.Manifest.Entries)
                if ((entry.Id + " " + Library.Details(entry.Id)).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0) entries.Items.Add(entry);
        }
        finally { entries.EndUpdate(); filtering = false; }
        CurrentEntryId = CurrentContextId = null; contexts.Items.Clear(); canvas.SetImage(null); details.Clear(); PreviewReady = true; UpdateStatus();
        if (old != null) foreach (DqixSymbolEntry entry in entries.Items) if (entry.Id == old)
        {
            SelectEntry(old);
            if (oldContext != null) foreach (DqixSymbolContext context in contexts.Items) if (context.Id == oldContext) { SelectContext(oldContext); break; }
            break;
        }
        if (CurrentEntryId == null && entries.Items.Count > 0)
            SelectEntry(((DqixSymbolEntry)entries.Items[0]).Id);
        if (gridLayout) BuildGrid();
    }
    public void SelectEntry(string id)
    {
        if (Library == null || !Library.ById.ContainsKey(id)) throw new ArgumentException("Unknown symbol identity.");
        bool visible = false; foreach (DqixSymbolEntry item in entries.Items) if (item.Id == id) visible = true;
        if (!visible) throw new ArgumentException("Symbol not in current filter.");
        filtering = true;
        try
        {
            entries.SelectedItem = Library.ById[id]; contexts.Items.Clear(); CurrentEntryId = id; CurrentContextId = null; CurrentDiagnosticTint = "grayscale"; canvas.SetImage(null);
            // Every context is listed: proven game colours, candidate banks and authorized grayscale
            // diagnostics alike. The list is display-only, each context's own status stays on the row
            // and in the status line, and nothing here admits a palette or substitutes one for another.
            foreach (DqixSymbolContext context in Library.ById[id].Contexts) contexts.Items.Add(context);
            contexts.SelectedIndex = -1; details.Text = Library.Details(id); PreviewReady = true; UpdateStatus();
        }
        finally { filtering = false; }
        DqixSymbolContext automatic = null;
        int proven = 0;
        foreach (DqixSymbolContext context in contexts.Items)
            if (context.Status == "proven-game-colors") { automatic = context; proven++; }
        if (proven == 1) SelectContext(automatic.Id);
        else if (proven == 0 && contexts.Items.Count == 1)
            SelectContext(((DqixSymbolContext)contexts.Items[0]).Id);
        SelectTile(id);
    }
    private void SelectTile(string id)
    {
        foreach (DqixTileItem item in grid.Items)
        {
            DqixSymbolEntry entry = item.Tag as DqixSymbolEntry;
            if (entry != null && entry.Id == id) { grid.SetSelected(item); return; }
        }
    }
    public void SelectContext(string contextId)
    {
        if (CurrentEntryId == null) throw new InvalidOperationException("Select a symbol source first.");
        DqixSymbolContext chosen = null;
        foreach (DqixSymbolContext context in contexts.Items) if (context.Id == contextId) chosen = context;
        if (chosen == null) throw new ArgumentException("Context unavailable; no substitution.");
        filtering = true; contexts.SelectedItem = chosen; filtering = false;
        CurrentContextId = null; CurrentDiagnosticTint = "grayscale"; canvas.SetImage(null);
        Run(delegate {
            canvas.SetImage(Library.ReadDisplay(CurrentEntryId, contextId, true, "grayscale", true));
            CurrentContextId = contextId; PreviewReady = true; UpdateStatus();
        });
    }
    public void SetSelected(string id, string contextId, bool value)
    {
        if (!value) { selected.Remove(id); selectedTints.Remove(id); UpdateStatus(); return; }
        if (contextId == DqixSymbolLibrary.UnresolvedMetadataContext)
        {
            DqixSymbolEntry entry;
            // "Unresolved" is an explicit identity-level blocker, not merely an empty context list: an
            // identity may carry an unadmitted candidate context and still have no admitted palette.
            if (id == null || !Library.ById.TryGetValue(id, out entry) || String.IsNullOrEmpty(entry.UnresolvedReason))
                throw new InvalidOperationException("Choose an unresolved source explicitly for metadata-only picks.");
            Library.VerifyInputs(); selected[id] = contextId; selectedTints.Remove(id); UpdateStatus(); return;
        }
        using (Bitmap image = Library.ReadNative(id, contextId, true, true)) { }
        if (contextId == DqixSymbolLibrary.GrayscaleContext)
        {
            if (id != CurrentEntryId || contextId != CurrentContextId || !PreviewReady || canvas.Image == null)
                throw new InvalidOperationException("Preview the diagnostic tint before capturing a pick.");
            selectedTints[id] = CurrentDiagnosticTint;
        }
        else selectedTints.Remove(id);
        selected[id] = contextId; UpdateStatus();
    }
    public void SetDiagnosticTint(string tint)
    {
        try
        {
            if (CurrentEntryId == null || CurrentContextId != DqixSymbolLibrary.GrayscaleContext)
                throw new InvalidOperationException("Select an authorized diagnostic cell32..39 first.");
            using (var image = Library.ReadDisplay(CurrentEntryId, CurrentContextId, false, tint))
                canvas.SetImage(new Bitmap(image));
            CurrentDiagnosticTint = tint == null ? "grayscale" : tint.ToUpperInvariant();
            if (CurrentDiagnosticTint == "GRAYSCALE") CurrentDiagnosticTint = "grayscale";
            PreviewReady = true; LastError = null; UpdateStatus();
        }
        catch { canvas.SetImage(null); PreviewReady = false; currentPng.Enabled = tintButton.Enabled = grayButton.Enabled = false; throw; }
    }
    public string ExportSelected(string parent)
    {
        LastExportDirectory = Library.Export(selected, parent, true, selectedTints, true);
        status.Text = "Source-bound symbols export; diagnostic tints captured at pick time — NOT GAME PALETTE PROOF; unresolved picks metadata only: " + LastExportDirectory; return LastExportDirectory;
    }
    public string ExportCurrentPng(string parent)
    {
        LastExportDirectory = null;
        try
        {
            if (Library == null || CurrentEntryId == null || CurrentContextId == null || !PreviewReady || canvas.Image == null)
                throw new InvalidOperationException("Choose an available explicit palette context with a native assembled preview; unresolved or ambiguous sources cannot export a PNG.");
            using (Bitmap native = Library.ReadNative(CurrentEntryId, CurrentContextId, true, CurrentDiagnosticTint, true))
                if (native.Width != canvas.Image.Width || native.Height != canvas.Image.Height || DqixSymbolLibrary.RgbaHash(native) != DqixSymbolLibrary.RgbaHash(canvas.Image))
                    throw new InvalidDataException("Current symbol preview is stale or differs from its source-bound native PNG.");
            var pick = new Dictionary<string, string>(StringComparer.Ordinal);
            pick.Add(CurrentEntryId, CurrentContextId);
            var tint = new Dictionary<string, string>(StringComparer.Ordinal);
            if (CurrentContextId == DqixSymbolLibrary.GrayscaleContext) tint.Add(CurrentEntryId, CurrentDiagnosticTint);
            LastExportDirectory = Library.Export(pick, parent, true, tint, true);
            status.Text = ((DqixSymbolContext)contexts.SelectedItem).Status +
                (CurrentContextId == DqixSymbolLibrary.GrayscaleContext ? " — USER DIAGNOSTIC COLORS — NOT GAME PALETTE PROOF. Tint: " + CurrentDiagnosticTint : "") +
                " — Current native-size assembled PNG + bound context metadata exported (display background/zoom excluded): " + LastExportDirectory;
            return LastExportDirectory;
        }
        catch
        {
            canvas.SetImage(null); PreviewReady = false; currentPng.Enabled = false;
            throw;
        }
    }
    // The grid/list preference is one in-session display choice shared with the viewer heading. The
    // gallery reuses the same thumbnail store as the list; picks still go through the explicit button.
    public bool GridLayout { get { return gridLayout; } }
    public void SetGridLayout(bool value)
    {
        if (Library == null) { gridLayout = false; grid.Visible = false; entries.Visible = true; return; }
        bool changed = gridLayout != value; gridLayout = value;
        grid.Visible = value; entries.Visible = !value;
        grid.Appearance = canvas.Appearance;
        if (value && changed) BuildGrid();
    }
    private void BuildGrid()
    {
        grid.Reset();
        grid.ShowChecks = false;
        foreach (object value in entries.Items) grid.Items.Add(CreateTile((DqixSymbolEntry)value));
        grid.Finish();
    }
    // One cache key per identity. Every context class is always available now, so the thumbnail for
    // an identity no longer depends on which opt-in is set and the key is just the identity.
    private string ThumbKey(string id)
    {
        return id;
    }
    private DqixTileItem CreateTile(DqixSymbolEntry entry)
    {
        string key = ThumbKey(entry.Id);
        Bitmap image = thumbnails.Get(key);
        bool failed = thumbnails.IsFailed(key);
        return new DqixTileItem { Tag = entry, Title = entry.Id,
            Subtitle = ContextSummary(entry, true),
            Image = image, ShowCheck = false, Error = failed ? "no preview" : null };
    }
    // One-line honesty label per identity. The list rows show the full wording; the narrow tiles
    // show only the class word, because the tile's class is already stated in its subtitle and every
    // non-proven class stays visibly caveated wherever the pixels are shown or exported.
    private static string ContextSummary(DqixSymbolEntry entry, bool compact)
    {
        if (entry.Contexts.Length == 0) return "palette unresolved — no preview";
        bool proven = false, candidateContext = false, diagnosticContext = false;
        foreach (DqixSymbolContext context in entry.Contexts)
        {
            if (context.Status == "proven-game-colors") proven = true;
            else if (context.Status == DqixSymbolLibrary.CandidateStatus) candidateContext = true;
            else diagnosticContext = true;
        }
        var parts = new List<string>();
        if (proven) parts.Add(compact ? "proven colours" : "proven game colours");
        if (candidateContext) parts.Add(compact ? "candidate" : "candidate — not admitted");
        if (diagnosticContext) parts.Add(compact ? "diagnostic grey" : "diagnostic grayscale — not game colours");
        return String.Join(" + ", parts.ToArray());
    }
    // Thumbnails load lazily only for tiles actually painted, exactly like the list rows.
    private void OnTilePainted(DqixTileItem item)
    {
        if (!gridLayout || Library == null) return;
        DqixSymbolEntry entry = item.Tag as DqixSymbolEntry;
        if (entry == null || item.Image != null || thumbnails.IsFailed(ThumbKey(entry.Id))) return;
        RequestThumbnail(entry.Id);
    }
    private void RefreshGrid()
    {
        if (!gridLayout || grid.Items.Count == 0) return;
        foreach (DqixTileItem item in grid.Items)
        {
            DqixSymbolEntry entry = item.Tag as DqixSymbolEntry;
            if (entry == null) continue;
            string key = ThumbKey(entry.Id);
            item.Image = thumbnails.Get(key);
            item.Error = thumbnails.IsFailed(key) ? "no preview" : null;
        }
        grid.Invalidate();
    }
    // Display-only row thumbnails. Each identity resolves through its sole proven context, else its
    // first candidate, else an authorized grayscale diagnostic; resolution happens once, in the
    // background, through the display-only read so a long list does not re-hash every
    // source/evidence input per row. Palette proof and exports are unchanged: identities with no
    // context still show "no preview" rather than a guess.
    private void DrawEntry(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= entries.Items.Count) return;
        DqixSymbolEntry entry = (DqixSymbolEntry)entries.Items[e.Index];
        string key = ThumbKey(entry.Id);
        Bitmap image = thumbnails.Get(key);
        bool failed = thumbnails.IsFailed(key);
        if (image == null && !failed && Library != null) RequestThumbnail(entry.Id);
        DqixThumbnailList.PaintRow(e, canvas.Appearance, image, entry.Id,
            ContextSummary(entry, false),
            false, CheckState.Unchecked, failed ? "no preview" : null, image == null && !failed);
    }
    // The decision — which context to show — is made here on the UI thread and captured by the
    // closure, so the cache key and the pixels it names always agree.
    private DqixSymbolContext ThumbnailContext(DqixSymbolEntry entry)
    {
        foreach (DqixSymbolContext context in entry.Contexts)
            if (context.Status == "proven-game-colors") return context;
        // A candidate outranks an authorized grayscale diagnostic, because a candidate is a
        // real-palette composition while the diagnostic is a synthetic index ramp. An identity with
        // none of the three shows nothing.
        foreach (DqixSymbolContext context in entry.Contexts)
            if (context.Status == DqixSymbolLibrary.CandidateStatus) return context;
        foreach (DqixSymbolContext context in entry.Contexts)
            if (DqixSymbolLibrary.IsAuthorizedGrayscale(entry, context)) return context;
        return null;
    }
    private void RequestThumbnail(string id)
    {
        DqixSymbolContext chosen = ThumbnailContext(Library.ById[id]);
        thumbnails.Request(ThumbKey(id), delegate
        {
            if (chosen == null) return null;
            return Library.ReadDisplay(id, chosen.Id, true, "grayscale", true);
        });
    }
    public DqixPreviewExport.StillResult ExportSymbolPreview(string parent, IEnumerable<string> protectedRoots, int width, int height)
    {
        if (!PreviewReady || canvas == null || canvas.Image == null)
            throw new InvalidOperationException("No verified symbol preview.");
        var img = canvas.Image;
        int w = width > 0 ? width : img.Width;
        int h = height > 0 ? height : img.Height;
        if (w <= 0 || h <= 0) throw new ArgumentException("Invalid dimensions.");
        string expectedHash = DqixTextureExport.NativeRgbaHash(img);
        var recipe = new DqixPreviewExport.StillRecipe
        {
            Section = "Symbols",
            Identity = (CurrentEntryId ?? "symbol") + ":" + (CurrentContextId ?? "context"),
            Label = CurrentEntryId ?? "symbol",
            CaptureMode = "content",
            Width = w,
            Height = h,
            SizeMode = "current-preview",
            BackgroundArgb = unchecked((int)0xFFFFFFFF),
            PreserveAlpha = true,
            TimingProfileVersion = DqixPreviewTiming.ProfileVersion,
            SamplingMode = "static",
        };
        recipe.SourceHashes["preview-rgba-sha256"] = expectedHash;
        recipe.Limitations.Add("Symbol diagnostic tint preview; not a native export.");
        var roots = new List<string>(Library.ProtectedDirectories);
        if (protectedRoots != null) roots.AddRange(protectedRoots);
        return DqixPreviewExport.ExportStill(recipe, delegate
        {
            var currentImg = canvas.Image;
            if (currentImg == null) throw new IOException("Symbol preview unavailable.");
            string actual = DqixTextureExport.NativeRgbaHash(currentImg);
            if (!String.Equals(actual, expectedHash, StringComparison.Ordinal)) throw new IOException("Symbol preview changed before export.");
            if (w != currentImg.Width || h != currentImg.Height)
            {
                var scaled = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                    g.DrawImage(currentImg, 0, 0, w, h);
                }
                return scaled;
            }
            return new Bitmap(currentImg);
        }, parent, roots);
    }

    protected override void Dispose(bool disposing) { if (disposing) { canvas.SetImage(null); if (thumbnails != null) { thumbnails.Changed -= RefreshGrid; thumbnails.Dispose(); } } base.Dispose(disposing); }
}
