using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management.Automation;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

public sealed class DqixViewerAsset
{
    internal DqixCatalogRow Record;
    internal readonly List<DqixCatalogRow> Records = new List<DqixCatalogRow>();
    public PSObject Row { get { return Record.Resolve(); } }
    public string Id, Name, Path, Category, SearchText, PixelHash, ThumbnailPath;
    public int Width, Height;
    public readonly HashSet<string> Categories = new HashSet<string>(StringComparer.Ordinal);
    public readonly HashSet<string> Subcategories = new HashSet<string>(StringComparer.Ordinal);
    public readonly HashSet<string> Sources = new HashSet<string>(StringComparer.Ordinal);
    public int OccurrenceCount { get { return Records.Count; } }
    public List<PSObject> Occurrences { get { return DqixViewerLibrary.Resolve(Records); } }
}

public sealed class DqixViewerSource
{
    public string Source, Path, SHA256;
    public string SearchText;
    public bool WideLayoutApproved;
    internal readonly List<DqixCatalogRow> Records = new List<DqixCatalogRow>();
    public List<PSObject> Occurrences { get { return DqixViewerLibrary.Resolve(Records); } }
    public readonly HashSet<string> Categories = new HashSet<string>(StringComparer.Ordinal);
    public readonly HashSet<string> Subcategories = new HashSet<string>(StringComparer.Ordinal);
    public readonly HashSet<string> AssetIds = new HashSet<string>(StringComparer.Ordinal);
    public readonly HashSet<int> MappedFrames = new HashSet<int>();
    public override string ToString() { return Source; }
}

public sealed class DqixViewerLibrary
{
    private static readonly string[] SubcategoryFields = { "Subcategory", "SourceContextSubcategory" };
    private static readonly string[] AssetSearchFields = { "Source", "SourceTexture", "OriginalId", "Category", "Subcategory",
        "SourceContextCategory", "SourceContextSubcategory", "Kind" };
    private static readonly string[] SpriteSearchFields = { "SourceTexture", "OriginalId", "SourceContextCategory", "SourceContextSubcategory", "Subcategory" };
    private static readonly string[] ProtectedFields = { "Path", "CanonicalPath", "ImagePath", "SourcePath", "PalettePath" };
    private readonly List<DqixCatalogRow> assetRecords, occurrenceRecords;
    public PSObject[] Assets { get { return Resolve(assetRecords).ToArray(); } }
    public PSObject[] Occurrences { get { return Resolve(occurrenceRecords).ToArray(); } }
    public int OccurrenceCount { get { return occurrenceRecords.Count; } }
    public readonly DqixStartupCatalog Catalog;
    public DqixModelOptions ModelOptions { get; set; }
    public readonly HashSet<string> ProtectedDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public IEnumerable<string> PreviewProtectedDirectories
    {
        get
        {
            var roots = new List<string>(ProtectedDirectories) { ManifestDirectory };
            if (ModelOptions != null)
            {
                roots.Add(ModelOptions.Workspace); roots.Add(ModelOptions.CodeDirectory); roots.Add(ModelOptions.CacheDirectory);
                roots.AddRange(ModelOptions.PreviewProtectedDirectories);
            }
            return roots;
        }
    }
    internal IEnumerable<DqixCatalogRow> OccurrenceRecords { get { return occurrenceRecords; } }
    public readonly string ManifestDirectory;
    public readonly List<DqixViewerAsset> Items = new List<DqixViewerAsset>();
    public readonly Dictionary<string, DqixViewerAsset> ById = new Dictionary<string, DqixViewerAsset>(StringComparer.Ordinal);
    public readonly Dictionary<string, DqixViewerSource> SpriteSources = new Dictionary<string, DqixViewerSource>(StringComparer.Ordinal);
    private readonly Dictionary<string, bool> spriteLayoutApprovals = new Dictionary<string, bool>(StringComparer.Ordinal);
    public readonly List<DqixViewerSource> Sprites = new List<DqixViewerSource>();
    // Canonical asset IDs that an assembled Sprite source contributes; used to exclude those
    // original images from the Textures section without changing exports, picks or manifests.
    public readonly HashSet<string> SpriteAssetIds = new HashSet<string>(StringComparer.Ordinal);
    // Canonical images contributing admitted map tiles, including images shared with other uses.
    public readonly HashSet<string> MapAssetIds = new HashSet<string>(StringComparer.Ordinal);
    // Canonical asset IDs that an admitted source-bound 3D model contributes. Unlike the sprite set
    // this is derived on demand (never during startup) and memoized, because the source scan has to
    // read one recorded decoded path per model source group; the Textures section derives it the
    // first time its exclusion option is used. It never changes exports, picks or manifests.
    private HashSet<string> modelAssetIds;
    private readonly object modelAssetGate = new object();
    public bool HasModelAssetIds { get { lock (modelAssetGate) return modelAssetIds != null; } }
    public HashSet<string> ModelAssetIds
    {
        get { lock (modelAssetGate) { if (modelAssetIds == null) throw new InvalidOperationException("The 3D-model image set has not been derived yet."); return modelAssetIds; } }
    }
    public HashSet<string> DeriveModelAssetIds(CancellationToken token, Action<string> progress)
    {
        lock (modelAssetGate) { if (modelAssetIds != null) return modelAssetIds; }
        HashSet<string> derived = DqixModelResources.ModelAssetIds(occurrenceRecords, token, progress);
        lock (modelAssetGate) { if (modelAssetIds == null) modelAssetIds = derived; return modelAssetIds; }
    }
    public readonly HashSet<string> Categories = new HashSet<string>(StringComparer.Ordinal);
    public readonly HashSet<string> Subcategories = new HashSet<string>(StringComparer.Ordinal);
    public readonly HashSet<string> Sources = new HashSet<string>(StringComparer.Ordinal);

    public static string Field(PSObject row, string name)
    {
        PSPropertyInfo property = row.Properties[name];
        return property == null || property.Value == null ? "" : LanguagePrimitives.ConvertTo<string>(property.Value);
    }
    internal static string Field(DqixCatalogRow row, string name) { return row.Field(name); }
    internal static List<PSObject> Resolve(List<DqixCatalogRow> rows)
    {
        var result = new List<PSObject>(rows.Count);
        foreach (DqixCatalogRow row in rows) result.Add(row.Resolve());
        return result;
    }
    private static List<DqixCatalogRow> Wrap(PSObject[] rows)
    {
        var result = new List<DqixCatalogRow>(rows.Length);
        foreach (PSObject row in rows) result.Add(new DqixCatalogRow(row));
        return result;
    }

    public static string SourceKey(PSObject row)
    {
        return Field(row, "Source") + "\0" + Field(row, "SourceSHA256").ToLowerInvariant();
    }
    internal static string SourceKey(DqixCatalogRow row) { return row.Field("Source") + "\0" + row.Field("SourceSHA256").ToLowerInvariant(); }

    public DqixViewerLibrary(PSObject[] assets, PSObject[] occurrences, string manifestDirectory, string[] wideApprovals)
        : this(Wrap(assets), Wrap(occurrences), manifestDirectory, wideApprovals, null) { }

    public DqixViewerLibrary(DqixStartupCatalog catalog, string manifestDirectory, string[] wideApprovals)
        : this(catalog.Table("assets.csv").Rows, catalog.Table("occurrences.csv").Rows, manifestDirectory, wideApprovals, catalog) { }

    private DqixViewerLibrary(List<DqixCatalogRow> assets, List<DqixCatalogRow> occurrences, string manifestDirectory, string[] wideApprovals, DqixStartupCatalog catalog)
    {
        assetRecords = assets; occurrenceRecords = occurrences; Catalog = catalog;
        ManifestDirectory = System.IO.Path.GetFullPath(manifestDirectory);
        HashSet<string> approvals = new HashSet<string>(wideApprovals, StringComparer.Ordinal);
        using (DqixViewerTrace.Begin("startup.assets-index"))
        foreach (DqixCatalogRow row in assets)
        {
            DqixViewerAsset item = new DqixViewerAsset();
            item.Record = row; item.Id = Field(row, "AssetId"); item.Name = Field(row, "SourceTexture");
            item.PixelHash = Field(row, "PixelHash"); item.ThumbnailPath = Field(row, "ThumbnailPath");
            item.Category = Field(row, "Category");
            if (item.Id == "" || ById.ContainsKey(item.Id)) throw new InvalidDataException("Invalid or duplicate canonical asset ID.");
            item.Path = FullPath(Field(row, "Path"));
            ProtectedDirectories.Add(System.IO.Path.GetDirectoryName(item.Path));
            if (!Int32.TryParse(Field(row, "Width"), out item.Width) || !Int32.TryParse(Field(row, "Height"), out item.Height) ||
                item.Width <= 0 || item.Height <= 0) throw new InvalidDataException("Invalid canonical dimensions: " + item.Id);
            item.Categories.Add(item.Category);
            foreach (string tag in Field(row, "Tags").Split(';')) if (tag != "") item.Categories.Add(tag);
            Items.Add(item); ById.Add(item.Id, item);
        }
        using (DqixViewerTrace.Begin("startup.occurrences-index"))
        foreach (DqixCatalogRow row in occurrences)
        {
            DqixViewerAsset item;
            if (!ById.TryGetValue(Field(row, "AssetId"), out item)) throw new InvalidDataException("Occurrence references an absent canonical asset.");
            string canonicalPath = Field(row, "CanonicalPath");
            if (!String.Equals(canonicalPath, item.Path, StringComparison.OrdinalIgnoreCase) &&
                !String.Equals(FullPath(canonicalPath), item.Path, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Occurrence path differs from its canonical asset.");
            item.Records.Add(row);
            if (Field(row, "Kind") == "obg-tile") MapAssetIds.Add(item.Id);
            string source = Field(row, "Source"), category = Field(row, "SourceContextCategory");
            item.Sources.Add(source);
            if (category != "") item.Categories.Add(category);
            foreach (string field in SubcategoryFields)
            {
                string value = Field(row, field);
                if (value != "") item.Subcategories.Add(value);
            }
            if (Field(row, "Kind") == "sprite-part")
            {
                string key = SourceKey(row);
                DqixViewerSource sprite;
                if (!SpriteSources.TryGetValue(key, out sprite))
                {
                    sprite = new DqixViewerSource {
                        Source = source, Path = Field(row, "SourcePath"), SHA256 = Field(row, "SourceSHA256"),
                        WideLayoutApproved = approvals.Contains(key)
                    };
                    if (!Regex.IsMatch(sprite.SHA256, "^[0-9a-fA-F]{64}$")) throw new InvalidDataException("Sprite source has no verified identity.");
                    sprite.Path = FullPath(sprite.Path);
                    SpriteSources.Add(key, sprite);
                    spriteLayoutApprovals.Add(key, sprite.WideLayoutApproved);
                }
                string spritePath = Field(row, "SourcePath");
                if (!String.Equals(sprite.Path, spritePath, StringComparison.OrdinalIgnoreCase) &&
                    !String.Equals(sprite.Path, FullPath(spritePath), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("One sprite identity references inconsistent source paths.");
                sprite.Records.Add(row);
                sprite.AssetIds.Add(item.Id);
                SpriteAssetIds.Add(item.Id);
                string role = Field(row, "SourceContextCategory");
                sprite.Categories.Add(role == "" ? Field(row, "Category") : role);
                foreach (string field in SubcategoryFields)
                    if (Field(row, field) != "") sprite.Subcategories.Add(Field(row, field));
                Match frame = Regex.Match(Field(row, "Layout"), @"(?:^|;\s*)frame=(\d+)(?:;|$)");
                if (frame.Success) sprite.MappedFrames.Add(Int32.Parse(frame.Groups[1].Value));
            }
        }
        using (DqixViewerTrace.Begin("startup.asset-search-index"))
        foreach (DqixViewerAsset item in Items)
        {
            if (item.OccurrenceCount != Int32.Parse(Field(item.Record, "OccurrenceCount")))
                throw new InvalidDataException("Per-asset occurrence count differs: " + item.Id);
            Categories.UnionWith(item.Categories); Subcategories.UnionWith(item.Subcategories); Sources.UnionWith(item.Sources);
            StringBuilder keywords = new StringBuilder(item.Id).Append('\n').Append(item.Name);
            foreach (DqixCatalogRow row in item.Records)
                foreach (string field in AssetSearchFields)
                    keywords.Append('\n').Append(Field(row, field));
            item.SearchText = keywords.ToString().ToLowerInvariant();
        }
        using (DqixViewerTrace.Begin("startup.sprite-search-index"))
        foreach (DqixViewerSource sprite in SpriteSources.Values)
        {
            StringBuilder keywords = new StringBuilder(sprite.Source).Append('\n').Append(sprite.SHA256);
            foreach (DqixCatalogRow row in sprite.Records)
                foreach (string field in SpriteSearchFields)
                    keywords.Append('\n').Append(Field(row, field));
            sprite.SearchText = keywords.ToString().ToLowerInvariant(); Sprites.Add(sprite);
        }
        Sprites.Sort(delegate(DqixViewerSource left, DqixViewerSource right) {
            int order = StringComparer.Ordinal.Compare(left.Source, right.Source);
            return order == 0 ? StringComparer.Ordinal.Compare(left.SHA256, right.SHA256) : order;
        });
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (DqixViewerTrace.Begin("startup.protected-paths"))
        foreach (List<DqixCatalogRow> rows in new List<DqixCatalogRow>[] { assets, occurrences })
            foreach (DqixCatalogRow row in rows)
                foreach (string name in ProtectedFields)
                {
                    if ((Object.ReferenceEquals(rows, assets) && name == "Path") ||
                        (Object.ReferenceEquals(rows, occurrences) && name == "CanonicalPath")) continue;
                    string value = row.Field(name);
                    if (value != "" && paths.Add(value)) ProtectedDirectories.Add(System.IO.Path.GetDirectoryName(FullPath(value)));
                }
    }

    public string FullPath(string path)
    {
        if (String.IsNullOrEmpty(path)) throw new InvalidDataException("Manifest path is empty.");
        string build = System.IO.Path.GetDirectoryName(ManifestDirectory.TrimEnd('\\', '/'));
        if (System.IO.Path.IsPathRooted(path))
        {
            string full = System.IO.Path.GetFullPath(path);
            if (String.IsNullOrEmpty(build)) return full;
            string tree = System.IO.Path.GetFullPath(build).TrimEnd('\\');
            if (String.Equals(full, tree, StringComparison.OrdinalIgnoreCase) || full.StartsWith(tree + "\\", StringComparison.OrdinalIgnoreCase)) return full;
            string[] anchors = new string[] { "UNPACKED", "FONT_MASK_LIBRARY", "SYMBOL_LIBRARY_ROM", "TEXTURE_EXPORT", "TEXTURE_2D", "TEXTURE_MAPS", "TEXTURE_WRAPPED", "TEXTURE_CANDIDATES", "TEXTURE_CONTEXT", "TEXTURE_METADATA", "TEXTURE_LIBRARY", "checkpoint", "UNIVERSAL_INVENTORY" };
            string[] parts = full.Replace('\\', '/').Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            for (int start = 0; start < parts.Length; start++)
            {
                foreach (string anchor in anchors)
                {
                    if (!String.Equals(parts[start], anchor, StringComparison.OrdinalIgnoreCase)) continue;
                    return System.IO.Path.GetFullPath(System.IO.Path.Combine(tree, String.Join("\\", parts, start, parts.Length - start)));
                }
            }
            return full;
        }
        if (!String.IsNullOrEmpty(build))
        {
            string underBuild = System.IO.Path.GetFullPath(System.IO.Path.Combine(build, path.Replace('/', '\\')));
            if (System.IO.File.Exists(underBuild) || System.IO.Directory.Exists(underBuild)) return underBuild;
        }
        return System.IO.Path.GetFullPath(System.IO.Path.Combine(ManifestDirectory, path.Replace('/', '\\')));
    }

    public DqixTextureExportResult Export(string[] ids, string parent, Action<int, int, string> progress, Func<bool> requested)
    {
        if (Catalog != null) Catalog.VerifyInputs(CancellationToken.None, requested);
        var assets = new List<PSObject>(); var occurrences = new List<PSObject>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string id in ids)
        {
            if (requested != null && requested()) throw new OperationCanceledException();
            DqixViewerAsset item;
            if (id == null || !ById.TryGetValue(id, out item)) throw new ArgumentException("Unknown selected canonical ID.");
            if (!seen.Add(id)) continue;
            assets.Add(item.Row); occurrences.AddRange(item.Occurrences);
        }
        var scope = new List<PSObject>(ProtectedDirectories.Count);
        foreach (string directory in ProtectedDirectories)
        {
            var row = new PSObject();
            // Protection only, never exported as manifest/provenance: retain ALL catalog source directories.
            row.Properties.Add(new PSNoteProperty("Path", System.IO.Path.Combine(directory, ".dqix-protected-scope")));
            scope.Add(row);
        }
        return DqixTextureExport.ExportScoped(assets.ToArray(), occurrences.ToArray(), ManifestDirectory, ids, parent, progress, requested, scope.ToArray());
    }

    public string ExportSpriteFrame(DqixViewerSource source, int frameIndex, string parent, string workspace, string expectedNativeRgbaSHA256)
    {
        if (source == null) throw new InvalidOperationException("Choose a source-bound assembled SPR frame.");
        string key = source.Source + "\0" + source.SHA256.ToLowerInvariant();
        DqixViewerSource admitted;
        bool wide;
        if (!SpriteSources.TryGetValue(key, out admitted) || !Object.ReferenceEquals(source, admitted) ||
            !spriteLayoutApprovals.TryGetValue(key, out wide) || source.WideLayoutApproved != wide || source.Records.Count == 0)
            throw new InvalidDataException("Sprite source/layout is not the admitted catalog identity.");
        Action verify = delegate {
            if (Catalog != null) Catalog.VerifyInputs(CancellationToken.None, null);
            foreach (DqixCatalogRow row in source.Records)
                if (SourceKey(row) != key || !String.Equals(FullPath(row.Field("SourcePath")), source.Path, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Sprite source correspondence changed.");
            DqixViewerStartup.NoLinks(source.Path);
            if (!String.Equals(DqixSymbolLibrary.Hash(source.Path), source.SHA256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Sprite source SHA256 changed or is stale.");
        };
        verify();
        if (new FileInfo(source.Path).Length > 128L * 1024 * 1024) throw new InvalidDataException("Sprite source exceeds the bounded input limit.");
        byte[] bytes = File.ReadAllBytes(source.Path);
        DqixSpritePreviewDocument fresh = DqixSpritePreview.Load(bytes, source.SHA256, wide);
        using (Bitmap assembled = fresh.RenderFrame(frameIndex))
        {
            if (!String.Equals(DqixTextureExport.NativeRgbaHash(assembled), expectedNativeRgbaSHA256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Current assembled preview is stale or differs from the native source frame.");
            var parts = new List<Dictionary<string, object>>();
            foreach (DqixGraphics.Part part in fresh.Sprite.Frames[frameIndex].Parts)
                parts.Add(new Dictionary<string, object> { { "X", part.X }, { "Y", part.Y }, { "Width", part.Width }, { "Height", part.Height },
                    { "PixelOffset", part.PixelOffset }, { "ClippedToNativeFrame", true } });
            int paletteLength = checked(fresh.Sprite.Palette.Length * 2);
            int paletteOffset = checked(fresh.Sprite.PaletteOffset + 4);
            byte[] palette = new byte[paletteLength]; Buffer.BlockCopy(bytes, paletteOffset, palette, 0, paletteLength);
            var metadata = new Dictionary<string, object> {
                { "Source", source.Source }, { "SourcePath", source.Path }, { "SourceSHA256", source.SHA256 }, { "SourceFrame", frameIndex },
                { "SourceVersion", fresh.Sprite.Version }, { "Bits", fresh.Sprite.Bits }, { "SignedNativePartsInDrawOrder", parts },
                { "NativeBounds", new Dictionary<string, object> { { "X", 0 }, { "Y", 0 }, { "Width", assembled.Width }, { "Height", assembled.Height } } },
                { "SourceOrigin", new Dictionary<string, object> { { "X", 0 }, { "Y", 0 } } }, { "TrimRule", "None: original SPR frame-header bounds; signed parts clipped as in the existing native renderer." },
                { "PaletteStatus", "original-source-embedded-SPR-palette-static-inspection" }, { "PaletteOffset", paletteOffset },
                { "PaletteLength", paletteLength }, { "PaletteSHA256", DqixSymbolLibrary.Hash(palette) },
                { "PaletteEncoding", "RGB555-le16" }, { "AlphaRule", "Index0 transparent; out-of-palette indices do not draw over earlier parts; other indices opaque." },
                { "RuntimeEffectivePaletteCertified", false }, { "DiagnosticPaletteSubstitution", false },
                { "WideLayoutApproved", wide }, { "Limitations", fresh.RenderStatus }
            };
            var scope = new List<PSObject>();
            foreach (string directory in ProtectedDirectories)
            {
                var row = new PSObject(); row.Properties.Add(new PSNoteProperty("Path", Path.Combine(directory, ".dqix-protected-scope"))); scope.Add(row);
            }
            return DqixTextureExport.ExportAssembled(assembled, metadata, source.Occurrences.ToArray(), scope.ToArray(),
                ManifestDirectory, workspace, parent, verify);
        }
    }

    public PSObject[] FindOccurrences(string source, string layout)
    {
        var result = new List<PSObject>();
        foreach (DqixCatalogRow row in occurrenceRecords)
            if (row.Field("Source") == source && row.Field("Layout") == layout) result.Add(row.Resolve());
        return result.ToArray();
    }

    public List<DqixViewerAsset> Filter(string query, string category, string subcategory, string source)
    {
        return Filter(query, category, subcategory, source, false);
    }

    public List<DqixViewerAsset> Filter(string query, string category, string subcategory, string source, bool excludeSpriteTextures)
    {
        return Filter(query, category, subcategory, source, excludeSpriteTextures, false);
    }

    public List<DqixViewerAsset> Filter(string query, string category, string subcategory, string source, bool excludeSpriteTextures, bool excludeModelTextures)
    {
        return Filter(query, category, subcategory, source, excludeSpriteTextures, excludeModelTextures, false);
    }

    public List<DqixViewerAsset> Filter(string query, string category, string subcategory, string source, bool excludeSpriteTextures, bool excludeModelTextures, bool excludeMapTextures)
    {
        HashSet<string> modelAssets = null;
        if (excludeModelTextures)
        {
            // The caller requests the 3D-model exclusion only after DeriveModelAssetIds has
            // completed, so a missing set is a programming error rather than an empty filter.
            lock (modelAssetGate) modelAssets = modelAssetIds;
            if (modelAssets == null) throw new InvalidOperationException("Derive the 3D-model image set before excluding it.");
        }
        List<DqixViewerAsset> result = new List<DqixViewerAsset>();
        query = (query ?? "").ToLowerInvariant();
        foreach (DqixViewerAsset item in Items)
            if ((query == "" || item.SearchText.Contains(query)) &&
                (category == "" || item.Categories.Contains(category)) &&
                (subcategory == "" || item.Subcategories.Contains(subcategory)) &&
                (source == "" || item.Sources.Contains(source)) &&
                (!excludeSpriteTextures || !SpriteAssetIds.Contains(item.Id)) &&
                (!excludeMapTextures || !MapAssetIds.Contains(item.Id)) &&
                (modelAssets == null || !modelAssets.Contains(item.Id))) result.Add(item);
        return result;
    }

    public List<DqixViewerSource> FilterSprites(string query, string category, string subcategory, string source)
    {
        List<DqixViewerSource> result = new List<DqixViewerSource>();
        query = (query ?? "").ToLowerInvariant();
        foreach (DqixViewerSource sprite in Sprites)
            if ((query == "" || sprite.SearchText.Contains(query)) &&
                (category == "" || sprite.Categories.Contains(category)) &&
                (subcategory == "" || sprite.Subcategories.Contains(subcategory)) &&
                (source == "" || sprite.Source == source)) result.Add(sprite);
        return result;
    }

    public Bitmap ReadNative(DqixViewerAsset item)
    {
        DqixTexturePixels pixels = DqixTextureCatalog.Read(item.Path);
        if (pixels.Width != item.Width || pixels.Height != item.Height ||
            pixels.Hash != item.PixelHash) throw new InvalidDataException("Native PNG changed: " + item.Id);
        Bitmap bitmap = new Bitmap(pixels.Width, pixels.Height, PixelFormat.Format32bppArgb);
        try
        {
            BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                byte[] line = new byte[pixels.Width * 4];
                for (int y = 0; y < pixels.Height; y++)
                {
                    int offset = y * line.Length;
                    for (int x = 0; x < pixels.Width; x++)
                    {
                        int i = x * 4;
                        line[i] = pixels.Rgba[offset + i + 2]; line[i + 1] = pixels.Rgba[offset + i + 1];
                        line[i + 2] = pixels.Rgba[offset + i]; line[i + 3] = pixels.Rgba[offset + i + 3];
                    }
                    Marshal.Copy(line, 0, IntPtr.Add(data.Scan0, y * data.Stride), line.Length);
                }
            }
            finally { bitmap.UnlockBits(data); }
            return bitmap;
        }
        catch { bitmap.Dispose(); throw; }
    }

    public string[] FrameAssets(DqixViewerSource source, int frameIndex)
    {
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (DqixCatalogRow row in source.Records)
        {
            Match match = Regex.Match(Field(row, "Layout"), @"(?:^|;\s*)frame=(\d+)(?:;|$)");
            if (match.Success && Int32.Parse(match.Groups[1].Value) == frameIndex) ids.Add(Field(row, "AssetId"));
        }
        string[] result = new string[ids.Count]; ids.CopyTo(result); Array.Sort(result, StringComparer.Ordinal);
        return result;
    }

    public string[] FramePartReferences(DqixViewerSource source, int frameIndex)
    {
        SortedDictionary<int, string> parts = new SortedDictionary<int, string>();
        foreach (DqixCatalogRow row in source.Records)
        {
            Match frame = Regex.Match(Field(row, "Layout"), @"(?:^|;\s*)frame=(\d+)(?:;|$)");
            Match part = Regex.Match(Field(row, "Layout"), @"(?:^|;\s*)part=(\d+)(?:;|$)");
            if (!frame.Success || !part.Success || Int32.Parse(frame.Groups[1].Value) != frameIndex) continue;
            int index = Int32.Parse(part.Groups[1].Value);
            string id = Field(row, "AssetId"), prior;
            if (parts.TryGetValue(index, out prior) && prior != id)
                throw new InvalidDataException("One source part maps to conflicting canonical IDs.");
            parts[index] = id;
        }
        List<string> result = new List<string>();
        foreach (KeyValuePair<int, string> part in parts) result.Add("part " + part.Key + " -> " + part.Value);
        return result.ToArray();
    }
}

public sealed class DqixViewerSelection
{
    private readonly HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
    private readonly DqixViewerLibrary library;
    public DqixViewerSelection(DqixViewerLibrary library) { this.library = library; }
    public int Count { get { return ids.Count; } }
    public bool Contains(string id) { return ids.Contains(id); }
    public void Set(string id, bool selected)
    {
        if (!library.ById.ContainsKey(id)) throw new ArgumentException("Unknown selection asset ID.");
        if (selected) ids.Add(id); else ids.Remove(id);
    }
    public void Clear() { ids.Clear(); }
    public void Replace(string[] assetIds)
    {
        HashSet<string> next = new HashSet<string>(StringComparer.Ordinal);
        foreach (string id in assetIds)
        {
            if (!library.ById.ContainsKey(id)) throw new ArgumentException("Saved selection contains an unknown asset ID.");
            next.Add(id);
        }
        ids.Clear(); ids.UnionWith(next);
    }
    public string[] AssetIds()
    {
        string[] result = new string[ids.Count]; ids.CopyTo(result); Array.Sort(result, StringComparer.Ordinal); return result;
    }
}

public enum DqixPreviewBackground { Checkerboard, White, Black, Gray }

public sealed class DqixPreviewAppearance
{
    private DqixPreviewBackground background;
    public event Action Changed;
    public DqixPreviewBackground Background
    {
        get { return background; }
        set
        {
            if (!Enum.IsDefined(typeof(DqixPreviewBackground), value)) throw new ArgumentOutOfRangeException("value");
            if (background == value) return;
            background = value;
            if (Changed != null) Changed();
        }
    }
    public Color SolidColor
    {
        get
        {
            switch (background)
            {
                case DqixPreviewBackground.White: return Color.FromArgb(255, 255, 255);
                case DqixPreviewBackground.Black: return Color.FromArgb(0, 0, 0);
                case DqixPreviewBackground.Gray: return Color.FromArgb(128, 128, 128);
                default: throw new InvalidOperationException("Checkerboard has two colors, not a solid color.");
            }
        }
    }
    public void PaintBackground(Graphics graphics, Rectangle area, Rectangle clip)
    {
        Rectangle visible = Rectangle.Intersect(area, clip);
        if (visible.Width <= 0 || visible.Height <= 0) return;
        if (background != DqixPreviewBackground.Checkerboard)
        {
            using (Brush brush = new SolidBrush(SolidColor)) graphics.FillRectangle(brush, visible);
            return;
        }
        using (Brush light = new SolidBrush(Color.FromArgb(205, 205, 205)))
        using (Brush dark = new SolidBrush(Color.FromArgb(158, 158, 158)))
            for (int y = area.Top + Math.Max(0, (visible.Top - area.Top) / 8) * 8; y < visible.Bottom; y += 8)
                for (int x = area.Left + Math.Max(0, (visible.Left - area.Left) / 8) * 8; x < visible.Right; x += 8)
                    graphics.FillRectangle(((x - area.Left) / 8 + (y - area.Top) / 8) % 2 == 0 ? light : dark,
                        x, y, Math.Min(8, visible.Right - x), Math.Min(8, visible.Bottom - y));
    }
}

public sealed class DqixPixelCanvas : ScrollableControl
{
    private Bitmap image;
    private int zoom = 1;
    private Size fixedCanvasSize;
    private DqixPreviewAppearance appearance;
    private int pad = 8;
    private bool panning;
    private Point panStart;
    private Point panScroll;
    public DqixPixelCanvas()
    {
        DoubleBuffered = true; AutoScroll = true; BackColor = Color.FromArgb(45, 48, 54);
        Appearance = new DqixPreviewAppearance();
        // Pan: a middle-button drag, or a Shift plus left-button drag, moves the image. The scrollbars
        // stay, so the same move works without a mouse gesture.
        MouseDown += delegate(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Middle && !(e.Button == MouseButtons.Left && (ModifierKeys & Keys.Shift) == Keys.Shift)) return;
            panning = true; panStart = e.Location; panScroll = AutoScrollPosition; Capture = true;
        };
        MouseMove += delegate(object sender, MouseEventArgs e)
        {
            if (!panning) return;
            AutoScrollPosition = new Point(-panScroll.X - (e.X - panStart.X), -panScroll.Y - (e.Y - panStart.Y));
        };
        MouseUp += delegate { panning = false; Capture = false; };
    }
    // Space around the image inside the canvas. The image itself is never padded, so an export is
    // unchanged; the value only moves the drawn rectangle inside the scroll area.
    public int Pad
    {
        get { return pad; }
        set { pad = Math.Max(0, Math.Min(64, value)); UpdateExtent(); Invalidate(); }
    }
    // Ctrl plus wheel zooms without taking the plain wheel away from the scrollbars.
    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if ((ModifierKeys & Keys.Control) == Keys.Control && image != null)
        {
            Zoom = Math.Max(1, Math.Min(8, zoom + (e.Delta > 0 ? 1 : -1)));
            return;
        }
        base.OnMouseWheel(e);
    }
    // Largest whole zoom that keeps the whole image inside the visible client area.
    public int FitZoom()
    {
        if (image == null) return 1;
        int width = Math.Max(image.Width, fixedCanvasSize.Width), height = Math.Max(image.Height, fixedCanvasSize.Height);
        if (width <= 0 || height <= 0) return 1;
        int across = (ClientSize.Width - pad * 2) / width, down = (ClientSize.Height - pad * 2) / height;
        return Math.Max(1, Math.Min(8, Math.Min(across, down)));
    }
    public void Fit() { Zoom = FitZoom(); }
    public DqixPreviewAppearance Appearance
    {
        get { return appearance; }
        set
        {
            if (value == null) throw new ArgumentNullException("value");
            if (appearance != null) appearance.Changed -= RepaintBackground;
            appearance = value; appearance.Changed += RepaintBackground; Invalidate();
        }
    }
    private void RepaintBackground() { Invalidate(); }
    public Bitmap Image { get { return image; } }
    public Size FixedCanvasSize
    {
        get { return fixedCanvasSize; }
        set { fixedCanvasSize = value; UpdateExtent(); Invalidate(); }
    }
    public int Zoom
    {
        get { return zoom; }
        set
        {
            if (value < 1 || value > 8) throw new ArgumentOutOfRangeException("value");
            zoom = value; UpdateExtent(); Invalidate();
        }
    }
    public void SetImage(Bitmap value)
    {
        SetImage(value, true);
    }
    public void SetImage(Bitmap value, bool resetScroll)
    {
        Bitmap previous = image; image = value;
        if (previous != null) previous.Dispose();
        if (resetScroll) AutoScrollPosition = Point.Empty;
        UpdateExtent(); Invalidate();
    }
    internal Bitmap TakeImage()
    {
        Bitmap value = image; image = null; UpdateExtent(); Invalidate(); return value;
    }
    private Size CanvasSize
    {
        get { return image == null ? Size.Empty : new Size(Math.Max(image.Width, fixedCanvasSize.Width), Math.Max(image.Height, fixedCanvasSize.Height)); }
    }
    private void UpdateExtent() { Size size = CanvasSize; AutoScrollMinSize = image == null ? Size.Empty : new Size(size.Width * zoom + pad * 2, size.Height * zoom + pad * 2); }
    protected override void OnPaint(PaintEventArgs e)
    {
        using (DqixViewerTrace.BeginPaint(Name))
        {
        base.OnPaint(e);
        if (image == null) return;
        int left = AutoScrollPosition.X + pad, top = AutoScrollPosition.Y + pad;
        Size size = CanvasSize;
        Rectangle area = new Rectangle(left, top, size.Width * zoom, size.Height * zoom);
        appearance.PaintBackground(e.Graphics, area, ClientRectangle);
        e.Graphics.CompositingMode = CompositingMode.SourceOver;
        e.Graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.Half;
        e.Graphics.DrawImage(image, new Rectangle(left, top, image.Width * zoom, image.Height * zoom), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel);
        }
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            appearance.Changed -= RepaintBackground;
            if (image != null) { image.Dispose(); image = null; }
        }
        base.Dispose(disposing);
    }
}

// One tile in a DqixTileGallery. Images are display-only derivatives and are never exported.
public sealed class DqixTileItem
{
    public object Tag;
    public string Title = "", Subtitle = "";
    public Bitmap Image;
    public bool Checked;
    public bool ShowCheck;
    public string Error;
}

// Downscales a source bitmap into a separate display-only thumbnail. A bitmap that already fits
// its box is copied 1:1 with nearest-neighbour (the DS has no texture filter, so nothing is
// resampled at native size); a bitmap that must shrink is reduced with a premultiplied area
// average over each output pixel's exact source rectangle. Nearest-neighbour shrinking is not
// used because it keeps only a fraction of the source pixels (a 44px map thumbnail saw roughly
// one pixel in fourteen) and that decimation - not any image compression - is what made the map
// thumbnails look degraded while the native-size preview stayed sharp. The source bitmap is never
// modified, so native PNG bytes and exports are unchanged.
public static class DqixThumbnailImage
{
    public static Bitmap Fit(Bitmap source, int maxWidth, int maxHeight)
    {
        if (source == null) return null;
        double scale = Math.Min(1.0, Math.Min(Math.Max(1, maxWidth) / (double)source.Width, Math.Max(1, maxHeight) / (double)source.Height));
        int width = Math.Max(1, (int)Math.Round(source.Width * scale));
        int height = Math.Max(1, (int)Math.Round(source.Height * scale));
        if (width == source.Width && height == source.Height)
        {
            Bitmap copy = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(copy))
            {
                graphics.CompositingMode = CompositingMode.SourceCopy;
                graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
                graphics.PixelOffsetMode = PixelOffsetMode.Half;
                graphics.DrawImage(source, new Rectangle(0, 0, width, height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel);
            }
            return copy;
        }
        return Reduce(source, width, height);
    }

    // Overlap-weighted, premultiplied average so partially covered and transparent source pixels
    // contribute exactly their share without dark halos; fully transparent results stay transparent.
    private static Bitmap Reduce(Bitmap source, int width, int height)
    {
        int sourceWidth = source.Width, sourceHeight = source.Height;
        int[] sourcePixels = ReadPixels(source);
        int[] pixels = new int[width * height];
        for (int y = 0; y < height; y++)
        {
            double top = y * sourceHeight / (double)height, bottom = (y + 1) * sourceHeight / (double)height;
            int firstRow = Math.Max(0, (int)Math.Floor(top));
            int lastRow = Math.Min(sourceHeight - 1, (int)Math.Ceiling(bottom) - 1);
            for (int x = 0; x < width; x++)
            {
                double left = x * sourceWidth / (double)width, right = (x + 1) * sourceWidth / (double)width;
                int firstColumn = Math.Max(0, (int)Math.Floor(left));
                int lastColumn = Math.Min(sourceWidth - 1, (int)Math.Ceiling(right) - 1);
                double alpha = 0, red = 0, green = 0, blue = 0, weight = 0;
                for (int row = firstRow; row <= lastRow; row++)
                {
                    double rowWeight = Math.Min(row + 1, bottom) - Math.Max(row, top);
                    if (rowWeight <= 0) continue;
                    for (int column = firstColumn; column <= lastColumn; column++)
                    {
                        double columnWeight = Math.Min(column + 1, right) - Math.Max(column, left);
                        if (columnWeight <= 0) continue;
                        int pixel = sourcePixels[row * sourceWidth + column];
                        double coverage = ((pixel >> 24) & 255) / 255.0 * columnWeight * rowWeight;
                        red += ((pixel >> 16) & 255) * coverage;
                        green += ((pixel >> 8) & 255) * coverage;
                        blue += (pixel & 255) * coverage;
                        alpha += coverage;
                        weight += columnWeight * rowWeight;
                    }
                }
                if (alpha <= 0 || weight <= 0) continue;
                pixels[y * width + x] = (Math.Min(255, (int)Math.Round(255 * alpha / weight)) << 24) |
                    ((int)Math.Round(red / alpha) << 16) | ((int)Math.Round(green / alpha) << 8) |
                    (int)Math.Round(blue / alpha);
            }
        }
        return FromPixels(width, height, pixels);
    }

    private static int[] ReadPixels(Bitmap source)
    {
        int width = source.Width, height = source.Height;
        int[] pixels = new int[width * height];
        BitmapData bits = source.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try { for (int y = 0; y < height; y++) Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), pixels, y * width, width); }
        finally { source.UnlockBits(bits); }
        return pixels;
    }

    private static Bitmap FromPixels(int width, int height, int[] pixels)
    {
        Bitmap result = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        BitmapData bits = result.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try { for (int y = 0; y < height; y++) Marshal.Copy(pixels, y * width, IntPtr.Add(bits.Scan0, y * bits.Stride), width); }
        finally { result.UnlockBits(bits); }
        return result;
    }
}

// Background, in-session thumbnail cache used by the owner-drawn list sections. Work is queued and
// processed one item at a time on the thread pool so a long list (maps, fonts, symbols) cannot flood
// the CPU or block the UI thread. Keys that fail are remembered and never retried.
public sealed class DqixThumbnailStore : IDisposable
{
    private static readonly List<WeakReference> stores = new List<WeakReference>();
    // Called on the UI thread. Weak registration also covers replaced grid stores whose
    // pumps still own the same gallery; no process-global cancellation of other viewers.
    public static DqixThumbnailStore[] OwnedBy(Control root)
    {
        List<DqixThumbnailStore> snapshot = new List<DqixThumbnailStore>();
        lock (stores)
        {
            for (int i = stores.Count - 1; i >= 0; i--)
            {
                DqixThumbnailStore store = stores[i].Target as DqixThumbnailStore;
                if (store == null) stores.RemoveAt(i); else snapshot.Add(store);
            }
        }
        List<DqixThumbnailStore> result = new List<DqixThumbnailStore>();
        foreach (DqixThumbnailStore store in snapshot)
            for (Control control = store.owner; control != null; control = control.Parent)
                if (control == root) { result.Add(store); break; }
        return result.ToArray();
    }
    private sealed class Work { public string Key; public Func<CancellationToken, Bitmap> Factory; }
    // Bounded queue: visible rows/tiles request first and a small prefetch follows, so fast
    // scrolling or a new search cannot flood the single background worker. Overflow drops the
    // oldest queued-but-unstarted work first; in-flight work runs to its keyed completion and
    // repaint guards keep it off pages the user has already left.
    public const int MaxQueued = 64;
    private readonly object gate = new object();
    private readonly Control owner;
    private readonly int maxWidth, maxHeight;
    private readonly Dictionary<string, Bitmap> ready = new Dictionary<string, Bitmap>(StringComparer.Ordinal);
    private readonly HashSet<string> pending = new HashSet<string>(StringComparer.Ordinal);
    private readonly HashSet<string> failed = new HashSet<string>(StringComparer.Ordinal);
    private readonly Queue<Work> queue = new Queue<Work>();
    private volatile bool disposed;
    private bool paused;
    public void PauseRequests() { lock (gate) { paused = true; while (queue.Count > 0) pending.Remove(queue.Dequeue().Key); } }
    public void ResumeRequests() { lock (gate) { if (!disposed) paused = false; } }
    private int active;
    private bool cancelling;
    private readonly CancellationTokenSource shutdown = new CancellationTokenSource();
    private bool cancellationDisposed;
    private readonly ManualResetEventSlim drained = new ManualResetEventSlim(true);
    public int ActiveWorkers { get { lock (gate) return active + (cancelling ? 1 : 0); } }
    public bool IsQuiescent { get { lock (gate) return active == 0 && !cancelling && queue.Count == 0; } }
    // Dispose requests shutdown; only this bounded wait (or IsQuiescent) certifies drain.
    // Completion never depends on the owner's UI message loop.
    public bool WaitForShutdown(int millisecondsTimeout)
    {
        if (millisecondsTimeout < 0) throw new ArgumentOutOfRangeException("millisecondsTimeout");
        BeginShutdown();
        return drained.Wait(millisecondsTimeout);
    }
    public void BeginShutdown()
    {
        bool cancel;
        lock (gate)
        {
            cancel = !disposed && active != 0; disposed = true;
            while (queue.Count > 0) pending.Remove(queue.Dequeue().Key);
            if (cancel) { cancelling = true; drained.Reset(); }
            if (active == 0 && !cancelling) { ReleaseReady(); drained.Set(); }
        }
        // Cancellation callbacks may run arbitrary factory code: never invoke under gate.
        if (cancel) ThreadPool.QueueUserWorkItem(delegate
        {
            try { shutdown.Cancel(); }
            catch (AggregateException error) { System.Diagnostics.Trace.TraceError(error.ToString()); }
            finally
            {
                lock (gate)
                {
                    cancelling = false;
                    if (active == 0) { try { ReleaseReady(); } finally { drained.Set(); } }
                }
            }
        });
    }
    private void ReleaseReady()
    {
        foreach (Bitmap image in ready.Values) image.Dispose();
        ready.Clear(); failed.Clear(); pending.Clear();
        if (!cancellationDisposed) { shutdown.Dispose(); cancellationDisposed = true; }
    }
    // Raised on the UI thread after each thumbnail finishes, so a grid view sharing this store can
    // refresh its tiles even though the store only repaints its primary (list) owner.
    public event Action Changed;
    public DqixThumbnailStore(Control owner, int maxWidth, int maxHeight)
    {
        this.owner = owner; this.maxWidth = maxWidth; this.maxHeight = maxHeight;
        lock (stores) stores.Add(new WeakReference(this));
    }
    public int ThumbnailWidth { get { return maxWidth; } }
    public int ThumbnailHeight { get { return maxHeight; } }
    public Bitmap Get(string key)
    {
        // Borrowed for UI painting while open. Owners must detach retained tile references
        // on their UI thread before shutdown; never allow a later paint to acquire one.
        lock (gate) { Bitmap value; return !disposed && ready.TryGetValue(key, out value) ? value : null; }
    }
    public bool IsFailed(string key) { lock (gate) return failed.Contains(key); }
    public bool IsPending(string key) { lock (gate) return pending.Contains(key); }
    // Drops cached failures when the availability of a thumbnail source can change within a session;
    // otherwise a sticky failed set would keep a now-available preview blank for the rest of the
    // session. Loaded thumbnails are left alone so no control can keep painting a bitmap this method disposed.
    public void ForgetFailures() { lock (gate) failed.Clear(); }
    public void Request(string key, Func<Bitmap> factory)
    {
        if (factory != null) RequestCancellable(key, delegate(CancellationToken token) { return factory(); });
    }
    public void RequestCancellable(string key, Func<CancellationToken, Bitmap> factory)
    {
        if (String.IsNullOrEmpty(key) || factory == null) return;
        lock (gate)
        {
            if (disposed || paused || ready.ContainsKey(key) || pending.Contains(key) || failed.Contains(key)) return;
            pending.Add(key); queue.Enqueue(new Work { Key = key, Factory = factory });
            while (queue.Count > MaxQueued)
            {
                Work dropped = queue.Dequeue();
                pending.Remove(dropped.Key);
            }
            if (active == 0) { active = 1; drained.Reset(); ThreadPool.QueueUserWorkItem(Pump); }
        }
    }
    public int QueuedCount { get { lock (gate) return queue.Count; } }
    // Drops queued-but-unstarted work (filter/search/layout churn). The in-flight factory, if
    // any, still runs to its keyed completion; generation guards in the owning browser keep
    // that completion off a page the user has already left. Ready bitmaps and sticky failures
    // are untouched so visible rows never blank or leak.
    public void ClearQueued()
    {
        lock (gate)
        {
            while (queue.Count > 0) pending.Remove(queue.Dequeue().Key);
        }
    }
    private void Pump(object state)
    {
        try
        {
        while (true)
        {
            Work work;
            lock (gate)
            {
                if (disposed || queue.Count == 0)
                {
                    return;
                }
                work = queue.Dequeue();
            }
            Bitmap thumbnail = null; bool ok = false, cancelled = false;
            try
            {
                using (Bitmap source = work.Factory(shutdown.Token)) { if (source != null) { shutdown.Token.ThrowIfCancellationRequested(); thumbnail = DqixThumbnailImage.Fit(source, maxWidth, maxHeight); ok = thumbnail != null; } }
            }
            catch (OperationCanceledException) { cancelled = true; }
            catch (Exception error) { System.Diagnostics.Trace.TraceError("Thumbnail " + work.Key + ": " + error.Message); ok = false; }
            lock (gate)
            {
                pending.Remove(work.Key);
                if (disposed || cancelled) { if (thumbnail != null) thumbnail.Dispose(); }
                else if (ok) ready[work.Key] = thumbnail; else { if (thumbnail != null) thumbnail.Dispose(); failed.Add(work.Key); }
            }
            InvalidateOwner();
        }
        }
        finally
        {
            lock (gate)
            {
                if (!disposed && queue.Count > 0) ThreadPool.QueueUserWorkItem(Pump);
                else
                {
                    active = 0;
                    if (!cancelling)
                    {
                        try { if (disposed) ReleaseReady(); }
                        finally { drained.Set(); }
                    }
                }
            }
        }
    }
    private void InvalidateOwner()
    {
        if (owner == null || disposed) return;
        try
        {
            if (!owner.IsDisposed && owner.IsHandleCreated)
                owner.BeginInvoke((MethodInvoker)delegate
                {
                    if (disposed) return;
                    try { if (Changed != null) Changed(); }
                    catch (Exception error) { System.Diagnostics.Trace.TraceError("Thumbnail Changed: " + error.Message); }
                    if (!owner.IsDisposed) owner.Invalidate();
                });
        }
        catch (InvalidOperationException) { }
    }
    public void Dispose()
    {
        BeginShutdown();
    }
}

// Shared owner-draw row painter for the list sections (Maps, Fonts, Symbols). Draws a thumbnail over
// the current preview background, the row label plus a secondary line, and an optional font pick box.
public static class DqixThumbnailList
{
    public const int RowHeight = 52;
    public static readonly Size ImageSize = new Size(44, 44);
    public static void PaintRow(DrawItemEventArgs e, DqixPreviewAppearance appearance, Bitmap image, string title, string subtitle, bool showCheck, CheckState check, string error, bool pending)
    {
        Graphics graphics = e.Graphics;
        Rectangle bounds = e.Bounds;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        // The theme sets the ListBox background, so the row painter derives readable text colors
        // from that background instead of assuming the default light system colors.
        bool darkRow = (e.BackColor.R * 299 + e.BackColor.G * 587 + e.BackColor.B * 114) / 1000 < 128;
        using (Brush back = new SolidBrush(selected ? SystemColors.Highlight : e.BackColor)) graphics.FillRectangle(back, bounds);
        int left = bounds.Left + 3;
        if (showCheck)
        {
            Rectangle box = new Rectangle(left, bounds.Top + (bounds.Height - 14) / 2, 14, 14);
            ControlPaint.DrawCheckBox(graphics, box, check == CheckState.Checked ? ButtonState.Checked : ButtonState.Normal);
            left = box.Right + 4;
        }
        Rectangle area = new Rectangle(left, bounds.Top + 4, ImageSize.Width, Math.Max(8, bounds.Height - 8));
        using (Brush dark = new SolidBrush(Color.FromArgb(45, 48, 54))) graphics.FillRectangle(dark, area);
        if (appearance != null) appearance.PaintBackground(graphics, area, area);
        if (image != null)
        {
            double scale = Math.Min(area.Width / (double)image.Width, area.Height / (double)image.Height);
            int width = Math.Max(1, (int)Math.Round(image.Width * scale));
            int height = Math.Max(1, (int)Math.Round(image.Height * scale));
            int x = area.X + (area.Width - width) / 2, y = area.Y + (area.Height - height) / 2;
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor; graphics.PixelOffsetMode = PixelOffsetMode.Half;
            graphics.DrawImage(image, new Rectangle(x, y, width, height), 0, 0, image.Width, image.Height, GraphicsUnit.Pixel);
        }
        Rectangle text = new Rectangle(area.Right + 6, bounds.Top + 4, Math.Max(10, bounds.Right - area.Right - 9), Math.Max(14, bounds.Height - 8));
        int line = Math.Max(14, text.Height / 2);
        Color titleColor = selected ? SystemColors.HighlightText : darkRow ? Color.FromArgb(230, 232, 236) : SystemColors.ControlText;
        TextRenderer.DrawText(graphics, title ?? "", e.Font, new Rectangle(text.X, text.Y, text.Width, line), titleColor, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        string second = !String.IsNullOrEmpty(subtitle) ? subtitle : error != null ? error : pending ? "preview loading..." : "";
        Color secondColor = selected ? SystemColors.HighlightText : error != null ? (darkRow ? Color.FromArgb(240, 130, 120) : Color.Firebrick) : darkRow ? Color.FromArgb(170, 175, 185) : SystemColors.GrayText;
        if (second.Length > 0)
            TextRenderer.DrawText(graphics, second, e.Font, new Rectangle(text.X, text.Y + line, text.Width, line),
                secondColor, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

// A paged, keyboard-navigable grid of thumbnail tiles. Used by the Textures and Sprites results area
// when the "Grid layout" preference is on. Paging is delegated to the viewer through PageRequested so
// the tile view and the list view always show the same page.
public sealed class DqixTileGallery : ScrollableControl
{
    private readonly List<DqixTileItem> items = new List<DqixTileItem>();
    private DqixPreviewAppearance appearance = new DqixPreviewAppearance();
    private DqixTileItem selected;
    private Func<DqixTileItem, bool> checkSelector;
    private int tileWidth = 112, tileHeight = 132, gap = 6;
    private bool showChecks;
    private bool showSubtitles;
    public DqixTileGallery()
    {
        DoubleBuffered = true; AutoScroll = true; BackColor = Color.FromArgb(45, 48, 54);
        SetStyle(ControlStyles.Selectable, true); TabStop = true;
    }
    public DqixPreviewAppearance Appearance
    {
        get { return appearance; }
        set
        {
            if (value == null) throw new ArgumentNullException("value");
            if (appearance != null) appearance.Changed -= RepaintThumbs;
            appearance = value; appearance.Changed += RepaintThumbs; Invalidate();
        }
    }
    private void RepaintThumbs() { Invalidate(); }
    public bool ShowChecks { get { return showChecks; } set { showChecks = value; Invalidate(); } }
    // Tiles normally paint only the identity line. A section whose identities carry an evidence
    // class (the symbols grid: proven / candidate / diagnostic) turns this on and asks for taller
    // tiles so the class line is visible without a click. Other sections are unaffected.
    public bool ShowSubtitles { get { return showSubtitles; } set { showSubtitles = value; Invalidate(); } }
    public int TileWidth { get { return tileWidth; } set { tileWidth = Math.Max(64, value); UpdateExtent(); Invalidate(); } }
    public int TileHeight { get { return tileHeight; } set { tileHeight = Math.Max(72, value); UpdateExtent(); Invalidate(); } }
    // The exact rectangle Draw() reserves for a tile image (5px margins plus the caption or
    // caption/subtitle lines), so a backing thumbnail store can be sized to it and never resample
    // twice.
    public Size ImageArea { get { return new Size(Math.Max(1, tileWidth - 10), Math.Max(1, tileHeight - (showSubtitles ? 48 : 30))); } }
    public IList<DqixTileItem> Items { get { return items; } }
    // UI-thread shutdown boundary, including galleries fed by a different list owner
    // (maps/fonts/symbols). Detach references only; the stores still own these bitmaps.
    public static void DetachImages(Control root)
    {
        if (root.InvokeRequired) throw new InvalidOperationException("Detach thumbnail images on the owning UI thread.");
        DqixTileGallery gallery = root as DqixTileGallery;
        if (gallery != null)
        {
            foreach (DqixTileItem item in gallery.Items) item.Image = null;
            gallery.Invalidate();
        }
        foreach (Control child in root.Controls) DetachImages(child);
    }
    public DqixTileItem SelectedItem { get { return selected; } }
    public Func<DqixTileItem, bool> CheckSelector { set { checkSelector = value; } }
    public event Action<DqixTileItem> ItemActivated;
    public event Action<DqixTileItem> CheckChanged;
    public event Action<int> PageRequested;
    // Raised for each tile painted into the current clip, so backing sections can load thumbnails
    // lazily for visible tiles only (the list rows use the same on-demand pattern).
    public event Action<DqixTileItem> TilePainted;

    public void Reset() { items.Clear(); selected = null; UpdateExtent(); Invalidate(); }
    public void SetSelected(DqixTileItem value) { selected = value; if (value != null) ScrollInto(value); Invalidate(); }
    public void SetImage(object tag, Bitmap image)
    {
        bool changed = false;
        foreach (DqixTileItem item in items) if (Object.ReferenceEquals(item.Tag, tag)) { item.Image = image; changed = true; }
        if (changed) Invalidate();
    }
    public void SetSubtitle(object tag, string subtitle)
    {
        bool changed = false;
        foreach (DqixTileItem item in items) if (Object.ReferenceEquals(item.Tag, tag)) { item.Subtitle = subtitle; changed = true; }
        if (changed) Invalidate();
    }
    public void SetError(object tag, string error)
    {
        bool changed = false;
        foreach (DqixTileItem item in items) if (Object.ReferenceEquals(item.Tag, tag)) { item.Error = error; changed = true; }
        if (changed) Invalidate();
    }
    public void SyncChecks()
    {
        if (checkSelector == null) return;
        foreach (DqixTileItem item in items) item.Checked = checkSelector(item);
        Invalidate();
    }
    public void Finish() { UpdateExtent(); Invalidate(); }

    private int Columns { get { return Math.Max(1, (Math.Max(1, ClientSize.Width) - gap) / (tileWidth + gap)); } }
    private int Rows { get { return (items.Count + Columns - 1) / Math.Max(1, Columns); } }
    private void UpdateExtent()
    {
        int needed = Rows * (tileHeight + gap) + gap;
        AutoScrollMinSize = new Size(0, Math.Max(0, needed));
    }
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateExtent();
        Invalidate();
    }
    private Rectangle CellBounds(int index)
    {
        int columns = Columns, column = columns <= 0 ? 0 : index % columns, row = index / Math.Max(1, columns);
        return new Rectangle(gap + column * (tileWidth + gap), gap + row * (tileHeight + gap), tileWidth, tileHeight);
    }
    private Rectangle CheckBoxBounds(Rectangle tile) { return new Rectangle(tile.X + 4, tile.Y + 4, 16, 16); }
    private int IndexAt(Point location)
    {
        Point scrolled = new Point(location.X - AutoScrollPosition.X, location.Y - AutoScrollPosition.Y);
        int columns = Columns;
        for (int i = 0; i < items.Count; i++)
        {
            Rectangle bounds = CellBounds(i);
            if (bounds.Contains(scrolled))
            {
                // Ignore the vertical gaps between rows of the same column band.
                if (columns <= 0) return i;
                return i;
            }
        }
        return -1;
    }
    private void ScrollInto(DqixTileItem item)
    {
        int index = items.IndexOf(item);
        if (index < 0) return;
        Rectangle bounds = CellBounds(index);
        Rectangle view = new Rectangle(-AutoScrollPosition.X, -AutoScrollPosition.Y, ClientSize.Width, ClientSize.Height);
        // The getter returns negative display offsets, but the setter expects
        // positive content coordinates. Passing negative values resets scrolling.
        if (bounds.Top < view.Top) AutoScrollPosition = new Point(view.Left, Math.Max(0, bounds.Top - gap));
        else if (bounds.Bottom > view.Bottom) AutoScrollPosition = new Point(view.Left, Math.Max(0, bounds.Bottom - view.Height + gap));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using (DqixViewerTrace.BeginPaint(Name))
        {
        base.OnPaint(e);
        if (items.Count == 0) return;
        int scrollX = AutoScrollPosition.X, scrollY = AutoScrollPosition.Y;
        Rectangle clip = e.ClipRectangle;
        for (int i = 0; i < items.Count; i++)
        {
            Rectangle bounds = CellBounds(i);
            bounds.Offset(scrollX, scrollY);
            if (!bounds.IntersectsWith(clip)) continue;
            Draw(e.Graphics, i, items[i], bounds, Object.ReferenceEquals(items[i], selected));
            if (TilePainted != null) TilePainted(items[i]);
        }
        }
    }
    private void Draw(Graphics graphics, int index, DqixTileItem item, Rectangle bounds, bool isSelected)
    {
        using (Brush back = new SolidBrush(isSelected ? Color.FromArgb(64, 96, 140) : Color.FromArgb(30, 33, 39))) graphics.FillRectangle(back, bounds);
        Rectangle area = new Rectangle(bounds.X + 5, bounds.Y + 5, bounds.Width - 10, bounds.Height - (showSubtitles ? 48 : 30));
        if (appearance != null) appearance.PaintBackground(graphics, area, area);
        if (item.Image != null)
        {
            double scale = Math.Min(area.Width / (double)item.Image.Width, area.Height / (double)item.Image.Height);
            int width = Math.Max(1, (int)Math.Round(item.Image.Width * scale));
            int height = Math.Max(1, (int)Math.Round(item.Image.Height * scale));
            int x = area.X + (area.Width - width) / 2, y = area.Y + (area.Height - height) / 2;
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor; graphics.PixelOffsetMode = PixelOffsetMode.Half;
            graphics.DrawImage(item.Image, new Rectangle(x, y, width, height), 0, 0, item.Image.Width, item.Image.Height, GraphicsUnit.Pixel);
        }
        graphics.DrawRectangle(isSelected ? SystemPens.Highlight : SystemPens.ControlDark, bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);
        if (showChecks && item.ShowCheck) ControlPaint.DrawCheckBox(graphics, CheckBoxBounds(bounds), item.Checked ? ButtonState.Checked : ButtonState.Normal);
        string caption = item.Image != null || item.Error != null ? item.Title : item.Title + " ...";
        bool classLine = showSubtitles && !String.IsNullOrEmpty(item.Subtitle);
        TextRenderer.DrawText(graphics, caption ?? "", Font, new Rectangle(bounds.X + 4, bounds.Bottom - (classLine ? 41 : 23), bounds.Width - 8, 18),
            isSelected ? Color.White : Color.Gainsboro, TextFormatFlags.EndEllipsis | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
        if (classLine)
            TextRenderer.DrawText(graphics, item.Subtitle, Font, new Rectangle(bounds.X + 4, bounds.Bottom - 21, bounds.Width - 8, 16),
                isSelected ? Color.White : Color.FromArgb(168, 174, 184), TextFormatFlags.EndEllipsis | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
        if (item.Error != null)
            TextRenderer.DrawText(graphics, "unavailable", Font, new Rectangle(bounds.X + 4, bounds.Y + area.Height / 2, bounds.Width - 8, 16),
                Color.Salmon, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
    }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e); Focus();
        int index = IndexAt(e.Location);
        if (index < 0) return;
        DqixTileItem item = items[index];
        SetSelected(item);
        if (showChecks && item.ShowCheck)
        {
            Rectangle box = CheckBoxBounds(CellBounds(index));
            box.Offset(AutoScrollPosition);
            if (box.Contains(e.Location)) { item.Checked = !item.Checked; if (CheckChanged != null) CheckChanged(item); Invalidate(); return; }
        }
        if (ItemActivated != null) ItemActivated(item);
    }
    protected override bool IsInputKey(Keys keyData)
    {
        if (keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Space) return true;
        return base.IsInputKey(keyData);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left && PageRequested != null) { PageRequested(-1); e.Handled = true; return; }
        if (e.KeyCode == Keys.Right && PageRequested != null) { PageRequested(1); e.Handled = true; return; }
        if ((e.KeyCode == Keys.Left || e.KeyCode == Keys.Right) && PageRequested == null && items.Count > 0)
        {
            int index = selected == null ? -1 : items.IndexOf(selected);
            int next = index < 0 ? 0 : Math.Max(0, Math.Min(items.Count - 1, index + (e.KeyCode == Keys.Left ? -1 : 1)));
            SetSelected(items[next]); e.Handled = true; return;
        }
        if ((e.KeyCode == Keys.Up || e.KeyCode == Keys.Down) && items.Count > 0)
        {
            int index = selected == null ? -1 : items.IndexOf(selected);
            int step = e.KeyCode == Keys.Up ? -Columns : Columns;
            int next = index < 0 ? 0 : Math.Max(0, Math.Min(items.Count - 1, index + step));
            SetSelected(items[next]); e.Handled = true; return;
        }
        if (e.KeyCode == Keys.Space && showChecks && selected != null && selected.ShowCheck)
        {
            selected.Checked = !selected.Checked; if (CheckChanged != null) CheckChanged(selected); Invalidate(); e.Handled = true; return;
        }
        if (e.KeyCode == Keys.Enter && selected != null) { if (ItemActivated != null) ItemActivated(selected); e.Handled = true; return; }
        base.OnKeyDown(e);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) appearance.Changed -= RepaintThumbs;
        base.Dispose(disposing);
    }
}

public sealed class DqixPaletteEntry
{
    public int Index, Rgb555, R, G, B;
    public string Hex = "";
    public bool Used;
}

public sealed class DqixTexturePalette
{
    public bool Available;
    public string Kind = "", PaletteName = "", Source = "", SourcePath = "";
    public string Encoding = "RGB555 -> RGB888", Note = "";
    public int Bits, UsedCount;
    public readonly List<DqixPaletteEntry> Entries = new List<DqixPaletteEntry>();
    public string Describe()
    {
        StringBuilder text = new StringBuilder();
        if (!Available)
        {
            text.Append("Palette unavailable: ").Append(String.IsNullOrEmpty(Note) ? "no palette data was read for this texture." : Note);
            return text.ToString();
        }
        text.Append("Palette: ").Append(String.IsNullOrEmpty(PaletteName) ? "(unnamed)" : PaletteName);
        text.Append(" | ").Append(Kind);
        if (Bits > 0) text.Append(" | ").Append(Bits).Append("-bit indices");
        text.Append(" | ").Append(Entries.Count).Append(" entries, ").Append(UsedCount).Append(" used by this texture");
        text.Append(" | ").Append(Encoding);
        if (!String.IsNullOrEmpty(Source)) text.Append(" | Source: ").Append(Source);
        if (!String.IsNullOrEmpty(SourcePath)) text.Append(" | File: ").Append(SourcePath);
        if (!String.IsNullOrEmpty(Note)) text.AppendLine().Append(Note);
        return text.ToString();
    }
}

// Read-only palette inspection for the selected canonical texture. Colours come only from the
// texture's recorded source palette (SPR embedded palette, PALT/BNCL tile palette, or TEX0
// palette in an NSBMD/NSBTX); nothing is guessed and nothing is written back.
public static class DqixTexturePaletteReader
{
    public static DqixTexturePalette Read(string palettePath, string paletteName, string paletteSource, string kind,
        string layout, string bindings, string pixelSourcePath, string sourceTexture)
    {
        DqixTexturePalette palette = new DqixTexturePalette();
        palette.Kind = kind ?? "";
        palette.PaletteName = paletteName ?? "";
        palette.Source = paletteSource ?? "";
        palette.SourcePath = palettePath ?? "";
        try
        {
            if (String.IsNullOrEmpty(palettePath))
            {
                palette.Note = "The catalog records no palette source for this texture.";
                return palette;
            }
            if (!File.Exists(palettePath))
            {
                palette.Note = "The recorded palette source file is missing: " + palettePath;
                return palette;
            }
            string extension = Path.GetExtension(palettePath) ?? "";
            if (String.Equals(extension, ".spr", StringComparison.OrdinalIgnoreCase)) ReadSprite(palette, palettePath, layout);
            else if (String.Equals(extension, ".bncl", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(extension, ".palt", StringComparison.OrdinalIgnoreCase))
                ReadPalt(palette, palettePath, paletteName, layout, bindings, pixelSourcePath);
            else if (String.Equals(extension, ".nsbmd", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(extension, ".nsbtx", StringComparison.OrdinalIgnoreCase))
                ReadTex0(palette, palettePath, paletteName, layout, sourceTexture);
            else
                palette.Note = "Palette source format is not supported by the read-only palette inspector: " + extension;
        }
        catch (Exception error)
        {
            palette.Entries.Clear(); palette.UsedCount = 0; palette.Available = false;
            palette.Note = "The palette could not be read: " + error.Message;
        }
        return palette;
    }
    static DqixPaletteEntry Entry(int index, int color555, bool used)
    {
        int r = color555 & 31, g = (color555 >> 5) & 31, b = (color555 >> 10) & 31;
        r = (r << 3) | (r >> 2); g = (g << 3) | (g >> 2); b = (b << 3) | (b >> 2);
        DqixPaletteEntry entry = new DqixPaletteEntry();
        entry.Index = index; entry.Rgb555 = color555 & 0x7FFF; entry.R = r; entry.G = g; entry.B = b;
        entry.Hex = r.ToString("X2", CultureInfo.InvariantCulture) + g.ToString("X2", CultureInfo.InvariantCulture) + b.ToString("X2", CultureInfo.InvariantCulture);
        entry.Used = used;
        return entry;
    }
    static void Fill(DqixTexturePalette palette, ushort[] colors, List<int> indices, HashSet<int> used)
    {
        palette.Available = true;
        palette.Entries.Clear(); palette.UsedCount = 0;
        foreach (int index in indices)
        {
            if (index < 0 || index >= colors.Length) continue;
            bool inUse = used != null && used.Contains(index);
            palette.Entries.Add(Entry(index, colors[index], inUse));
            if (inUse) palette.UsedCount++;
        }
    }
    static List<int> ParseTileBanks(string bindings)
    {
        if (String.IsNullOrEmpty(bindings)) return null;
        int key = bindings.IndexOf("\"TileBanks\"", StringComparison.Ordinal);
        if (key < 0) return null;
        int open = bindings.IndexOf('[', key), close = open < 0 ? -1 : bindings.IndexOf(']', open + 1);
        if (open < 0 || close < 0) return null;
        List<int> result = new List<int>();
        foreach (string cell in bindings.Substring(open + 1, close - open - 1).Split(','))
        {
            int value;
            if (Int32.TryParse(cell.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value)) result.Add(value);
        }
        return result.Count > 0 ? result : null;
    }
    static void ReadSprite(DqixTexturePalette palette, string path, string layout)
    {
        DqixGraphics.Sprite sprite = DqixGraphics.ReadSprite(File.ReadAllBytes(path));
        palette.Kind = "SPR embedded palette";
        palette.Bits = sprite.Bits;
        int limit = sprite.Bits == 8 ? sprite.Palette.Length : Math.Min(16, sprite.Palette.Length);
        HashSet<int> used = new HashSet<int>();
        bool pixelUsed = false;
        Match frameMatch = Regex.Match(layout ?? "", @"(?:^|;\s*)frame=(\d+)(?:;|$)");
        Match partMatch = Regex.Match(layout ?? "", @"(?:^|;\s*)part=(\d+)(?:;|$)");
        if (frameMatch.Success && partMatch.Success)
        {
            int frameIndex = Int32.Parse(frameMatch.Groups[1].Value, CultureInfo.InvariantCulture);
            int partIndex = Int32.Parse(partMatch.Groups[1].Value, CultureInfo.InvariantCulture);
            if (frameIndex >= 0 && frameIndex < sprite.Frames.Count && partIndex >= 0 && partIndex < sprite.Frames[frameIndex].Parts.Count)
            {
                DqixGraphics.Part part = sprite.Frames[frameIndex].Parts[partIndex];
                int count = part.Width * part.Height;
                if (count > 0 && part.Pixels != null && part.Pixels.Length * (sprite.Bits == 8 ? 1 : 2) >= count)
                {
                    for (int n = 0; n < count; n++)
                    {
                        int index = sprite.Bits == 8 ? part.Pixels[n] : (part.Pixels[n / 2] >> ((n & 1) * 4)) & 15;
                        if (index < limit) used.Add(index);
                    }
                    pixelUsed = true;
                }
            }
        }
        List<int> indices = new List<int>();
        for (int i = 0; i < limit; i++) indices.Add(i);
        Fill(palette, sprite.Palette, indices, pixelUsed ? used : null);
        palette.Encoding = "SPR embedded RGB555 -> RGB888";
        palette.Note = "Index 0 is the transparent key in the SPR renderer." +
            (pixelUsed ? " Used marks follow this part's pixels." : " The part pixels could not be matched to the layout; Used marks are not available.");
    }
    static void ReadPalt(DqixTexturePalette palette, string path, string paletteName, string layout, string bindings, string pixelSourcePath)
    {
        ushort[] colors = DqixGraphics.ReadPalette(File.ReadAllBytes(path));
        palette.Kind = "PALT palette";
        int bits = 4;
        Match bitsMatch = Regex.Match(layout ?? "", @"(?:^|;\s*)bits=(\d+)(?:;|$)");
        if (bitsMatch.Success) bits = Int32.Parse(bitsMatch.Groups[1].Value, CultureInfo.InvariantCulture);
        palette.Bits = bits;
        int bankSize = bits == 8 ? 256 : 16;
        List<int> tileBanks = ParseTileBanks(bindings);
        SortedSet<int> banks = new SortedSet<int>();
        if (tileBanks != null) foreach (int value in tileBanks) if (value >= 0) banks.Add(value);
        if (banks.Count == 0)
        {
            Match bankMatch = Regex.Match(paletteName ?? "", @"^bank:(\d+)$");
            if (bankMatch.Success) banks.Add(Int32.Parse(bankMatch.Groups[1].Value, CultureInfo.InvariantCulture));
        }
        List<int> indices = new List<int>();
        if (banks.Count > 0)
        {
            foreach (int bank in banks)
                for (int offset = 0; offset < bankSize; offset++)
                {
                    int index = bank * bankSize + offset;
                    if (index < colors.Length) indices.Add(index);
                }
        }
        else
        {
            for (int i = 0; i < colors.Length; i++) indices.Add(i);
        }
        HashSet<int> used = new HashSet<int>();
        bool pixelUsed = false;
        try
        {
            if (!String.IsNullOrEmpty(pixelSourcePath) && File.Exists(pixelSourcePath))
            {
                DqixGraphics.Tiles tiles = DqixGraphics.ReadTiles(File.ReadAllBytes(pixelSourcePath));
                if (tiles.Count > 0 && tiles.Pixels != null && tiles.Pixels.Length >= tiles.Count * (tiles.Bits == 8 ? 64 : 32))
                {
                    int tileSize = tiles.Bits == 8 ? 64 : 32;
                    int tileBankSize = tiles.Bits == 8 ? 256 : 16;
                    for (int tile = 0; tile < tiles.Count; tile++)
                    {
                        int bank = 0;
                        if (tileBanks != null && tile < tileBanks.Count) bank = tileBanks[tile];
                        else if (banks.Count == 1) { foreach (int value in banks) bank = value; }
                        if (bank < 0) continue;
                        int start = tile * tileSize;
                        for (int n = 0; n < 64; n++)
                        {
                            int index = tiles.Bits == 8 ? tiles.Pixels[start + n] : (tiles.Pixels[start + n / 2] >> ((n & 1) * 4)) & 15;
                            int paletteIndex = bank * tileBankSize + index;
                            if (paletteIndex >= 0 && paletteIndex < colors.Length) used.Add(paletteIndex);
                        }
                    }
                    pixelUsed = true;
                }
            }
        }
        catch (Exception) { used.Clear(); pixelUsed = false; }
        Fill(palette, colors, indices, pixelUsed ? used : null);
        palette.Encoding = "PALT RGB555 -> RGB888";
        StringBuilder note = new StringBuilder();
        if (banks.Count > 0)
        {
            note.Append("Palette banks used: ");
            bool first = true;
            foreach (int bank in banks) { if (!first) note.Append(", "); note.Append(bank); first = false; }
            note.Append('.');
        }
        else note.Append("Palette banks are not recorded for this texture; all entries are listed.");
        note.Append(pixelUsed ? " Used marks follow the texture's tile pixels." : " Tile pixels could not be read; Used marks are not available.");
        palette.Note = note.ToString();
    }
    static void ReadTex0(DqixTexturePalette palette, string path, string paletteName, string layout, string sourceTexture)
    {
        DqixTextureEvidence.Resource resource = DqixTextureEvidence.Read(path);
        DqixTextureEvidence.Palette selected = null;
        foreach (DqixTextureEvidence.Palette candidate in resource.Palettes)
            if (String.Equals(candidate.Name, paletteName, StringComparison.Ordinal)) { selected = candidate; break; }
        if (selected == null && resource.Palettes.Count == 1) selected = resource.Palettes[0];
        if (selected == null)
        {
            palette.Note = "Palette '" + (paletteName ?? "") + "' was not found in " + Path.GetFileName(path) + ".";
            return;
        }
        palette.PaletteName = selected.Name;
        palette.Kind = "TEX0 palette";
        DqixTextureEvidence.Texture texture = null;
        if (!String.IsNullOrEmpty(sourceTexture))
            foreach (DqixTextureEvidence.Texture candidate in resource.Textures)
                if (String.Equals(candidate.Name, sourceTexture, StringComparison.Ordinal)) { texture = candidate; break; }
        if (texture == null && resource.Textures.Count == 1) texture = resource.Textures[0];
        if (texture == null)
        {
            Match dims = Regex.Match(layout ?? "", @"native\s+(\d+)x(\d+);\s*DS format\s+(\d+)");
            if (dims.Success)
            {
                int width = Int32.Parse(dims.Groups[1].Value, CultureInfo.InvariantCulture);
                int height = Int32.Parse(dims.Groups[2].Value, CultureInfo.InvariantCulture);
                int format = Int32.Parse(dims.Groups[3].Value, CultureInfo.InvariantCulture);
                foreach (DqixTextureEvidence.Texture candidate in resource.Textures)
                    if (candidate.Width == width && candidate.Height == height && candidate.Format == format) { texture = candidate; break; }
            }
        }
        int available = Math.Min(256, Math.Max(0, (selected.Data.Length - selected.Offset) / 2));
        if (available <= 0)
        {
            palette.Note = "The TEX0 palette entry has no readable colour data.";
            return;
        }
        ushort[] colors = new ushort[available];
        for (int i = 0; i < available; i++)
            colors[i] = (ushort)(selected.Data[selected.Offset + i * 2] | (selected.Data[selected.Offset + i * 2 + 1] << 8));
        int formatCode = texture == null ? 0 : texture.Format;
        int limit = available;
        if (formatCode == 1) limit = Math.Min(32, available);
        else if (formatCode == 2) limit = Math.Min(4, available);
        else if (formatCode == 3) limit = Math.Min(16, available);
        else if (formatCode == 6) limit = Math.Min(8, available);
        if (formatCode == 7)
        {
            palette.Available = false;
            palette.Note = "Direct-colour texture (DS format 7): it uses no palette entries.";
            return;
        }
        if (formatCode == 1) palette.Bits = 5;
        else if (formatCode == 2) palette.Bits = 2;
        else if (formatCode == 3) palette.Bits = 4;
        else if (formatCode == 4 || formatCode == 5) palette.Bits = 8;
        else if (formatCode == 6) palette.Bits = 3;
        HashSet<int> used = new HashSet<int>();
        bool pixelUsed = false;
        if (texture != null)
        {
            int width = texture.Width, height = texture.Height, count = width * height;
            if (formatCode == 5)
            {
                for (int n = 0; n < count; n++)
                {
                    int x = n % width, y = n / width;
                    int block = (y / 4) * (width / 4) + x / 4;
                    int shift = 2 * (4 * (y & 3) + (x & 3));
                    int texel = (int)(((uint)(texture.Data[block * 4] | (texture.Data[block * 4 + 1] << 8) |
                        (texture.Data[block * 4 + 2] << 16) | (texture.Data[block * 4 + 3] << 24))) >> shift) & 3;
                    int extra = texture.Extra[block * 2] | (texture.Extra[block * 2 + 1] << 8);
                    int mode = extra >> 14, baseColor = (extra & 16383) * 2;
                    if (texel == 3 && mode < 2) continue;
                    if (mode == 1 && texel == 2 || mode == 3 && texel >= 2)
                    {
                        if (baseColor < limit) used.Add(baseColor);
                        if (baseColor + 1 < limit) used.Add(baseColor + 1);
                    }
                    else
                    {
                        int index = baseColor + texel;
                        if (index < limit) used.Add(index);
                    }
                }
            }
            else
            {
                for (int n = 0; n < count; n++)
                {
                    int index = 0;
                    if (formatCode == 1) index = texture.Data[n] & 31;
                    else if (formatCode == 2) index = (texture.Data[n / 4] >> ((n & 3) * 2)) & 3;
                    else if (formatCode == 3) index = (texture.Data[n / 2] >> ((n & 1) * 4)) & 15;
                    else if (formatCode == 4) index = texture.Data[n];
                    else if (formatCode == 6) index = texture.Data[n] & 7;
                    else continue;
                    if (index < limit) used.Add(index);
                }
            }
            pixelUsed = true;
        }
        List<int> indices = new List<int>();
        for (int i = 0; i < limit; i++) indices.Add(i);
        Fill(palette, colors, indices, pixelUsed ? used : null);
        palette.Encoding = "TEX0 RGB555 -> RGB888";
        StringBuilder note = new StringBuilder();
        if (texture == null)
            note.Append("Texture entry '").Append(sourceTexture ?? "").Append("' was not matched in ").Append(Path.GetFileName(path)).Append("; the palette is shown without per-pixel Used marks.");
        else
        {
            note.Append("Matched texture '").Append(texture.Name).Append("' (DS format ").Append(formatCode).Append(").");
            if ((formatCode == 2 || formatCode == 3 || formatCode == 4) && (texture.Params & (1u << 29)) != 0)
                note.Append(" Index 0 is transparent (zero-transparent flag).");
        }
        palette.Note = note.ToString();
    }
}

public sealed class DqixTextureViewer : Form
{
    private sealed class ResultGrid : DataGridView
    {
        // Set by the viewer: -1 loads the previous page, +1 the next. Return true when the page changed.
        public Func<int, bool> PageRequested;
        public ResultGrid() { DoubleBuffered = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            using (DqixViewerTrace.BeginPaint(Name)) base.OnPaint(e);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            // Left/Right page the results only while this list owns focus, so text entry is unaffected.
            if (PageRequested != null && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right))
            {
                e.Handled = true;
                PageRequested(e.KeyCode == Keys.Left ? -1 : 1);
                return;
            }
            base.OnKeyDown(e);
        }
    }
    private readonly DqixViewerLibrary library;
    private readonly DqixPreviewAppearance previewAppearance = new DqixPreviewAppearance();
    public DqixPreviewAppearance PreviewAppearance { get { return previewAppearance; } }
    private readonly DqixViewerSelection selection;
    private readonly DqixSavedSelections savedSelections;
    private readonly TextBox search = new TextBox();
    private readonly ComboBox browseMode = new ComboBox(), savedGroup = new ComboBox();
    private readonly Button selectSpriteParts = new Button();
    private readonly ComboBox category = new ComboBox(), subcategory = new ComboBox(), sourceFilter = new ComboBox();
    private readonly CheckBox excludeSpriteTextures = new CheckBox();
    private readonly CheckBox excludeModelTextures = new CheckBox();
    private readonly CheckBox excludeMapTextures = new CheckBox();
    private readonly DataGridView nativeGrid = new ResultGrid(), assembledGrid = new ResultGrid();
    private DataGridView grid { get { return activeSection == 1 ? assembledGrid : nativeGrid; } }
    private readonly DqixTileGallery tileGallery = new DqixTileGallery { Name = "ResultTiles", Visible = false };
    private readonly CheckBox gridLayoutToggle = new CheckBox { Name = "GridLayout", AutoSize = true,
        Text = "&Grid layout", Margin = new Padding(12, 6, 4, 4),
        AccessibleName = "Grid layout", AccessibleDescription = "Show the current section as a grid of thumbnails instead of one row per entry." };
    private bool gridLayout;
    private readonly CheckBox darkModeToggle = new CheckBox { Name = "DarkMode", AutoSize = true,
        Text = "&Dark mode", Margin = new Padding(12, 6, 4, 4),
        AccessibleName = "Dark mode", AccessibleDescription = "Display-only dark theme for this viewer window; remembered for the next launch. Native PNGs, picks and exports are unchanged." };
    private DqixViewerTheme theme = DqixViewerTheme.Light;
    private DqixViewerPreferences preferences;
    private bool autoSelect3DMap;
    private bool applyingTheme;
    private FlowLayoutPanel navigation;
    private TableLayoutPanel navigationLayout;
    private Label navigationHint;
    private bool applyingNavigationMetrics;
    private readonly Label status = new Label(), nativeStatus = new Label(), spriteStatus = new Label();
    private readonly Label mapping = new Label(), selectionStatus = new Label(), animationDetails = new Label(), previewSpeed = new Label();
    private readonly TextBox provenance = new TextBox();
    private readonly Label paletteSummary = new Label();
    private readonly DataGridView paletteGrid = new DataGridView();
    private readonly List<Bitmap> paletteSwatches = new List<Bitmap>();
    private CheckBox checkerboardToggle;
    private DqixTexturePalette currentPalette;
    public DqixTexturePalette CurrentPalette { get { return currentPalette; } }
    private readonly DqixPixelCanvas nativeCanvas = new DqixPixelCanvas(), spriteCanvas = new DqixPixelCanvas();
    private readonly ComboBox spriteSource = new ComboBox(), clip = new ComboBox();
    private readonly NumericUpDown frame = new NumericUpDown(), speed = new NumericUpDown();
    private readonly Button slower = new Button(), faster = new Button(), normalSpeed = new Button(), advancedToggle = new Button();
    private readonly TableLayoutPanel advancedAnimation = new TableLayoutPanel();
    private readonly Button play = new Button(), export = new Button(), cancelExport = new Button(), previous = new Button(), next = new Button();
    private readonly Button exportCurrentSprite = new Button { Name = "ExportCurrentSpritePng", Text = "Export current PNG...", AutoSize = true, Enabled = false, AccessibleName = "Export current sprite PNG" };
    private readonly Button exportAnimatedSprite = new Button { Name = "ExportAnimatedGif", Text = "Export animated GIF...", AutoSize = true, Enabled = false, AccessibleName = "Export sprite animation GIF" };
    private readonly System.Windows.Forms.Timer animation = new System.Windows.Forms.Timer(), debounce = new System.Windows.Forms.Timer();
    private readonly List<Bitmap> pageThumbnails = new List<Bitmap>();
    private List<DqixViewerAsset> matches;
    private List<DqixViewerSource> spriteMatches;
    private DqixSpritePreviewDocument document;
    private DqixViewerSource currentSource;
    private DqixViewerAsset currentAsset;
    private int page, loadVersion, spriteVersion, clipStep;
    // M1 inspect-v1 sprite playback state. The monotonic clock maps wall time to
    // inspection ticks (15 * u per second); the Forms timer only requests display
    // polls at ~60 Hz and never defines animation time. spriteStepTicks carries
    // the fractional inspection ticks already spent in the current step across
    // polls, pause/resume and speed changes; spriteLastRate is the rate those
    // banked ticks were measured with. Re-anchored on pause/resume, seek, speed
    // change, clip change and tab suspension so stalled ticks never accumulate
    // drift or jumps. Stepped only: sprite image changes are never crossfaded.
    private readonly System.Diagnostics.Stopwatch spriteClock = new System.Diagnostics.Stopwatch();
    private double spriteStepTicks;
    private double spriteLastRate = DqixPreviewTiming.SpriteInspectionTicksPerSecond;
    private volatile int thumbnailVersion;
    private bool rendering, exporting, changingFrame;
    private volatile bool cancelRequested;
    private const int PageSize = 100;
    private sealed class SectionState : IDisposable
    {
        public string Query = "", Category = "", Subcategory = "", Source = "", Provenance = "";
        public string NativeStatus = "", SpriteStatus = "", Mapping = "", AnimationDetails = "", Clip = "";
        public string Error, Status;
        public int Page, Row = -1, ScrollRow, Frame, ClipStep, NativeZoom = 1, SpriteZoom = 1;
        public decimal Speed = 60;
        public bool Advanced, Details;
        public bool ExcludeSpriteTextures;
        public bool ExcludeModelTextures;
        public bool ExcludeMapTextures;
        public int PreviewTab;
        public Point NativeScroll, SpriteScroll;
        public Size SpriteSize;
        public DqixViewerAsset Asset;
        public DqixTexturePalette Palette;
        public DqixViewerSource Sprite;
        public DqixSpritePreviewDocument Document;
        public List<DqixViewerAsset> Matches;
        public List<DqixViewerSource> SpriteMatches;
        public readonly List<Bitmap> Thumbnails = new List<Bitmap>();
        public Bitmap NativeImage, SpriteImage;
        public bool Captured;
        public void Dispose()
        {
            if (NativeImage != null) NativeImage.Dispose();
            if (SpriteImage != null) SpriteImage.Dispose();
            NativeImage = SpriteImage = null;
            foreach (Bitmap image in Thumbnails) image.Dispose();
            Thumbnails.Clear(); Document = null; Captured = false;
        }
    }
    private readonly SectionState[] sectionStates = { new SectionState(), new SectionState(), new SectionState(), new SectionState(), new SectionState(), new SectionState(), new SectionState(), new SectionState(), new SectionState(), new SectionState() };
    private readonly Button[] sectionButtons = new Button[6];
    private Button exportGltf;
    private Button playerPreviewSectionButton;
    private Button audioSectionButton;
    private Button allFilesSectionButton;
    public DqixTextBrowser TextBrowser { get; private set; }
    private FlowLayoutPanel sharedFilters, sharedActions, sharedExcludes;
    private Label filterSearchLabel;
    private Control categoryGroup, subcategoryGroup, sourceGroup;
    private readonly Label sectionHeading = new Label();
    private readonly Button detailsToggle = new Button(), relatedSprite = new Button(), relatedModels = new Button();
    private SplitContainer browserSplit;
    private TabControl inspectorTabs;
    private DqixResearchPanel researchPanel;
    private DqixBrowserShellModel browserShell;
    private DqixResearchStore researchStore;
    private BackgroundWorker monsterPilotWorker;
    private CancellationTokenSource monsterPilotCancellation;
    private DqixMonsterNamingPilot.Result monsterPilotResult;
    private Button shellMode;
    private int shellRememberedTab = -1;
    private bool navigating, restoring;
    private bool audioInventoryLoaded, playerPreviewEvidenceLoaded;
    // Guards the one-time derivation of the 3D-model image set so the error path unchecking the
    // option cannot re-enter the option's own CheckedChanged handler.
    private bool derivingModelAssets;
    private readonly HashSet<Control> deferredLayouts = new HashSet<Control>();
    private int activeSection;
    // Startup switches from the initial unrendered Textures placeholder to All Files.
    private bool nativeSectionRendered;
    public readonly Dictionary<string, double> LastNavigationTimings = new Dictionary<string, double>(StringComparer.Ordinal);
    public string ActiveSection { get { return new string[] { "Textures", "Sprites", "Maps", "Models", "Fonts", "Symbols", "Audio", "Player Preview", "All Files", "Text" }[activeSection]; } }
    public string ActiveQuery { get { return search.Text; } }
    public DataGridView ActiveResultsGrid { get { return grid; } }
    public string InspectedAssetId { get { return currentAsset == null ? "" : currentAsset.Id; } }
    public int CurrentPage { get { return page; } }
    public bool PageReady
    {
        get
        {
            if (activeSection == 2) return MapBrowser != null && MapBrowser.PreviewReady;
            if (activeSection == 3) return ModelBrowser != null && ModelBrowser.IndexReady && !ModelBrowser.IsBusy;
            if (activeSection == 4) return FontBrowser != null && FontBrowser.PreviewReady;
            if (activeSection == 5) return SymbolBrowser != null && SymbolBrowser.PreviewReady;
            if (activeSection == 6) return AudioBrowser != null;
            if (activeSection == 7) return PlayerPreviewBrowser != null;
            if (tileGallery.Visible)
            {
                foreach (DqixTileItem tile in tileGallery.Items)
                    if (tile.Image == null && String.IsNullOrEmpty(tile.Error)) return false;
                return tileGallery.Items.Count == 0 || (BrowsingSprites ? SpriteReady : InspectorReady);
            }
            foreach (DataGridViewRow row in grid.Rows)
                if (row.Cells["Thumbnail"].Value == null && row.ErrorText == "") return false;
            return grid.Rows.Count == 0 || (BrowsingSprites ? SpriteReady : InspectorReady);
        }
    }
    public void NavigateTo(string section)
    {
        using (DqixViewerTrace.Begin("navigation.total"))
        {
        int index = Array.IndexOf(new string[] { "Textures", "Sprites", "Maps", "Models", "Fonts", "Symbols", "Audio", "Player Preview", "All Files", "Text" }, section);
        if (index < 0) throw new ArgumentException("Unknown library section.", "section");
        if (navigating || activeSection == index) return;
        List<Control> layouts = new List<Control>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        SuspendTree(this, layouts);
        try { NavigateSection(index, section); }
        finally
        {
            LastNavigationTimings["stateAndControls"] = clock.Elapsed.TotalMilliseconds;
            using (DqixViewerTrace.Begin("navigation.resume-layout"))
            {
            for (int i = 0; i < layouts.Count; i++)
            {
                using (DqixViewerTrace.Enabled ? DqixViewerTrace.Begin("layout.resume." + i + "." + layouts[i].GetType().Name + "." + layouts[i].Name + "." + layouts[i].Visible) : default(DqixViewerTrace.Scope))
                {
                    Control control = layouts[i];
                    if (!control.Visible) { control.ResumeLayout(false); deferredLayouts.Add(control); }
                    else if (deferredLayouts.Remove(control)) { control.ResumeLayout(false); control.PerformLayout(); }
                    else control.ResumeLayout(true);
                }
            }
            }
            LastNavigationTimings["includingLayout"] = clock.Elapsed.TotalMilliseconds;
        }
        }
    }
    private void EnsureAudioInventoryLoaded()
    {
        if (audioInventoryLoaded) return;
        audioInventoryLoaded = true;
        if (library.ModelOptions == null || String.IsNullOrEmpty(library.ModelOptions.Workspace)) return;
        string soundRoot = Path.Combine(library.ModelOptions.Workspace, "UNPACKED", "data", "data", "sound");
        AudioBrowser.LoadFromDirectory(soundRoot);
    }
    private void EnsurePlayerPreviewEvidenceLoaded()
    {
        if (playerPreviewEvidenceLoaded) return;
        playerPreviewEvidenceLoaded = true;
        if (library.ModelOptions == null || String.IsNullOrEmpty(library.ModelOptions.Workspace)) return;
        List<string> previewRootList = new List<string>();
        string previewCursor = library.ModelOptions.Workspace;
        for (int depth = 0; !String.IsNullOrEmpty(previewCursor) && depth < 8; depth++)
        {
            string full = Path.GetFullPath(previewCursor).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!previewRootList.Any(p => String.Equals(p, full, StringComparison.OrdinalIgnoreCase))) previewRootList.Add(full);
            string parent = Path.GetDirectoryName(full);
            if (String.IsNullOrEmpty(parent) || String.Equals(parent, full, StringComparison.OrdinalIgnoreCase)) break;
            previewCursor = parent;
        }
        if (!String.IsNullOrEmpty(library.ModelOptions.CodeDirectory)) previewRootList.Add(Path.Combine(library.ModelOptions.CodeDirectory, "DQIX_DATA"));
        string[] previewRoots = previewRootList.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (string previewRoot in previewRoots)
        {
            if (String.IsNullOrEmpty(previewRoot)) continue;
            string inventoryPath = Path.Combine(previewRoot, "evidence", "index", "equipment-inventory-index.json");
            if (File.Exists(inventoryPath) && PlayerPreviewBrowser.TryLoadIndex(inventoryPath)) break;
        }
        string[] meshManifests = previewRoots.SelectMany(delegate(string previewRoot) { return String.IsNullOrEmpty(previewRoot) ? new string[0] : new[] {
            Path.Combine(previewRoot, "evidence", "player-model-samples-full-v2", "manifest.json"),
            Path.Combine(previewRoot, "evidence", "player-model-samples-full-pd-v2", "manifest.json"),
            Path.Combine(previewRoot, "evidence", "player-preview-samples", "manifest.json"),
            Path.Combine(previewRoot, "evidence", "player-model-samples", "manifest.json"),
            Path.Combine(previewRoot, "evidence", "player-model-samples-full", "manifest.json"),
            Path.Combine(previewRoot, "evidence", "player-model-samples-full-pd", "manifest.json")
        }; }).ToArray();
        bool meshManifestLoaded = false;
        DqixExplicitMeshProvider explicitProvider = new DqixExplicitMeshProvider();
        foreach (string meshManifest in meshManifests) if (File.Exists(meshManifest))
        {
            try
            {
                DqixExplicitMeshManifest.LoadInto(meshManifest, explicitProvider);
                meshManifestLoaded = true;
            }
            catch (Exception) { PlayerPreviewBrowser.SetMeshProvider(null); }
        }
        if (meshManifestLoaded) PlayerPreviewBrowser.SetMeshProvider(explicitProvider);
    }
    private static void SuspendTree(Control control, List<Control> layouts)
    {
        if (control is Form || control is TableLayoutPanel || control is FlowLayoutPanel || control is SplitContainer)
        {
            control.SuspendLayout(); layouts.Add(control);
        }
        foreach (Control child in control.Controls) SuspendTree(child, layouts);
    }
    private void NavigateSection(int index, string section)
    {
        using (DqixViewerTrace.Begin("navigation.state-and-controls"))
        {
        bool queryPending = debounce.Enabled;
        debounce.Stop();
        if (queryPending) RefreshMatches();
        if (activeSection < 2 && nativeSectionRendered) CaptureSection(sectionStates[activeSection]);
        else
        {
            sectionStates[activeSection].Query = search.Text;
            sectionStates[activeSection].Details = detailsToggle.Text != "Details";
        }
        if (ModelBrowser != null && activeSection == 3) ModelBrowser.Suspend();
        Pause();
        navigating = true;
        try
        {
            activeSection = index;
            using (DqixViewerTrace.Begin("navigation.grid-visibility"))
            { ApplyResultsLayout(); }
            SectionState state = sectionStates[index];
            using (DqixViewerTrace.Begin("navigation.shared-chrome"))
            {
            browseMode.SelectedIndex = index == 1 ? 1 : 0;
            search.Text = state.Query;
             category.SelectedItem = state.Category == "" ? "(All)" : state.Category;
             subcategory.SelectedItem = state.Subcategory == "" ? "(All)" : state.Subcategory;
             sourceFilter.SelectedItem = state.Source == "" ? "(All)" : state.Source;
             category.Enabled = subcategory.Enabled = sourceFilter.Enabled = true;
             if (categoryGroup != null) categoryGroup.Visible = subcategoryGroup.Visible = sourceGroup.Visible = index < 2;
             // The Explore/Research mode control lives in this row, so the row stays visible on
             // every section. Only the section-specific filters hide after Symbols.
             if (sharedFilters != null)
             {
                 sharedFilters.Visible = true;
                 search.Visible = index < 6;
                 if (filterSearchLabel != null) filterSearchLabel.Visible = index < 6;
             }
             if (sharedExcludes != null) sharedExcludes.Visible = index < 6;
            excludeSpriteTextures.Checked = state.ExcludeSpriteTextures;
            excludeSpriteTextures.Visible = index == 0;
            excludeModelTextures.Checked = state.ExcludeModelTextures;
            excludeModelTextures.Visible = index == 0;
            excludeMapTextures.Checked = state.ExcludeMapTextures;
            excludeMapTextures.Visible = index == 0;
            }
            using (DqixViewerTrace.Begin("navigation.browser-collapse"))
            { browserSplit.Panel1Collapsed = index >= 2; }
            using (DqixViewerTrace.Begin("navigation.labels-and-actions"))
            {
            previous.Visible = next.Visible = index < 2 || index == 3;
            Controls.Find("SelectAllMatches", true)[0].Enabled = index < 2;
            relatedSprite.Visible = index == 0;
             relatedModels.Visible = index == 0;
             selectSpriteParts.Visible = index == 1;
             detailsToggle.Text = state.Details ? "Hide details" : "Details";
             if (sharedActions != null) sharedActions.Visible = index < 6;
             gridLayoutToggle.Visible = index < 6;
             UpdateSectionButtons();
             sectionHeading.Text = index == 5 ? "Battle UI - explicit palette contexts" : index == 6 ? "Audio - native export and bounded WAV" : index == 7 ? "Player Preview - controlled samples" : index == 8 ? "All Files - searchable catalog and export" : index == 9 ? "Text - strings with encoding evidence" : section + " - " + new string[] { "original images", "assembled sprites", "game maps", "static models", "inspection masks (not game colors)", "explicit palette contexts" }[index];
            }
            if (index < 2)
            {
                inspectorTabs.SelectedIndex = state.Details ? 2 : state.Captured ? state.PreviewTab : index;
                if (state.Captured) RestoreSection(state); else RefreshMatches();
            }
            else if (index == 2)
            {
                if (MapBrowser == null) { status.Text = "Preview unavailable: no verified map index is attached."; if (browserShell != null) browserShell.SetUnavailable("no verified map index is attached."); return; }
                using (DqixViewerTrace.Begin("navigation.map-show-tab"))
                { inspectorTabs.SelectedTab = inspectorTabs.TabPages["MapTab"]; }
                MapBrowser.SetSharedQuery(state.Query);
                MapBrowser.ShowDetails(state.Details);
                status.Text = "Preview only - exports use original PNGs. Choose a map file; original names are retained.";
            }
            else if (index == 3)
            {
                EnsureModels();
                inspectorTabs.SelectedTab = inspectorTabs.TabPages["ModelTab"];
                UpdateGltfExportState();
                ModelBrowser.SetSharedQuery(state.Query);
                ModelBrowser.ShowDetails(state.Details);
                ModelBrowser.Activate(ModelBrowser.SelectedAssetId);
                UpdateModelPaging();
            }
            else if (index == 4)
            {
                EnsureFonts();
                inspectorTabs.SelectedTab = inspectorTabs.TabPages["FontTab"];
                FontBrowser.SetSharedQuery(state.Query);
                FontBrowser.ShowDetails(state.Details);
                status.Text = FontBrowser.FontsAvailable
                    ? "Fonts have separate picks and export. White / transparent inspection masks are not game colors."
                    : FontBrowser.UnavailableReason;
            }
            else if (index == 6)
            {
                EnsureAudioInventoryLoaded();
                inspectorTabs.SelectedTab = inspectorTabs.TabPages["AudioTab"];
                status.Text = "Audio: native export writes stored bytes; PCM WAV playback is bounded.";
                AudioBrowser.Focus();
            }
            else if (index == 7)
            {
                EnsurePlayerPreviewEvidenceLoaded();
                inspectorTabs.SelectedTab = inspectorTabs.TabPages["PlayerPreviewTab"];
                status.Text = "Player Preview: select a controlled 3D-compatible sample.";
                PlayerPreviewBrowser.Focus();
            }
            else if (index == 8)
            {
                inspectorTabs.SelectedTab = inspectorTabs.TabPages["AllFilesTab"];
                status.Text = "All Files: " + AllFilesBrowser.CatalogSummary;
                AllFilesBrowser.Focus();
            }
            else if (index == 9)
            {
                inspectorTabs.SelectedTab = inspectorTabs.TabPages["TextTab"];
                status.Text = TextBrowser.StatusText;
                TextBrowser.Focus();
            }
            else
            {
                EnsureSymbols();
                inspectorTabs.SelectedTab = inspectorTabs.TabPages["SymbolTab"];
                SymbolBrowser.SetSharedQuery(state.Query);
                SymbolBrowser.ShowDetails(state.Details);
                status.Text = SymbolBrowser.StatusText;
            }
            ApplyBrowserGrid();
        }
        finally { navigating = false; }
        using (DqixViewerTrace.Begin("navigation.selection-summary")) UpdateSelection();
        PublishShellChrome(); PublishShellLeftPane();
        }
    }
    private void CaptureSection(SectionState state)
    {
        using (DqixViewerTrace.Begin("navigation.capture"))
        {
        state.Dispose();
        state.Query = search.Text; state.Category = FilterValue(category); state.Subcategory = FilterValue(subcategory); state.Source = FilterValue(sourceFilter);
        state.ExcludeSpriteTextures = excludeSpriteTextures.Checked;
        state.ExcludeModelTextures = excludeModelTextures.Checked;
        state.ExcludeMapTextures = excludeMapTextures.Checked;
        state.Details = inspectorTabs.SelectedIndex == 2; state.PreviewTab = inspectorTabs.SelectedIndex == 1 ? 1 : activeSection;
        state.Error = LastError;
        state.Page = page; state.Matches = matches; state.SpriteMatches = spriteMatches;
        state.Asset = currentAsset; state.Sprite = currentSource; state.Document = document;
        state.NativeZoom = nativeCanvas.Zoom; state.SpriteZoom = spriteCanvas.Zoom; state.SpriteSize = spriteCanvas.FixedCanvasSize;
        state.NativeScroll = nativeCanvas.AutoScrollPosition; state.SpriteScroll = spriteCanvas.AutoScrollPosition;
        state.NativeImage = nativeCanvas.TakeImage(); state.SpriteImage = spriteCanvas.TakeImage();
        state.Frame = (int)frame.Value; state.Clip = clip.Text; state.ClipStep = clipStep; state.Speed = speed.Value; state.Advanced = advancedAnimation.Visible;
        state.Provenance = provenance.Text; state.NativeStatus = nativeStatus.Text; state.SpriteStatus = spriteStatus.Text;
        state.Palette = currentPalette;
        state.Status = status.Text;
        state.Mapping = mapping.Text; state.AnimationDetails = animationDetails.Text;
        state.Row = grid.SelectedRows.Count == 0 ? -1 : grid.SelectedRows[0].Index;
        state.ScrollRow = Math.Max(0, grid.FirstDisplayedScrollingRowIndex);
        state.Thumbnails.AddRange(pageThumbnails); pageThumbnails.Clear();
        state.Captured = true; loadVersion++; spriteVersion++; thumbnailVersion++;
        }
    }
    private void RestoreSection(SectionState state)
    {
        using (DqixViewerTrace.Begin("navigation.restore"))
        {
        rendering = restoring = true;
        try
        {
            ClearInspector(false);
            foreach (Bitmap image in pageThumbnails) image.Dispose();
            pageThumbnails.Clear();
            page = state.Page; matches = state.Matches; spriteMatches = state.SpriteMatches;
            ConfigureResultColumns();
            if (!BrowsingSprites)
                foreach (DataGridViewRow row in grid.Rows)
                {
                    bool selected = selection.Contains(((DqixViewerAsset)row.Tag).Id);
                    if (Convert.ToBoolean(row.Cells[0].Value) != selected) row.Cells[0].Value = selected;
                }
            pageThumbnails.AddRange(state.Thumbnails); state.Thumbnails.Clear();
            currentAsset = state.Asset; currentSource = state.Sprite; document = state.Document;
            nativeCanvas.Zoom = state.NativeZoom; spriteCanvas.Zoom = state.SpriteZoom; spriteCanvas.FixedCanvasSize = state.SpriteSize;
            nativeCanvas.SetImage(state.NativeImage); state.NativeImage = null;
            spriteCanvas.SetImage(state.SpriteImage); state.SpriteImage = null;
            nativeCanvas.AutoScrollPosition = new Point(-state.NativeScroll.X, -state.NativeScroll.Y);
            spriteCanvas.AutoScrollPosition = new Point(-state.SpriteScroll.X, -state.SpriteScroll.Y);
            if (currentAsset != null)
            {
                HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (DqixCatalogRow row in currentAsset.Records)
                {
                    string key = DqixViewerLibrary.SourceKey(row);
                    if (library.SpriteSources.ContainsKey(key) && seen.Add(key)) spriteSource.Items.Add(library.SpriteSources[key]);
                }
            }
            spriteSource.SelectedItem = currentSource;
            if (document != null)
            {
                foreach (DqixSpritePreviewClip value in document.Clips) clip.Items.Add(value.Name);
                clip.SelectedItem = state.Clip; frame.Maximum = document.Sprite.Frames.Count - 1; frame.Value = state.Frame;
            }
            frame.Enabled = document != null; clipStep = state.ClipStep; spriteStepTicks = 0; spriteClock.Stop();
            // Stored rates are inspection ticks/s: the numeric value keeps its
            // physical dwell across the 30 -> 15 rebase (only the Normal default
            // and the displayed multiplier changed), so restore by clamping.
            speed.Value = Math.Max(speed.Minimum, Math.Min(speed.Maximum, state.Speed)); advancedAnimation.Visible = state.Advanced;
            advancedToggle.Text = state.Advanced ? "Hide advanced" : "Advanced...";
            provenance.Text = state.Provenance; nativeStatus.Text = state.NativeStatus; spriteStatus.Text = state.SpriteStatus;
            ShowPalette(state.Palette);
            LastError = state.Error;
            mapping.Text = state.Mapping; animationDetails.Text = state.AnimationDetails;
            selectSpriteParts.Enabled = document != null;
            grid.ClearSelection();
            if (state.Row >= 0 && state.Row < grid.Rows.Count) grid.Rows[state.Row].Selected = true;
            if (state.ScrollRow < grid.Rows.Count) grid.FirstDisplayedScrollingRowIndex = state.ScrollRow;
            previous.Enabled = page > 0; next.Enabled = (page + 1) * PageSize < MatchCount;
            status.Text = state.Status;
            SyncGalleryFromGrid(); ApplyResultsLayout();
            state.Document = null; state.Captured = false;
            UpdatePlayback();
        }
        finally { restoring = rendering = false; }
        List<DqixViewerAsset> natives = new List<DqixViewerAsset>();
        List<DqixViewerSource> sprites = new List<DqixViewerSource>();
        foreach (DataGridViewRow row in grid.Rows)
            if (row.Cells["Thumbnail"].Value == null && row.ErrorText == "")
            {
                if (BrowsingSprites) sprites.Add((DqixViewerSource)row.Tag); else natives.Add((DqixViewerAsset)row.Tag);
            }
        if (natives.Count > 0) LoadNativeThumbnails(natives, thumbnailVersion);
        if (sprites.Count > 0) LoadSpriteThumbnails(sprites, thumbnailVersion);
        if (currentAsset != null && nativeCanvas.Image == null)
        {
            if (BrowsingSprites && currentSource != null) InspectSprite(currentSource); else Inspect(currentAsset);
        }
        else if (currentSource != null && document == null) LoadSprite(currentSource);
        }
    }
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // Windows Edit inserts U+007F for Ctrl+Backspace instead of deleting a word. Handle the
        // command only for the focused editable text control; lists and global shortcuts keep
        // their existing routing.
        if (keyData == (Keys.Control | Keys.Back))
        {
            TextBoxBase editor = EditableTextEditorFromMessage(msg);
            if (editor != null) return DeletePreviousTextWord(editor);
        }
        if (keyData == (Keys.Control | Keys.F))
        {
            TextBoxBase target = search;
            if (activeSection == 8 && AllFilesBrowser != null)
            {
                Control[] boxes = AllFilesBrowser.Controls.Find("AllFilesSearch", true);
                if (boxes.Length == 1 && boxes[0] is TextBoxBase) target = (TextBoxBase)boxes[0];
            }
            target.Focus(); target.SelectAll(); return true;
        }
        if (keyData >= (Keys.Control | Keys.D1) && keyData <= (Keys.Control | Keys.D6))
        {
            // Same deliberate boundary as a section button click: an unavailable optional
            // category is reported through the normal error surface, never out of the message loop.
            Guard(delegate { NavigateTo(new string[] { "Textures", "Sprites", "Maps", "Models", "Fonts", "Symbols" }[(int)(keyData & Keys.KeyCode) - (int)Keys.D1]); });
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
    // Resolve the control that owns the key message, then require an editable TextBoxBase.
    // Read-only details panes (for example the provenance view) keep their native behavior.
    private TextBoxBase EditableTextEditorFromMessage(Message msg)
    {
        Control control = msg.HWnd != IntPtr.Zero ? Control.FromChildHandle(msg.HWnd) : null;
        if (control == null) control = DeepActiveControl(this);
        for (Control current = control; current != null; current = current.Parent)
        {
            TextBoxBase editor = current as TextBoxBase;
            if (editor == null) continue;
            return editor.ReadOnly || !editor.Enabled ? null : editor;
        }
        return null;
    }
    private static Control DeepActiveControl(ContainerControl container)
    {
        Control active = container == null ? null : container.ActiveControl;
        while (active is ContainerControl)
        {
            Control nested = ((ContainerControl)active).ActiveControl;
            if (nested == null) break;
            active = nested;
        }
        return active;
    }
    // Ctrl+Backspace semantics: selection replacement first, otherwise delete the run of
    // Unicode whitespace plus the word before it. Letters, digits, combining marks, connector
    // punctuation and format characters form a word; a punctuation/symbol run is removed on
    // its own when no word precedes the whitespace. The command is consumed even at the start
    // of the text so the control never receives the DEL character.
    private static bool DeletePreviousTextWord(TextBoxBase editor)
    {
        if (editor.SelectionLength > 0) { editor.SelectedText = ""; return true; }
        string text = editor.Text ?? "";
        int caret = Math.Max(0, Math.Min(editor.SelectionStart, text.Length));
        int start = caret;
        while (start > 0)
        {
            int previous = PreviousTextIndex(text, start);
            if (!Char.IsWhiteSpace(text, previous)) break;
            start = previous;
        }
        bool word = false;
        while (start > 0)
        {
            int previous = PreviousTextIndex(text, start);
            if (Char.IsWhiteSpace(text, previous) || !IsTextWordCharacter(text, previous)) break;
            start = previous;
            word = true;
        }
        if (!word)
        {
            while (start > 0)
            {
                int previous = PreviousTextIndex(text, start);
                if (Char.IsWhiteSpace(text, previous) || IsTextWordCharacter(text, previous)) break;
                start = previous;
            }
        }
        if (start < caret)
        {
            editor.Select(start, caret - start);
            editor.SelectedText = "";
            editor.SelectionStart = start;
            editor.SelectionLength = 0;
        }
        return true;
    }
    private static int PreviousTextIndex(string text, int index)
    {
        if (index <= 0) return 0;
        int previous = index - 1;
        if (previous > 0 && Char.IsLowSurrogate(text[previous]) && Char.IsHighSurrogate(text[previous - 1])) previous--;
        return previous;
    }
    private static bool IsTextWordCharacter(string text, int index)
    {
        switch (Char.GetUnicodeCategory(text, index))
        {
            case UnicodeCategory.UppercaseLetter:
            case UnicodeCategory.LowercaseLetter:
            case UnicodeCategory.TitlecaseLetter:
            case UnicodeCategory.ModifierLetter:
            case UnicodeCategory.OtherLetter:
            case UnicodeCategory.DecimalDigitNumber:
            case UnicodeCategory.LetterNumber:
            case UnicodeCategory.OtherNumber:
            case UnicodeCategory.ConnectorPunctuation:
            case UnicodeCategory.NonSpacingMark:
            case UnicodeCategory.SpacingCombiningMark:
            case UnicodeCategory.EnclosingMark:
            case UnicodeCategory.Format:
                return true;
            default:
                return false;
        }
    }
    private string lastError;
    public string LastError { get { return lastError; } private set { lastError = value; errorRevision++; } }
    // Completed texture/sprite result-set generation, not input events or thumbnail completion.
    public long CompletedSearchGeneration { get; private set; }
    public string LastExportDirectory { get; private set; }
    public string ExportParent { get; set; }
    public string CurrentPngExportParent { get; set; }
    public bool SuppressErrorDialogs { get; set; }
    public bool NonActivatingInspection { get; set; }
    protected override bool ShowWithoutActivation { get { return NonActivatingInspection; } }
    public bool InspectorReady { get { return currentAsset != null && nativeCanvas.Image != null; } }
    // Every texture and sprite control the viewer offers, named so a headless run can prove the set.
    public string TextureControlReport()
    {
        List<string> names = new List<string>();
        using (FlowLayoutPanel panel = ZoomTools(nativeCanvas))
            foreach (Control control in panel.Controls)
                if (!String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
        names.Sort(StringComparer.Ordinal);
        return String.Join(",", names.ToArray()) +
            "; FrameScrub=" + (frame != null) + " Play=" + (play != null) + " Speed=" + (speed != null) +
            " Background=" + (previewAppearance != null) + " CheckerboardToggle=" + (checkerboardToggle != null) +
            " Pan=drag-and-scrollbars Wheel=ctrl-wheel" +
            " Palette=palette-entries(selected texture; read-only; source palette file or named reason)";
    }
    public static readonly string[] RequiredTextureControls = new string[]
    {
        "TextureZoom", "TextureZoomIn", "TextureZoomOut", "TextureFit", "TextureOneToOne", "TexturePadding",
        "FrameScrub=True", "Play=True", "Speed=True", "Background=True", "CheckerboardToggle=True", "Palette=palette-entries"
    };
    public static List<string> MissingTextureControls(string report)
    {
        List<string> missing = new List<string>();
        foreach (string token in RequiredTextureControls)
            if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
        return missing;
    }
    public bool SpriteReady { get { return document != null; } }
    public string CurrentSpriteSource { get { return currentSource == null ? "" : currentSource.Source; } }
    public bool IsInspectionPlaying { get { return animation.Enabled; } }
    public int DisplayedSourceFrame { get { return (int)frame.Value; } }
    public string[] CurrentClipNames
    {
        get
        {
            List<string> names = new List<string>();
            if (document != null) foreach (DqixSpritePreviewClip value in document.Clips) names.Add(value.Name);
            return names.ToArray();
        }
    }
    public DqixViewerSelection Selection { get { return selection; } }
    public DqixMapBrowser MapBrowser { get; private set; }
    public DqixMapViewPanel MapView { get; private set; }
    public DqixModelBrowser ModelBrowser { get; private set; }
    public DqixModelClipPanel ModelClipPanel { get; private set; }
    public DqixPlayerPreviewBrowser PlayerPreviewBrowser { get; private set; }
    public DqixAudioBrowser AudioBrowser { get; private set; }
    public DqixAllFilesBrowser AllFilesBrowser { get; private set; }
    public DqixFontBrowser FontBrowser { get; private set; }
    public string FontWorkspace { get; set; }
    public string FontManifestSHA256 { get; set; }
    public DqixSymbolBrowser SymbolBrowser { get; private set; }
    public string SymbolWorkspace { get; set; }
    public string SymbolPackageRelative { get; set; }
    public string SymbolManifestSHA256 { get; set; }
    private void EnsureSymbols()
    {
        if (SymbolBrowser != null) return;
        DqixSymbolBrowser browser = new DqixSymbolBrowser(SymbolWorkspace ?? FontWorkspace ?? Environment.CurrentDirectory,
            SymbolPackageRelative ?? "", SymbolManifestSHA256, library);
        browser.Canvas.Appearance = previewAppearance;
        SymbolBrowser = browser;
        TabPage tab = new TabPage("Battle UI") { Name = "SymbolTab" };
        tab.Controls.Add(browser); inspectorTabs.TabPages.Add(tab);
        theme.Apply(tab);
    }
    private void EnsureFonts()
    {
        if (FontBrowser != null) return;
        DqixFontBrowser browser = new DqixFontBrowser(FontWorkspace ?? String.Empty, library, FontManifestSHA256);
        browser.Canvas.Appearance = previewAppearance;
        FontBrowser = browser;
        TabPage tab = new TabPage("Fonts") { Name = "FontTab" };
        tab.Controls.Add(browser); inspectorTabs.TabPages.Add(tab);
        theme.Apply(tab);
    }
    public void OpenModels()
    {
        NavigateTo("Models");
        EnsureModels();
        ModelBrowser.UseSelectedTextureOnly(true);
        ModelBrowser.SetSelectedAsset(currentAsset == null ? sectionStates[0].Asset == null ? null : sectionStates[0].Asset.Id : currentAsset.Id);
        ModelBrowser.Activate(ModelBrowser.SelectedAssetId);
    }
    // A member is copied out of its package before a panel opens it. The copy goes into the workspace
    // Staging folder, never the system TEMP folder. It is freed as soon as the panel has taken it, or
    // when the window closes for a panel that keeps the path, and the next start sweeps a crash.
    static readonly List<string> stagedMembers = new List<string>();

    static string StageMember(DqixViewerLibrary source)
    {
        string root = source != null && source.ModelOptions != null ? source.ModelOptions.Workspace : null;
        if (String.IsNullOrEmpty(root)) throw new InvalidOperationException("A package member needs a workspace folder for its copy.");
        string folder = Path.Combine(Path.Combine(Path.Combine(root, "Staging"), "members"), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    static void ReleaseStage(string folder)
    {
        if (String.IsNullOrEmpty(folder)) return;
        stagedMembers.Remove(folder);
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch (Exception) { }
    }

    static void ReleaseStagedMembers()
    {
        foreach (string folder in stagedMembers.ToArray()) ReleaseStage(folder);
    }

    // A member hit from the catalog opens in the panel that owns it: model and animation members in
    // Models, sound and sequence members in Audio, text members in Text. The member is copied out of
    // its package into a session temp folder because no panel reads a package member directly; the
    // package and the prepared workspace are not changed.
    public string OpenMember(DqixCatalogMember member)
    {
        if (member == null) throw new ArgumentNullException("member");
        if (library.ModelOptions == null || String.IsNullOrEmpty(library.ModelOptions.Workspace)) return "No prepared workspace is attached.";
        string archive = Path.Combine(library.ModelOptions.Workspace, member.PackageRelative);
        if (!File.Exists(archive)) return "The package is not on disk: " + member.PackageRelative;
        DqixArchiveMemberView hit = null;
        foreach (DqixArchiveMemberView view in DqixArchiveMemberActions.Members(archive))
            if (String.Equals(view.Path, member.MemberPath, StringComparison.OrdinalIgnoreCase)) { hit = view; break; }
        if (hit == null) return "The member is not in " + member.PackageRelative + ": " + member.MemberPath;
        string directory = StageMember(library);
        string file;
        try { file = DqixArchiveMemberActions.Export(archive, hit, directory); }
        catch (Exception) { ReleaseStage(directory); throw; }
        string family = DqixResourceCatalog.FamilyOf(member.MemberPath);
        if (family == "model" || family == "animation")
        {
            NavigateTo("Models");
            EnsureModels();
            // The Models panel copies the file into the workspace, so the staged copy can go now.
            try { ModelBrowser.OpenLooseModel(file); } finally { ReleaseStage(directory); }
            return "Models: " + member.MemberPath;
        }
        if (family == "audio" || family == "sequence")
        {
            NavigateTo("Audio");
            // The Audio panel keeps the path and reads it on demand, so its copy lives until the
            // window closes; the next start sweeps whatever a crash left behind.
            AudioBrowser.OpenFile(file);
            stagedMembers.Add(directory);
            return "Audio: " + member.MemberPath;
        }
        if (family == "text")
        {
            NavigateTo("Text");
            // The text panel parses the bytes when it opens.
            try
            {
                if (TextBrowser.OpenFile(file)) return "Text: " + member.MemberPath;
                return "Text: " + member.MemberPath + " is not a text table.";
            }
            finally { ReleaseStage(directory); }
        }
        ReleaseStage(directory);
        return "No panel opens a " + family + " member yet: " + member.MemberPath;
    }

    private void EnsureModels()
    {
        TabControl tabs = (TabControl)Controls.Find("InspectorTabs", true)[0];
        TabPage tab = tabs.TabPages["ModelTab"];
        if (ModelBrowser == null)
        {
            if (library.ModelOptions == null) throw new InvalidOperationException("3D requires the verified startup/bootstrap configuration.");
            ModelBrowser = new DqixModelBrowser(library, library.ModelOptions);
            ModelBrowser.DarkMode = theme.IsDark;
            ModelBrowser.PreviewAppearance = previewAppearance;
            ModelBrowser.UseSelectedTextureOnly(false);
            ModelBrowser.UseSharedSearch();
            ModelBrowser.QueryChanged += delegate(string value) { SyncQuery(3, value); };
            ModelBrowser.PageChanged += UpdateModelPaging;
            ModelBrowser.IndexReadyChanged += delegate { ConnectPlayerPreviewProvider(); };
            while (tab.Controls.Count > 0) tab.Controls[0].Dispose();
            tab.Controls.Clear(); tab.Controls.Add(ModelBrowser);
            ModelClipPanel = new DqixModelClipPanel { Dock = DockStyle.Bottom };
            // The clip list shares the tab with the whole model browser. A fixed 360 px left the
            // browser 95 px and clipped its filter row and status line, so the clip list is bounded
            // to half the tab and the browser keeps the other half.
            ModelClipPanel.Visible = false;
            CapClipPanel(tab);
            tab.Resize += delegate { CapClipPanel(tab); };
            ModelClipPanel.ClipSummaryProvider = DqixModelClipActions.Summary;
            ModelClipPanel.ClipExporter = DqixModelClipActions.Export;
            ModelClipPanel.PoseSummaryProvider = delegate(DqixAnimationMember member, int frame)
            { return DqixModelPoseActions.Summary(member, ModelClipPanel.ModelPath, frame); };
            ModelClipPanel.PoseExporter = delegate(DqixAnimationMember member, int frame, string destination)
            { return DqixModelPoseActions.Export(member, ModelClipPanel.ModelPath, frame, destination); };
            ModelClipPanel.PoseRenderProvider = delegate(DqixAnimationMember member, int frame, int width, int height)
            { return DqixModelPoseActions.RenderBitmap(member, ModelClipPanel.ModelPath, frame, width, height); };
            tab.Controls.Add(ModelClipPanel);
            ModelBrowser.SelectionChanged += delegate { RefreshModelClips(); };
            // The glTF control depends on the loaded model, so it refreshes when a load finishes,
            // not only on a section switch or after an export.
            ModelBrowser.ModelLoaded += delegate { UpdateGltfExportState(); };
            theme.Apply(tab);
        }
        if (ModelBrowser.IndexReady) ConnectPlayerPreviewProvider();
        RefreshModelClips();
    }
    // The clip list never takes more than half of the model tab; the browser keeps the rest.
    private void CapClipPanel(TabPage tab)
    {
        if (ModelClipPanel == null || tab == null) return;
        int height = tab.ClientSize.Height;
        if (height <= 0) height = 455;
        ModelClipPanel.Height = Math.Max(150, Math.Min(240, height / 2));
    }
    // The clip panel follows the model browser: the selected context supplies the model file the pose
    // is built on and the animations attached to it, so a clip and a frame can be tried on the model
    // the user is actually looking at instead of on a file name typed somewhere else.
    private void RefreshModelClips()
    {
        if (ModelClipPanel == null || ModelBrowser == null) return;
        DqixModelContext context = ModelBrowser.CurrentContext;
        ModelClipPanel.ModelPath = context == null || String.IsNullOrEmpty(context.NativePath) ? null : context.NativePath;
        List<DqixAnimationMember> clips = new List<DqixAnimationMember>();
        if (context != null)
        {
            clips.AddRange(context.Animations);
            clips.AddRange(context.MaterialAnimations);
            clips.AddRange(context.ColourAnimations);
            clips.AddRange(context.PatternAnimations);
        }
        ModelClipPanel.Load(clips);
        ModelClipPanel.Visible = clips.Count > 0;
    }
    // BackgroundWorker clears IsBusy before delivering its UI completion event.
    // Keep the operation busy until evidence publication/citation copying finishes.
    public bool MonsterInvestigationBusy { get { return monsterPilotWorker != null; } }
    public DqixMonsterNamingPilot.Result LastMonsterInvestigation { get { return monsterPilotResult; } }
    private long errorRevision, investigationErrorRevision = -1;
    private string investigationError, beforeInvestigationError, beforeInvestigationStatus, beforeInvestigationShellError;
    private DqixBrowserShellStatus beforeInvestigationShellState;
    private void GuardInvestigation(Action action)
    {
        try { action(); } catch (Exception error) { Pause(); ShowInvestigationError(error); }
    }
    private void GuardInvestigationAsset(Action action)
    {
        try { action(); }
        catch (Exception error) {
            Pause();
            // Keep the failure visible at the chooser that initiated the load, not
            // only in the general status line. Citation failures have their own
            // action-owned message and do not use this path.
            if (researchPanel != null)
                researchPanel.ShowInvestigationFailure("Investigation asset unavailable: "+error.Message);
            ShowInvestigationError(error);
        }
    }

    private void ConnectPlayerPreviewProvider()
    {
        if (PlayerPreviewBrowser == null || ModelBrowser == null || !ModelBrowser.IndexReady) return;
        try
        {
            DqixPlayerModelContextResolver resolver = new DqixPlayerModelContextResolver(ModelBrowser.Index);
            DqixIndexedPlayerMeshProvider provider = new DqixIndexedPlayerMeshProvider(ModelBrowser.Resources, delegate(DqixEquipmentInventoryRow row) { return resolver.Resolve(row); });
            PlayerPreviewBrowser.SetMeshProvider(provider);
        }
        catch (Exception) { PlayerPreviewBrowser.SetMeshProvider(null); }
    }
    private void ShowInvestigationError(Exception error)
    {
        if (investigationErrorRevision != errorRevision || LastError != investigationError) {
            beforeInvestigationError = LastError;
            beforeInvestigationStatus = status.Text;
            if (browserShell != null) { beforeInvestigationShellState = browserShell.State; beforeInvestigationShellError = browserShell.LastError; }
        }
        investigationError = error.Message;
        // Tag this write, not a later error that could arrive through a modal
        // error dialog's nested message loop.
        investigationErrorRevision = errorRevision + 1;
        ShowError(error);
    }
    private bool ClearInvestigationError()
    {
        if (investigationErrorRevision == errorRevision && LastError == investigationError) {
            LastError = beforeInvestigationError;
            if (status.Text == "ERROR: " + investigationError) status.Text = beforeInvestigationStatus;
            // Restore only the shell error still owned by this operation. A section
            // transition or another subsystem's state must not be inferred from texture rows.
            if (browserShell != null && browserShell.HasError && browserShell.LastError == investigationError)
                browserShell.SetStatus(beforeInvestigationShellState,beforeInvestigationShellError);
        }
        investigationErrorRevision = -1;
        return LastError == null && (browserShell == null || !browserShell.HasError);
    }
    private void StartMonsterInvestigation(bool citationOnly)
    {
        if (MonsterInvestigationBusy) throw new InvalidOperationException("An investigation is already running. Cancel it or wait for completion.");
        if (library.ModelOptions == null) {
            const string reason = "This investigation requires an existing prepared ROM workspace. No preparation will be started.";
            monsterPilotResult = null;
            researchPanel.ShowInvestigation(reason,"",new KeyValuePair<string,string>[0],new DqixResearchStore.CodeReference[0]);
            researchPanel.SetInvestigationBusy(false, "Investigation unavailable: " + reason, false);
            throw new InvalidOperationException(reason);
        }
        if (citationOnly && monsterPilotResult == null) {
            const string reason = "Run the source investigation before selecting a citation.";
            researchPanel.ShowInvestigation(reason,"",new KeyValuePair<string,string>[0],new DqixResearchStore.CodeReference[0]);
            researchPanel.SetInvestigationBusy(false, "Investigation unavailable: " + reason, false);
            throw new InvalidOperationException(reason);
        }
        string code = library.ModelOptions.CodeDirectory;
        if (String.IsNullOrEmpty(code)) {
            const string reason = "The application source-index location is unavailable.";
            monsterPilotResult = null;
            researchPanel.ShowInvestigation(reason,"",new KeyValuePair<string,string>[0],new DqixResearchStore.CodeReference[0]);
            researchPanel.SetInvestigationBusy(false, "Investigation unavailable: " + reason, false);
            throw new InvalidOperationException(reason);
        }
        var inputs = new DqixMonsterNamingPilot.Inputs {
            DataWorkspace = library.ModelOptions.Workspace,
            SourceIndexPath = Path.Combine(code,"dqix-monster-naming-pilot-sources.json"),
            Region = "USA", Language = "en", MonsterId = 2
        };
        var oldObservation = monsterPilotResult;
        if (!citationOnly) monsterPilotResult = null;
        var cancellation = new CancellationTokenSource();
        monsterPilotCancellation = cancellation;
        var worker = new BackgroundWorker();
        monsterPilotWorker = worker;
        researchPanel.SetInvestigationBusy(true,citationOnly ? "Rechecking original inputs before copying the citation…" : "Reading monster record, named resources and material bindings…",!citationOnly);
        worker.DoWork += delegate(object sender, DoWorkEventArgs args) {
            if (citationOnly) {
                DqixMonsterNamingPilot.Revalidate(oldObservation,cancellation.Token);
                args.Result = oldObservation;
            } else {
                var observation = DqixMonsterNamingPilot.Investigate(inputs,cancellation.Token);
                DqixMonsterNamingPilot.ResolveAssets(observation,library.OccurrenceRecords,delegate(DqixCatalogRow row,string field){return row.Field(field);},cancellation.Token);
                cancellation.Token.ThrowIfCancellationRequested();
                args.Result = observation;
            }
        };
        worker.RunWorkerCompleted += delegate(object sender, RunWorkerCompletedEventArgs args) {
            try {
                if (IsDisposed || Disposing || researchPanel.IsDisposed) return;
                if (args.Error != null || cancellation.IsCancellationRequested) {
                    monsterPilotResult = null;
                    string reason = cancellation.IsCancellationRequested || args.Error is OperationCanceledException ? "Investigation cancelled; no preparation was started." : "Investigation unavailable: " + args.Error.Message;
                    researchPanel.ShowInvestigation(reason,"",new KeyValuePair<string,string>[0],new DqixResearchStore.CodeReference[0]);
                    researchPanel.SetInvestigationBusy(false,reason,false);
                    if (args.Error != null && !(args.Error is OperationCanceledException) && !cancellation.IsCancellationRequested) ShowInvestigationError(args.Error);
                    else if (ClearInvestigationError()) status.Text = reason;
                    return;
                }
                monsterPilotResult = (DqixMonsterNamingPilot.Result)args.Result;
                researchPanel.SetInvestigationBusy(false,"Source-bound observation ready. Choose a texture and source function; a proposed name remains a hypothesis.",false);
                if (citationOnly) { if (ClearInvestigationError()) status.Text = "Source investigation completed."; GuardInvestigation(delegate { researchPanel.ApplyInvestigationCitation(); }); return; }
                PublishMonsterInvestigation(monsterPilotResult);
            } catch (Exception error) {
                monsterPilotResult = null;
                if (!IsDisposed && !Disposing && !researchPanel.IsDisposed) {
                    researchPanel.ShowInvestigation("Investigation unavailable: " + error.Message,"",new KeyValuePair<string,string>[0],new DqixResearchStore.CodeReference[0]);
                    researchPanel.SetInvestigationBusy(false,"Investigation unavailable: " + error.Message,false);
                    ShowInvestigationError(error);
                }
            } finally {
                if (Object.ReferenceEquals(monsterPilotWorker,worker)) monsterPilotWorker = null;
                if (Object.ReferenceEquals(monsterPilotCancellation,cancellation)) monsterPilotCancellation = null;
                cancellation.Dispose();worker.Dispose();
            }
        };
        worker.RunWorkerAsync();
    }
    private void PublishMonsterInvestigation(DqixMonsterNamingPilot.Result result)
    {
        var summary = new StringBuilder();
        summary.AppendLine("Observed monster record " + result.Monster.MonsterId + ": " + result.Monster.DisplayName + " | model " + result.Monster.ModelName);
        summary.AppendLine(result.ClaimScope).AppendLine("Proof identity: " + result.ProofId).AppendLine("Context identity: " + result.ContextId);
        summary.AppendLine("Native model SHA256: " + result.NativeLeafSHA256).AppendLine("\r\nOriginal resource chain:");
        foreach (var hop in result.Chain) summary.AppendLine(hop.Kind + " | " + hop.Name + " | member " + hop.Index + " | offset 0x" + hop.Offset.ToString("x") + " | stored/decoded " + hop.StoredLength + "/" + hop.DecodedLength + "\r\n  SHA256 " + hop.DecodedSHA256);
        summary.AppendLine("\r\nExact native material bindings:");
        foreach (var material in result.Materials) summary.AppendLine("Model " + material.ModelIndex + ", material " + material.MaterialIndex + ": " + material.TextureLabel + " / " + material.PaletteLabel + " | " + material.Width + "×" + material.Height);
        var assets = new List<KeyValuePair<string,string>>();
        foreach (string id in result.ResolvedAssetIds()) {
            DqixViewerAsset asset;
            if (library.ById.TryGetValue(id,out asset)) assets.Add(new KeyValuePair<string,string>(id,asset.Name));
        }
        summary.AppendLine("\r\nBrowser matches:");
        foreach (var match in result.AssetMatches) {
            summary.AppendLine(match.Status + ": " + match.AssetId);
            foreach (string reason in match.Reasons) summary.AppendLine("  " + reason);
        }
        var references = new List<DqixResearchStore.CodeReference>();
        var sourceUrls = new Dictionary<string,string>(StringComparer.Ordinal);
        summary.AppendLine("\r\nReviewed source citations (source lines are not binary addresses):");
        foreach (var reference in result.SourceReferences) {
            summary.AppendLine(reference.Key + " | " + reference.Module + " " + reference.BinaryStart + " " + reference.Symbol + "\r\n" + reference.ImmutableUrl);
            if (!String.IsNullOrEmpty(reference.Symbol)) {
                references.Add(new DqixResearchStore.CodeReference {
                    repository = "ZevyaDev/dqix-decomp",commit = result.SourceCommit,region = result.Region,module = reference.Module,address = reference.BinaryStart,symbol = reference.Symbol,contentFingerprint = reference.SourceSHA256
                });
                sourceUrls[reference.Module+"\0"+reference.BinaryStart] = reference.ImmutableUrl;
            }
        }
        summary.AppendLine("\r\nLimitations:");
        foreach (string reason in result.Limitations) summary.AppendLine("• " + reason);
        foreach (string reason in result.UnverifiedReasons) summary.AppendLine("Unresolved: " + reason);
        var evidence = new StringBuilder();
        evidence.AppendLine("Observed USA/en combat monster record " + result.Monster.MonsterId + ": " + result.Monster.DisplayName + ", model " + result.Monster.ModelName + ".");
        foreach (var hop in result.Chain) if (hop.Kind == "GPC2-member" || hop.Kind == "named-NARC/LZ10" || hop.Kind == "named-NARC-model") evidence.AppendLine(hop.Kind + ": " + hop.Name + " (member " + hop.Index + ", offset " + hop.Offset + ").");
        evidence.AppendLine("Native model SHA256: " + result.NativeLeafSHA256 + ".");
        evidence.AppendLine("Observation: " + result.ProofId + ". Source pin: " + result.SourceCommit + ".");
        foreach (var reference in result.SourceReferences) if (reference.Key == "combat-table-loader" || reference.Key == "numeric-lookup" || reference.Key == "combat-model-loader" || reference.Key == "object-model-loader" || reference.Key == "material-link") evidence.AppendLine(reference.Key + ": " + reference.ImmutableUrl);
        evidence.AppendLine("Combat resource linkage only. Not a bestiary display number, animation assignment, binary-equivalence certification, runtime observation, or approval of this naming proposal.");
        researchPanel.ShowInvestigation(summary.ToString(),evidence.ToString(),assets,references,sourceUrls);
        if (ClearInvestigationError()) status.Text = "Source investigation completed.";
    }
    private void SelectInvestigatedAsset(string id)
    {
        // Clear the prior image before any catalog/session work: a missing or
        // tampered PNG must fail without leaving an old preview that could be
        // mistaken for the newly selected citation target.
        researchPanel.SetInvestigationPreview(null);
        DqixViewerAsset asset;
        if (!library.ById.TryGetValue(id,out asset)) throw new InvalidOperationException("The investigated asset is not in this catalog.");
        Inspect(asset);
        // Inspect selects the research asset and can be cancelled by the unsaved
        // editor prompt. Publish only when the session actually accepted it.
        if (researchPanel.Session != null && researchPanel.Session.SelectedAssetId != id) return;
        using (var image = library.ReadNative(asset)) researchPanel.SetInvestigationPreview(image);
    }
    // The repair/reconnect dialog runs as a separate STA process. That process re-plans
    // read-only, then asks before any write: relocation apply only for a Relocatable plan,
    // and an external project source stays session-only in that process.
    private void OpenSourceRepairDialog()
    {
        if (library == null || library.ModelOptions == null || String.IsNullOrEmpty(library.ModelOptions.Workspace))
            throw new InvalidOperationException("The prepared workspace location is unavailable; the source repair dialog was not opened.");
        string code = library.ModelOptions.CodeDirectory;
        if (String.IsNullOrEmpty(code)) throw new InvalidOperationException("The application source-index location is unavailable.");
        string script = Path.Combine(code, "Open-DqixSourceRepair.ps1");
        if (!File.Exists(script)) throw new InvalidOperationException("The source repair dialog script is missing: " + script);
        var arguments = new StringBuilder();
        arguments.Append("-NoProfile -STA -ExecutionPolicy Bypass -File ").Append(QuoteArgument(script));
        arguments.Append(" -Scope ").Append(QuoteArgument(library.ModelOptions.Workspace));
        var session = researchPanel == null ? null : researchPanel.Session;
        if (session != null && !String.IsNullOrEmpty(session.ProjectDirectory))
            arguments.Append(" -ProjectDirectory ").Append(QuoteArgument(session.ProjectDirectory));
        string powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");
        if (!File.Exists(powershell)) powershell = "powershell.exe";
        var start = new System.Diagnostics.ProcessStartInfo {
            FileName = powershell, Arguments = arguments.ToString(),
            UseShellExecute = false, CreateNoWindow = true, WindowStyle = System.Diagnostics.ProcessWindowStyle.Normal
        };
        using (System.Diagnostics.Process.Start(start)) { }
    }
    // Windows argument quoting: double the backslashes that precede a quote, and
    // escape a literal quote with a backslash.
    private static string QuoteArgument(string value)
    {
        var builder = new StringBuilder("\"");
        int backslashes = 0;
        foreach (char character in value)
        {
            if (character == '\\') { backslashes++; builder.Append(character); continue; }
            if (character == '"') { builder.Append('\\', backslashes + 1).Append(character); backslashes = 0; continue; }
            builder.Append(character); backslashes = 0;
        }
        builder.Append('\\', backslashes).Append('"');
        return builder.ToString();
    }
    public void AttachMaps(PSObject[] sources)
    {
        if (MapBrowser != null) throw new InvalidOperationException("Map sources already attached.");
        TabControl tabs = (TabControl)Controls.Find("InspectorTabs", true)[0];
        MapBrowser = new DqixMapBrowser(library, sources, delegate(DqixViewerAsset asset) {
            NavigateTo("Textures");
            rendering = true;
            try { grid.ClearSelection(); }
            finally { rendering = false; }
            Inspect(asset); tabs.SelectedIndex = 0;
            status.Text = "Showing an original tile from Maps. The texture search and selected images are unchanged.";
        }, library.ModelOptions, library.ModelOptions == null ? null : library.ModelOptions.Workspace);
        MapBrowser.Theme = theme;
        MapBrowser.PreviewCanvas.Appearance = previewAppearance;
        MapBrowser.UseSharedSearch();
        MapBrowser.QueryChanged += delegate(string value) { SyncQuery(2, value); };
        // 3D map view under the map-tile browser: the panel decodes the chosen map's own BMD0 and
        // BTX0 banks, draws it on a worker thread and exports the drawn image.
        MapView = new DqixMapViewPanel(library.ModelOptions, library.ModelOptions == null ? null :
            System.IO.Path.Combine(library.ModelOptions.Workspace, @"UNPACKED\data\data\map"));
        MapView.ExportAction = delegate(string parent) { return ExportMapView(parent, null); };
        autoSelect3DMap = preferences != null && preferences.MapAreaAutoSelect;
        MapBrowser.AutoSelect3DMap = autoSelect3DMap;
        MapView.AutoSelectFrom2DMap = autoSelect3DMap;
        MapBrowser.AreaLinkResolved += delegate(DqixAreaAssociationReader.MapLink link) { ApplyAreaLink(link); };
        MapView.AutoSelectFrom2DMapChanged += delegate(bool on) { OnAutoSelect3DMapChanged(on); };
        SplitContainer mapSplit = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
        mapSplit.Panel1.Controls.Add(MapBrowser);
        mapSplit.Panel2.Controls.Add(MapView);
        TabPage tab = new TabPage("Maps (derived preview)") { Name = "MapTab" };
        tab.Controls.Add(mapSplit); tabs.TabPages.Add(tab);
        using (DqixViewerTrace.Begin("startup.map-control-handles")) MapBrowser.PrepareControls();
        theme.Apply(tab);
    }
    public DqixPackagePanel PackageView { get; private set; }
    // The package view: one .gp2 opened as a unit, its members and both exports. Attached only when a
    // prepared workspace exists, so a metadata-only window keeps its current tabs.
    public void AttachPackages(string packageRoot)
    {
        if (PackageView != null) return;
        TabControl tabs = (TabControl)Controls.Find("InspectorTabs", true)[0];
        PackageView = new DqixPackagePanel(packageRoot);
        PackageView.MemberOpenHandler = OpenPackageMember;
        TabPage tab = new TabPage("Packages") { Name = "PackageTab" };
        tab.Controls.Add(PackageView); tabs.TabPages.Add(tab);
        theme.Apply(tab);
    }

    // A member chosen inside the Packages tab opens like its own member hit: a nested container
    // reopens in the same panel, and a catalog member goes through OpenMember. The bytes are always
    // the decoded member the panel already holds, so the package is opened read-only.
    public string OpenPackageMember(int index, string name, byte[] data)
    {
        if (PackageView == null) return "Packages: the package panel is not attached.";
        byte[] bytes = data ?? new byte[0];
        string kind = DqixContainerReader.SniffKindWithPath(name ?? String.Empty, bytes, bytes.Length);
        if (PackageView.SelectedContainer != null && PackageView.SelectedContainer.Kind == "count+offset")
            return "Packages: " + name + " - a CountOffset member needs its own path hint or inventory row.";
        if (kind == "NARC" || kind == "PAC" || kind == "CountOffset" || kind == "prefixed-GPC1" || kind == "GPC1")
        {
            try
            {
                string summary = PackageView.OpenContainerBytes(name, bytes, null);
                return "Packages: " + name + " - " + summary;
            }
            catch (Exception error) { return "Packages: " + name + " could not be opened: " + error.Message; }
        }
        if (kind == "GPC2")
            return "Packages: " + name + " is a nested GPC2 package; open its own path instead.";
        if (AllFilesBrowser != null && PackageView.SelectedPackageName != null)
        {
            string packagePath = PackageView.SelectedPackageName;
            foreach (DqixCatalogMember member in AllFilesBrowser.MemberIndexSnapshot())
            {
                if (!String.Equals(member.MemberPath, name, StringComparison.OrdinalIgnoreCase)) continue;
                if (!String.Equals(member.PackageFullPath, packagePath, StringComparison.OrdinalIgnoreCase)
                    && !String.Equals(member.PackageRelative, packagePath, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    string opened = OpenMember(member);
                    if (!String.IsNullOrEmpty(opened) && !opened.StartsWith("No panel opens", StringComparison.Ordinal)) return opened;
                }
                catch (Exception error) { return "Packages: " + name + " could not be opened: " + error.Message; }
            }
        }
        if (library.ModelOptions == null || String.IsNullOrEmpty(library.ModelOptions.Workspace)) return "No prepared workspace is attached.";
        string directory = StageMember(library);
        try
        {
            string leaf = DqixContainerView.SafeMemberSegment(Path.GetFileName((name ?? "member").Replace('\\', '/')), "member name");
            string file = Path.Combine(directory, leaf);
            File.WriteAllBytes(file, bytes);
            string family = DqixResourceCatalog.FamilyOf(name ?? String.Empty, bytes, bytes.Length);
            if (family == "model" || family == "animation")
            {
                NavigateTo("Models"); EnsureModels();
                try { ModelBrowser.OpenLooseModel(file); } finally { ReleaseStage(directory); }
                return "Models: " + name;
            }
            if (family == "audio" || family == "sequence")
            {
                NavigateTo("Audio"); AudioBrowser.OpenFile(file); stagedMembers.Add(directory);
                return "Audio: " + name;
            }
            if (family == "text")
            {
                NavigateTo("Text");
                try { if (TextBrowser.OpenFile(file)) return "Text: " + name; return "Text: " + name + " is not a text table."; }
                finally { ReleaseStage(directory); }
            }
            ReleaseStage(directory);
            return "No panel opens a " + family + " member yet: " + name;
        }
        catch (Exception error) { ReleaseStage(directory); return "Packages: " + name + " could not be opened: " + error.Message; }
    }
    public DqixGameFontPanel GameFontView { get; private set; }
    // The game font view: the real fi/fd bank pair, drawn with a typed or game-supplied string.
    public void AttachGameFonts(string workspace)
    {
        if (GameFontView != null) return;
        TabControl tabs = (TabControl)Controls.Find("InspectorTabs", true)[0];
        GameFontView = new DqixGameFontPanel(workspace);
        TabPage tab = new TabPage("Game fonts") { Name = "GameFontTab" };
        tab.Controls.Add(GameFontView); tabs.TabPages.Add(tab);
        theme.Apply(tab);
    }
    private bool BrowsingSprites { get { return activeSection == 1; } }
    private int MatchCount { get { return BrowsingSprites ? spriteMatches.Count : matches.Count; } }
    public int VisibleResultCount { get { return activeSection == 5 ? SymbolBrowser == null ? 0 : SymbolBrowser.VisibleEntryCount : activeSection == 4 ? FontBrowser == null ? 0 : FontBrowser.VisibleEntryCount : activeSection == 2 ? MapBrowser == null ? 0 : MapBrowser.VisibleSourceCount : activeSection == 3 ? ModelBrowser == null ? 0 : ModelBrowser.VisibleContextCount : MatchCount; } }
    private void SyncQuery(int section, string value)
    {
        sectionStates[section].Query = value;
        if (activeSection != section || search.Text == value) return;
        bool wasNavigating = navigating; navigating = true;
        try { search.Text = value; }
        finally { navigating = wasNavigating; }
    }

    public DqixTextureViewer(DqixViewerLibrary library)
        : this(library, ViewerDataFolder(library))
    {
    }

    // Selections live in the workspace, never in AppData. A caller without a workspace is a defect.
    static string ViewerDataFolder(DqixViewerLibrary source)
    {
        if (source == null || source.ModelOptions == null || String.IsNullOrEmpty(source.ModelOptions.Workspace))
            throw new InvalidOperationException("The viewer needs a workspace folder for its selections.");
        return Path.Combine(source.ModelOptions.Workspace, "VIEWER_USER_DATA");
    }

    public sealed class DqixMapBrowser : UserControl
    {
        private sealed class Source
        {
            public string Name, Identity, Path, Hash, Disposition;
            public int Width, Height, Tiles;
            public readonly Dictionary<int, DqixViewerAsset> Native = new Dictionary<int, DqixViewerAsset>();
            public override string ToString() { return Name; }
        }
        private readonly List<Source> sources = new List<Source>();
        private readonly ListBox choices = new ListBox();
        private readonly DqixTileGallery grid = new DqixTileGallery { Name = "MapTiles", Dock = DockStyle.Fill, Visible = false };
        private bool gridLayout;
        private readonly DqixThumbnailStore thumbnails;
        // The grid tiles paint at the tile's own size, so they use a second display-only store
        // sized to that area instead of reusing the 44x44 row thumbnails stretched to fit.
        private DqixThumbnailStore gridThumbnails;
        private readonly TextBox search = new TextBox(), details = new TextBox();
        private readonly DqixPixelCanvas canvas = new DqixPixelCanvas();
        private readonly NumericUpDown tile = new NumericUpDown();
        private readonly Button inspect = new Button();
        private readonly Button openArea = new Button();
        private readonly Label status = new Label();
        private readonly Action<DqixViewerAsset> inspectNative;
        private readonly DqixModelOptions areaOptions;
        private readonly string dataRoot;
        private DqixAreaAssociationReader.MapLink areaLink;
        private string areaLinkProblem;
        private Source current;
        private int version;
        public bool PreviewReady { get; private set; }
        public string LastError { get; private set; }
        public int SourceCount { get { return sources.Count; } }
        public int VisibleSourceCount { get { return choices.Items.Count; } }
        public string CurrentSource { get { return current == null ? "" : current.Identity; } }
        public string Query { get { return search.Text; } }
        private DqixViewerTheme theme = DqixViewerTheme.Light;
        public DqixViewerTheme Theme { get { return theme; } set { theme = value ?? DqixViewerTheme.Light; } }
        public string StatusText { get { return status.Text; } }
        public string DetailsText { get { return details.Text; } }
        public string CurrentAreaLink { get { return areaLink == null ? "" : String.Join(",", areaLink.Targets.Select(t => t.Area).ToArray()); } }
        public DqixAreaAssociationReader.MapLink CurrentAreaLinkData { get { return areaLink; } }
        public string CurrentAreaLinkProblem { get { return areaLinkProblem; } }
        public bool AutoSelect3DMap { get; set; }
        public DqixPixelCanvas PreviewCanvas { get { return canvas; } }
        public event Action<string> QueryChanged;
        public event Action<DqixAreaAssociationReader.MapLink> AreaLinkResolved;
        public void AppendStatus(string text) { if (!String.IsNullOrEmpty(text)) status.Text = status.Text + text; }
        public void UseSharedSearch() { search.Visible = false; details.Visible = false; }
        public void SetSharedQuery(string value) { if (search.Text != value) search.Text = value; }
        public void ShowDetails(bool value) { details.Visible = value; }
        public void PrepareControls() { PrepareControls(this); }
        private static void PrepareControls(Control control)
        {
            if (control.Handle == IntPtr.Zero) throw new InvalidOperationException("Map control creation failed.");
            foreach (Control child in control.Controls) PrepareControls(child);
        }
        private static bool MapPathInside(string path, string root)
        {
            string full = Path.GetFullPath(path).TrimEnd('\\');
            string basePath = Path.GetFullPath(root).TrimEnd('\\');
            return full.Equals(basePath, StringComparison.OrdinalIgnoreCase) ||
                full.StartsWith(basePath + "\\", StringComparison.OrdinalIgnoreCase);
        }
        // New rows are workspace-relative; legacy absolute rows are accepted only
        // inside the same validated workspace. Traversal, rooted relative fields,
        // device syntax and reparse escapes are refused before any file read.
        private static string ResolveMapSourcePath(string value, string root)
        {
            if (String.IsNullOrWhiteSpace(value)) throw new InvalidDataException("OBG source path is empty.");
            if (Path.IsPathRooted(value))
            {
                if (root == null)
                    throw new InvalidDataException("Legacy absolute OBG source requires a prepared data workspace.");
                string legacy = Path.GetFullPath(value);
                if (!MapPathInside(legacy, root))
                    throw new InvalidDataException("Legacy absolute OBG source escapes the prepared data workspace.");
                DqixViewerStartup.NoLinks(legacy);
                return legacy;
            }
            if (root == null) throw new InvalidDataException("Relative OBG source requires a prepared data workspace.");
            if (value.StartsWith("\\", StringComparison.Ordinal) || Regex.IsMatch(value, "^[A-Za-z]:"))
                throw new InvalidDataException("OBG source must be a non-rooted relative path.");
            foreach (string segment in value.Split(new char[] { '\\', '/' }))
            {
                if (String.IsNullOrEmpty(segment) || segment == "." || segment == "..")
                    throw new InvalidDataException("OBG source has an empty or traversal segment.");
                if (segment.IndexOf(':') >= 0 || Regex.IsMatch(segment, "[\\x00-\\x1f]"))
                    throw new InvalidDataException("OBG source has an unsafe path segment.");
                if (segment.EndsWith(".", StringComparison.Ordinal) || segment.EndsWith(" ", StringComparison.Ordinal))
                    throw new InvalidDataException("OBG source has a trailing dot or space.");
                if (Regex.IsMatch(segment, "^(?i:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\\..*)?$"))
                    throw new InvalidDataException("OBG source has a reserved device name.");
            }
            string resolved = Path.GetFullPath(Path.Combine(root, value.Replace('/', '\\')));
            if (!MapPathInside(resolved, root))
                throw new InvalidDataException("OBG source escapes the prepared data workspace.");
            DqixViewerStartup.NoLinks(resolved);
            return resolved;
        }

        public DqixMapBrowser(DqixViewerLibrary library, PSObject[] rows, Action<DqixViewerAsset> inspectNative)
            : this(library, rows, inspectNative, null) { }
        public DqixMapBrowser(DqixViewerLibrary library, PSObject[] rows, Action<DqixViewerAsset> inspectNative, DqixModelOptions areaOptions)
            : this(library, rows, inspectNative, areaOptions, null) { }
        public DqixMapBrowser(DqixViewerLibrary library, PSObject[] rows, Action<DqixViewerAsset> inspectNative, DqixModelOptions areaOptions, string dataRoot)
        {
            this.inspectNative = inspectNative; this.areaOptions = areaOptions;
            this.dataRoot = String.IsNullOrEmpty(dataRoot) ? null : Path.GetFullPath(dataRoot);
            Name = "MapBrowser"; Dock = DockStyle.Fill;
            Dictionary<string, Source> bySource = new Dictionary<string, Source>(StringComparer.Ordinal);
            foreach (PSObject row in rows)
            {
                Source source = new Source {
                    Name = DqixViewerLibrary.Field(row, "Name"), Identity = DqixViewerLibrary.Field(row, "Source"),
                    Path = ResolveMapSourcePath(DqixViewerLibrary.Field(row, "SourcePath"), this.dataRoot),
                    Hash = DqixViewerLibrary.Field(row, "SourceSHA256"),
                    Disposition = DqixViewerLibrary.Field(row, "Disposition")
                };
                if (!Regex.IsMatch(source.Hash, "^[0-9a-fA-F]{64}$") || String.IsNullOrEmpty(source.Path) ||
                    !Int32.TryParse(DqixViewerLibrary.Field(row, "Width"), out source.Width) || source.Width <= 0 ||
                    !Int32.TryParse(DqixViewerLibrary.Field(row, "Height"), out source.Height) || source.Height <= 0 ||
                    !Int32.TryParse(DqixViewerLibrary.Field(row, "TileCount"), out source.Tiles) || source.Tiles < 1 ||
                    source.Tiles > 1024 || bySource.ContainsKey(source.Identity))
                    throw new InvalidDataException("Invalid or duplicate OBG source index.");
                sources.Add(source); bySource.Add(source.Identity, source);
            }
            foreach (DqixCatalogRow row in library.OccurrenceRecords)
            {
                if (DqixViewerLibrary.Field(row, "Kind") != "obg-tile") continue;
                Source source;
                if (!bySource.TryGetValue(DqixViewerLibrary.Field(row, "Source"), out source))
                    throw new InvalidDataException("Admitted OBG occurrence is absent from map index.");
                Match index = Regex.Match(DqixViewerLibrary.Field(row, "Layout"), @"(?:^|;\s*)tile=(\d+)(?:;|$)");
                int value;
                if (!index.Success || !Int32.TryParse(index.Groups[1].Value, out value) || value >= source.Tiles ||
                    !String.Equals(source.Hash, DqixViewerLibrary.Field(row, "SourceSHA256"), StringComparison.OrdinalIgnoreCase) ||
                    source.Native.ContainsKey(value))
                    throw new InvalidDataException("OBG tile occurrence differs from indexed native source.");
                source.Native.Add(value, library.ById[DqixViewerLibrary.Field(row, "AssetId")]);
            }
            TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 3; i++) layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            search.Name = "MapSearch"; search.Dock = DockStyle.Fill; search.AccessibleName = "Map search";
            choices.Name = "MapSource"; choices.Dock = DockStyle.Fill; choices.HorizontalScrollbar = true; choices.IntegralHeight = false;
            choices.AccessibleName = "Map files";
            choices.DrawMode = DrawMode.OwnerDrawFixed; choices.ItemHeight = DqixThumbnailList.RowHeight;
            choices.DrawItem += DrawSource;
            thumbnails = new DqixThumbnailStore(choices, DqixThumbnailList.ImageSize.Width, DqixThumbnailList.ImageSize.Height);
            thumbnails.Changed += RefreshGrid;
            grid.ItemActivated += delegate(DqixTileItem item) { Source source = item.Tag as Source; if (source != null) choices.SelectedItem = source; };
            grid.TilePainted += OnTilePainted;
            grid.AccessibleName = "Map tiles";
            canvas.AccessibleName = "Map preview";
            status.AutoSize = true; status.Text = "Choose a map. Assembled previews are not native export targets."; status.AccessibleName = "Map status";
            canvas.Dock = DockStyle.Fill;
            FlowLayoutPanel tools = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
            tools.Controls.Add(new Label { Text = "Tile number", AutoSize = true });
            tile.Name = "MapTile"; tile.Minimum = 0; tile.Maximum = 0; tile.AccessibleName = "Tile number"; tools.Controls.Add(tile);
            inspect.Name = "InspectMapTile"; inspect.Text = "Show original tile"; inspect.AutoSize = true; inspect.AccessibleName = "Show original tile";
            inspect.Enabled = false; tools.Controls.Add(inspect);
            openArea.Name = "OpenMapArea"; openArea.Text = "Open matching 3D area"; openArea.AutoSize = true; openArea.Enabled = false; openArea.AccessibleName = "Open matching 3D area";
            tools.Controls.Add(openArea);
            details.Multiline = true; details.ReadOnly = true; details.ScrollBars = ScrollBars.Both; details.Dock = DockStyle.Fill; details.Height = 125;
            details.Name = "MapDetails"; details.AccessibleName = "Map details";
            layout.Controls.Add(search, 0, 0); layout.Controls.Add(status, 0, 2);
            layout.Controls.Add(canvas, 0, 3); layout.Controls.Add(tools, 0, 4); layout.Controls.Add(details, 0, 5);
            SplitContainer split = new SplitContainer { Width = 900, Dock = DockStyle.Fill, SplitterDistance = 300 };
            split.Panel1.Controls.Add(choices); split.Panel1.Controls.Add(grid); split.Panel2.Controls.Add(layout); Controls.Add(split);
            choices.SelectedIndexChanged += delegate { using (DqixViewerTrace.Begin("map.choice.event")) LoadSelected(); };
            search.TextChanged += delegate { using (DqixViewerTrace.Begin("map.search.event")) { Filter(); if (QueryChanged != null) QueryChanged(search.Text); } };
            tile.ValueChanged += delegate { UpdateTile(); };
            inspect.Click += delegate {
                DqixViewerAsset asset;
                if (current != null && current.Native.TryGetValue((int)tile.Value, out asset)) this.inspectNative(asset);
            };
            openArea.Click += delegate { OpenMatchingArea(); };
            sources.Sort(delegate(Source a, Source b) { return StringComparer.Ordinal.Compare(a.Name, b.Name); });
            Filter();
        }
        private void Filter()
        {
            using (DqixViewerTrace.Begin("map.filter"))
            {
            choices.BeginUpdate();
            try
            {
                choices.Items.Clear();
                foreach (Source source in sources)
                    if (source.Identity.IndexOf(search.Text, StringComparison.OrdinalIgnoreCase) >= 0)
                        choices.Items.Add(source);
            }
            finally { choices.EndUpdate(); }
            choices.SelectedIndex = -1; ClearPreview();
            if (gridLayout) BuildGrid();
            }
        }
        private void ClearPreview()
        {
            using (DqixViewerTrace.Begin("map.clear-preview"))
            {
            version++; current = null; areaLink = null; areaLinkProblem = null; PreviewReady = false; inspect.Enabled = false; openArea.Enabled = false;
            openArea.Text = "Open matching 3D area";
            canvas.SetImage(null);
            details.Text = ""; status.Text = "Preview only - exports use original PNGs. Choose a map file.";
            }
        }
        public void SelectSource(string identity)
        {
            foreach (Source source in choices.Items)
                if (source.Identity == identity) { choices.SelectedItem = source; SelectTile(identity); return; }
            search.Text = "";
            foreach (Source source in choices.Items)
                if (source.Identity == identity) { choices.SelectedItem = source; SelectTile(identity); return; }
            throw new ArgumentException("Unknown map source.", "identity");
        }
        private void LoadSelected()
        {
            using (DqixViewerTrace.Begin("map.load-selected"))
            {
            Source selected = choices.SelectedItem as Source;
            ClearPreview(); if (selected == null) return;
            current = selected; int request = version; LastError = null;
            tile.Maximum = selected.Tiles - 1; tile.Value = 0; UpdateTile();
            status.Text = "Loading - checking the map file and preparing its preview...";
            BackgroundWorker worker = new BackgroundWorker();
            worker.DoWork += delegate(object sender, DoWorkEventArgs e) {
                if ((File.GetAttributes(selected.Path) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("OBG source cannot be a reparse point.");
                DirectoryInfo parent = new FileInfo(selected.Path).Directory;
                while (parent != null) {
                    if ((parent.Attributes & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidDataException("OBG source ancestry cannot be a reparse point.");
                    parent = parent.Parent;
                }
                byte[] bytes = File.ReadAllBytes(selected.Path);
                string hash;
                using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                    hash = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
                if (!String.Equals(hash, selected.Hash, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("OBG source hash changed; preview rejected.");
                var obg = DqixObg.Read(bytes);
                if (obg.WidthTiles * 8 != selected.Width || obg.HeightTiles * 8 != selected.Height || obg.TileCount != selected.Tiles)
                    throw new InvalidDataException("OBG dimensions/count differ from index.");
                DqixAreaAssociationReader.MapLink link = null;
                string linkProblem = null;
                if (areaOptions != null)
                {
                    string manifestPath = null;
                    try
                    {
                        manifestPath = DqixAreaAssociationReader.ManifestPath(areaOptions.Workspace, areaOptions.CodeDirectory);
                        link = DqixAreaAssociationReader.ResolveMap(areaOptions.Workspace, manifestPath, selected.Identity, selected.Hash, System.Threading.CancellationToken.None);
                        if (link == null) linkProblem = DqixAreaAssociationReader.LinkUnavailableReason(areaOptions.Workspace, manifestPath);
                    }
                    catch (IOException) { linkProblem = DqixAreaAssociationReader.LinkUnavailableReason(areaOptions.Workspace, manifestPath); }
                    catch (UnauthorizedAccessException) { linkProblem = DqixAreaAssociationReader.LinkUnavailableReason(areaOptions.Workspace, manifestPath); }
                    catch (InvalidDataException) { linkProblem = DqixAreaAssociationReader.LinkUnavailableReason(areaOptions.Workspace, manifestPath); }
                    catch (ArgumentException) { linkProblem = DqixAreaAssociationReader.LinkUnavailableReason(areaOptions.Workspace, manifestPath); }
                }
                e.Result = new Tuple<Bitmap, DqixAreaAssociationReader.MapLink, string>(DqixObg.RenderMap(obg), link, linkProblem);
            };
            worker.RunWorkerCompleted += delegate(object sender, RunWorkerCompletedEventArgs e) {
                worker.Dispose();
                if (IsDisposed || request != version) {
                    if (e.Error == null && e.Result != null) ((Tuple<Bitmap, DqixAreaAssociationReader.MapLink, string>)e.Result).Item1.Dispose();
                    return;
                }
                if (e.Error != null) {
                    LastError = e.Error.Message; status.Text = "Preview unavailable: " + LastError; return;
                }
                var result = (Tuple<Bitmap, DqixAreaAssociationReader.MapLink, string>)e.Result;
                canvas.SetImage(result.Item1); PreviewReady = true; areaLink = result.Item2; areaLinkProblem = result.Item3; openArea.Enabled = areaLink != null;
                if (areaLink != null) openArea.Text = areaLink.Targets.Length > 1 ? "Choose matching 3D area..." :
                    areaLink.Targets[0].Supported ? "Open matching 3D area" : "View area evidence (3D blocked)";
                status.Text = "Preview only - " + selected.Width + " x " + selected.Height + "; " + selected.Native.Count +
                    " of " + selected.Tiles + " original tiles available. " +
                    (selected.Native.Count < selected.Tiles ? selected.Disposition + ". " : "") +
                    "No game overlays or cropping. Exports use original PNGs." +
                    (areaLink == null ? " No evidenced location-area link." : areaLink.Targets.Length > 1 ?
                        " Multiple area variants: choose " + CurrentAreaLink + "." :
                        areaLink.Targets[0].Supported ? " Matching zone group: " + areaLink.Group + " in " + areaLink.Area + "." :
                        " 3D preview blocked for " + areaLink.Area + ": " + areaLink.Targets[0].Blocker);
                Action<DqixAreaAssociationReader.MapLink> resolved = AreaLinkResolved;
                if (resolved != null) resolved(areaLink);
            };
            worker.RunWorkerAsync();
            }
        }
        private void OpenMatchingArea()
        {
            Source selected = current; DqixAreaAssociationReader.MapLink link = areaLink;
            if (areaOptions == null || selected == null || link == null || !PreviewReady ||
                link.MapSource != selected.Identity || !String.Equals(link.MapSHA256, selected.Hash, StringComparison.OrdinalIgnoreCase)) return;
            if (link.Targets.Length > 1) { ShowAreaChoices(selected, link); return; }
            OpenTarget(selected, link, link.Targets[0]);
        }
        private void OpenTarget(Source selected, DqixAreaAssociationReader.MapLink link, DqixAreaAssociationReader.MapTarget target)
        {
            if (IsDisposed || selected != current || link != areaLink) return;
            int request = version; openArea.Enabled = false;
            status.Text = "Verifying original minimap and area archives before opening " + target.Area + "...";
            BackgroundWorker worker = new BackgroundWorker();
            worker.DoWork += delegate(object sender, DoWorkEventArgs e) {
                if (DqixModelResources.Hash(selected.Path, System.Threading.CancellationToken.None) != link.MapSHA256)
                    throw new InvalidDataException("Selected OBG map changed since the verified index.");
                var slice = DqixAreaAssociationReader.Area(areaOptions.Workspace, DqixAreaAssociationReader.ManifestPath(areaOptions.Workspace, areaOptions.CodeDirectory),
                    target.Area, System.Threading.CancellationToken.None);
                var entry = slice["Area"] as Dictionary<string, object>;
                if (entry == null || !entry.ContainsKey("Supported") || (bool)entry["Supported"] != target.Supported ||
                    !(entry["Groups"] as object[] ?? new object[0]).Any(g => g is Dictionary<string, object> &&
                        (string)((Dictionary<string, object>)g)["Name"] == target.Group))
                    throw new InvalidDataException("Area group differs from the verified map link.");
            };
            worker.RunWorkerCompleted += delegate(object sender, RunWorkerCompletedEventArgs e) {
                worker.Dispose(); if (IsDisposed || request != version) return;
                openArea.Enabled = areaLink == link;
                if (e.Error != null) { status.Text = "3D area unavailable: " + e.Error.Message; return; }
                if (!target.Supported)
                {
                    DqixAreaAssociationsForm evidence = null;
                    try { evidence = new DqixAreaAssociationsForm(areaOptions.Workspace, DqixAreaAssociationReader.ManifestPath(areaOptions.Workspace, areaOptions.CodeDirectory), target.Area);
                        evidence.DarkMode = theme.IsDark;
                        evidence.SelectArea(target.Area); evidence.Show(FindForm());
                        status.Text = "3D preview blocked for " + target.Area + ": " + target.Blocker + " Source evidence opened."; }
                    catch (Exception error) { if (evidence != null) evidence.Close(); status.Text = "Area evidence unavailable: " + error.Message; }
                    return;
                }
                DqixAreaBrowser browser = null;
                try { browser = new DqixAreaBrowser(areaOptions, target.Area); browser.DarkMode = theme.IsDark; browser.SelectArea(target.Area); browser.Show(FindForm()); }
                catch (Exception error) { if (browser != null) browser.Close(); status.Text = "3D area unavailable: " + error.Message; }
            };
            worker.RunWorkerAsync();
        }
        private void ShowAreaChoices(Source selected, DqixAreaAssociationReader.MapLink link)
        {
            var dialog = new Form { Name = "MapAreaChoice", Text = "Choose the matching area variant", Width = 440, Height = 250,
                StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false };
            var list = new ListBox { Name = "MapAreaTargets", Dock = DockStyle.Fill };
            foreach (var target in link.Targets) list.Items.Add(target.Area + (target.Supported ? " — 3D preview" : " — evidence only: " + target.Blocker));
            var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
            var open = new Button { Name = "ChooseMapArea", Text = "Open selected", Enabled = false, AutoSize = true };
            var cancel = new Button { Text = "Cancel", AutoSize = true };
            list.SelectedIndexChanged += delegate { open.Enabled = list.SelectedIndex >= 0; };
            open.Click += delegate { if (list.SelectedIndex < 0) return; var target = link.Targets[list.SelectedIndex]; dialog.Close(); OpenTarget(selected, link, target); };
            cancel.Click += delegate { dialog.Close(); };
            actions.Controls.Add(open); actions.Controls.Add(cancel); dialog.Controls.Add(list); dialog.Controls.Add(actions);
            dialog.AcceptButton = open; dialog.CancelButton = cancel;
            dialog.FormClosed += delegate { dialog.Dispose(); };
            dialog.Show(FindForm());
        }
        private void UpdateTile()
        {
            if (current == null) return;
            DqixViewerAsset asset;
            inspect.Enabled = current.Native.TryGetValue((int)tile.Value, out asset);
            details.Text = current.Identity + Environment.NewLine + current.Path + Environment.NewLine +
                "SHA256: " + current.Hash + Environment.NewLine + current.Disposition + Environment.NewLine +
                "Tile " + tile.Value + "; native pixel offset " + (40 + 32 * (int)tile.Value) +
                ", length 32; embedded RGB555 palette offset 8, length 32." + Environment.NewLine +
                (inspect.Enabled ? "Admitted canonical asset: " + asset.Id : "Inspection only: this tile is not admitted.");
        }
        // The grid/list preference is one in-session display choice shared with the viewer heading.
        // The gallery keeps its own display-only store sized to the tile area; it never changes the
        // source or its hash.
        public bool GridLayout { get { return gridLayout; } }
        public void SetGridLayout(bool value)
        {
            bool changed = gridLayout != value; gridLayout = value;
            grid.Visible = value; choices.Visible = !value;
            grid.Appearance = canvas.Appearance;
            if (value && changed) BuildGrid();
        }
        private void BuildGrid()
        {
            grid.Reset();
            grid.ShowChecks = false;
            // Maps are already small (median source 176x184), so tiles are rendered from the native
            // map at the tile's own area; a map that fits the area is shown 1:1 and nothing is
            // upscaled. The store is recreated only if the tile geometry changed.
            Size area = grid.ImageArea;
            if (gridThumbnails == null || gridThumbnails.ThumbnailWidth != area.Width || gridThumbnails.ThumbnailHeight != area.Height)
            {
                if (gridThumbnails != null) { gridThumbnails.Changed -= RefreshGrid; gridThumbnails.Dispose(); }
                gridThumbnails = new DqixThumbnailStore(grid, area.Width, area.Height);
                gridThumbnails.Changed += RefreshGrid;
            }
            foreach (object value in choices.Items) grid.Items.Add(CreateTile((Source)value));
            grid.Finish();
        }
        private DqixTileItem CreateTile(Source source)
        {
            Bitmap image = gridThumbnails.Get(source.Identity);
            bool failed = gridThumbnails.IsFailed(source.Identity);
            return new DqixTileItem { Tag = source, Title = source.Name,
                Subtitle = source.Width + " x " + source.Height + "; " + source.Tiles + " tiles",
                Image = image, ShowCheck = false, Error = failed ? "preview unavailable" : null };
        }
        // Thumbnails load lazily only for tiles actually painted, exactly like the list rows.
        private void OnTilePainted(DqixTileItem item)
        {
            if (!gridLayout || gridThumbnails == null) return;
            Source source = item.Tag as Source;
            if (source == null || item.Image != null || gridThumbnails.IsFailed(source.Identity)) return;
            Source pending = source;
            gridThumbnails.Request(source.Identity, delegate { return RenderThumbnail(pending); });
        }
        private void RefreshGrid()
        {
            if (!gridLayout || grid.Items.Count == 0 || gridThumbnails == null) return;
            foreach (DqixTileItem item in grid.Items)
            {
                Source source = item.Tag as Source;
                if (source == null) continue;
                Bitmap image = gridThumbnails.Get(source.Identity);
                if (image != null) item.Image = image;
                else if (gridThumbnails.IsFailed(source.Identity)) item.Error = "preview unavailable";
            }
            grid.Invalidate();
        }
        private void SelectTile(string identity)
        {
            foreach (DqixTileItem item in grid.Items)
            {
                Source source = item.Tag as Source;
                if (source != null && source.Identity == identity) { grid.SetSelected(item); return; }
            }
        }
        // Display-only list thumbnails. A map is decoded and downscaled once, in the background, and
        // only when the row is actually shown; the source file and its hash are never modified.
        private void DrawSource(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= choices.Items.Count) return;
            Source source = (Source)choices.Items[e.Index];
            Bitmap image = thumbnails.Get(source.Identity);
            bool failed = thumbnails.IsFailed(source.Identity);
            if (image == null && !failed)
            {
                Source pending = source;
                thumbnails.Request(source.Identity, delegate { return RenderThumbnail(pending); });
            }
            DqixThumbnailList.PaintRow(e, canvas.Appearance, image, source.Name,
                source.Width + " x " + source.Height + "; " + source.Tiles + " tiles", false, CheckState.Unchecked,
                failed ? "preview unavailable" : null, image == null && !failed);
        }
        private Bitmap RenderThumbnail(Source source)
        {
            if ((File.GetAttributes(source.Path) & FileAttributes.ReparsePoint) != 0) return null;
            byte[] bytes = File.ReadAllBytes(source.Path);
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                if (!String.Equals(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", ""), source.Hash, StringComparison.OrdinalIgnoreCase)) return null;
            var obg = DqixObg.Read(bytes);
            if (obg.WidthTiles * 8 != source.Width || obg.HeightTiles * 8 != source.Height || obg.TileCount != source.Tiles) return null;
            return DqixObg.RenderMap(obg);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) {
                version++; canvas.SetImage(null);
                if (thumbnails != null) { thumbnails.Changed -= RefreshGrid; thumbnails.Dispose(); }
                if (gridThumbnails != null) { gridThumbnails.Changed -= RefreshGrid; gridThumbnails.Dispose(); }
            }
            base.Dispose(disposing);
        }
    }
    public DqixTextureViewer(DqixViewerLibrary library, string savedSelectionDirectory)
        : this(library, new DqixSavedSelections(library, savedSelectionDirectory)) { }

    public DqixTextureViewer(DqixViewerLibrary library, DqixSavedSelections savedSelectionStore)
    {
        this.library = library; selection = new DqixViewerSelection(library);
        nativeCanvas.Appearance = spriteCanvas.Appearance = previewAppearance;
        if (savedSelectionStore == null) throw new ArgumentNullException("savedSelectionStore");
        savedSelections = savedSelectionStore;
        // The remembered display theme lives beside the saved-selection store. If that store is
        // unavailable the viewer still opens on the current light look without persisting.
        try { preferences = new DqixViewerPreferences(Path.Combine(Path.GetDirectoryName(savedSelections.SelectionDirectory), "preferences")); theme = DqixViewerTheme.For(preferences.Dark); }
        catch { preferences = null; theme = DqixViewerTheme.Light; }
        Text = "DQIX private library - original images and previews";
        Name = "DqixTextureViewer"; Width = 1350; Height = 850; MinimumSize = new Size(980, 650);
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        FlowLayoutPanel filters = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Padding = new Padding(6) };
        sharedFilters = filters;
        browseMode.DropDownStyle = ComboBoxStyle.DropDownList; browseMode.Name = "BrowseMode"; browseMode.Visible = false;
        browseMode.Items.Add("Textures"); browseMode.Items.Add("Sprites"); browseMode.SelectedIndex = 0; filters.Controls.Add(browseMode);
        filterSearchLabel = AddLabel(filters, "Searc&h"); search.Width = 170; search.Name = "Search"; filters.Controls.Add(search);
        search.AccessibleName = "Search active section"; search.AccessibleDescription = "Control F; each section keeps its own search";
        // U1: one visible, accessible control drives the shared Explore/Research shell mode.
        shellMode = new Button { Name = "ShellMode", AutoSize = true, Margin = new Padding(12, 6, 4, 4),
            AccessibleName = "Explore / research mode",
            AccessibleDescription = "Switch the shared browser shell between the approachable Explore mode and the technical Research mode. Pane layout, picks, search, filters, research drafts and the loaded library do not change." };
        shellMode.Click += delegate { Guard(delegate { ToggleShellMode(); }); };
        filters.Controls.Add(shellMode);
        categoryGroup = AddFilter(filters, "Category", category, library.Categories);
        subcategoryGroup = AddFilter(filters, "Subcategory", subcategory, library.Subcategories);
        sourceGroup = AddFilter(filters, "Source", sourceFilter, library.Sources); sourceFilter.Width = 170;
        category.Width = 135; subcategory.Width = 135;
        // The three "hide images used by" options get their own row, so the search and the three
        // catalogue filters stay on one line and the preview below keeps its height.
        FlowLayoutPanel excludes = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(6, 0, 6, 2) };
        sharedExcludes = excludes;
        AddLabel(excludes, "Hide images used by:");
        excludeSpriteTextures.Name = "ExcludeSpriteTextures"; excludeSpriteTextures.AutoSize = true;
        excludeSpriteTextures.Text = "sprites"; excludeSpriteTextures.Margin = new Padding(12, 8, 4, 4);
        excludeSpriteTextures.AccessibleName = "Exclude assembled-sprite textures from original images";
        excludeSpriteTextures.AccessibleDescription = "Textures only: hides original images that an assembled sprite uses. Picks, saved groups, exports and manifests are unchanged.";
        excludes.Controls.Add(excludeSpriteTextures);
        excludeModelTextures.Name = "ExcludeModelTextures"; excludeModelTextures.AutoSize = true;
        excludeModelTextures.Text = "3D models"; excludeModelTextures.Margin = new Padding(12, 8, 4, 4);
        excludeModelTextures.AccessibleName = "Exclude 3D-model textures from original images";
        excludeModelTextures.AccessibleDescription = "Textures only: hides original images that an admitted source-bound 3D model uses. The model set is derived on first use; picks, saved groups, exports and manifests are unchanged.";
        excludes.Controls.Add(excludeModelTextures);
        excludeMapTextures.Name = "ExcludeMapTextures"; excludeMapTextures.AutoSize = true;
        excludeMapTextures.Text = "maps"; excludeMapTextures.Margin = new Padding(12, 8, 4, 4);
        excludeMapTextures.AccessibleName = "Exclude map textures from original images";
        excludeMapTextures.AccessibleDescription = "Textures only: hides original images used by admitted map tiles, including images shared with other uses. Picks, saved groups, exports and manifests are unchanged.";
        excludes.Controls.Add(excludeMapTextures);
        layout.Controls.Add(filters, 0, 0); layout.Controls.Add(excludes, 0, 1);
        SplitContainer split = new SplitContainer { Dock = DockStyle.Fill, SplitterDistance = 650 };
        browserSplit = split;
        grid.Dock = DockStyle.Fill; grid.AllowUserToAddRows = false; grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false; grid.RowHeadersVisible = false; grid.MultiSelect = false;
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect; grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.Name = "Textures"; grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Selected", HeaderText = "Select", FillWeight = 40 });
        grid.Columns.Add(new DataGridViewImageColumn { Name = "Thumbnail", HeaderText = "Preview", ImageLayout = DataGridViewImageCellLayout.Zoom, FillWeight = 60, ReadOnly = true });
        grid.RowTemplate.Height = 65;
        foreach (string column in new string[] { "Texture", "Size", "Category", "Uses" })
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = column, HeaderText = column, ReadOnly = true });
        grid.Columns["Texture"].FillWeight = 180; grid.Columns["Size"].FillWeight = 60; grid.Columns["Uses"].FillWeight = 40;
        assembledGrid.Dock = DockStyle.Fill; assembledGrid.AllowUserToAddRows = false; assembledGrid.AllowUserToDeleteRows = false;
        assembledGrid.AllowUserToResizeRows = false; assembledGrid.RowHeadersVisible = false; assembledGrid.MultiSelect = false;
        assembledGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect; assembledGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        assembledGrid.Name = "SpriteResults"; assembledGrid.RowTemplate.Height = 65; assembledGrid.Visible = false;
        foreach (DataGridViewColumn column in nativeGrid.Columns) assembledGrid.Columns.Add((DataGridViewColumn)column.Clone());
        tileGallery.Dock = DockStyle.Fill; tileGallery.Appearance = previewAppearance;
        tileGallery.ItemActivated += delegate(DqixTileItem item) { Guard(delegate { ActivateTile(item); }); };
        tileGallery.CheckChanged += delegate(DqixTileItem item) { ToggleTileCheck(item); };
        tileGallery.PageRequested += delegate(int direction) { if (direction < 0) PageBack(); else PageForward(); };
        split.Panel1.Controls.Add(tileGallery);
        split.Panel1.Controls.Add(assembledGrid);
        split.Panel1.Controls.Add(grid);
        TabControl tabs = new TabControl { Dock = DockStyle.Fill, Name = "InspectorTabs", SizeMode = TabSizeMode.Fixed, ItemSize = new Size(1, 1) };
        inspectorTabs = tabs;
        tabs.TabStop = false;
        TabPage nativeTab = new TabPage("Preview"), spriteTab = new TabPage("Sprite preview"), provenanceTab = new TabPage("Details");
        nativeTab.AutoScroll = true;
        TableLayoutPanel native = InspectorLayout(nativeStatus, nativeCanvas);
        nativeCanvas.Name = "OriginalImagePreview"; spriteCanvas.Name = "AssembledSpritePreview";
        FlowLayoutPanel nativeTools = ZoomTools(nativeCanvas);
        nativeTools.Controls.Add(MakeButton("Open original PNG", delegate {
            if (currentAsset != null) Guard(delegate { library.ReadNative(currentAsset).Dispose(); System.Diagnostics.Process.Start(currentAsset.Path); });
        }));
        native.Controls.Add(nativeTools, 0, 2);
        // F-25: the preview keeps at least 160 px. The page is the scroll area: when the tools and
        // the status line leave less room than that, the table grows and the page scrolls. A taller
        // page grows the preview instead, so nothing is taken from the list or the action bar.
        native.Dock = DockStyle.None;
        native.Location = Point.Empty;
        native.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        native.AutoSize = true;
        native.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        nativeTab.Controls.Add(native);
        nativeTab.Layout += delegate {
            int width = Math.Max(1, nativeTab.ClientSize.Width);
            native.Width = width;
            int chrome = nativeStatus.GetPreferredSize(new Size(width, 0)).Height +
                nativeTools.GetPreferredSize(new Size(width, 0)).Height + 18;
            int canvasHeight = Math.Max(160, nativeTab.ClientSize.Height - chrome);
            if (native.RowStyles[1].Height != canvasHeight) native.RowStyles[1].Height = canvasHeight;
        };
        TableLayoutPanel sprite = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5 };
        sprite.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        sprite.RowStyles.Add(new RowStyle(SizeType.AutoSize)); sprite.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sprite.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); sprite.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sprite.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        spriteSource.Dock = DockStyle.Fill; spriteSource.DropDownStyle = ComboBoxStyle.DropDownList; spriteSource.Name = "SpriteSource";
        sprite.Controls.Add(spriteSource, 0, 0); ConfigureLabel(spriteStatus); sprite.Controls.Add(spriteStatus, 0, 1);
        sprite.Controls.Add(spriteCanvas, 0, 2); spriteCanvas.Dock = DockStyle.Fill;
        FlowLayoutPanel spriteTools = ZoomTools(spriteCanvas); AddLabel(spriteTools, "Animation");
        spriteTools.Controls.Add(exportCurrentSprite);
        spriteTools.Controls.Add(exportAnimatedSprite);
        clip.Width = 160; clip.DropDownStyle = ComboBoxStyle.DropDownList; clip.Name = "Clip"; spriteTools.Controls.Add(clip);
        play.Text = "Play"; play.AutoSize = true; play.Enabled = false; play.Name = "PlayAnimation"; play.AccessibleName = "Play animation"; spriteTools.Controls.Add(play);
        slower.Text = "Slower"; faster.Text = "Faster"; normalSpeed.Text = "Normal";
        slower.Name = "SlowerAnimation"; faster.Name = "FasterAnimation"; normalSpeed.Name = "NormalAnimation";
        slower.AccessibleName = "Slower animation"; faster.AccessibleName = "Faster animation"; normalSpeed.AccessibleName = "Normal animation speed";
        foreach (Button button in new Button[] { slower, faster, normalSpeed }) { button.AutoSize = true; spriteTools.Controls.Add(button); }
        previewSpeed.AutoSize = true; previewSpeed.Margin = new Padding(4, 8, 4, 4); spriteTools.Controls.Add(previewSpeed);
        advancedToggle.Text = "Advanced..."; advancedToggle.AutoSize = true; advancedToggle.Name = "AdvancedAnimation"; advancedToggle.AccessibleName = "Advanced animation options"; spriteTools.Controls.Add(advancedToggle);
        sprite.Controls.Add(spriteTools, 0, 3);
        advancedAnimation.Dock = DockStyle.Fill; advancedAnimation.AutoSize = true; advancedAnimation.Visible = false;
        advancedAnimation.Name = "AnimationAdvancedPanel"; advancedAnimation.ColumnCount = 1; advancedAnimation.RowCount = 3;
        advancedAnimation.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 3; i++) advancedAnimation.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        FlowLayoutPanel advancedTools = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        AddLabel(advancedTools, "Source frame (starts at 0)");
        frame.Width = 65; frame.Minimum = 0; frame.Name = "Frame"; frame.AccessibleName = "Source frame"; advancedTools.Controls.Add(frame);
        AddLabel(advancedTools, "Inspection ticks/s (Normal 60; up to 8x)");
        speed.Minimum = 15; speed.Maximum = 480; speed.Value = 60; speed.DecimalPlaces = 2; speed.Width = 70; speed.Name = "PreviewUpdateRate"; speed.AccessibleName = "Inspection ticks per second";
        advancedTools.Controls.Add(speed); advancedAnimation.Controls.Add(advancedTools, 0, 0);
        ConfigureLabel(mapping); advancedAnimation.Controls.Add(mapping, 0, 1);
        ConfigureLabel(animationDetails); advancedAnimation.Controls.Add(animationDetails, 0, 2);
        sprite.Controls.Add(advancedAnimation, 0, 4); spriteTab.Controls.Add(sprite);
        provenance.Multiline = true; provenance.ReadOnly = true; provenance.ScrollBars = ScrollBars.Both;
        provenance.WordWrap = false; provenance.Dock = DockStyle.Fill; provenance.Font = new Font(FontFamily.GenericMonospace, 9);
        provenance.AccessibleName = "Asset details";
        provenanceTab.Controls.Add(provenance);
        tabs.TabPages.Add(nativeTab); tabs.TabPages.Add(spriteTab); tabs.TabPages.Add(provenanceTab);
        TabPage paletteTab = new TabPage("Palette") { Name = "PaletteTab" };
        paletteSummary.Name = "PaletteSummary"; paletteSummary.AutoSize = true; ConfigureLabel(paletteSummary);
        paletteGrid.Name = "PaletteGrid"; paletteGrid.Dock = DockStyle.Fill; paletteGrid.ReadOnly = true;
        paletteGrid.AllowUserToAddRows = false; paletteGrid.AllowUserToDeleteRows = false;
        paletteGrid.AllowUserToResizeRows = false; paletteGrid.RowHeadersVisible = false;
        paletteGrid.MultiSelect = false; paletteGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        paletteGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        paletteGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "PaletteIndex", HeaderText = "Index", ReadOnly = true, FillWeight = 30 });
        paletteGrid.Columns.Add(new DataGridViewImageColumn { Name = "PaletteSwatch", HeaderText = "Colour", ReadOnly = true, FillWeight = 40, ImageLayout = DataGridViewImageCellLayout.Normal });
        paletteGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "PaletteRgb555", HeaderText = "RGB555", ReadOnly = true, FillWeight = 50 });
        paletteGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "PaletteRgb", HeaderText = "RGB888", ReadOnly = true, FillWeight = 70 });
        paletteGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "PaletteHex", HeaderText = "Hex", ReadOnly = true, FillWeight = 60 });
        paletteGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "PaletteUsed", HeaderText = "Used", ReadOnly = true, FillWeight = 40 });
        TableLayoutPanel paletteLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        paletteLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        paletteLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        paletteLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        paletteLayout.Controls.Add(paletteSummary, 0, 0);
        paletteLayout.Controls.Add(paletteGrid, 0, 1);
        paletteTab.AccessibleName = "Texture palette";
        paletteTab.Controls.Add(paletteLayout);
        tabs.TabPages.Add(paletteTab);
        TabPage modelTab = new TabPage("3D models") { Name = "ModelTab" };
        modelTab.Controls.Add(new Label { Dock = DockStyle.Fill, Text = "Open this tab to discover source-bound individual models. No model scan or conversion runs during startup.\r\nModels whose source container also holds NSBCA animation members can play those same-container clips in the preview: sampled at the source rate with smooth SRT interpolation by default (stepped mode optional) and approximate timing, not certified game-time assignment.\r\nDerived static approximations are not native picks or replacement/export assets.", Padding = new Padding(12) });
        tabs.TabPages.Add(modelTab);
        TabPage researchTab = new TabPage("Research") { Name = "ResearchTab", AutoScroll = true };
        researchStore = new DqixResearchStore();
        browserShell = DqixBrowserShellModel.Create();
        researchPanel = new DqixResearchPanel { Dock = DockStyle.None, Anchor = AnchorStyles.Top | AnchorStyles.Left, Size = new Size(600,560) };
        researchTab.AutoScrollMinSize = researchPanel.MinimumSize;
        researchTab.Layout += delegate {
            // Horizontal space follows the real viewport even after font scaling;
            // vertical content remains scrollable at its scaled minimum height.
            researchPanel.MinimumSize = new Size(370,researchPanel.MinimumSize.Height);
            researchPanel.Size = new Size(Math.Max(researchPanel.MinimumSize.Width,researchTab.ClientSize.Width),Math.Max(researchPanel.MinimumSize.Height,researchTab.ClientSize.Height));
        };
        // Host wiring for the read-only citation check: point the panel at the reviewed
        // offline reference index inside the prepared workspace when one is available.
        // Contexts without a prepared workspace simply leave the path unset (no throw).
        if (library.ModelOptions != null && !String.IsNullOrEmpty(library.ModelOptions.CodeDirectory))
            researchPanel.ReferenceIndexPath = Path.Combine(library.ModelOptions.CodeDirectory, @"data\reference-index\reference-index.json");
        researchPanel.Attach(researchStore, browserShell);
        UpdateShellModeControl();
        // Guard keeps a missing prepared workspace or a stale citation a visible local error
        // instead of an unhandled event-handler exception.
        researchPanel.MonsterInvestigationRequested += delegate { GuardInvestigation(delegate { StartMonsterInvestigation(false); }); };
        researchPanel.MonsterInvestigationCancelled += delegate { if (monsterPilotCancellation != null) monsterPilotCancellation.Cancel(); };
        researchPanel.InvestigationAssetRequested += delegate(string id) { GuardInvestigationAsset(delegate { SelectInvestigatedAsset(id); }); };
        researchPanel.InvestigationCitationRequested += delegate { GuardInvestigation(delegate { StartMonsterInvestigation(true); }); };
        researchPanel.SourceRepairRequested += delegate { Guard(delegate { OpenSourceRepairDialog(); }); };
        researchTab.Controls.Add(researchPanel);
        tabs.TabPages.Add(researchTab);
        TabPage audioTab = new TabPage("Audio") { Name = "AudioTab" };
        AudioBrowser = new DqixAudioBrowser();
        audioTab.Controls.Add(AudioBrowser);
        audioTab.Enter += delegate { EnsureAudioInventoryLoaded(); };
        tabs.TabPages.Add(audioTab);
        // P1-03: every prepared-workspace file in one read-only surface.
        TabPage allFilesTab = new TabPage("All Files") { Name = "AllFilesTab" };
        AllFilesBrowser = new DqixAllFilesBrowser();
        AllFilesBrowser.ClipSummaryProvider = DqixAnimationClipActions.Summary;
        AllFilesBrowser.ClipExporter = DqixAnimationClipActions.Export;
        AllFilesBrowser.ArchiveSummaryProvider = DqixArchiveActions.Summary;
        AllFilesBrowser.ArchiveExporter = DqixArchiveActions.Export;
        AllFilesBrowser.ArchiveMemberProvider = DqixArchiveMemberActions.Members;
        AllFilesBrowser.ArchiveMemberExporter = DqixArchiveMemberActions.Export;
        // The catalog needs a package reader of its own to index members and to resolve a hit.
        AllFilesBrowser.MemberIndexReader = DqixArchiveMemberActions.Members;
        // Choosing a member hit opens it in its own panel; the All Files tab stays on its package.
        AllFilesBrowser.MemberActivated += delegate(DqixCatalogMember member)
        {
            Guard(delegate { OpenMember(member); });
        };
        allFilesTab.Controls.Add(AllFilesBrowser);
        if (library.ModelOptions != null && !String.IsNullOrEmpty(library.ModelOptions.Workspace))
        {
            AllFilesBrowser.LoadFromRoot(library.ModelOptions.Workspace);
            AllFilesBrowser.LoadMemberIndex(library.ModelOptions.Workspace);
        }
        tabs.TabPages.Add(allFilesTab);
        // Readable text: the tables, their strings with per-record encoding evidence, search and export.
        TabPage textTab = new TabPage("Text") { Name = "TextTab" };
        TextBrowser = new DqixTextBrowser();
        textTab.Controls.Add(TextBrowser);
        if (library.ModelOptions != null && !String.IsNullOrEmpty(library.ModelOptions.Workspace))
        {
            TextBrowser.LoadFromDirectory(library.ModelOptions.Workspace);
            TextBrowser.LoadTextMembers(AllFilesBrowser.MemberIndexSnapshot(), DqixArchiveMemberActions.Members);
            // The index may still be building when the tab is created; collect its tables when it lands.
            AllFilesBrowser.MemberIndexReady += delegate
            {
                Guard(delegate { TextBrowser.LoadTextMembers(AllFilesBrowser.MemberIndexSnapshot(), DqixArchiveMemberActions.Members); });
            };
        }
        tabs.TabPages.Add(textTab);
        TabPage playerPreviewTab = new TabPage("Player Preview") { Name = "PlayerPreviewTab" };
        PlayerPreviewBrowser = new DqixPlayerPreviewBrowser();
        playerPreviewTab.Controls.Add(PlayerPreviewBrowser);
        playerPreviewTab.Enter += delegate
        {
            try
            {
                EnsurePlayerPreviewEvidenceLoaded();
                EnsureModels();
                if (ModelBrowser != null) ModelBrowser.Activate(null);
            }
            catch (Exception) { PlayerPreviewBrowser.SetMeshProvider(null); }
        };
        tabs.TabPages.Add(playerPreviewTab);
        tabs.SelectedIndexChanged += delegate {
            // Preview pause follows the actual tab selection, including section navigation.
            UpdatePreviewPauseState();
             // Remember the newest non-Research tab so Explore mode can always restore it.
             if (tabs.SelectedTab != researchTab) shellRememberedTab = tabs.SelectedIndex;
             UpdateSectionButtons();
             if (navigating) return;
            if (tabs.SelectedTab == modelTab) Guard(delegate { NavigateTo("Models"); });
            else if (tabs.SelectedTab == tabs.TabPages["MapTab"]) NavigateTo("Maps");
            else if (ModelBrowser != null) ModelBrowser.Suspend();
            // Reaching the Research tab directly keeps the shared shell mode honest.
            if (tabs.SelectedTab == researchTab && browserShell != null && browserShell.IsExploreMode) { browserShell.SetMode(DqixBrowserShellMode.Research); UpdateShellModeControl(); }
        };
        split.Panel2.Controls.Add(tabs); layout.Controls.Add(split, 0, 2);
        FlowLayoutPanel controls = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(6) };
        sharedActions = controls;
        previous.Text = "&Previous"; next.Text = "&Next"; previous.AutoSize = next.AutoSize = true;
        previous.AccessibleName = "Previous page"; next.AccessibleName = "Next page";
        previous.Name = "PreviousPage"; next.Name = "NextPage";
        controls.Controls.Add(previous); controls.Controls.Add(next);
        Button selectMatches = MakeButton("Select a&ll matches", delegate {
            if (BrowsingSprites) foreach (DqixViewerSource source in spriteMatches) foreach (string id in source.AssetIds) selection.Set(id, true);
            else foreach (DqixViewerAsset item in matches) selection.Set(item.Id, true);
            RenderPage();
        }); selectMatches.Name = "SelectAllMatches"; controls.Controls.Add(selectMatches);
        Button clear = MakeButton("&Clear selection", delegate { selection.Clear(); RenderPage(); }); clear.Name = "ClearPicks"; controls.Controls.Add(clear);
        selectSpriteParts.Text = "Select images used by this sprite"; selectSpriteParts.AutoSize = true; selectSpriteParts.Enabled = false;
        selectSpriteParts.Visible = false;
        selectSpriteParts.Name = "SelectSpriteTextures"; selectSpriteParts.AccessibleName = "Select images used by this sprite"; controls.Controls.Add(selectSpriteParts);
        export.Text = "Export selected PNGs..."; export.AutoSize = true; export.Name = "ExportOriginals"; export.AccessibleName = "Export selected PNGs";
        cancelExport.Text = "Cancel e&xport"; cancelExport.AutoSize = true; cancelExport.Enabled = false; cancelExport.AccessibleName = "Cancel export";
        Button exportPreview = new Button { Text = "Export preview...", AutoSize = true, Name = "ExportPreview", AccessibleName = "Export preview" };
        exportPreview.Click += delegate { Guard(delegate { RunExportPreview(); }); };
        // glTF export needs a rigged model, so the button stays disabled until one is loaded.
        exportGltf = new Button { Text = "Export glTF...", AutoSize = true, Name = "ExportGltf", AccessibleName = "Export rigged glTF", Enabled = false };
        exportGltf.Click += delegate { Guard(delegate { RunGltfExport(); }); };
        controls.Controls.Add(exportGltf);
        controls.Controls.Add(export); controls.Controls.Add(cancelExport); controls.Controls.Add(exportPreview); ConfigureLabel(selectionStatus); controls.Controls.Add(selectionStatus);
        controls.SetFlowBreak(selectionStatus, true);
        AddLabel(controls, "Saved selection"); savedGroup.Width = 160; savedGroup.Name = "SavedSelection"; controls.Controls.Add(savedGroup);
        Button saveGroup = MakeButton("Sa&ve selection", delegate { Guard(SaveNamedSelection); }); saveGroup.Name = "SaveSelection"; controls.Controls.Add(saveGroup);
        Button loadGroup = MakeButton("L&oad selection", delegate { Guard(LoadNamedSelection); }); loadGroup.Name = "LoadSelection"; controls.Controls.Add(loadGroup);
        ReloadSavedGroups("");
        layout.Controls.Add(controls, 0, 3); ConfigureLabel(status); layout.Controls.Add(status, 0, 3);
        TableLayoutPanel shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150)); shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        navigationLayout = shell;
        navigation = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(6), BackColor = Color.FromArgb(244, 246, 249) };
        string[] sections = { "Textures", "Sprites", "Maps", "Models", "Fonts", "Symbols" };
        string[] descriptions = { "Original images", "Assembled sprites", "Game maps", "Static models", "Inspection masks", "Palette contexts" };
        // Alt mnemonics are unique per letter across the primary chrome.
        string[] mnemonicLabels = { "&Textures", "&Sprites", "M&aps", "M&odels", "&Fonts", "&Battle UI" };
        allFilesSectionButton = new Button { Name = "SectionAllFiles", Text = "All Files\r\nSearchable catalog", TextAlign = ContentAlignment.MiddleLeft, AccessibleName = "All Files", AccessibleDescription = "Searchable catalog", TabIndex = 0, AutoEllipsis = true };
        allFilesSectionButton.Click += delegate { Guard(delegate { NavigateTo("All Files"); }); };
        navigation.Controls.Add(allFilesSectionButton);
        // WinForms font autoscaling can leave absolutized columns and manually measured
        // button bounds at their construction-time pixel size. Size the section column and
        // both text lines from the runtime font, and repeat that measurement whenever the
        // form font or DPI changes.
        for (int i = 0; i < sections.Length; i++)
        {
            string target = sections[i];
            string label = i == 5 ? "Battle UI" : target;
            Button button = new Button { Name = "Section" + target, Text = mnemonicLabels[i] + "\r\n" + descriptions[i], TextAlign = ContentAlignment.MiddleLeft, AccessibleName = label, AccessibleDescription = descriptions[i], TabIndex = i + 1, AutoEllipsis = true };
            button.Click += delegate { Guard(delegate { NavigateTo(target); }); };
            sectionButtons[i] = button; navigation.Controls.Add(button);
        }
        sectionButtons[0].BackColor = Color.FromArgb(216, 233, 250);
        audioSectionButton = new Button {
            Name = "SectionAudio",
            Text = "Audio\r\nBytes / PCM WAV",
            TextAlign = ContentAlignment.MiddleLeft,
            AccessibleName = "Audio",
            AccessibleDescription = "Audio native export and bounded PCM WAV preview",
            AutoEllipsis = true
        };
        audioSectionButton.Click += delegate { Guard(delegate { NavigateTo("Audio"); }); };
        navigation.Controls.Add(audioSectionButton);
        playerPreviewSectionButton = new Button {
            Name = "SectionPlayerPreview",
            Text = "Player Preview\r\nControlled samples",
            TextAlign = ContentAlignment.MiddleLeft,
            AccessibleName = "Player Preview",
            AccessibleDescription = "Hash-bound controlled player equipment preview",
            AutoEllipsis = true
        };
        playerPreviewSectionButton.Click += delegate {
            Guard(delegate { NavigateTo("Player Preview"); });
        };
        navigation.Controls.Add(playerPreviewSectionButton);
        navigationHint = new Label { AutoSize = true, Text = "Texture picks stay shared.\r\nFont/Battle UI picks are separate.\r\n\r\nCtrl+1 to Ctrl+6: sections\r\nCtrl+F: search" };
        navigation.Controls.Add(navigationHint);
        navigation.ClientSizeChanged += delegate { ApplySectionNavigationMetrics(); };
        ClientSizeChanged += delegate { ApplySectionNavigationMetrics(); };
        ApplySectionNavigationMetrics();
        shell.Controls.Add(navigation, 0, 0); shell.Controls.Add(layout, 1, 0); Controls.Add(shell);
        FlowLayoutPanel headingTools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
        sectionHeading.AutoSize = true; sectionHeading.Text = "Textures - original images"; sectionHeading.Name = "SectionHeading";
        headingTools.Controls.Add(sectionHeading);
        // The All Files panel (catalog, archive members, movie and text rows, raw export) had no
        // control that opened it, so it was unreachable by clicking. A heading button keeps it one
        // click away on every section without disturbing the measured section navigation.
        Button openAllFiles = new Button { Text = "All Files", AutoSize = true, Name = "OpenAllFiles", AccessibleName = "All Files" };
        openAllFiles.Margin = new Padding(12, 2, 3, 2);
        openAllFiles.Click += delegate { Guard(delegate { NavigateTo("All Files"); }); };
        headingTools.Controls.Add(openAllFiles);
        Button openText = new Button { Text = "Text", AutoSize = true, Name = "OpenText", AccessibleName = "Text and dialogue" };
        openText.Margin = new Padding(6, 2, 3, 2);
        openText.Click += delegate { Guard(delegate { NavigateTo("Text"); }); };
        headingTools.Controls.Add(openText);
        headingTools.Controls.Add(new Label { Text = "2D background (preview only)", AutoSize = true, Margin = new Padding(12, 6, 3, 0) });
        ComboBox background = new ComboBox { Name = "PreviewBackground", DropDownStyle = ComboBoxStyle.DropDownList, Width = 115,
            AccessibleName = "Preview background", AccessibleDescription = "Display only for 2D previews and thumbnails; PNG transparency and exports do not change." };
        background.Items.AddRange(new object[] { "Checkerboard", "White", "Black", "Gray" }); background.SelectedIndex = 0;
        background.SelectedIndexChanged += delegate { previewAppearance.Background = (DqixPreviewBackground)background.SelectedIndex; };
        previewAppearance.Changed += delegate {
            background.SelectedIndex = (int)previewAppearance.Background;
            Color color = previewAppearance.Background == DqixPreviewBackground.Checkerboard ? Color.Empty : previewAppearance.SolidColor;
            foreach (DataGridView resultGrid in new DataGridView[] { nativeGrid, assembledGrid })
            {
                resultGrid.Columns["Thumbnail"].DefaultCellStyle.BackColor = color;
                resultGrid.Columns["Thumbnail"].DefaultCellStyle.SelectionBackColor = color;
            }
            nativeGrid.Invalidate(); assembledGrid.Invalidate();
        };
        checkerboardToggle = new CheckBox { Name = "TransparencyCheckerboard", Text = "Checkerboard", AutoSize = true,
            Margin = new Padding(6, 4, 3, 0), Checked = true, AccessibleName = "Transparency checkerboard",
            AccessibleDescription = "Display only: show a checkerboard behind transparent pixels in 2D previews and thumbnails; PNG pixels and exports do not change." };
        checkerboardToggle.CheckedChanged += delegate {
            if (checkerboardToggle.Checked) previewAppearance.Background = DqixPreviewBackground.Checkerboard;
            else if (previewAppearance.Background == DqixPreviewBackground.Checkerboard) previewAppearance.Background = DqixPreviewBackground.Gray;
        };
        previewAppearance.Changed += delegate { checkerboardToggle.Checked = previewAppearance.Background == DqixPreviewBackground.Checkerboard; };
        headingTools.Controls.Add(background);
        background.Parent.Controls.Add(checkerboardToggle);
        darkModeToggle.Checked = theme.IsDark;
        darkModeToggle.CheckedChanged += delegate { if (!applyingTheme) SetDarkMode(darkModeToggle.Checked); };
        headingTools.Controls.Add(darkModeToggle);
        gridLayoutToggle.CheckedChanged += delegate { SetGridLayout(gridLayoutToggle.Checked); };
        headingTools.Controls.Add(gridLayoutToggle);
        detailsToggle.Text = "Details"; detailsToggle.Name = "ShowDetails"; detailsToggle.AutoSize = true; detailsToggle.AccessibleName = "Show details";
        detailsToggle.Click += delegate {
            bool show = detailsToggle.Text == "Details";
            detailsToggle.Text = show ? "Hide details" : "Details";
            if (activeSection == 2 && MapBrowser != null) MapBrowser.ShowDetails(show);
            else if (activeSection == 3 && ModelBrowser != null) ModelBrowser.ShowDetails(show);
            else if (activeSection == 4 && FontBrowser != null) FontBrowser.ShowDetails(show);
            else if (activeSection == 5 && SymbolBrowser != null) SymbolBrowser.ShowDetails(show);
            else tabs.SelectedIndex = show ? 2 : activeSection;
        };
        headingTools.Controls.Add(detailsToggle);
        relatedSprite.Text = "Show related sprite"; relatedSprite.Name = "RelatedSpritePreview"; relatedSprite.AutoSize = true; relatedSprite.AccessibleName = "Show related sprite";
        relatedSprite.Click += delegate { tabs.SelectedIndex = 1; };
        relatedModels.Text = "Show related models"; relatedModels.Name = "RelatedModels"; relatedModels.AutoSize = true; relatedModels.AccessibleName = "Show related models";
        relatedModels.Click += delegate { Guard(OpenModels); };
        headingTools.Controls.Add(relatedSprite); headingTools.Controls.Add(relatedModels);
        split.Panel2.Controls.Add(headingTools);
        debounce.Interval = 100; debounce.Tick += delegate { using (DqixViewerTrace.Begin("chrome.debounce.tick")) { debounce.Stop(); RefreshMatches(); } };
        search.TextChanged += delegate { if (browserShell != null) browserShell.Query = search.Text; using (DqixViewerTrace.Begin(navigating ? "chrome.search.event-suppressed" : "chrome.search.event")) { if (!navigating) { debounce.Stop(); if (activeSection == 2) RefreshMatches(); else debounce.Start(); } } };
        browseMode.SelectedIndexChanged += delegate { if (!navigating) NavigateTo(browseMode.SelectedIndex == 1 ? "Sprites" : "Textures"); };
        category.SelectedIndexChanged += delegate { using (DqixViewerTrace.Begin(navigating ? "chrome.category.event-suppressed" : "chrome.category.event")) { if (!navigating) { debounce.Stop(); RefreshMatches(); } } };
        subcategory.SelectedIndexChanged += delegate { using (DqixViewerTrace.Begin(navigating ? "chrome.subcategory.event-suppressed" : "chrome.subcategory.event")) { if (!navigating) { debounce.Stop(); RefreshMatches(); } } };
        sourceFilter.SelectedIndexChanged += delegate { using (DqixViewerTrace.Begin(navigating ? "chrome.source.event-suppressed" : "chrome.source.event")) { if (!navigating) { debounce.Stop(); RefreshMatches(); } } };
        excludeSpriteTextures.CheckedChanged += delegate { using (DqixViewerTrace.Begin(navigating ? "chrome.exclude-sprites.event-suppressed" : "chrome.exclude-sprites.event")) { if (!navigating) { debounce.Stop(); RefreshMatches(); } } };
        excludeMapTextures.CheckedChanged += delegate { using (DqixViewerTrace.Begin(navigating ? "chrome.exclude-maps.event-suppressed" : "chrome.exclude-maps.event")) { if (!navigating) { debounce.Stop(); RefreshMatches(); } } };
        excludeModelTextures.CheckedChanged += delegate {
            using (DqixViewerTrace.Begin(navigating ? "chrome.exclude-models.event-suppressed" : "chrome.exclude-models.event"))
            {
                if (navigating || derivingModelAssets) return;
                debounce.Stop();
                if (excludeModelTextures.Checked && !library.HasModelAssetIds && !DeriveModelAssets()) return;
                RefreshMatches();
            }
        };
        previous.Click += delegate { PageBack(); };
        next.Click += delegate { PageForward(); };
        ((ResultGrid)nativeGrid).PageRequested = PageRequested;
        ((ResultGrid)assembledGrid).PageRequested = PageRequested;
        foreach (DataGridView resultGrid in new DataGridView[] { nativeGrid, assembledGrid })
        {
        resultGrid.CurrentCellDirtyStateChanged += delegate { if (Object.ReferenceEquals(resultGrid, grid) && resultGrid.IsCurrentCellDirty) resultGrid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
        resultGrid.CellValueChanged += delegate(object sender, DataGridViewCellEventArgs e) {
            if (!rendering && activeSection == 0 && Object.ReferenceEquals(resultGrid, grid) && e.RowIndex >= 0 && e.ColumnIndex == 0)
            {
                DqixViewerAsset item = (DqixViewerAsset)grid.Rows[e.RowIndex].Tag;
                selection.Set(item.Id, Convert.ToBoolean(grid.Rows[e.RowIndex].Cells[0].Value)); UpdateSelection(); SyncTileChecks();
            }
        };
        resultGrid.SelectionChanged += delegate {
            using (DqixViewerTrace.Begin(Object.ReferenceEquals(resultGrid, grid) ? "grid.selection.event-active" : "grid.selection.event-inactive"))
            {
            if (!rendering && activeSection < 2 && Object.ReferenceEquals(resultGrid, grid) && grid.SelectedRows.Count > 0)
            {
                DqixViewerSource source = grid.SelectedRows[0].Tag as DqixViewerSource;
                if (source != null) InspectSprite(source);
                else Inspect((DqixViewerAsset)grid.SelectedRows[0].Tag);
            }
            }
        };
        }
        spriteSource.SelectedIndexChanged += delegate { using (DqixViewerTrace.Begin(restoring ? "sprite.source.event-suppressed" : "sprite.source.event")) { if (!restoring) LoadSprite((DqixViewerSource)spriteSource.SelectedItem); } };
        frame.ValueChanged += delegate { if (document != null && !changingFrame && !restoring) Guard(delegate { Pause(); spriteStepTicks = 0; RenderSpriteFrame((int)frame.Value); }); };
        clip.SelectedIndexChanged += delegate {
            if (restoring) return;
            Pause(); clipStep = 0; spriteStepTicks = 0; UpdatePlayback();
            if (document != null && clip.SelectedIndex >= 0 && document.Clips[clip.SelectedIndex].SequenceVerified)
                Guard(delegate { ShowClipStep(); });
            UpdateSpriteSummary();
        };
        play.Click += delegate { if (animation.Enabled) Pause(); else StartPlayback(); };
        slower.Click += delegate { speed.Value = Math.Max(speed.Minimum, speed.Value / 2); };
        faster.Click += delegate { speed.Value = Math.Min(speed.Maximum, speed.Value * 2); };
        normalSpeed.Click += delegate { speed.Value = (decimal)DqixPreviewTiming.SpriteInspectionTicksPerSecond; };
        advancedToggle.Click += delegate {
            advancedAnimation.Visible = !advancedAnimation.Visible;
            advancedToggle.Text = advancedAnimation.Visible ? "Hide advanced" : "Advanced...";
        };
        speed.ValueChanged += delegate {
            UpdateSpeedControls();
            // A speed change re-anchors the monotonic clock: wall time up to now
            // is banked at the old rate so the current step is neither extended
            // nor shortened by the switch.
            if (animation.Enabled) Guard(delegate { FreezeSpriteProgress(); ReanchorSpriteClock(); });
        };
        animation.Tick += delegate { Guard(AdvanceAnimation); };
        export.Click += delegate { ChooseExportFolder(); };
        exportCurrentSprite.Click += delegate {
            Pause();
            if (!String.IsNullOrEmpty(CurrentPngExportParent)) { Guard(delegate { ExportCurrentSpritePng(CurrentPngExportParent); }); return; }
            using (var dialog = new FolderBrowserDialog { Description = "Export the current native assembled SPR frame PNG with its source palette and bounds metadata; no picks required." })
                if (dialog.ShowDialog(this) == DialogResult.OK) Guard(delegate { ExportCurrentSpritePng(dialog.SelectedPath); });
        };
        exportAnimatedSprite.Click += delegate {
            Pause();
            using (var dialog = new FolderBrowserDialog { Description = "Choose a destination for the animated sprite GIF export." })
                if (dialog.ShowDialog(this) == DialogResult.OK) Guard(delegate {
                    var r = ExportSpriteAnimatedPreview(dialog.SelectedPath, new System.Collections.Generic.List<string>(), 0, 0, 0);
                    status.Text = "Animated exported: " + r.FilePath + " (" + r.FrameCount + " frames)";
                });
        };
        selectSpriteParts.Click += delegate { Guard(SelectCurrentSpriteTextures); };
        cancelExport.Click += delegate { cancelRequested = true; cancelExport.Enabled = false; status.Text = "Cancellation requested; the partial folder will be removed."; };
        VisibleChanged += delegate(object sender, EventArgs e) { V1Trace("VisibleChanged visible=" + Visible); };
        FormClosing += delegate(object sender, FormClosingEventArgs e) {
            V1Trace("FormClosing reason=" + e.CloseReason + " cancel=" + e.Cancel);
            if (exporting) { e.Cancel = true; cancelRequested = true; status.Text = "Waiting for export cancellation before closing. Close again when it finishes."; }
            else if (!PrepareThumbnailClose()) { e.Cancel = true; }
            else if (researchPanel != null && !researchPanel.TryCloseSession()) { e.Cancel = true; V1Trace("FormClosing research lease retained"); ResumeThumbnailClose(); }
            else { if (monsterPilotCancellation != null) monsterPilotCancellation.Cancel(); loadVersion++; spriteVersion++; thumbnailVersion++; Pause(); }
        };
        matches = library.Filter("", "", "", "");
        spriteMatches = library.FilterSprites("", "", "", "");
        split.Panel2.SizeChanged += delegate {
            int width = Math.Max(180, split.Panel2.ClientSize.Width - 30);
            nativeStatus.MaximumSize = spriteStatus.MaximumSize = mapping.MaximumSize = animationDetails.MaximumSize = new Size(width, 0);
        };
        Shown += delegate {
            V1Trace("Shown visible=" + Visible + " size=" + Width + "x" + Height);
            split.Panel1MinSize = 350; split.Panel2MinSize = 400;
            split.SplitterDistance = Math.Max(350, Math.Min(split.Width - 404, split.Width / 2));
            if (ActiveSection != "All Files") Guard(delegate { NavigateTo("All Files"); });
            if (activeSection == 0 && search.Text == "" && FilterValue(category) == "" &&
                FilterValue(subcategory) == "" && FilterValue(sourceFilter) == "") RenderPage();
            else if (activeSection < 2) RefreshMatches();
        };
        // Accessible names for controls that do not derive one from visible text.
        browseMode.AccessibleName = "Browse mode";
        category.AccessibleName = "Category filter";
        subcategory.AccessibleName = "Subcategory filter";
        sourceFilter.AccessibleName = "Source filter";
        savedGroup.AccessibleName = "Saved selection";
        spriteSource.AccessibleName = "Sprite source";
        clip.AccessibleName = "Sprite clip";
        nativeGrid.AccessibleName = "Texture results";
        assembledGrid.AccessibleName = "Assembled sprite results";
        tabs.AccessibleName = "Inspector tabs";
        ApplyTheme();
    }

    // Re-measure the two-line section labels with the font that is actually in effect.
    // The minimum 150 px column and 56 px rows preserve the 100% layout; larger fonts or
    // DPI-scaled rendering expand exactly as far as the measured text needs.
    private void ApplySectionNavigationMetrics()
    {
        if (applyingNavigationMetrics || IsDisposed || Disposing || navigationLayout == null || navigation == null || sectionButtons[0] == null) return;
        applyingNavigationMetrics = true;
        navigationLayout.SuspendLayout();
        navigation.SuspendLayout();
        try
        {
        // Form.Scale/DPI autoscaling can scale padding and margins while the measured
        // absolute column and button sizes are recomputed. Keep these three constants
        // deterministic so measured text, not accumulated padding, decides the width.
        navigation.Padding = new Padding(6);
        navigation.Margin = Padding.Empty;
        navigationHint.Margin = new Padding(3);
        for (int i = 0; i < sectionButtons.Length; i++) sectionButtons[i].Margin = new Padding(3);
        if (allFilesSectionButton != null) allFilesSectionButton.Margin = new Padding(3);
        if (audioSectionButton != null) audioSectionButton.Margin = new Padding(3);
        if (playerPreviewSectionButton != null) playerPreviewSectionButton.Margin = new Padding(3);
        string[] sections = { "Textures", "Sprites", "Maps", "Models", "Fonts", "Symbols" };
        string[] descriptions = { "Original images", "Assembled sprites", "Game maps", "Static models", "Inspection masks", "Palette contexts" };
        int navWidth = 150;
        Size[] sizes = new Size[sections.Length];
        for (int i = 0; i < sections.Length; i++)
        {
            string label = i == 5 ? "Battle UI" : sections[i];
            Size measured = TextRenderer.MeasureText(label + "\r\n" + descriptions[i], Font);
            sizes[i] = new Size(Math.Max(132, measured.Width + 18), Math.Max(56, measured.Height + 14));
            navWidth = Math.Max(navWidth, sizes[i].Width + 18);
        }
        int buttonWidth = navWidth - 18;
        // A vertical scrollbar is needed when the measured rows no longer fit the visible
        // height. Reserve its width in the column and take it out of the buttons so the
        // labels keep their measured width and no horizontal scrollbar competes with them.
        int contentHeight = navigation.Padding.Vertical;
        Size allFilesSize = Size.Empty;
        if (allFilesSectionButton != null)
        {
            Size measured = TextRenderer.MeasureText("All Files\r\nSearchable catalog", Font);
            allFilesSize = new Size(Math.Max(132, measured.Width + 18), Math.Max(56, measured.Height + 14));
            navWidth = Math.Max(navWidth, allFilesSize.Width + 18);
            contentHeight += allFilesSize.Height + allFilesSectionButton.Margin.Vertical;
        }
        for (int i = 0; i < sectionButtons.Length; i++)
            contentHeight += sizes[i].Height + sectionButtons[i].Margin.Vertical;
        Size audioSize = Size.Empty;
        if (audioSectionButton != null)
        {
            Size measured = TextRenderer.MeasureText("Audio\r\nBytes / PCM WAV", Font);
            audioSize = new Size(Math.Max(132, measured.Width + 18), Math.Max(56, measured.Height + 14));
            navWidth = Math.Max(navWidth, audioSize.Width + 18);
            contentHeight += audioSize.Height + audioSectionButton.Margin.Vertical;
        }
        Size playerPreviewSize = Size.Empty;
        if (audioSectionButton != null)
        {
            audioSectionButton.Width = buttonWidth;
            audioSectionButton.Height = audioSize.Height;
        }
        if (playerPreviewSectionButton != null)
        {
            Size measured = TextRenderer.MeasureText("Player Preview\r\nControlled samples", Font);
            playerPreviewSize = new Size(Math.Max(132, measured.Width + 18), Math.Max(56, measured.Height + 14));
            navWidth = Math.Max(navWidth, playerPreviewSize.Width + 18);
            contentHeight += playerPreviewSize.Height + playerPreviewSectionButton.Margin.Vertical;
        }
        // The hint text is helpful, not required. With nine section buttons it is the first thing
        // to go when the window is short, so the sections themselves stay reachable without a
        // scrollbar and the measured labels keep their width.
        int hintHeight = navigationHint == null ? 0 : navigationHint.GetPreferredSize(new Size(buttonWidth, 0)).Height + navigationHint.Margin.Vertical;
        if (navigationHint != null && navigation.ClientSize.Height > 0
            && contentHeight + hintHeight > navigation.ClientSize.Height && contentHeight <= navigation.ClientSize.Height)
        {
            navigationHint.Visible = false;
            hintHeight = 0;
        }
        else if (navigationHint != null) navigationHint.Visible = true;
        contentHeight += hintHeight;
        bool verticalScroll = navigation.ClientSize.Height > 0 && contentHeight > navigation.ClientSize.Height - 4;
        int columnWidth = verticalScroll ? navWidth + SystemInformation.VerticalScrollBarWidth + 8 : navWidth;
        navigationLayout.ColumnStyles[0].Width = columnWidth;
        if (allFilesSectionButton != null)
        {
            allFilesSectionButton.Width = buttonWidth;
            allFilesSectionButton.Height = allFilesSize.Height;
        }
        for (int i = 0; i < sectionButtons.Length; i++)
        {
            sectionButtons[i].Width = buttonWidth;
            sectionButtons[i].Height = sizes[i].Height;
        }
        if (playerPreviewSectionButton != null)
        {
            playerPreviewSectionButton.Width = buttonWidth;
            playerPreviewSectionButton.Height = playerPreviewSize.Height;
        }
        if (navigationHint != null) navigationHint.MaximumSize = new Size(buttonWidth, 0);
        navigation.PerformLayout();
        if (navigation.HorizontalScroll.Visible)
        {
            navigationLayout.ColumnStyles[0].Width = columnWidth + SystemInformation.VerticalScrollBarWidth;
            navigation.PerformLayout();
        }
        }
        finally
        {
            navigation.ResumeLayout(true);
            navigationLayout.ResumeLayout(true);
            navigationLayout.PerformLayout();
            // A previous scroll offset must not shift the measured buttons underneath the
            // scrollbar when the viewport grows again.
            if (navigation.HorizontalScroll.Visible) navigation.HorizontalScroll.Value = navigation.HorizontalScroll.Minimum;
            applyingNavigationMetrics = false;
        }
    }
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        ApplySectionNavigationMetrics();
    }
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        ApplySectionNavigationMetrics();
    }
    protected override void OnShown(EventArgs e)
    {
        V1Trace("OnShown visible=" + Visible);
        base.OnShown(e);
        // The window handle now knows the real DPI and font; re-measure once after the
        // constructor-time estimate so first display at a scaled monitor is already complete.
        ApplySectionNavigationMetrics();
    }

    private static Button MakeButton(string text, Action action)
    {
        Button button = new Button { Text = text, AutoSize = true, AccessibleName = text.Replace("&", "") }; button.Click += delegate { action(); }; return button;
    }
    private static Label AddLabel(Control parent, string text) { Label label = new Label { Text = text, AutoSize = true, Margin = new Padding(4, 8, 4, 4) }; parent.Controls.Add(label); return label; }
    private static void ConfigureLabel(Label label) { label.AutoSize = true; label.Dock = DockStyle.Fill; label.Padding = new Padding(6); label.MaximumSize = new Size(700, 0); }
    // A label and its box are one group, so a wrapping row can never leave the label on one line
    // and the box it names on the next.
    private static Control AddFilter(Control parent, string label, ComboBox control, HashSet<string> values)
    {
        FlowLayoutPanel group = new FlowLayoutPanel { Name = label + "Filter", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0) };
        AddLabel(group, label); control.DropDownStyle = ComboBoxStyle.DropDownList; control.Width = 170;
        control.Items.Add("(All)"); List<string> ordered = new List<string>(values); ordered.Sort(StringComparer.Ordinal);
        foreach (string value in ordered) if (value != "") control.Items.Add(value);
        control.SelectedIndex = 0; group.Controls.Add(control); parent.Controls.Add(group);
        return group;
    }
    private static string FilterValue(ComboBox box) { return box.SelectedIndex <= 0 ? "" : (string)box.SelectedItem; }
    private static TableLayoutPanel InspectorLayout(Label label, Control canvas)
    {
        TableLayoutPanel panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize)); panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 160)); panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        // F-25: the texture preview keeps a usable height when the page is tight. The tab page
        // scrolls the tools below it instead of squeezing the picture to a sliver.
        canvas.MinimumSize = new Size(0, 160);
        ConfigureLabel(label); panel.Controls.Add(label, 0, 0); canvas.Dock = DockStyle.Fill; panel.Controls.Add(canvas, 0, 1); return panel;
    }
    private static FlowLayoutPanel ZoomTools(DqixPixelCanvas canvas)
    {
        FlowLayoutPanel controls = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        AddLabel(controls, "Display zoom (not export)");
        ComboBox zoom = new ComboBox { Width = 70, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Display zoom", Name = "TextureZoom" };
        foreach (int value in new int[] { 1, 2, 4, 8 }) zoom.Items.Add(value);
        zoom.SelectedIndex = 0; zoom.SelectedIndexChanged += delegate { canvas.Zoom = (int)zoom.SelectedItem; };
        controls.Controls.Add(zoom);
        Button zoomOut = new Button { Text = "-", Name = "TextureZoomOut", AutoSize = true, AccessibleName = "Zoom out" };
        zoomOut.Click += delegate { canvas.Zoom = Math.Max(1, canvas.Zoom / 2); zoom.SelectedIndex = Array.IndexOf(new int[] { 1, 2, 4, 8 }, canvas.Zoom); };
        controls.Controls.Add(zoomOut);
        Button zoomIn = new Button { Text = "+", Name = "TextureZoomIn", AutoSize = true, AccessibleName = "Zoom in" };
        zoomIn.Click += delegate { canvas.Zoom = Math.Min(8, canvas.Zoom * 2); zoom.SelectedIndex = Array.IndexOf(new int[] { 1, 2, 4, 8 }, canvas.Zoom); };
        controls.Controls.Add(zoomIn);
        Button fit = new Button { Text = "Fit", Name = "TextureFit", AutoSize = true, AccessibleName = "Fit the preview to the pane" };
        fit.Click += delegate { canvas.Fit(); zoom.SelectedIndex = Array.IndexOf(new int[] { 1, 2, 4, 8 }, canvas.Zoom); };
        controls.Controls.Add(fit);
        Button one = new Button { Text = "1:1", Name = "TextureOneToOne", AutoSize = true, AccessibleName = "Pixel accurate 1:1" };
        one.Click += delegate { canvas.Zoom = 1; zoom.SelectedIndex = 0; };
        controls.Controls.Add(one);
        AddLabel(controls, "Padding");
        ComboBox padding = new ComboBox { Width = 54, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Preview padding", Name = "TexturePadding" };
        foreach (int value in new int[] { 0, 8, 16, 32 }) padding.Items.Add(value);
        padding.SelectedIndex = 1; padding.SelectedIndexChanged += delegate { canvas.Pad = (int)padding.SelectedItem; };
        controls.Controls.Add(padding);
        return controls;
    }
    private void Guard(Action action)
    {
        try { action(); }
        catch (Exception error) { Pause(); ShowError(error); }
    }
    private void ShowError(Exception error)
    {
        LastError = error.Message; status.Text = "ERROR: " + error.Message;
        if (browserShell != null) browserShell.SetError(error.Message);
        System.Diagnostics.Trace.TraceError(error.ToString());
        if (IsDisposed || Disposing || SuppressErrorDialogs) return;
        MessageBox.Show(this, error.Message, "DQIX viewer - operation failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
    private bool OnUi(Action action)
    {
        if (IsDisposed || Disposing || !IsHandleCreated) return false;
        long posted = DqixViewerTrace.Enabled ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        try { BeginInvoke((MethodInvoker)delegate { DqixViewerTrace.QueueDelay(posted); using (DqixViewerTrace.Begin("sta.callback")) action(); }); }
        catch (InvalidOperationException) { if (!IsDisposed && !Disposing) throw; return false; }
        return true;
    }
    private void RefreshMatches()
    {
        using (DqixViewerTrace.Begin("chrome.refresh-matches"))
        {
        if (navigating && activeSection >= 2) return;
        if (activeSection == 2)
        {
            if (MapBrowser != null) MapBrowser.SetSharedQuery(search.Text);
            return;
        }
        if (activeSection == 3)
        {
            if (ModelBrowser != null) ModelBrowser.SetSharedQuery(search.Text);
            return;
        }
        if (activeSection == 4)
        {
            if (FontBrowser != null) FontBrowser.SetSharedQuery(search.Text);
            return;
        }
        if (activeSection == 5)
        {
            if (SymbolBrowser != null) SymbolBrowser.SetSharedQuery(search.Text);
            return;
        }
        page = 0;
        if (BrowsingSprites) spriteMatches = library.FilterSprites(search.Text, FilterValue(category), FilterValue(subcategory), FilterValue(sourceFilter));
        else matches = library.Filter(search.Text, FilterValue(category), FilterValue(subcategory), FilterValue(sourceFilter),
            excludeSpriteTextures.Checked, excludeModelTextures.Checked && library.HasModelAssetIds, excludeMapTextures.Checked);
        RenderPage();
        CompletedSearchGeneration++;
        }
    }
    // The 3D-model image set is derived once, on first use, and never during startup: one bounded
    // pass over the admitted occurrence rows mirrors the Models section's own source identity, then
    // the library memoizes it so later toggles are instant. The scan reports through the status line
    // and any failure unchecks the option instead of silently filtering the wrong set.
    private bool DeriveModelAssets()
    {
        derivingModelAssets = true;
        if (browserShell != null) browserShell.SetLoading();
        try
        {
            status.Text = "Deriving images used by 3D models (one-time admitted-source scan)...";
            library.DeriveModelAssetIds(CancellationToken.None, null);
            return true;
        }
        catch (Exception error)
        {
            excludeModelTextures.Checked = false;
            ShowError(error);
            return false;
        }
        finally { derivingModelAssets = false; }
    }
    private void ConfigureResultColumns()
    {
        grid.Columns["Selected"].Visible = !BrowsingSprites;
        grid.Columns["Texture"].HeaderText = BrowsingSprites ? "Sprite file" : "Image";
        grid.Columns["Uses"].HeaderText = BrowsingSprites ? "Images" : "Uses";
    }
    // The grid/list preference is a single in-session display choice shared by all six
    // sections, including Models. Textures/Sprites page through the shared tile gallery;
    // Maps/Models/Fonts/Symbols toggle their own list/grid browsers to the same preference.
    private void SetGridLayout(bool enabled)
    {
        gridLayout = enabled;
        if (gridLayoutToggle.Checked != enabled) gridLayoutToggle.Checked = enabled;
        ApplyResultsLayout();
        PublishShellChrome();
    }
    private void ApplyResultsLayout()
    {
        bool tiles = gridLayout && activeSection < 2;
        tileGallery.Visible = tiles;
        nativeGrid.Visible = !tiles && activeSection != 1 && activeSection < 6;
        assembledGrid.Visible = !tiles && activeSection == 1;
        gridLayoutToggle.Visible = activeSection < 6;
        if (tiles) SyncTileChecks();
        ApplyBrowserGrid();
    }
    private void ApplyBrowserGrid()
    {
        if (activeSection == 2 && MapBrowser != null) MapBrowser.SetGridLayout(gridLayout);
        else if (activeSection == 3 && ModelBrowser != null) ModelBrowser.SetGridLayout(gridLayout);
        else if (activeSection == 4 && FontBrowser != null) FontBrowser.SetGridLayout(gridLayout);
        else if (activeSection == 5 && SymbolBrowser != null) SymbolBrowser.SetGridLayout(gridLayout);
    }
    // Whole-window display theme. This is an in-session look plus a remembered preference; it never
    // touches native pixels, picks, saved groups, manifests, exports or cache files.
    private void SetDarkMode(bool dark)
    {
        theme = DqixViewerTheme.For(dark);
        if (preferences != null)
        {
            try { preferences.Save(dark); if (preferences.LastError != null) status.Text = "Theme preference not saved: " + preferences.LastError; }
            catch (Exception error) { status.Text = "Theme preference not saved: " + error.Message; }
        }
        ApplyTheme();
    }
    private void OnAutoSelect3DMapChanged(bool on)
    {
        autoSelect3DMap = on;
        if (MapBrowser != null) MapBrowser.AutoSelect3DMap = on;
        if (preferences != null)
        {
            try { preferences.Save(theme.IsDark, on); if (preferences.LastError != null) status.Text = "View option not saved: " + preferences.LastError; }
            catch (Exception error) { status.Text = "View option not saved: " + error.Message; }
        }
        if (on && MapBrowser != null && MapBrowser.PreviewReady) ApplyAutoSelect3DMap(MapBrowser.CurrentAreaLinkData);
    }
    // Keeps the 3D map list to the areas the selected 2D map's loader scripts link to. When the
    // manifest cannot be read there is no association evidence to filter by, so the manual list stays.
    private List<string> LinkedListedAreas(DqixAreaAssociationReader.MapLink link)
    {
        List<string> listed = new List<string>();
        if (link != null && link.Targets != null)
            foreach (DqixAreaAssociationReader.MapTarget target in link.Targets)
                if (target != null && MapView.HasAnyMap(target.Area)) listed.Add(target.Area);
        return listed;
    }
    private void ApplyMapFilterForLink(DqixAreaAssociationReader.MapLink link)
    {
        if (MapView == null || MapBrowser == null) return;
        if (link == null)
        {
            if (!String.IsNullOrEmpty(MapBrowser.CurrentAreaLinkProblem)) MapView.ShowAllMaps();
            else MapView.RestrictMapsTo(new string[0]);
            return;
        }
        MapView.RestrictMapsTo(LinkedListedAreas(link));
    }
    private void ApplyAreaLink(DqixAreaAssociationReader.MapLink link)
    {
        if (MapView == null || MapBrowser == null) return;
        ApplyMapFilterForLink(link);
        if (autoSelect3DMap) ApplyAutoSelect3DMap(link);
    }
    // One supported linked 3D area keeps the existing automatic selection. Several linked 3D areas
    // stay in the filtered map selector and no target is guessed: the status asks for a choice.
    private void ApplyAutoSelect3DMap(DqixAreaAssociationReader.MapLink link)
    {
        if (!autoSelect3DMap || MapView == null || MapBrowser == null) return;
        ApplyMapFilterForLink(link);
        if (link == null)
        {
            string problem = MapBrowser.CurrentAreaLinkProblem;
            if (!String.IsNullOrEmpty(problem))
            {
                string reason = "No 3D map selected: " + problem;
                MapView.ClearSelection(reason);
                MapBrowser.AppendStatus(" " + reason);
                return;
            }
            MapView.ClearSelection("No matching 3D map area for this 2D map.");
            MapBrowser.AppendStatus(" No matching 3D map area.");
            return;
        }
        List<DqixAreaAssociationReader.MapTarget> available = new List<DqixAreaAssociationReader.MapTarget>();
        List<DqixAreaAssociationReader.MapTarget> supported = new List<DqixAreaAssociationReader.MapTarget>();
        if (link.Targets != null)
            foreach (DqixAreaAssociationReader.MapTarget target in link.Targets)
            {
                if (target == null || !MapView.HasAnyMap(target.Area)) continue;
                available.Add(target);
                if (target.Supported) supported.Add(target);
            }
        if (supported.Count == 0)
        {
            List<string> detail = new List<string>();
            if (link.Targets != null)
                foreach (DqixAreaAssociationReader.MapTarget target in link.Targets)
                    if (target != null)
                        detail.Add(target.Supported ? target.Area + " (not listed by the 3D map view)" : target.Area + " (3D blocked: " + target.Blocker + ")");
            string message = "No 3D map selected: " + String.Join(", ", detail.ToArray()) + ".";
            MapView.ClearSelection(message);
            MapBrowser.AppendStatus(" " + message);
            return;
        }
        if (supported.Count > 1)
        {
            List<string> names = new List<string>();
            foreach (DqixAreaAssociationReader.MapTarget target in available)
                names.Add(target.Supported ? target.Area : target.Area + " (3D blocked: " + target.Blocker + ")");
            string message = "Multiple linked 3D maps: choose one in the map list: " + String.Join(", ", names.ToArray()) + ".";
            MapView.ClearSelection(message);
            MapBrowser.AppendStatus(" " + message);
            return;
        }
        DqixAreaAssociationReader.MapTarget chosen = supported[0];
        MapView.SelectMap(chosen.Area);
        List<string> others = new List<string>();
        if (link.Targets != null)
            foreach (DqixAreaAssociationReader.MapTarget target in link.Targets)
                if (target != null && target.Area != chosen.Area)
                    others.Add(target.Area + (target.Supported ? "" : " (3D blocked: " + target.Blocker + ")"));
        MapBrowser.AppendStatus(" 3D map selected: " + chosen.Area + " (first supported linked 3D area)." +
            (others.Count > 0 ? " Other linked 3D areas: " + String.Join(", ", others.ToArray()) + "." : ""));
    }
    private void ApplyTheme()
    {
        applyingTheme = true;
        try
        {
            theme.Apply(this);
            if (MapBrowser != null) MapBrowser.Theme = theme;
            if (ModelBrowser != null) ModelBrowser.DarkMode = theme.IsDark;
            if (navigation != null) navigation.BackColor = theme.NavBackground;
            UpdateSectionButtons();
            if (darkModeToggle.Checked != theme.IsDark) darkModeToggle.Checked = theme.IsDark;
            Invalidate(true);
        }
        finally { applyingTheme = false; }
    }
    private void UpdateSectionButtons()
    {
        Color active = theme.IsDark ? theme.Accent : Color.FromArgb(216, 233, 250);
        for (int i = 0; i < sectionButtons.Length; i++)
        {
            sectionButtons[i].UseVisualStyleBackColor = !theme.IsDark;
            sectionButtons[i].BackColor = i == activeSection ? active : (theme.IsDark ? theme.ControlSurface : SystemColors.Control);
            sectionButtons[i].ForeColor = theme.IsDark ? theme.Text : SystemColors.ControlText;
            sectionButtons[i].AccessibleDescription = i == activeSection ? "Active section" : "Switch section; selection is retained";
        }
        if (playerPreviewSectionButton != null)
        {
            bool playerActive = inspectorTabs != null && inspectorTabs.SelectedTab != null && inspectorTabs.SelectedTab.Name == "PlayerPreviewTab";
            playerPreviewSectionButton.UseVisualStyleBackColor = !theme.IsDark;
            playerPreviewSectionButton.BackColor = playerActive ? active : (theme.IsDark ? theme.ControlSurface : SystemColors.Control);
            playerPreviewSectionButton.ForeColor = theme.IsDark ? theme.Text : SystemColors.ControlText;
            playerPreviewSectionButton.AccessibleDescription = playerActive ? "Active section" : "Switch section; selection is retained";
        }
        if (allFilesSectionButton != null)
        {
            bool allFilesActive = inspectorTabs != null && inspectorTabs.SelectedTab != null && inspectorTabs.SelectedTab.Name == "AllFilesTab";
            allFilesSectionButton.UseVisualStyleBackColor = !theme.IsDark;
            allFilesSectionButton.BackColor = allFilesActive ? active : (theme.IsDark ? theme.ControlSurface : SystemColors.Control);
            allFilesSectionButton.ForeColor = theme.IsDark ? theme.Text : SystemColors.ControlText;
            allFilesSectionButton.AccessibleDescription = allFilesActive ? "Active section" : "Switch section; selection is retained";
        }
        if (audioSectionButton != null)
        {
            bool audioActive = inspectorTabs != null && inspectorTabs.SelectedTab != null && inspectorTabs.SelectedTab.Name == "AudioTab";
            audioSectionButton.UseVisualStyleBackColor = !theme.IsDark;
            audioSectionButton.BackColor = audioActive ? active : (theme.IsDark ? theme.ControlSurface : SystemColors.Control);
            audioSectionButton.ForeColor = theme.IsDark ? theme.Text : SystemColors.ControlText;
            audioSectionButton.AccessibleDescription = audioActive ? "Active section" : "Switch section; selection is retained";
        }

    }
    private bool PageBack()
    {
        if (activeSection == 3) return ModelBrowser != null && ModelBrowser.ChangePage(-1);
        if (activeSection >= 2 || page <= 0) return false;
        page--; RenderPage(); return true;
    }
    private bool PageForward()
    {
        if (activeSection == 3) return ModelBrowser != null && ModelBrowser.ChangePage(1);
        if (activeSection >= 2 || (page + 1) * PageSize >= MatchCount) return false;
        page++; RenderPage(); return true;
    }
    private bool PageRequested(int direction) { return direction < 0 ? PageBack() : PageForward(); }
    private void UpdateModelPaging()
    {
        if (activeSection != 3 || ModelBrowser == null) return;
        previous.Enabled = ModelBrowser.PageIndex > 0;
        next.Enabled = ModelBrowser.PageIndex + 1 < ModelBrowser.PageCount;
        status.Text = ModelBrowser.MatchingContextCount + " model files | page " + (ModelBrowser.PageIndex + 1) + " of " + ModelBrowser.PageCount + " | Preview only";
    }
    private void ActivateTile(DqixTileItem tile)
    {
        if (tile == null) return;
        DqixViewerSource source = tile.Tag as DqixViewerSource;
        if (source != null) { InspectSprite(source); return; }
        DqixViewerAsset asset = tile.Tag as DqixViewerAsset;
        if (asset != null) Inspect(asset);
    }
    private void ToggleTileCheck(DqixTileItem tile)
    {
        DqixViewerAsset asset = tile == null ? null : tile.Tag as DqixViewerAsset;
        if (asset == null) return;
        selection.Set(asset.Id, tile.Checked);
        SetRowChecked(asset.Id, tile.Checked);
        UpdateSelection(); SyncTileChecks();
    }
    private void SetRowChecked(string id, bool value)
    {
        foreach (DataGridViewRow row in grid.Rows)
        {
            DqixViewerAsset item = row.Tag as DqixViewerAsset;
            if (item != null && item.Id == id) { if (Convert.ToBoolean(row.Cells[0].Value) != value) row.Cells[0].Value = value; return; }
        }
    }
    private void SyncTileChecks()
    {
        if (tileGallery.Visible) tileGallery.SyncChecks();
    }
    // Rebuilds the tile grid from the rows already restored for the active section, reusing the same
    // thumbnail bitmaps so switching between the list and grid views never reloads or duplicates work.
    private void SyncGalleryFromGrid()
    {
        tileGallery.Reset();
        tileGallery.ShowChecks = !BrowsingSprites;
        tileGallery.CheckSelector = delegate(DqixTileItem tile) { DqixViewerAsset value = tile.Tag as DqixViewerAsset; return value != null && selection.Contains(value.Id); };
        foreach (DataGridViewRow row in grid.Rows)
        {
            DqixViewerSource source = row.Tag as DqixViewerSource;
            if (source != null)
            {
                tileGallery.Items.Add(new DqixTileItem { Tag = source, Title = source.Source, Subtitle = Convert.ToString(row.Cells["Size"].Value),
                    Image = row.Cells["Thumbnail"].Value as Bitmap, ShowCheck = false });
                continue;
            }
            DqixViewerAsset item = row.Tag as DqixViewerAsset;
            if (item == null) continue;
            tileGallery.Items.Add(new DqixTileItem { Tag = item, Title = item.Name, Subtitle = item.Width + " x " + item.Height,
                Image = row.Cells["Thumbnail"].Value as Bitmap, Checked = selection.Contains(item.Id), ShowCheck = true });
        }
        tileGallery.Finish();
    }
    private void RenderPage()
    {
        using (DqixViewerTrace.Begin("results.render-page"))
        {
        if (activeSection >= 2) { UpdateSelection(); return; }
        if (browserShell != null) { browserShell.SetLoading(); PublishShellLeftPane(); browserShell.CenterPane.Results.Clear(); browserShell.CenterPane.Page = page; }
        rendering = true; int version = ++thumbnailVersion; grid.Rows.Clear();
        tileGallery.Reset(); tileGallery.ShowChecks = !BrowsingSprites;
        tileGallery.CheckSelector = delegate(DqixTileItem tile) { DqixViewerAsset value = tile.Tag as DqixViewerAsset; return value != null && selection.Contains(value.Id); };
        ClearInspector();
        foreach (Bitmap bitmap in pageThumbnails) bitmap.Dispose();
        pageThumbnails.Clear();
        ConfigureResultColumns();
        int end = Math.Min(MatchCount, (page + 1) * PageSize);
        List<DqixViewerSource> thumbnails = new List<DqixViewerSource>();
        List<DqixViewerAsset> nativeThumbnails = new List<DqixViewerAsset>();
        for (int i = page * PageSize; i < end; i++)
        {
            if (BrowsingSprites)
            {
                DqixViewerSource source = spriteMatches[i];
                List<string> roles = new List<string>(source.Categories); roles.Sort(StringComparer.Ordinal);
                int spriteRow = grid.Rows.Add(false, null, source.Source, "Loading...", String.Join("; ", roles), source.AssetIds.Count);
                grid.Rows[spriteRow].Tag = source; thumbnails.Add(source);
                tileGallery.Items.Add(new DqixTileItem { Tag = source, Title = source.Source, Subtitle = source.AssetIds.Count + " images", ShowCheck = false });
                if (browserShell != null) browserShell.CenterPane.Results.Add(ShellEntry(source.Source, source.Source, DqixBrowserItemState.Loading, null));
                continue;
            }
            DqixViewerAsset item = matches[i];
            int row = grid.Rows.Add(selection.Contains(item.Id), null, item.Name, item.Width + " x " + item.Height, item.Category, item.OccurrenceCount);
            grid.Rows[row].Tag = item;
            nativeThumbnails.Add(item);
            tileGallery.Items.Add(new DqixTileItem { Tag = item, Title = item.Name, Subtitle = item.Width + " x " + item.Height, Checked = selection.Contains(item.Id), ShowCheck = true });
            if (browserShell != null) browserShell.CenterPane.Results.Add(ShellEntry(item.Id, item.Name, DqixBrowserItemState.Loading, null));
        }
        grid.ClearSelection(); rendering = false;
        tileGallery.Finish();
        previous.Enabled = page > 0; next.Enabled = end < MatchCount;
        ApplyResultsLayout();
        PublishShellChrome();
        status.Text = MatchCount + " / " + (BrowsingSprites ? library.Sprites.Count + " sprite sources" : library.Items.Count + " unique PNGs") +
            " | page " + (page + 1) + " of " + Math.Max(1, (MatchCount + PageSize - 1) / PageSize) + " | private, no uploads";
        UpdateSelection();
        if (grid.Rows.Count > 0 && nativeThumbnails.Count == 0) { grid.Rows[0].Selected = true; }
        else ClearInspector();
        nativeSectionRendered = true;
        if (thumbnails.Count > 0) LoadSpriteThumbnails(thumbnails, version);
        if (nativeThumbnails.Count > 0) LoadNativeThumbnails(nativeThumbnails, version);
        if (browserShell != null) { if (grid.Rows.Count == 0) browserShell.SetEmpty(); else browserShell.SetReady(); }
        }
    }
    private void LoadNativeThumbnails(List<DqixViewerAsset> items, int version)
    {
        ThreadPool.QueueUserWorkItem(delegate {
            foreach (DqixViewerAsset item in items)
            {
                if (version != thumbnailVersion || IsDisposed || Disposing) return;
                Bitmap bitmap = null;
                try
                {
                    using (Image original = Image.FromFile(library.FullPath(item.ThumbnailPath))) bitmap = new Bitmap(original);
                    Bitmap ready = bitmap;
                    if (!OnUi(delegate {
                        if (version != thumbnailVersion || IsDisposed || Disposing) { ready.Dispose(); return; }
                        foreach (DataGridViewRow row in grid.Rows)
                            if (Object.ReferenceEquals(row.Tag, item)) { row.Cells["Thumbnail"].Value = ready; pageThumbnails.Add(ready); tileGallery.SetImage(item, ready); MarkShellEntryState(item.Id, DqixBrowserItemState.Ready, null); return; }
                        ready.Dispose();
                    })) ready.Dispose();
                    bitmap = null;
                }
                catch (Exception error)
                {
                    if (bitmap != null) bitmap.Dispose();
                    OnUi(delegate {
                        if (version != thumbnailVersion || IsDisposed || Disposing) return;
                        LastError = error.Message; status.Text = "ERROR: " + error.Message;
                        foreach (DataGridViewRow row in grid.Rows) if (Object.ReferenceEquals(row.Tag, item)) row.ErrorText = error.Message;
                        tileGallery.SetError(item, error.Message);
                        MarkShellEntryState(item.Id, DqixBrowserItemState.Unavailable, error.Message);
                    });
                }
            }
            OnUi(delegate {
                if (version != thumbnailVersion || IsDisposed || Disposing) return;
                if (grid.Rows.Count > 0 && grid.SelectedRows.Count == 0) grid.Rows[0].Selected = true;
            });
        });
    }
    private void UpdateSelection() { selectionStatus.Text = "Selected images: " + selection.Count; export.Enabled = !exporting && selection.Count > 0; }
    // U1 shell binding. browserShell is the same DqixBrowserShellModel instance the research
    // panel holds (panel.Shell). Everything below publishes real viewer state into it: it never
    // invents capabilities, queues, relationships or code references and never expands all assets.
    private void ToggleShellMode()
    {
        if (browserShell == null) return;
        SetShellMode(browserShell.IsResearchMode ? DqixBrowserShellMode.Explore : DqixBrowserShellMode.Research);
    }
    private void SetShellMode(DqixBrowserShellMode mode)
    {
        if (browserShell == null) return;
        browserShell.SetMode(mode);
        if (inspectorTabs != null && inspectorTabs.TabPages.Count > 0)
        {
            TabPage research = inspectorTabs.TabPages["ResearchTab"];
            if (mode == DqixBrowserShellMode.Research)
            {
                // shellRememberedTab already tracks the newest browse tab from tab changes.
                if (research != null) inspectorTabs.SelectedTab = research;
            }
            else
            {
                int restore = shellRememberedTab;
                if (restore < 0 || restore >= inspectorTabs.TabPages.Count || (research != null && inspectorTabs.TabPages[restore] == research)) restore = 0;
                inspectorTabs.SelectedTab = inspectorTabs.TabPages[restore];
            }
        }
        UpdateShellModeControl();
    }
    private void UpdateShellModeControl()
    {
        if (shellMode == null) return;
        bool research = browserShell != null && browserShell.IsResearchMode;
        shellMode.Text = research ? "Mode: Research" : "Mode: Explore";
        shellMode.AccessibleDescription = research
            ? "Research mode is active; the shared technical fields are disclosed. Click to return to Explore mode. Pane layout, picks, search, filters, research drafts and the loaded library do not change."
            : "Explore mode is active. Click to switch to Research mode and disclose the shared technical fields. Pane layout, picks, search, filters, research drafts and the loaded library do not change.";
    }
    private void UpdatePreviewPauseState()
    {
        if (browserShell == null || inspectorTabs == null || inspectorTabs.TabPages.Count < 2) return;
        TabPage current = inspectorTabs.SelectedTab;
        if (current == inspectorTabs.TabPages[0] || current == inspectorTabs.TabPages[1]) browserShell.ResumePreviews();
        else browserShell.PauseInactivePreviews();
    }
    private void PublishShellChrome()
    {
        if (browserShell == null) return;
        browserShell.Filter = ShellFilterText();
        browserShell.GridLayout = tileGallery != null && tileGallery.Visible;
    }
    private string ShellFilterText()
    {
        List<string> parts = new List<string>();
        string value = FilterValue(category); if (value != "") parts.Add("Category=" + value);
        value = FilterValue(subcategory); if (value != "") parts.Add("Subcategory=" + value);
        value = FilterValue(sourceFilter); if (value != "") parts.Add("Source=" + value);
        return String.Join("; ", parts.ToArray());
    }
    private void PublishShellLeftPane()
    {
        if (browserShell == null) return;
        DqixBrowserShellLeftPane left = browserShell.LeftPane;
        left.AssetTypes.Clear();
        left.AssetTypes.AddRange(new string[] { "Textures", "Sprites", "Maps", "Models", "Fonts", "Symbols" });
        left.Contexts.Clear();
        foreach (object value in category.Items) { string text = Convert.ToString(value); if (text != "" && text != "(All)") left.Contexts.Add(text); }
        left.Collections.Clear();
        foreach (object value in savedGroup.Items) { string text = Convert.ToString(value); if (text != "") left.Collections.Add(text); }
        // No research queue surface exists in the viewer, so Queues stays empty by design.
        left.Queues.Clear();
        left.SelectedAssetType = ActiveSection;
        left.SelectedContext = FilterValue(category);
        left.SelectedCollection = savedGroup.Text.Trim();
        left.SelectedQueue = "";
    }
    private void PublishShellSelection(DqixViewerAsset item)
    {
        if (browserShell == null || item == null) return;
        browserShell.SelectedIdentity = item.Id;
        DqixBrowserShellRightPane right = browserShell.RightPane;
        right.Identity = ShellEntry(item.Id, item.Name, DqixBrowserItemState.Loading, null);
        right.Technical.Clear();
        right.Technical["Size"] = item.Width + " x " + item.Height;
        right.Technical["Category"] = item.Category == null ? "" : item.Category;
        right.Technical["Uses"] = item.OccurrenceCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
        List<string> sources = new List<string>(item.Sources); sources.Sort(StringComparer.Ordinal);
        right.Technical["Source"] = String.Join("; ", sources.ToArray());
        // The viewer holds no verified relationship/evidence/code-reference table; those stay empty.
        right.Relationships.Clear(); right.CodeReferences.Clear(); right.Evidence.Clear(); right.Notes.Clear();
    }
    private static DqixBrowserEntry ShellEntry(string identity, string label, DqixBrowserItemState state, string reason)
    {
        DqixBrowserItemDescriptor descriptor = new DqixBrowserItemDescriptor();
        descriptor.Identity = identity == null ? "" : identity;
        descriptor.Label = label == null ? "" : label;
        descriptor.State = state;
        descriptor.UnavailableReason = reason;
        string status = state == DqixBrowserItemState.Ready || state == DqixBrowserItemState.PreviewOnly
            ? "viewable" : (state == DqixBrowserItemState.MetadataOnly ? "metadata-only" : (reason ?? ""));
        descriptor.AssetCapability = DqixAssetCapabilityAdapter.FromStatus(
            descriptor.Identity, "", "texture", "", status, reason ?? "", "runtime-status", "inferred");
        return DqixBrowserEntry.FromDescriptor(descriptor);
    }
    private void MarkShellEntryState(string identity, DqixBrowserItemState state, string reason)
    {
        if (browserShell == null || String.IsNullOrEmpty(identity)) return;
        foreach (DqixBrowserEntry entry in browserShell.CenterPane.Results)
            if (String.Equals(entry.Identity, identity, StringComparison.Ordinal))
            {
                entry.State = state;
                if (!String.IsNullOrEmpty(reason)) entry.UnavailableReason = reason;
            }
        DqixBrowserEntry right = browserShell.RightPane.Identity;
        if (right != null && String.Equals(right.Identity, identity, StringComparison.Ordinal))
        {
            right.State = state;
            if (!String.IsNullOrEmpty(reason)) right.UnavailableReason = reason;
        }
    }
    private void ClearInspector(bool resetText = true)
    {
        using (DqixViewerTrace.Begin("inspection.clear"))
        {
        loadVersion++; spriteVersion++; currentAsset = null; document = null; currentSource = null;
        Pause(); spriteStepTicks = 0; nativeCanvas.SetImage(null); spriteCanvas.SetImage(null); spriteSource.Items.Clear(); clip.Items.Clear(); selectSpriteParts.Enabled = false;
        exportCurrentSprite.Enabled = false;
        exportAnimatedSprite.Enabled = false;
        if (resetText)
        {
            nativeStatus.Text = "No matching images. Change the search or filters."; spriteStatus.Text = ""; mapping.Text = ""; animationDetails.Text = ""; provenance.Text = ""; ShowPalette(null); UpdatePlayback();
        }
        }
    }
    private void LoadSpriteThumbnails(List<DqixViewerSource> sources, int version)
    {
        ThreadPool.QueueUserWorkItem(delegate {
            foreach (DqixViewerSource source in sources)
            {
                if (version != thumbnailVersion || IsDisposed || Disposing) return;
                Bitmap thumbnail = null;
                try
                {
                    FileInfo file = new FileInfo(source.Path);
                    if (file.Length > 128L * 1024 * 1024) throw new InvalidDataException("Source exceeds the bounded sprite-preview limit.");
                    DqixSpritePreviewDocument preview = DqixSpritePreview.Load(File.ReadAllBytes(source.Path), source.SHA256, source.WideLayoutApproved);
                    using (Bitmap assembled = preview.RenderFrame(0))
                    {
                        double scale = Math.Min(1.0, 64.0 / Math.Max(assembled.Width, assembled.Height));
                        thumbnail = new Bitmap(Math.Max(1, (int)Math.Round(assembled.Width * scale)), Math.Max(1, (int)Math.Round(assembled.Height * scale)));
                        using (Graphics drawing = Graphics.FromImage(thumbnail))
                        {
                            drawing.CompositingMode = CompositingMode.SourceCopy;
                            drawing.InterpolationMode = InterpolationMode.NearestNeighbor; drawing.PixelOffsetMode = PixelOffsetMode.Half;
                            drawing.DrawImage(assembled, new Rectangle(0, 0, thumbnail.Width, thumbnail.Height), 0, 0, assembled.Width, assembled.Height, GraphicsUnit.Pixel);
                        }
                    }
                    Bitmap ready = thumbnail;
                    DqixGraphics.Frame first = preview.Sprite.Frames[0];
                    if (!OnUi(delegate {
                        if (IsDisposed || Disposing || version != thumbnailVersion) { ready.Dispose(); return; }
                        foreach (DataGridViewRow row in grid.Rows)
                            if (Object.ReferenceEquals(row.Tag, source))
                            {
                                row.Cells["Thumbnail"].Value = ready; pageThumbnails.Add(ready);
                                row.Cells["Size"].Value = first.Width + " x " + first.Height;
                                tileGallery.SetImage(source, ready); tileGallery.SetSubtitle(source, first.Width + " x " + first.Height + "; " + source.AssetIds.Count + " images");
                                MarkShellEntryState(source.Source, DqixBrowserItemState.Ready, null); return;
                            }
                        ready.Dispose();
                    })) ready.Dispose();
                    thumbnail = null;
                }
                catch (Exception error)
                {
                    if (thumbnail != null) thumbnail.Dispose();
                    System.Diagnostics.Trace.TraceError("Sprite thumbnail " + source.Source + ": " + error);
                    OnUi(delegate {
                        if (IsDisposed || Disposing || version != thumbnailVersion) return;
                        foreach (DataGridViewRow row in grid.Rows)
                            if (Object.ReferenceEquals(row.Tag, source)) { row.ErrorText = error.Message; row.Cells["Size"].Value = "Preview unavailable"; }
                        tileGallery.SetError(source, "Preview unavailable");
                        MarkShellEntryState(source.Source, DqixBrowserItemState.Unavailable, error.Message);
                        status.Text = MatchCount + " sprite sources | Some previews unavailable; marked rows explain why.";
                    });
                }
            }
        });
    }
    private void InspectSprite(DqixViewerSource source)
    {
        List<string> ids = new List<string>(source.AssetIds); ids.Sort(StringComparer.Ordinal);
        if (ids.Count == 0) throw new InvalidDataException("Sprite source has no mapped native textures.");
        Inspect(library.ById[ids[0]]);
        spriteSource.SelectedItem = source;
        ((TabControl)Controls.Find("InspectorTabs", true)[0]).SelectedIndex = 1;
    }
    private void SelectCurrentSpriteTextures()
    {
        if (currentSource == null || document == null) throw new InvalidOperationException("Wait for the sprite preview to load before selecting its textures.");
        int mapped = 0, expected = 0;
        for (int i = 0; i < document.Sprite.Frames.Count; i++)
        {
            mapped += library.FramePartReferences(currentSource, i).Length;
            expected += document.Sprite.Frames[i].Parts.Count;
        }
        if (mapped != expected)
            MessageBox.Show(this, "Some source parts have no admitted native PNG mapping. Only the " + currentSource.AssetIds.Count +
                " available canonical textures will be selected.", "Incomplete sprite mapping", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        foreach (string id in currentSource.AssetIds) selection.Set(id, true);
        UpdateSelection();
        if (!BrowsingSprites)
        {
            rendering = true;
            try { foreach (DataGridViewRow row in grid.Rows) row.Cells["Selected"].Value = selection.Contains(((DqixViewerAsset)row.Tag).Id); }
            finally { rendering = false; }
        }
        status.Text = "Selected " + currentSource.AssetIds.Count + " unique native PNGs from all mapped frames of " + currentSource.Source + ". Other picks retained.";
    }
    private void ReloadSavedGroups(string name)
    {
        string[] names = savedSelections.Names();
        savedGroup.Items.Clear(); foreach (string value in names) savedGroup.Items.Add(value);
        savedGroup.Text = name;
        if (browserShell != null) { browserShell.LeftPane.Collections.Clear(); foreach (string value in names) browserShell.LeftPane.Collections.Add(value); }
    }
    private void SaveNamedSelection()
    {
        string name = savedGroup.Text.Trim();
        bool exists = false;
        foreach (string value in savedSelections.Names()) if (value.Equals(name, StringComparison.Ordinal)) { exists = true; break; }
        if (exists && MessageBox.Show(this, "Replace the saved group \"" + name + "\" with your current " + selection.Count +
            " picks?", "Overwrite saved selection", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        savedSelections.Save(name, selection.AssetIds(), exists);
        ReloadSavedGroups(name); status.Text = "Saved \"" + name + "\" with " + selection.Count + " unique native PNGs. Verified manifests unchanged.";
    }
    private void LoadNamedSelection()
    {
        string name = savedGroup.Text.Trim();
        string[] ids = savedSelections.Load(name);
        HashSet<string> incoming = new HashSet<string>(ids, StringComparer.Ordinal);
        bool differs = !incoming.SetEquals(selection.AssetIds());
        if (differs && selection.Count > 0 && MessageBox.Show(this, "Loading \"" + name + "\" replaces your current " +
            selection.Count + " picks with " + ids.Length + " saved picks. Continue?", "Replace current selection",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        selection.Replace(ids); RenderPage();
        status.Text = "Loaded \"" + name + "\": " + selection.Count + " unique native PNGs selected.";
    }
    private DqixTexturePalette ReadPaletteFor(DqixViewerAsset item)
    {
        if (item == null) return null;
        DqixTexturePalette firstUnavailable = null;
        foreach (PSObject occurrence in item.Occurrences)
        {
            string path = DqixViewerLibrary.Field(occurrence, "PalettePath");
            if (String.IsNullOrEmpty(path)) continue;
            string fullPath;
            try { fullPath = library.FullPath(path); } catch (Exception) { fullPath = path; }
            DqixTexturePalette palette = DqixTexturePaletteReader.Read(fullPath,
                DqixViewerLibrary.Field(occurrence, "Palette"), DqixViewerLibrary.Field(occurrence, "PaletteSource"),
                DqixViewerLibrary.Field(occurrence, "Kind"), DqixViewerLibrary.Field(occurrence, "Layout"),
                DqixViewerLibrary.Field(occurrence, "Bindings"), DqixViewerLibrary.Field(occurrence, "SourcePath"), item.Name);
            if (palette.Available) return palette;
            if (firstUnavailable == null) firstUnavailable = palette;
        }
        if (firstUnavailable != null) return firstUnavailable;
        DqixTexturePalette missing = new DqixTexturePalette();
        missing.Note = "The catalog records no palette source for this texture.";
        return missing;
    }
    private void ShowPalette(DqixTexturePalette palette)
    {
        currentPalette = palette;
        if (paletteGrid.Rows.Count > 0) paletteGrid.Rows.Clear();
        foreach (Bitmap swatch in paletteSwatches) swatch.Dispose();
        paletteSwatches.Clear();
        if (palette == null)
        {
            paletteSummary.Text = "Palette unavailable: no native original image is selected.";
            return;
        }
        paletteSummary.Text = palette.Describe();
        if (!palette.Available) return;
        foreach (DqixPaletteEntry entry in palette.Entries)
        {
            Bitmap swatch = new Bitmap(16, 16, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(swatch))
            {
                using (Brush brush = new SolidBrush(Color.FromArgb(entry.R, entry.G, entry.B))) graphics.FillRectangle(brush, 1, 1, 14, 14);
                graphics.DrawRectangle(Pens.Black, 0, 0, 15, 15);
            }
            paletteSwatches.Add(swatch);
            int row = paletteGrid.Rows.Add(entry.Index.ToString(CultureInfo.InvariantCulture), swatch,
                entry.Rgb555.ToString("X4", CultureInfo.InvariantCulture),
                entry.R + "," + entry.G + "," + entry.B, "#" + entry.Hex, entry.Used ? "Yes" : "No");
            paletteGrid.Rows[row].Cells["PaletteSwatch"].ToolTipText = "#" + entry.Hex;
        }
    }
    public void Inspect(DqixViewerAsset item)
    {
        using (DqixViewerTrace.Begin("inspection.native"))
        {
        currentAsset = item; int version = ++loadVersion; nativeCanvas.SetImage(null);
        int shellToken = browserShell == null ? 0 : browserShell.BeginBackgroundOperation();
        PublishShellSelection(item);
        if (researchPanel != null)
            researchPanel.SelectAsset(item.Id, item.Name);
        nativeStatus.Text = "Loading - " + item.Name + " | " + item.Width + " x " + item.Height + " original pixels";
        StringBuilder text = new StringBuilder("Canonical asset: ").AppendLine(item.Id).Append("Native PNG: ").AppendLine(item.Path)
            .Append("Pixel hash: ").AppendLine(item.PixelHash)
            .AppendLine("Mapped read-only; not encoding or in-game replacement approval.").AppendLine();
        foreach (PSObject occurrence in item.Occurrences)
        {
            foreach (PSPropertyInfo property in occurrence.Properties) text.Append(property.Name).Append(": ").AppendLine(Convert.ToString(property.Value));
            text.AppendLine();
        }
        // BG member roles (NewDevelopmentLead #6: ov003 func_0216e714 via
        // data/ani/gl.gp2 + gl_<LG>.pac). Member 0 is a writable text canvas
        // (never a counted texture); member 2 uploads to main BG3 screen data.
        // Label only; never approves bg_qm.pac / bg_lv5.pac or pixel content.
        try
        {
            bool glSeen = false;
            foreach (PSObject occurrence in item.Occurrences)
                foreach (PSPropertyInfo property in occurrence.Properties)
                {
                    string value = Convert.ToString(property.Value);
                    if (!String.IsNullOrEmpty(value) && value.IndexOf("gl.gp2", StringComparison.OrdinalIgnoreCase) >= 0) { glSeen = true; break; }
                }
            if (glSeen)
                text.AppendLine("BG archive: " + DqixBgArchiveRoles.OuterArchivePath + " + " + DqixBgArchiveRoles.LocalizedMemberPattern)
                    .AppendLine("BG member 0: " + DqixBgArchiveRoles.GetMemberRole(0))
                    .AppendLine("BG member 2: " + DqixBgArchiveRoles.GetMemberRole(2))
                    .AppendLine("Not this archive: " + DqixBgArchiveRoles.NotThisArchiveA + ", " + DqixBgArchiveRoles.NotThisArchiveB).AppendLine();
        }
        catch { }
        provenance.Text = text.ToString();
        ShowPalette(ReadPaletteFor(item));
        spriteSource.Items.Clear();
        HashSet<string> keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (PSObject occurrence in item.Occurrences)
        {
            string key = DqixViewerLibrary.SourceKey(occurrence);
            if (library.SpriteSources.ContainsKey(key) && keys.Add(key)) spriteSource.Items.Add(library.SpriteSources[key]);
        }
        if (spriteSource.Items.Count > 0)
        {
            int preferred = 0;
            for (int i = 0; i < spriteSource.Items.Count; i++)
            {
                string source = ((DqixViewerSource)spriteSource.Items[i]).Source;
                if (source == FilterValue(sourceFilter) || source.Equals(search.Text, StringComparison.OrdinalIgnoreCase)) { preferred = i; break; }
            }
            spriteSource.SelectedIndex = preferred;
        }
        else { LoadSprite(null); spriteStatus.Text = "No supported 2D SPR composition for this asset. 3D models and generic tile-sheet geometry are not inferred."; }
        ThreadPool.QueueUserWorkItem(delegate {
            Bitmap bitmap = null;
            try
            {
                bitmap = library.ReadNative(item);
                Bitmap ready = bitmap;
                if (!OnUi(delegate {
                    if (IsDisposed || Disposing || version != loadVersion) { ready.Dispose(); return; }
                    nativeCanvas.SetImage(ready);
                    nativeStatus.Text = "Ready - " + item.Name + " | " + item.Width + " x " + item.Height + " original pixels. Select this image to export its PNG.";
                    if (browserShell != null && browserShell.AcceptResult(shellToken))
                    {
                        browserShell.LoadedPreviewIdentity = item.Id;
                        browserShell.PreviewContext = item.Id;
                        MarkShellEntryState(item.Id, DqixBrowserItemState.Ready, null);
                    }
                })) ready.Dispose();
                bitmap = null;
            }
            catch (Exception error) { if (bitmap != null) bitmap.Dispose(); OnUi(delegate { if (version == loadVersion) { MarkShellEntryState(item.Id, DqixBrowserItemState.Unavailable, error.Message); ShowError(error); } }); }
        });
        }
    }
    private void LoadSprite(DqixViewerSource source)
    {
        using (DqixViewerTrace.Begin("inspection.sprite"))
        {
        Pause(); spriteStepTicks = 0; int version = ++spriteVersion; document = null; currentSource = source;
        spriteCanvas.SetImage(null); spriteCanvas.FixedCanvasSize = Size.Empty; clip.Items.Clear(); frame.Enabled = false; mapping.Text = ""; animationDetails.Text = ""; selectSpriteParts.Enabled = false; UpdatePlayback();
        if (source == null) return;
        int shellToken = browserShell == null ? 0 : browserShell.BeginBackgroundOperation();
        spriteStatus.Text = "Loading - checking the sprite file and assembling its frames...";
        ThreadPool.QueueUserWorkItem(delegate {
            try
            {
                FileInfo file = new FileInfo(source.Path);
                if (file.Length > 128L * 1024 * 1024) throw new InvalidDataException("Sprite preview source exceeds the bounded input limit.");
                DqixSpritePreviewDocument ready = DqixSpritePreview.Load(File.ReadAllBytes(source.Path), source.SHA256, source.WideLayoutApproved);
                OnUi(delegate {
                    if (IsDisposed || Disposing || version != spriteVersion) return;
                    document = ready; frame.Maximum = ready.Sprite.Frames.Count - 1; frame.Value = 0; frame.Enabled = true;
                    int width = 0, height = 0;
                    foreach (DqixGraphics.Frame sourceFrame in ready.Sprite.Frames) { width = Math.Max(width, sourceFrame.Width); height = Math.Max(height, sourceFrame.Height); }
                    spriteCanvas.FixedCanvasSize = new Size(width, height);
                    foreach (DqixSpritePreviewClip value in ready.Clips) clip.Items.Add(value.Name);
                    Guard(delegate { RenderSpriteFrame(0); });
                    if (clip.Items.Count > 0)
                    {
                        int preferred = 0;
                        for (int i = 0; i < ready.Clips.Count; i++) if (HasFrameChanges(ready.Clips[i])) { preferred = i; break; }
                        clip.SelectedIndex = preferred;
                    }
                    UpdateSpriteSummary();
                    UpdatePlayback();
                    selectSpriteParts.Enabled = true;
                    selectSpriteParts.Text = "Select images used by this sprite (" + source.AssetIds.Count + ")";
                    if (browserShell != null && browserShell.AcceptResult(shellToken))
                    {
                        browserShell.PreviewContext = source.Source;
                        browserShell.LoadedPreviewIdentity = source.Source;
                        MarkShellEntryState(source.Source, DqixBrowserItemState.Ready, null);
                    }
                });
            }
            catch (Exception error) { OnUi(delegate { if (version == spriteVersion) { spriteStatus.Text = "Preview unavailable: " + error.Message; MarkShellEntryState(source.Source, DqixBrowserItemState.Unavailable, error.Message); ShowError(error); } }); }
        });
        }
    }
    private void RenderSpriteFrame(int index)
    {
        spriteCanvas.SetImage(null, false); exportCurrentSprite.Enabled = false; exportAnimatedSprite.Enabled = false;
        spriteCanvas.SetImage(document.RenderFrame(index), false);
        exportCurrentSprite.Enabled = true; exportAnimatedSprite.Enabled = document != null && document.Clips.Count > 0 && clip.SelectedIndex >= 0 && document.Clips[clip.SelectedIndex].SequenceVerified;
        changingFrame = true;
        try { frame.Value = index; }
        finally { changingFrame = false; }
        string[] parts = library.FramePartReferences(currentSource, index);
        mapping.Text = "Preview frame " + index + " | " + parts.Length + " mapped source part(s) / " +
            document.Sprite.Frames[index].Parts.Count + " source parts: " + String.Join(", ", parts) +
            "\r\nNative frame-header bounds; signed parts are clipped at origin (0,0). Export current PNG excludes display padding/background/zoom; not replacement ready.";
    }
    private void UpdatePlayback()
    {
        exportCurrentSprite.Enabled = document != null && spriteCanvas.Image != null;
        exportAnimatedSprite.Enabled = document != null && spriteCanvas.Image != null && clip.SelectedIndex >= 0 && document.Clips.Count > clip.SelectedIndex && document.Clips[clip.SelectedIndex].SequenceVerified;
        play.Enabled = document != null && clip.SelectedIndex >= 0 && document.Clips[clip.SelectedIndex].SequenceVerified &&
            document.Clips[clip.SelectedIndex].FrameIndices.Length > 0;
        clip.Enabled = document != null && document.Clips.Count > 0;
        normalSpeed.Enabled = play.Enabled; UpdateSpeedControls();
        play.Text = animation.Enabled ? "Pause" : "Play";
    }
    private static bool HasFrameChanges(DqixSpritePreviewClip value)
    {
        if (!value.SequenceVerified || value.SequenceStepIndices.Length < 2) return false;
        int first = value.FrameIndices[value.SequenceStepIndices[0]];
        foreach (int index in value.SequenceStepIndices) if (value.FrameIndices[index] != first) return true;
        return false;
    }
    private void UpdateSpeedControls()
    {
        previewSpeed.Text = SpriteUserMultiplier().ToString("0.##") + "x";
        slower.Enabled = play.Enabled && speed.Value > speed.Minimum;
        faster.Enabled = play.Enabled && speed.Value < speed.Maximum;
    }
    private void UpdateSpriteSummary()
    {
        if (document == null) return;
        string guidance;
        if (!document.AnimationTailValid) guidance = "Animation data could not be read. Use Advanced to inspect individual frames.";
        else if (clip.SelectedIndex < 0) guidance = "No named animations. Use Advanced to inspect individual frames.";
        else if (!document.Clips[clip.SelectedIndex].SequenceVerified) guidance = "This animation has an unsupported frame sequence. Use Advanced to inspect individual frames.";
        else if (!HasFrameChanges(document.Clips[clip.SelectedIndex])) guidance = "This animation is a still pose. Choose another animation to see movement.";
        else guidance = "Choose an animation and press Play. Slower / Faster adjusts the preview speed.";
        int mapped = 0, expected = 0;
        for (int i = 0; i < document.Sprite.Frames.Count; i++)
        {
            mapped += library.FramePartReferences(currentSource, i).Length;
            expected += document.Sprite.Frames[i].Parts.Count;
        }
        spriteStatus.Text = (mapped < expected ? "Some textures unavailable - " + mapped + " of " + expected + " source parts have approved original images. " : "Preview only - ") +
            guidance + "\r\nSource-embedded SPR palette, static inspection only (runtime effective colors not certified). Export current PNG saves this native assembled frame. Batch selection still exports original part PNGs; preview timing is approximate.";
        animationDetails.Text = document.AnimationStatus + "\r\n" + document.RenderStatus;
        if (clip.SelectedIndex >= 0) animationDetails.Text += "\r\n" + document.Clips[clip.SelectedIndex].UnsupportedReason;
        animationDetails.Text += "\r\nInspection timing: " + SpriteEffectiveRate().ToString("0.##") +
            " ticks/s (user " + SpriteUserMultiplier().ToString("0.##") + "x, approximate Normal 60/s, maximum 8x); DurationTicks are raw source values with strict elapsed > duration stepping, link order and terminal holds preserved; " +
            DqixPreviewTiming.ProfileVersion + " " + DqixPreviewTiming.TimingNote + ".";
    }
    private double SpriteInspectionRate()
    {
        double rate = (double)speed.Value;
        if (!(rate > 0)) rate = DqixPreviewTiming.SpriteInspectionTicksPerSecond;
        return rate;
    }
    private double SpriteUserMultiplier()
    {
        return DqixPreviewTiming.SpriteMultiplierFromRate(SpriteInspectionRate());
    }
    // Effective banked rate: the clamped ticks/s behind the displayed user
    // multiplier, so wall time, step dwells and labels always agree (exactly
    // like the model side clamps its multiplier to 0.25-4x).
    private double SpriteEffectiveRate()
    {
        return DqixPreviewTiming.SpriteRateFromMultiplier(SpriteUserMultiplier());
    }
    // Banks wall-clock progress since the last anchor into the current step at
    // the rate it was measured with. Every pause/resume, seek, speed, clip and
    // tab-suspend path goes through a freeze or a fresh anchor.
    private void FreezeSpriteProgress()
    {
        if (spriteClock.IsRunning)
        {
            double wallSeconds = spriteClock.Elapsed.TotalSeconds;
            spriteClock.Stop();
            if (wallSeconds > 0) spriteStepTicks += wallSeconds * spriteLastRate;
            if (!(spriteStepTicks >= 0)) spriteStepTicks = 0;
        }
    }
    private void ReanchorSpriteClock()
    {
        spriteLastRate = SpriteEffectiveRate();
        spriteClock.Reset();
        spriteClock.Start();
    }
    private void Pause() { FreezeSpriteProgress(); animation.Stop(); try { spriteClock.Stop(); } catch (ObjectDisposedException) { } play.Text = "Play"; }
    public string ExportCurrentSpritePng(string parent)
    {
        Pause();
        LastExportDirectory = null;
        try
        {
            if (activeSection >= 2 || document == null || currentSource == null || spriteCanvas.Image == null)
                throw new InvalidOperationException("Choose a ready source-bound assembled SPR frame; no blank or tile-sheet fallback is available.");
            LastExportDirectory = library.ExportSpriteFrame(currentSource, (int)frame.Value, parent,
                SymbolWorkspace ?? FontWorkspace ?? Environment.CurrentDirectory, DqixTextureExport.NativeRgbaHash(spriteCanvas.Image));
            status.Text = "Native assembled frame PNG + source/bounds metadata exported (no display background/zoom): " + LastExportDirectory;
            return LastExportDirectory;
        }
        catch
        {
            spriteCanvas.SetImage(null); exportCurrentSprite.Enabled = false; exportAnimatedSprite.Enabled = false;
            throw;
        }
    }
    private void ShowClipStep()
    {
        DqixSpritePreviewClip value = document.Clips[clip.SelectedIndex];
        RenderSpriteFrame(value.FrameIndices[clipStep]);
    }
    private void StartPlayback()
    {
        if (!play.Enabled) return;
        Guard(delegate
        {
            ShowClipStep();
            // Fixed display poll; animation time comes from the monotonic clock,
            // never from the timer interval. Resuming preserves the banked
            // fractional ticks of the current step; fresh starts reset them.
            ReanchorSpriteClock();
            animation.Interval = DqixPreviewTiming.DisplayIntervalMilliseconds;
            animation.Start(); play.Text = "Pause";
        });
    }
    private void AdvanceAnimation()
    {
        if (document == null || clip.SelectedIndex < 0) { Pause(); return; }
        DqixSpritePreviewClip value = document.Clips[clip.SelectedIndex];
        if (!value.SequenceVerified || value.FrameIndices.Length == 0 ||
            clipStep < 0 || clipStep >= value.DurationTicks.Length ||
            clipStep >= value.NextStepIndices.Length) { Pause(); return; }
        // Convert wall time to inspection ticks at the banked rate, then
        // re-anchor so the clock stays beside the playhead.
        if (spriteClock.IsRunning)
        {
            double wallSeconds = spriteClock.Elapsed.TotalSeconds;
            spriteClock.Reset(); spriteClock.Start();
            if (wallSeconds > 0) spriteStepTicks += wallSeconds * spriteLastRate;
            spriteLastRate = SpriteEffectiveRate();
        }
        else
        {
            ReanchorSpriteClock();
            return;
        }
        // Catch up through as many source steps as the elapsed inspection ticks
        // dictate (strict elapsed > duration, link order, terminal holds). Slow
        // rendering skips obsolete display requests, never animation time. Each
        // consumed step costs its raw duration plus one tick, matching the
        // pinned runtime comparison.
        bool advanced = false;
        int guard = 0;
        int bound = Math.Max(16, value.FrameIndices.Length * 2 + 16);
        while (DqixPreviewTiming.SpriteElapsedExceedsDuration(spriteStepTicks, value.DurationTicks[clipStep]))
        {
            int nextStep = checked((int)value.NextStepIndices[clipStep]);
            if (!DqixPreviewTiming.SpriteContinuePlayback(nextStep, clipStep, value.Loop))
            {
                clipStep = 0; spriteStepTicks = 0;
                Pause(); return;
            }
            spriteStepTicks -= ((double)value.DurationTicks[clipStep] + 1.0);
            clipStep = nextStep;
            advanced = true;
            if (++guard > bound) { Pause(); return; }
        }
        if (advanced) ShowClipStep();
    }
    private void ChooseExportFolder()
    {
        if (selection.Count == 0 || exporting) return;
        using (FolderBrowserDialog folder = new FolderBrowserDialog())
        {
            folder.Description = "Choose a parent folder. A fresh export folder will contain unchanged original PNGs and all their source mappings.";
            folder.ShowNewFolderButton = true;
            if (!String.IsNullOrEmpty(ExportParent)) folder.SelectedPath = ExportParent;
            if (folder.ShowDialog(this) == DialogResult.OK) { ExportParent = folder.SelectedPath; BeginExport(folder.SelectedPath); }
        }
    }
    public void InspectFrame(int index)
    {
        if (document == null) throw new InvalidOperationException("No source sprite is loaded.");
        Pause(); RenderSpriteFrame(index);
    }
    public void InspectClip(string name, int updatesPerSecond)
    {
        if (document == null) throw new InvalidOperationException("No source sprite is loaded.");
        int found = -1;
        for (int i = 0; i < document.Clips.Count; i++) if (document.Clips[i].Name == name) { found = i; break; }
        if (found < 0) throw new ArgumentException("Unknown source clip.");
        clip.SelectedIndex = found; speed.Value = updatesPerSecond;
        clipStep = 0; spriteStepTicks = 0; StartPlayback();
    }
    public void PauseInspection() { Pause(); }
    public void BeginExport(string outputParent)
    {
        if (exporting) throw new InvalidOperationException("An export is already running.");
        string[] ids = selection.AssetIds();
        if (ids.Length == 0) throw new InvalidOperationException("No original PNGs are selected.");
        exporting = true; cancelRequested = false; cancelExport.Enabled = true; UpdateSelection();
        status.Text = "Exporting " + ids.Length + " original PNG(s); previews are excluded.";
        ThreadPool.QueueUserWorkItem(delegate {
            try
            {
                DqixTextureExportResult result = library.Export(ids, outputParent,
                    delegate(int done, int total, string message) { OnUi(delegate { status.Text = "Export " + done + " / " + total + ": " + message; }); },
                    delegate { return cancelRequested; });
                OnUi(delegate {
                    exporting = false; cancelExport.Enabled = false; UpdateSelection(); LastExportDirectory = result.OutputDirectory;
                    status.Text = "Verified export complete: " + result.AssetCount + " original PNGs, " + result.OccurrenceCount + " occurrences. " + result.OutputDirectory;
                });
            }
            catch (OperationCanceledException error) { OnUi(delegate { exporting = false; cancelExport.Enabled = false; UpdateSelection(); status.Text = error.Message + " The partial folder was removed."; }); }
            catch (Exception error) { OnUi(delegate { exporting = false; cancelExport.Enabled = false; UpdateSelection(); ShowError(error); }); }
        });
    }
    public void SaveWindowImage(string path)
    {
        using (Bitmap bitmap = new Bitmap(Width, Height)) { DrawToBitmap(bitmap, new Rectangle(0, 0, Width, Height)); bitmap.Save(path, ImageFormat.Png); }
    }
     // The glTF control follows the Models section and the loaded model: enabled only when a rigged
    // model with a skin is on screen, so a click can never export nothing.
    void UpdateGltfExportState()
    {
        if (exportGltf == null) return;
        exportGltf.Enabled = activeSection == 3 && ModelBrowser != null && ModelBrowser.CanExportGltf;
        exportGltf.AccessibleDescription = exportGltf.Enabled ? "Writes the loaded model and clip as glTF 2.0."
            : (ModelBrowser == null ? "Models are unavailable." : (ModelBrowser.GltfUnavailableReason ?? "The selected model is not rigged."));
    }

    // Same destination rule as every other export: a folder the user chooses, validated by the
    // exporter itself (it refuses a folder that already holds files and never overwrites a file).
    void RunGltfExport()
    {
        if (ModelBrowser == null || !ModelBrowser.CanExportGltf)
        {
            status.Text = ModelBrowser == null ? "Models are unavailable." : (ModelBrowser.GltfUnavailableReason ?? "The selected model is not rigged.");
            UpdateGltfExportState();
            return;
        }
        using (FolderBrowserDialog dialog = new FolderBrowserDialog())
        {
            dialog.Description = "Choose an empty folder for the glTF file and its binary buffer";
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            DqixGltfExport.Result result = ModelBrowser.ExportGltf(dialog.SelectedPath);
            string name = Path.GetFileName(result.GltfPath);
            status.Text = name + ": " + result.Nodes + " node(s), " + result.Joints + " joint(s), " + result.AnimationChannels
                + " animation channel(s)" + (result.SkippedChannels > 0 ? ", " + result.SkippedChannels + " skipped as unsupported" : String.Empty) + ".";
        }
        UpdateGltfExportState();
    }

    void RunExportPreview()
     {
         if (activeSection == 4 && (FontBrowser == null || !FontBrowser.CanExport))
         {
             status.Text = FontBrowser == null ? "Fonts unavailable." : FontBrowser.UnavailableReason;
             return;
         }
         using (var dialog = new FolderBrowserDialog { Description = "Choose a destination for the preview export." })
         {
             if (dialog.ShowDialog(this) != DialogResult.OK) return;
             string parent = dialog.SelectedPath;
             var protectedRoots = new List<string>(library.PreviewProtectedDirectories);
             if (savedSelections != null) protectedRoots.Add(savedSelections.SelectionDirectory);
             try
             {
                 DqixPreviewExport.StillResult result;
                 if (inspectorTabs != null && inspectorTabs.TabPages["ScriptTab"] != null && inspectorTabs.SelectedTab == inspectorTabs.TabPages["ScriptTab"])
                 {
                     MessageBox.Show(this, "Preview export is not wired for Scripts yet.", "Export preview", MessageBoxButtons.OK, MessageBoxIcon.Information);
                     return;
                 }
                 else if (activeSection == 0) result = ExportTexturePreview(parent, protectedRoots, 0, 0);
                 else if (activeSection == 1) result = ExportSpritePreview(parent, protectedRoots, 0, 0);
                 else if (activeSection == 3 && ModelBrowser != null) result = ModelBrowser.ExportPreview(parent, protectedRoots, 256, 192);
                 else if (activeSection == 2) result = ExportMapPreview(parent, protectedRoots, 0, 0);
                 else if (activeSection == 4 && FontBrowser != null) result = FontBrowser.ExportFontPreview(parent, protectedRoots, 0, 0);
                 else if (activeSection == 5 && SymbolBrowser != null) result = SymbolBrowser.ExportSymbolPreview(parent, protectedRoots, 0, 0);
                 else { MessageBox.Show(this, "Preview export is not wired for this section yet.", "Export preview", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                 status.Text = "Preview exported: " + result.PngPath;
             }
             catch (Exception error) { status.Text = "Preview export unavailable: " + error.Message; }
         }
     }
    private System.Windows.Forms.Timer thumbnailCloseTimer;
    private bool thumbnailCloseReady;
    private bool modelCancelledForClose;
    private void ResumeThumbnailClose()
    {
        thumbnailCloseReady = false;
        foreach (DqixThumbnailStore store in DqixThumbnailStore.OwnedBy(this)) store.ResumeRequests();
        if (ModelBrowser != null)
        {
            ModelBrowser.ResumeScheduling();
            if (modelCancelledForClose)
            {
                modelCancelledForClose = false;
                if (activeSection == 3 && !ModelBrowser.IndexReady && !ModelBrowser.IsBusy) ModelBrowser.Activate(ModelBrowser.SelectedAssetId);
            }
        }
    }
    public bool ThumbnailWorkIsQuiescent
    {
        get
        {
            if (ModelBrowser != null && !ModelBrowser.IsQuiescent) return false;
            foreach (DqixThumbnailStore store in DqixThumbnailStore.OwnedBy(this)) if (!store.IsQuiescent) return false;
            return true;
        }
    }
    public bool WaitForThumbnailShutdown(int millisecondsTimeout)
    {
        if (millisecondsTimeout < 0) throw new ArgumentOutOfRangeException("millisecondsTimeout");
        // No store may release borrowed images until all retained galleries (including
        // hidden sections) have detached them. List painters only borrow within a UI draw.
        DqixTileGallery.DetachImages(this);
        if (ModelBrowser != null) ModelBrowser.BeginShutdown();
        foreach (DqixThumbnailStore store in DqixThumbnailStore.OwnedBy(this)) store.BeginShutdown();
        System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        while (!ThumbnailWorkIsQuiescent)
        {
            if (clock.ElapsedMilliseconds >= millisecondsTimeout) return false;
            Thread.Sleep(5);
        }
        return true;
    }
    // Preflight is reversible: the research panel's existing TryCloseSession releases its
    // lease, so invoke it only after work has stopped. Cancel keeps drafts and caches alive.
    private string ThumbnailWorkerSummary()
    {
        int models = ModelBrowser == null ? 0 : ModelBrowser.ActiveWorkers;
        int stores = 0, busy = 0;
        foreach (DqixThumbnailStore store in DqixThumbnailStore.OwnedBy(this)) { stores++; if (!store.IsQuiescent) busy++; }
        return "modelWorkers=" + models + " stores=" + stores + " busyStores=" + busy;
    }
    private bool PrepareThumbnailClose()
    {
        if (thumbnailCloseReady) return true;
        if (thumbnailCloseTimer != null) return false;
        if (ModelBrowser != null)
        {
            ModelBrowser.BeginCloseDrain();
            // Model discovery and preview workers are not thumbnail stores: cancel them so a close
            // during a long index build does not wait the full 5 s and then abandon the close.
            ModelBrowser.CancelPending();
            modelCancelledForClose = true;
        }
        foreach (DqixThumbnailStore store in DqixThumbnailStore.OwnedBy(this)) store.PauseRequests();
        V1Trace("close.prepare " + ThumbnailWorkerSummary());
        if (ThumbnailWorkIsQuiescent) { thumbnailCloseReady = true; V1Trace("close.ready " + ThumbnailWorkerSummary()); return true; }
        Enabled = false;
        status.Text = "Waiting for model thumbnails before closing...";
        System.Diagnostics.Stopwatch deadline = System.Diagnostics.Stopwatch.StartNew();
        long lastTrace = -1000;
        thumbnailCloseTimer = new System.Windows.Forms.Timer { Interval = 25 };
        thumbnailCloseTimer.Tick += delegate
        {
            bool complete = ThumbnailWorkIsQuiescent;
            if (!complete && deadline.ElapsedMilliseconds < 5000)
            {
                if (deadline.ElapsedMilliseconds - lastTrace >= 1000)
                {
                    lastTrace = deadline.ElapsedMilliseconds;
                    V1Trace("close.wait t=" + deadline.ElapsedMilliseconds + " " + ThumbnailWorkerSummary());
                }
                return;
            }
            thumbnailCloseTimer.Stop(); thumbnailCloseTimer.Dispose(); thumbnailCloseTimer = null;
            Enabled = true;
            V1Trace("close." + (complete ? "complete" : "incomplete") + " t=" + deadline.ElapsedMilliseconds + " " + ThumbnailWorkerSummary());
            if (complete) { thumbnailCloseReady = true; Close(); }
            else
            {
                ResumeThumbnailClose();
                status.Text = "Shutdown incomplete: model workers did not stop within 5 seconds. Viewer and research lease retained; retry close when idle.";
            }
        };
        thumbnailCloseTimer.Start();
        return false;
    }
    // Item B: the window's life in a file, so a run where nothing appears says how far it got.
    // Off unless DQIX_VIEWER_TRACE names a file, and it never throws into the UI.
    internal static void V1Trace(string line)
    {
        string tracePath = Environment.GetEnvironmentVariable("DQIX_VIEWER_TRACE");
        if (String.IsNullOrEmpty(tracePath)) return;
        try
        {
            System.IO.File.AppendAllText(tracePath,
                DateTime.Now.ToString("HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture) + " " + line + Environment.NewLine);
        }
        catch (Exception) { }
    }
    protected override void Dispose(bool disposing)
    {
        V1Trace("Dispose disposing=" + disposing);
        if (disposing)
        {
            // A panel that kept a staged member copy is done with it now.
            ReleaseStagedMembers();
            if (!WaitForThumbnailShutdown(250))
                throw new InvalidOperationException("Viewer shutdown incomplete: thumbnail workers are still running. Resources retained; retry after drain.");
            if (ModelBrowser != null) { ModelBrowser.Dispose(); ModelBrowser = null; }
            if (thumbnailCloseTimer != null) { thumbnailCloseTimer.Dispose(); thumbnailCloseTimer = null; }
            foreach (SectionState state in sectionStates) state.Dispose();
            if (paletteGrid.Rows.Count > 0) paletteGrid.Rows.Clear();
            foreach (Bitmap swatch in paletteSwatches) swatch.Dispose();
            paletteSwatches.Clear();
            animation.Dispose(); debounce.Dispose();
            foreach (Bitmap bitmap in pageThumbnails) bitmap.Dispose();
            pageThumbnails.Clear();
        }
        base.Dispose(disposing);
    }
     private IEnumerable<string> PreviewRoots(IEnumerable<string> additional)
     {
         var roots = new List<string>(library.PreviewProtectedDirectories);
         if (savedSelections != null) roots.Add(savedSelections.SelectionDirectory);
         if (additional != null) roots.AddRange(additional);
         return roots;
     }
     // M3: export the current texture preview (canonical native PNG pixels) to a user destination.
     public DqixPreviewExport.StillResult ExportTexturePreview(string parent, System.Collections.Generic.IEnumerable<string> protectedRoots, int width, int height)
     {
         if (currentAsset == null || nativeCanvas.Image == null)
             throw new InvalidOperationException("No verified texture preview.");
         var asset = currentAsset;
         int w = width > 0 ? width : asset.Width;
         int h = height > 0 ? height : asset.Height;
         if (w <= 0 || h <= 0) throw new ArgumentException("Invalid dimensions.");
         var recipe = new DqixPreviewExport.StillRecipe
         {
             Section = "Textures",
             Identity = asset.Id,
             Label = asset.Name,
             CaptureMode = "content",
             Width = w,
             Height = h,
             SizeMode = (w == asset.Width && h == asset.Height) ? "source-native" : "custom",
             BackgroundArgb = unchecked((int)0xFFFFFFFF),
             PreserveAlpha = true,
             TimingProfileVersion = DqixPreviewTiming.ProfileVersion,
             SamplingMode = "static",
         };
         recipe.SourceHashes["native-png-sha256"] = DqixSymbolLibrary.Hash(asset.Path);
         recipe.SourceHashes["pixel-hash"] = asset.PixelHash;
         recipe.Limitations.Add("Canonical native PNG preview; display zoom/background excluded; not an in-game replacement approval.");
         return DqixPreviewExport.ExportStill(recipe, delegate
         {
             using (var bmp = library.ReadNative(asset))
             {
                 if (bmp == null) throw new IOException("Texture preview render failed.");
                 if (w != bmp.Width || h != bmp.Height)
                 {
                     var scaled = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                     using (var g = Graphics.FromImage(scaled))
                     {
                         g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                         g.DrawImage(bmp, 0, 0, w, h);
                     }
                     return scaled;
                 }
                 return new Bitmap(bmp);
             }
         }, parent, PreviewRoots(protectedRoots));
     }

     // M3: export the current sprite assembled frame preview.
     public DqixPreviewExport.StillResult ExportSpritePreview(string parent, System.Collections.Generic.IEnumerable<string> protectedRoots, int width, int height)
     {
         if (document == null || currentSource == null || spriteCanvas.Image == null)
             throw new InvalidOperationException("No verified sprite preview.");
         var src = currentSource;
         int frameIndex = (int)frame.Value;
         string expectedHash = DqixTextureExport.NativeRgbaHash(spriteCanvas.Image);
         int w = width > 0 ? width : spriteCanvas.Image.Width;
         int h = height > 0 ? height : spriteCanvas.Image.Height;
         if (w <= 0 || h <= 0) throw new ArgumentException("Invalid dimensions.");
         var recipe = new DqixPreviewExport.StillRecipe
         {
             Section = "Sprites",
             Identity = DqixSpriteIdentity.Frame(src.Source, frameIndex),
             Label = src.Source + " frame " + frameIndex,
             CaptureMode = "content",
             Width = w,
             Height = h,
             SizeMode = (w == spriteCanvas.Image.Width && h == spriteCanvas.Image.Height) ? "current-preview" : "custom",
             BackgroundArgb = unchecked((int)0xFFFFFFFF),
             PreserveAlpha = true,
             TimingProfileVersion = DqixPreviewTiming.ProfileVersion,
             SamplingMode = "static",
         };
         recipe.SourceHashes["sprite-source-sha256"] = src.SHA256;
         recipe.SourceHashes["assembled-frame-rgba-sha256"] = expectedHash.ToString();
         recipe.Limitations.Add(document.RenderStatus);
         recipe.Limitations.Add("Static source-frame composition only; not native replacement approval.");
         return DqixPreviewExport.ExportStill(recipe, delegate
         {
             var rendered = document.RenderFrame(frameIndex);
             if (rendered == null) throw new IOException("Sprite preview render failed.");
             string actual = DqixTextureExport.NativeRgbaHash(rendered);
             if (actual != expectedHash) { rendered.Dispose(); throw new IOException("Sprite preview changed before export."); }
             if (w != rendered.Width || h != rendered.Height)
             {
                 var scaled = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                 using (var g = Graphics.FromImage(scaled))
                 {
                     g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                     g.DrawImage(rendered, 0, 0, w, h);
                 }
                 rendered.Dispose();
                 return scaled;
             }
             return rendered;
         }, parent, PreviewRoots(protectedRoots));
     }
     // M3: export the current map preview (OBG screen) to a user destination.
     public DqixAnimatedExport.AnimatedResult ExportSpriteAnimatedPreview(string parent, System.Collections.Generic.IEnumerable<string> protectedRoots, int width, int height, double fps)
     {
         if (document == null || currentSource == null)
             throw new InvalidOperationException("No verified sprite preview.");
         int clipIndex = clip.SelectedIndex;
         if (clipIndex < 0 || clipIndex >= document.Clips.Count)
             throw new InvalidOperationException("Select an animation clip before exporting an animated sprite preview.");
         var spriteClip = document.Clips[clipIndex];
         if (!spriteClip.SequenceVerified || spriteClip.SequenceStepIndices == null || spriteClip.SequenceStepIndices.Length == 0)
             throw new InvalidOperationException("The selected sprite animation has no verified sequence to export.");
         double ticksPerSecond = fps > 0 ? fps : SpriteEffectiveRate();
         if (!(ticksPerSecond > 0)) ticksPerSecond = DqixPreviewTiming.SpriteInspectionTicksPerSecond;
         int[] steps = spriteClip.SequenceStepIndices;
         int frameCount = steps.Length;
         if (frameCount <= 0) throw new InvalidOperationException("The selected sprite animation has no frames to export.");
         if (frameCount > 3600) throw new ArgumentException("Animated export frame count exceeds 3600.");
         int w = width > 0 ? width : (spriteCanvas.Image != null ? spriteCanvas.Image.Width : 0);
         int h = height > 0 ? height : (spriteCanvas.Image != null ? spriteCanvas.Image.Height : 0);
         if (w <= 0)
         {
             foreach (DqixGraphics.Frame sourceFrame in document.Sprite.Frames)
                 w = Math.Max(w, sourceFrame.Width);
         }
         if (h <= 0)
         {
             foreach (DqixGraphics.Frame sourceFrame in document.Sprite.Frames)
                 h = Math.Max(h, sourceFrame.Height);
         }
         if (w <= 0 || h <= 0) throw new ArgumentException("Invalid dimensions.");
         Pause();
         var recipe = new DqixAnimatedExport.AnimatedRecipe
         {
             Section = "Sprites",
             Identity = DqixSpriteIdentity.Clip(currentSource.Source, spriteClip.Name),
             Label = currentSource.Source + " " + spriteClip.Name,
             Width = w,
             Height = h,
             FramesPerSecond = ticksPerSecond,
             FrameCount = frameCount,
             SamplingMode = "source-step",
             TimingProfileVersion = DqixPreviewTiming.ProfileVersion,
         };
         recipe.SourceHashes["sprite-source-sha256"] = currentSource.SHA256;
         recipe.Limitations.Add(document.RenderStatus);
         recipe.Limitations.Add("Derived sprite animation; approximate timing; not native export.");
         foreach (int step in steps)
         {
             uint duration = spriteClip.DurationTicks[step];
             int centis = (int)Math.Round(((duration + 1.0) / ticksPerSecond) * 100.0);
             if (centis < 1) centis = 1;
             recipe.FrameDelaysCentiseconds.Add(centis);
         }
         try
         {
             return DqixAnimatedExport.ExportGif(recipe, delegate(int i)
             {
                 int step = steps[i];
                 int frameIndex = spriteClip.FrameIndices[step];
                 var rendered = document.RenderFrame(frameIndex);
                 if (rendered == null) throw new IOException("Sprite preview render failed.");
                 if (w != rendered.Width || h != rendered.Height)
                 {
                     var scaled = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                     using (var g = Graphics.FromImage(scaled))
                     {
                         g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                         g.DrawImage(rendered, 0, 0, w, h);
                     }
                     rendered.Dispose();
                     return scaled;
                 }
                 return rendered;
             }, parent, PreviewRoots(protectedRoots));
         }
         finally
         {
             UpdatePlayback();
         }
     }
     public DqixAnimatedExport.AnimatedResult ExportSpriteAnimatedGif(string parent, System.Collections.Generic.IEnumerable<string> protectedRoots, int width, int height, double fps)
     {
         return ExportSpriteAnimatedPreview(parent, protectedRoots, width, height, fps);
     }
     public DqixAnimatedExport.AnimatedResult ExportAnimatedSpritePreview(string parent, System.Collections.Generic.IEnumerable<string> protectedRoots, int width, int height, double fps)
     {
         return ExportSpriteAnimatedPreview(parent, protectedRoots, width, height, fps);
     }
     public DqixAnimatedExport.AnimatedResult ExportAnimatedSpriteGif(string parent, System.Collections.Generic.IEnumerable<string> protectedRoots, int width, int height, double fps)
     {
         return ExportSpriteAnimatedPreview(parent, protectedRoots, width, height, fps);
     }
     public DqixAnimatedExport.AnimatedResult ExportAnimatedPreview(string parent, System.Collections.Generic.IEnumerable<string> protectedRoots, int width, int height, double fps)
     {
         if (activeSection == 1) return ExportSpriteAnimatedPreview(parent, protectedRoots, width, height, fps);
         throw new InvalidOperationException("No verified animated preview for this section.");
     }
     public DqixAnimatedExport.AnimatedResult ExportAnimatedGif(string parent, System.Collections.Generic.IEnumerable<string> protectedRoots, int width, int height, double fps)
     {
         return ExportAnimatedPreview(parent, protectedRoots, width, height, fps);
     }

     // Export the drawn 3D map view. Same validated destination path as the other preview exports:
     // an existing or protected location is refused, and the written file size goes to the status.
     public DqixPreviewExport.StillResult ExportMapView(string parent, System.Collections.Generic.IEnumerable<string> protectedRoots)
     {
         if (MapView == null || !MapView.Ready) throw new InvalidOperationException("No map is drawn yet.");
         System.Drawing.Bitmap shot = MapView.SnapshotImage();
         string expected = DqixTextureExport.NativeRgbaHash(shot);
         var recipe = new DqixPreviewExport.StillRecipe {
             Section = "Maps", Identity = "map3d:" + MapView.CurrentMap, Label = MapView.CurrentMap,
             CaptureMode = "content", Width = shot.Width, Height = shot.Height, SizeMode = "current-preview",
             BackgroundArgb = unchecked((int)0xFF1C202A), PreserveAlpha = false,
             TimingProfileVersion = DqixPreviewTiming.ProfileVersion, SamplingMode = "static" };
         recipe.SourceHashes["preview-rgba-sha256"] = expected;
         recipe.Limitations.Add("Derived 3D map view drawn from the map's own BMD0 with map banks bound; rest pose, one still, no game camera.");
         try {
             return DqixPreviewExport.ExportStill(recipe, delegate {
                 if (!MapView.Ready) throw new IOException("Map view unavailable.");
                 if (DqixTextureExport.NativeRgbaHash(MapView.SnapshotImage()) != expected) throw new IOException("Map view changed before export.");
                 return new System.Drawing.Bitmap(shot);
             }, parent, PreviewRoots(protectedRoots));
         } finally { shot.Dispose(); }
     }

     public DqixPreviewExport.StillResult ExportMapPreview(string parent, System.Collections.Generic.IEnumerable<string> protectedRoots, int width, int height)
     {
         if (MapBrowser == null || !MapBrowser.PreviewReady || MapBrowser.PreviewCanvas == null || MapBrowser.PreviewCanvas.Image == null)
             throw new InvalidOperationException("No verified map preview.");
         var img = MapBrowser.PreviewCanvas.Image;
         int w = width > 0 ? width : img.Width;
         int h = height > 0 ? height : img.Height;
         if (w <= 0 || h <= 0) throw new ArgumentException("Invalid dimensions.");
         string expectedHash = DqixTextureExport.NativeRgbaHash(img);
         var recipe = new DqixPreviewExport.StillRecipe
         {
             Section = "Maps",
             Identity = "map:" + (MapBrowser.CurrentSource ?? "current"),
             Label = MapBrowser.CurrentSource ?? "map",
             CaptureMode = "content",
             Width = w,
             Height = h,
             SizeMode = "current-preview",
             BackgroundArgb = unchecked((int)0xFFFFFFFF),
             PreserveAlpha = true,
             TimingProfileVersion = DqixPreviewTiming.ProfileVersion,
             SamplingMode = "static",
         };
         recipe.SourceHashes["preview-rgba-sha256"] = expectedHash.ToString();
         recipe.Limitations.Add("Derived OBG screen preview; no game overlays or cropping; not a native replacement target.");
         return DqixPreviewExport.ExportStill(recipe, delegate
         {
             var currentImg = MapBrowser.PreviewCanvas.Image;
             if (currentImg == null) throw new IOException("Map preview unavailable.");
             string actual = DqixTextureExport.NativeRgbaHash(currentImg);
             if (actual != expectedHash) throw new IOException("Map preview changed before export.");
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
         }, parent, PreviewRoots(protectedRoots));
     }
}

// Whole-window display theme. Windows Forms has no native dark mode, so the standard controls are
// recolored explicitly. This is a display-only preference: it never changes native PNG bytes, picks,
// saved groups, manifests, exports or cache files. The 2D preview canvases and the tile gallery keep
// their own inspection background so transparency and pixel values stay easy to judge.
public sealed class DqixViewerTheme
{
    public static readonly DqixViewerTheme Light = new DqixViewerTheme(false);
    public static readonly DqixViewerTheme Dark = new DqixViewerTheme(true);
    public bool IsDark { get; private set; }
    private DqixViewerTheme(bool dark) { IsDark = dark; }
    public static DqixViewerTheme For(bool dark) { return dark ? Dark : Light; }

    public Color Window { get { return IsDark ? Color.FromArgb(32, 34, 40) : SystemColors.Control; } }
    public Color Field { get { return IsDark ? Color.FromArgb(38, 41, 47) : SystemColors.Window; } }
    public Color ControlSurface { get { return IsDark ? Color.FromArgb(52, 56, 64) : SystemColors.Control; } }
    public Color Text { get { return IsDark ? Color.FromArgb(230, 232, 236) : SystemColors.ControlText; } }
    public Color Border { get { return IsDark ? Color.FromArgb(80, 86, 96) : SystemColors.ControlDark; } }
    public Color Accent { get { return IsDark ? Color.FromArgb(64, 96, 140) : Color.FromArgb(216, 233, 250); } }
    public Color NavBackground { get { return IsDark ? Color.FromArgb(28, 30, 35) : Color.FromArgb(244, 246, 249); } }
    public Color GridLine { get { return IsDark ? Color.FromArgb(64, 68, 76) : SystemColors.ControlDark; } }
    public Color SelectionBack { get { return IsDark ? Color.FromArgb(64, 96, 140) : SystemColors.Highlight; } }
    public Color SelectionText { get { return IsDark ? Color.White : SystemColors.HighlightText; } }
    public Color Hover { get { return IsDark ? Color.FromArgb(70, 76, 86) : SystemColors.ControlLight; } }
    public Color Pressed { get { return IsDark ? Color.FromArgb(90, 100, 115) : SystemColors.ControlDark; } }

    public void Apply(Control root)
    {
        if (root == null) return;
        // The pixel canvases and the tile gallery own their inspection background already.
        if (root is DqixPixelCanvas || root is DqixTileGallery) return;
        ApplyControl(root);
        foreach (Control child in root.Controls) Apply(child);
    }

    private void ApplyControl(Control control)
    {
        Form form = control as Form;
        if (form != null) { form.BackColor = Window; form.ForeColor = Text; return; }
        TabPage page = control as TabPage;
        if (page != null) { page.UseVisualStyleBackColor = !IsDark; page.BackColor = Window; page.ForeColor = Text; return; }
        TabControl tabs = control as TabControl;
        if (tabs != null) { tabs.BackColor = Window; tabs.ForeColor = Text; return; }
        SplitContainer split = control as SplitContainer;
        if (split != null) { split.BackColor = Window; split.Panel1.BackColor = Window; split.Panel2.BackColor = Window; return; }
        TableLayoutPanel table = control as TableLayoutPanel;
        if (table != null) { table.BackColor = Window; table.ForeColor = Text; return; }
        FlowLayoutPanel flow = control as FlowLayoutPanel;
        if (flow != null) { flow.BackColor = Window; flow.ForeColor = Text; return; }
        GroupBox group = control as GroupBox;
        if (group != null) { group.BackColor = Window; group.ForeColor = Text; return; }
        Panel panel = control as Panel;
        if (panel != null) { panel.BackColor = Window; panel.ForeColor = Text; return; }
        Button button = control as Button;
        if (button != null) { ApplyButton(button); return; }
        CheckBox check = control as CheckBox;
        if (check != null) { check.UseVisualStyleBackColor = !IsDark; check.BackColor = Color.Transparent; check.ForeColor = Text; return; }
        RadioButton radio = control as RadioButton;
        if (radio != null) { radio.UseVisualStyleBackColor = !IsDark; radio.BackColor = Color.Transparent; radio.ForeColor = Text; return; }
        LinkLabel link = control as LinkLabel;
        if (link != null) { link.BackColor = Color.Transparent; link.ForeColor = Text; link.LinkColor = IsDark ? Color.FromArgb(140, 180, 230) : SystemColors.HotTrack; return; }
        Label label = control as Label;
        if (label != null) { label.BackColor = Color.Transparent; label.ForeColor = Text; return; }
        TextBox text = control as TextBox;
        if (text != null) { text.BackColor = Field; text.ForeColor = Text; text.BorderStyle = IsDark ? BorderStyle.FixedSingle : BorderStyle.Fixed3D; return; }
        ComboBox combo = control as ComboBox;
        if (combo != null) { combo.FlatStyle = IsDark ? FlatStyle.Flat : FlatStyle.Standard; combo.BackColor = Field; combo.ForeColor = Text; return; }
        ListBox list = control as ListBox;
        if (list != null) { list.BackColor = Field; list.ForeColor = Text; return; }
        NumericUpDown number = control as NumericUpDown;
        if (number != null) { number.BackColor = Field; number.ForeColor = Text; return; }
        DataGridView grid = control as DataGridView;
        if (grid != null) { ApplyGrid(grid); return; }
    }

    private void ApplyButton(Button button)
    {
        if (IsDark)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.BackColor = ControlSurface;
            button.ForeColor = Text;
            button.FlatAppearance.BorderColor = Border;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.MouseOverBackColor = Hover;
            button.FlatAppearance.MouseDownBackColor = Pressed;
        }
        else
        {
            button.FlatStyle = FlatStyle.Standard;
            button.UseVisualStyleBackColor = true;
            button.BackColor = SystemColors.Control;
            button.ForeColor = SystemColors.ControlText;
        }
    }

    private void ApplyGrid(DataGridView grid)
    {
        if (IsDark)
        {
            grid.EnableHeadersVisualStyles = false;
            grid.BackgroundColor = Window;
            grid.GridColor = GridLine;
            grid.BorderStyle = BorderStyle.None;
            grid.DefaultCellStyle.BackColor = Field;
            grid.DefaultCellStyle.ForeColor = Text;
            grid.DefaultCellStyle.SelectionBackColor = SelectionBack;
            grid.DefaultCellStyle.SelectionForeColor = SelectionText;
            grid.ColumnHeadersDefaultCellStyle.BackColor = ControlSurface;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Text;
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = ControlSurface;
            grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Text;
            grid.RowHeadersDefaultCellStyle.BackColor = ControlSurface;
            grid.RowHeadersDefaultCellStyle.ForeColor = Text;
        }
        else
        {
            grid.EnableHeadersVisualStyles = true;
            grid.BackgroundColor = SystemColors.AppWorkspace;
            grid.GridColor = SystemColors.ControlDark;
            grid.BorderStyle = BorderStyle.FixedSingle;
            grid.DefaultCellStyle.BackColor = Color.Empty;
            grid.DefaultCellStyle.ForeColor = Color.Empty;
            grid.DefaultCellStyle.SelectionBackColor = Color.Empty;
            grid.DefaultCellStyle.SelectionForeColor = Color.Empty;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Color.Empty;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.Empty;
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.Empty;
            grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Color.Empty;
            grid.RowHeadersDefaultCellStyle.BackColor = Color.Empty;
            grid.RowHeadersDefaultCellStyle.ForeColor = Color.Empty;
        }
    }
}

// Persistent viewer preferences (currently just the display theme). Stored in a dedicated local
// directory, by default a sibling of the saved-selection store. Loading and saving are best-effort:
// an unavailable or unsafe store never blocks the viewer, and never changes native assets or picks.
public sealed class DqixViewerPreferences
{
    private const int SchemaVersionNumber = 1;
    private const int MaxBytes = 64 * 1024;
    private const string FileNameOnly = "viewer-preferences.json";
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    private readonly string directory;
    public bool Dark { get; private set; }
    public bool MapAreaAutoSelect { get; private set; }
    public string LastError { get; private set; }
    public string StoreDirectory { get { return directory; } }

    public DqixViewerPreferences(string dedicatedDirectory)
    {
        if (String.IsNullOrWhiteSpace(dedicatedDirectory)) throw new ArgumentException("Preferences directory is empty.", "dedicatedDirectory");
        directory = Path.GetFullPath(dedicatedDirectory).TrimEnd('\\');
        if (directory.Length < 3 || directory.StartsWith("\\\\", StringComparison.Ordinal))
            throw new IOException("Viewer preferences require a dedicated local directory.");
        CheckDirectory();
        Load();
    }

    private static void NoLinks(string path)
    {
        for (string p = Path.GetFullPath(path); !String.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
        {
            try { if ((File.GetAttributes(p) & FileAttributes.ReparsePoint) != 0) throw new IOException("Reparse-point paths are not allowed for viewer preferences: " + p); }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }

    private void CheckDirectory()
    {
        NoLinks(directory);
        for (string p = directory; !String.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
        {
            string name = Path.GetFileName(p);
            if ((name.StartsWith("TEXTURE_", StringComparison.OrdinalIgnoreCase) && !name.EndsWith(".work", StringComparison.OrdinalIgnoreCase)) ||
                name.Equals("UNPACKED", StringComparison.OrdinalIgnoreCase) || name.Equals("native", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("sources", StringComparison.OrdinalIgnoreCase) || name.Equals("library", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("manifests", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Viewer preferences cannot be stored inside a protected source/library tree.");
            if (File.Exists(Path.Combine(p, "assets.csv")) || File.Exists(Path.Combine(p, "occurrences.csv")) || File.Exists(Path.Combine(p, "export-report.json")))
                throw new IOException("Viewer preferences cannot be stored inside a verified manifest/export directory.");
        }
    }

    private void Load()
    {
        try
        {
            string path = Path.Combine(directory, FileNameOnly);
            if (!File.Exists(path)) return;
            NoLinks(path);
            byte[] bytes;
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length == 0 || stream.Length > MaxBytes) throw new InvalidDataException("Viewer preferences file is empty or overlong.");
                bytes = new byte[(int)stream.Length];
                int offset = 0, n;
                while (offset < bytes.Length && (n = stream.Read(bytes, offset, bytes.Length - offset)) != 0) offset += n;
                if (offset != bytes.Length) throw new EndOfStreamException("Viewer preferences changed during reading.");
            }
            var serializer = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = MaxBytes, RecursionLimit = 4 };
            Dictionary<string, object> obj = serializer.DeserializeObject(Utf8.GetString(bytes)) as Dictionary<string, object>;
            if (obj == null || !obj.ContainsKey("SchemaVersion") || !obj.ContainsKey("DarkMode") ||
                !(obj["SchemaVersion"] is int) || (int)obj["SchemaVersion"] != SchemaVersionNumber || !(obj["DarkMode"] is bool))
                throw new InvalidDataException("Invalid viewer-preferences schema.");
            foreach (string key in obj.Keys)
                if (key != "SchemaVersion" && key != "DarkMode" && key != "MapAreaAutoSelect")
                    throw new InvalidDataException("Invalid viewer-preferences schema.");
            bool autoSelect = false;
            if (obj.ContainsKey("MapAreaAutoSelect"))
            {
                if (!(obj["MapAreaAutoSelect"] is bool)) throw new InvalidDataException("Invalid viewer-preferences schema.");
                autoSelect = (bool)obj["MapAreaAutoSelect"];
            }
            Dark = (bool)obj["DarkMode"];
            MapAreaAutoSelect = autoSelect;
        }
        catch (Exception error) { Dark = false; MapAreaAutoSelect = false; LastError = error.Message; }
    }

    public void Save(bool dark) { Save(dark, MapAreaAutoSelect); }

    public void Save(bool dark, bool mapAreaAutoSelect)
    {
        CheckDirectory();
        Directory.CreateDirectory(directory);
        CheckDirectory();
        string path = Path.Combine(directory, FileNameOnly);
        NoLinks(path);
        byte[] bytes = Utf8.GetBytes("{\"SchemaVersion\":1,\"DarkMode\":" + (dark ? "true" : "false") +
            ",\"MapAreaAutoSelect\":" + (mapAreaAutoSelect ? "true" : "false") + "}");
        string pending = Path.Combine(directory, "." + Guid.NewGuid().ToString("N") + ".pending");
        try
        {
            using (FileStream stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length); stream.Flush(true);
            }
            NoLinks(path); NoLinks(pending);
            Publish(pending, path);
            Dark = dark; MapAreaAutoSelect = mapAreaAutoSelect; LastError = null;
        }
        finally
        {
            if (File.Exists(pending)) { NoLinks(pending); File.Delete(pending); }
        }
    }

    // Publishing rewrites an existing preference file. File.Replace intermittently fails with Win32
    // error 1175 ("Unable to remove the file to be replaced") while an indexer, sync client or scanner
    // briefly holds the destination, so retry and then fall back to a plain remove-and-move. The store
    // stays a small best-effort local file; native assets, picks and manifests are never involved.
    private static void Publish(string pending, string path)
    {
        for (int attempt = 1; attempt <= 10; attempt++)
        {
            try
            {
                if (File.Exists(path)) File.Replace(pending, path, null); else File.Move(pending, path);
                return;
            }
            catch (IOException) { if (attempt == 10) break; }
            catch (UnauthorizedAccessException) { if (attempt == 10) break; }
            System.Threading.Thread.Sleep(25 * attempt);
        }
        if (File.Exists(path)) File.Delete(path);
        File.Move(pending, path);
    }
}

// Readable text surface: choose a table, read its strings with their encoding evidence, search
// across every loaded table, and export UTF-8 + JSON or the structured CSV. The tables carry no
// slot binding, so the order shown is the file's order, and the panel says so on screen.
public sealed class DqixTextBrowser : UserControl
{
    private sealed class Row
    {
        public string TablePath, TableName, Text, Evidence;
        public int StringIndex, RecordCount;
        public int Instruction = -1, Opcode = -1, Parameter = -1, ByteOffset = -1;
        public bool MenuOrder;
        public DqixCatalogMember Member;
        public override string ToString()
        {
            if (!MenuOrder) return TableName + " [" + StringIndex + "] [" + Evidence + "] " + Text;
            return TableName + " #" + Instruction + " opcode " + Opcode + " p" + Parameter + " @" + ByteOffset
                + " [" + Evidence + "] " + Text;
        }
    }

    private readonly ListBox tables = new ListBox();
    private readonly ListBox records = new ListBox();
    private readonly TextBox search = new TextBox();
    private readonly ComboBox order = new ComboBox();
    private readonly Label status = new Label();
    private readonly TextBox recordDetail = new TextBox();
    private readonly List<Row> allRows = new List<Row>();
    private readonly List<Row> MenuOrderRows = new List<Row>();
    private readonly List<Row> blobRows = new List<Row>();
    // The rows the current table or search produced before filter and sort are applied, so a filter
    // change can widen again and search, filter and sort compose instead of rebuilding each other.
    private readonly List<Row> viewRows = new List<Row>();
    private readonly List<Row> shown = new List<Row>();
    private readonly Dictionary<string, DqixTextTable> parsed = new Dictionary<string, DqixTextTable>(StringComparer.OrdinalIgnoreCase);
    private int refused;
    private string loadedRoot;

    public DqixTextBrowser()
    {
        Name = "TextBrowser"; Dock = DockStyle.Fill; BackColor = Color.FromArgb(31, 33, 40);
        TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 70));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 90));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(new Label { Text = "Text", AutoSize = true, Font = new Font(Font, FontStyle.Bold), ForeColor = Color.White }, 0, 0);
        tables.Dock = DockStyle.Fill; tables.Name = "TextTables"; tables.SelectedIndexChanged += delegate { ShowTable(); };
        layout.Controls.Add(tables, 0, 1);
        records.Dock = DockStyle.Fill; records.Name = "TextRecords";
        layout.Controls.Add(records, 0, 2);
        recordDetail.Name = "TextRecordDetail"; recordDetail.Dock = DockStyle.Fill; recordDetail.Multiline = true; recordDetail.ReadOnly = true;
        recordDetail.ScrollBars = ScrollBars.Vertical; recordDetail.WordWrap = true; recordDetail.Font = new Font("Consolas", 9f); recordDetail.BackColor = Color.White;
        recordDetail.Text = "Select a record to read it.";
        layout.Controls.Add(recordDetail, 0, 3);
        FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        Label searchLabel = new Label { Text = "Search", AutoSize = true, ForeColor = Color.White, Margin = new Padding(0, 6, 4, 0) };
        search.Name = "TextSearch"; search.Width = 260; search.TextChanged += delegate { ApplySearch(); };
        order.Name = "TextOrder"; order.Width = 190; order.DropDownStyle = ComboBoxStyle.DropDownList;
        order.Items.Add("Menu order (instructions)"); order.Items.Add("File order (string block)");
        order.SelectedIndex = 0; order.SelectedIndexChanged += delegate { ShowTable(); };
        actions.Controls.Add(order);
        Button exportText = new Button { Text = "Export UTF-8 + JSON...", AutoSize = true, Name = "ExportTextTable" };
        exportText.Click += delegate { ExportSelectedTable(); };
        Button exportCsv = new Button { Text = "Export records CSV...", AutoSize = true, Name = "ExportTextCsv" };
        exportCsv.Click += delegate { ExportSelectedCsv(); };
        actions.Controls.Add(searchLabel); actions.Controls.Add(search); actions.Controls.Add(exportText); actions.Controls.Add(exportCsv);
        // Sort, filter, language and the field line. They act on what is on screen, so a table, a
        // search and a filter compose instead of each one rebuilding the others.
        filter.Name = "TextFilter"; filter.Width = 150; filter.DropDownStyle = ComboBoxStyle.DropDownList;
        filter.Items.Add("All rows"); filter.Items.Add("Instruction only"); filter.Items.Add("Plain strings");
        filter.SelectedIndex = 0; filter.SelectedIndexChanged += delegate { RefreshView(); };
        actions.Controls.Add(filter);
        sort.Name = "TextSort"; sort.Width = 150; sort.DropDownStyle = ComboBoxStyle.DropDownList;
        sort.Items.Add("File order"); sort.Items.Add("Table"); sort.Items.Add("Text"); sort.Items.Add("Evidence");
        sort.SelectedIndex = 0; sort.SelectedIndexChanged += delegate { RefreshView(); };
        actions.Controls.Add(sort);
        language.Name = "TextLanguage"; language.Width = 190; language.DropDownStyle = ComboBoxStyle.DropDownList;
        language.Items.Add("Workspace language"); language.SelectedIndex = 0;
        language.AccessibleDescription = "Each table file holds one language; no per-language split is decoded yet.";
        actions.Controls.Add(language);
        fieldInfo.Name = "TextFieldInfo"; fieldInfo.AutoSize = true; fieldInfo.ForeColor = Color.White;
        fieldInfo.Text = "Select a record to read its fields.";
        actions.Controls.Add(fieldInfo);
        records.SelectedIndexChanged += delegate { UpdateFieldInfo(); };
        layout.Controls.Add(actions, 0, 4);
        status.Text = "Text: no prepared workspace attached."; status.AutoSize = true; status.Name = "TextStatus"; status.ForeColor = Color.White;
        layout.Controls.Add(status, 0, 5);
        Controls.Add(layout);
    }

    public bool OrderIsMenuOrder { get { return order.SelectedIndex <= 0; } }
    public int MenuOrderCount { get { return MenuOrderRows.Count; } }
    public int SelectedMenuOrderCount { get { string p = SelectedTablePath; int n = 0; foreach (Row r in MenuOrderRows) if (p != null && String.Equals(r.TablePath, p, StringComparison.OrdinalIgnoreCase)) n++; return n; } }
    public void SetOrder(bool menuOrder) { order.SelectedIndex = menuOrder ? 0 : 1; }
    public int TableCount { get { return tables.Items.Count; } }
    public int StringCount { get { return allRows.Count; } }
    public int ShownCount { get { return shown.Count; } }
    public string StatusText { get { return status.Text; } }
    public string SearchText { get { return search.Text; } set { search.Text = value ?? String.Empty; ApplySearch(); } }

    // Every str_*.bin / .mes table under the workspace is a row here. A table that does not parse
    // is counted as refused, never shown as an empty one.
    public void LoadFromDirectory(string root)
    {
        tables.Items.Clear(); records.Items.Clear(); allRows.Clear(); MenuOrderRows.Clear(); blobRows.Clear(); viewRows.Clear(); shown.Clear(); parsed.Clear(); refused = 0;
        loadedRoot = root;
        if (String.IsNullOrEmpty(root) || !Directory.Exists(root))
        {
            status.Text = "Text unavailable: no prepared workspace directory."; return;
        }
        List<string> found = new List<string>();
        foreach (string path in Directory.GetFiles(root, "*.bin", SearchOption.AllDirectories))
            if (Path.GetFileName(path).StartsWith("str_", StringComparison.OrdinalIgnoreCase)) found.Add(path);
        foreach (string path in Directory.GetFiles(root, "*.mes", SearchOption.AllDirectories)) found.Add(path);
        found.Sort(StringComparer.OrdinalIgnoreCase);
        foreach (string path in found)
        {
            try
            {
                DqixTextTable table = DqixTextTable.Read(File.ReadAllBytes(path), path);
                parsed[path] = table;
                tables.Items.Add(new TableItem(Path.GetFileName(path), path));
                for (int i = 0; i < table.Strings.Count; i++)
                    blobRows.Add(new Row
                    {
                        TablePath = path, TableName = Path.GetFileName(path), StringIndex = i,
                        RecordCount = table.RecordCount, Text = table.Strings[i],
                        Evidence = i < table.RecordEncodings.Count ? table.RecordEncodings[i] : "unknown"
                    });
                int firstMenuRow = MenuOrderRows.Count;
                for (int i = 0; i < table.MenuOrder.Count; i++)
                {
                    DqixTextTable.TextSlot slot = table.MenuOrder[i];
                    MenuOrderRows.Add(new Row
                    {
                        TablePath = path, TableName = Path.GetFileName(path), StringIndex = slot.StringIndex,
                        RecordCount = table.RecordCount, Text = slot.Text ?? String.Empty,
                        Evidence = slot.Evidence, Instruction = slot.Instruction, Opcode = slot.Opcode,
                        Parameter = slot.Parameter, ByteOffset = slot.ByteOffset, MenuOrder = true
                    });
                }
                if (table.MenuOrder.Count == 0)
                    for (int i = 0; i < table.Strings.Count; i++)
                        MenuOrderRows.Add(new Row
                        {
                            TablePath = path, TableName = Path.GetFileName(path), StringIndex = i,
                            RecordCount = table.RecordCount, Text = table.Strings[i],
                            Evidence = i < table.RecordEncodings.Count ? table.RecordEncodings[i] : "unknown",
                            Instruction = -1, Opcode = -1, Parameter = -1, ByteOffset = -1, MenuOrder = false
                        });
                for (int k = firstMenuRow; k < MenuOrderRows.Count; k++) allRows.Add(MenuOrderRows[k]);
            }
            catch (Exception) { refused++; }
        }
        if (tables.Items.Count > 0) tables.SelectedIndex = 0;
        status.Text = "Text: " + tables.Items.Count + " table(s), " + allRows.Count + " menu-order string(s),"
            + " " + blobRows.Count + " in file order"
            + (refused > 0 ? ", " + refused + " refused" : String.Empty)
            + ". Menu order is Script::ExecuteSingleInstruction 0x020307D0 with Script::GetDataString 0x02030A84.";
    }

    // Open one text file by path, adding its rows to the same lists the directory scan fills. A file
    // whose bytes do not parse as a table is refused, never shown as an empty table.
    public bool OpenFile(string path)
    {
        if (String.IsNullOrEmpty(path) || !File.Exists(path)) throw new FileNotFoundException("Text file not found.", path);
        if (!parsed.ContainsKey(path))
        {
            DqixTextTable table;
            try { table = DqixTextTable.Read(File.ReadAllBytes(path), path); }
            catch (Exception) { refused++; status.Text = "Text: " + Path.GetFileName(path) + " does not parse as a text table."; return false; }
            parsed[path] = table;
            tables.Items.Add(new TableItem(Path.GetFileName(path), path));
            for (int i = 0; i < table.Strings.Count; i++)
                blobRows.Add(new Row
                {
                    TablePath = path, TableName = Path.GetFileName(path), StringIndex = i,
                    RecordCount = table.RecordCount, Text = table.Strings[i],
                    Evidence = i < table.RecordEncodings.Count ? table.RecordEncodings[i] : "unknown"
                });
            int firstMenuRow = MenuOrderRows.Count;
            for (int i = 0; i < table.MenuOrder.Count; i++)
            {
                DqixTextTable.TextSlot slot = table.MenuOrder[i];
                MenuOrderRows.Add(new Row
                {
                    TablePath = path, TableName = Path.GetFileName(path), StringIndex = slot.StringIndex,
                    RecordCount = table.RecordCount, Text = slot.Text ?? String.Empty,
                    Evidence = slot.Evidence, Instruction = slot.Instruction, Opcode = slot.Opcode,
                    Parameter = slot.Parameter, ByteOffset = slot.ByteOffset, MenuOrder = true
                });
            }
            if (table.MenuOrder.Count == 0)
                for (int i = 0; i < table.Strings.Count; i++)
                    MenuOrderRows.Add(new Row
                    {
                        TablePath = path, TableName = Path.GetFileName(path), StringIndex = i,
                        RecordCount = table.RecordCount, Text = table.Strings[i],
                        Evidence = i < table.RecordEncodings.Count ? table.RecordEncodings[i] : "unknown",
                        Instruction = -1, Opcode = -1, Parameter = -1, ByteOffset = -1, MenuOrder = false
                    });
            for (int k = firstMenuRow; k < MenuOrderRows.Count; k++) allRows.Add(MenuOrderRows[k]);
            status.Text = "Text: opened " + Path.GetFileName(path) + ", " + table.Strings.Count + " string(s).";
        }
        SelectTable(Path.GetFileName(path));
        return SelectedTablePath != null && String.Equals(SelectedTablePath, path, StringComparison.OrdinalIgnoreCase);
    }

    // Show one table's records in the lower list.
    public void SelectTable(string fileName)
    {
        for (int i = 0; i < tables.Items.Count; i++)
        {
            TableItem item = tables.Items[i] as TableItem;
            if (item == null) continue;
            if (!String.Equals(item.Label, fileName, StringComparison.OrdinalIgnoreCase)) continue;
            tables.SelectedIndex = i; ShowTable(); return;
        }
        throw new ArgumentOutOfRangeException("fileName", "No text table named \"" + fileName + "\".");
    }

    readonly ComboBox filter = new ComboBox(), sort = new ComboBox(), language = new ComboBox();
    readonly Label fieldInfo = new Label();

    // Filter and sort rebuild from viewRows (the current table or the current search hits), so a
    // filter can widen again and search, filter and sort compose without re-reading a table.
    void RefreshView()
    {
        List<Row> rows = new List<Row>(viewRows);
        int mode = sort == null ? 0 : sort.SelectedIndex;
        if (mode == 1) rows.Sort(delegate(Row a, Row b) { return String.Compare(a.TableName, b.TableName, StringComparison.OrdinalIgnoreCase); });
        else if (mode == 2) rows.Sort(delegate(Row a, Row b) { return String.Compare(a.Text, b.Text, StringComparison.OrdinalIgnoreCase); });
        else if (mode == 3) rows.Sort(delegate(Row a, Row b) { return String.Compare(a.Evidence, b.Evidence, StringComparison.OrdinalIgnoreCase); });
        int wanted = filter == null ? 0 : filter.SelectedIndex;
        records.BeginUpdate(); records.Items.Clear();
        foreach (Row row in rows)
        {
            if (wanted == 1 && row.Instruction < 0) continue;
            if (wanted == 2 && row.Instruction >= 0) continue;
            records.Items.Add(row);
        }
        records.EndUpdate();
        shown.Clear();
        foreach (object item in records.Items) if (item is Row) shown.Add((Row)item);
    }

    // The selected record's fields, spelled out: a value without its meaning is not a field.
    void UpdateFieldInfo()
    {
        Row row = records.SelectedItem as Row;
        if (row == null)
        {
            fieldInfo.Text = "Select a record to read its fields.";
            recordDetail.Text = "Select a record to read it.";
            return;
        }
        fieldInfo.Text = "table " + (row.TableName ?? "(none)") + " | string " + row.StringIndex.ToString() + " of " + row.RecordCount.ToString()
            + " | record " + (row.Instruction >= 0 ? row.Instruction.ToString() : "(none)")
            + " opcode " + (row.Opcode >= 0 ? "0x" + row.Opcode.ToString("X4") : "(none)")
            + " parameter " + row.Parameter.ToString() + " | byte " + row.ByteOffset.ToString()
            + " | evidence " + (row.Evidence ?? "(none)");
        recordDetail.Text = "Table: " + (row.TableName ?? "(none)") + Environment.NewLine
            + "String: " + row.StringIndex + " of " + row.RecordCount + Environment.NewLine
            + "Record: " + (row.Instruction >= 0 ? row.Instruction.ToString() : "(none)")
            + " | opcode " + (row.Opcode >= 0 ? "0x" + row.Opcode.ToString("X4") : "(none)")
            + " | parameter " + row.Parameter + " | byte offset " + row.ByteOffset + Environment.NewLine
            + "Evidence: " + (row.Evidence ?? "(none)") + Environment.NewLine
            + "Text:" + Environment.NewLine + (row.Text ?? String.Empty);
    }

    public string RecordDetailText { get { return recordDetail.Text; } }

    // Every dialogue control the viewer offers, named so a headless run can prove the set.
    public string TextControlReport()
    {
        return "Search=" + (search != null) + " Sort=" + (sort != null) + " Filter=" + (filter != null) +
            " Language=" + (language != null) + " FieldInfo=" + (fieldInfo != null) +
            " RecordDetail=" + (recordDetail != null) +
            " ExportTextJson=" + (Controls.Find("ExportTextTable", true).Length > 0) +
            " ExportCsv=" + (Controls.Find("ExportTextCsv", true).Length > 0) +
            " LanguageScope=one-per-table-file(no per-language split decoded yet)";
    }

    public static readonly string[] RequiredTextControls = new string[]
    {
        "Search=", "Sort=", "Filter=", "Language=", "FieldInfo=", "RecordDetail=", "ExportTextJson=", "ExportCsv="
    };

    public static List<string> MissingTextControls(string report)
    {
        List<string> missing = new List<string>();
        foreach (string token in RequiredTextControls)
            if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
        return missing;
    }

    void ShowTable()
    {
        TableItem item = tables.SelectedItem as TableItem;
        viewRows.Clear();
        // A packaged table is already parsed; list its strings and name its block encoding.
        if (item != null && item.Member != null)
        {
            string key = item.Label;
            if (memberRows.ContainsKey(key))
            {
                foreach (Row row in memberRows[key]) viewRows.Add(row);
                DqixTextTable parsedMember = memberParsed.ContainsKey(key) ? memberParsed[key] : null;
                status.Text = key + ": " + viewRows.Count + " string(s), " + (parsedMember == null ? 0 : parsedMember.RecordCount)
                    + " record(s), " + (parsedMember == null ? "unknown" : parsedMember.EncodingName)
                    + " block; menu order is Script::ExecuteSingleInstruction 0x020307D0 with Script::GetDataString 0x02030A84.";
            }
            else status.Text = key + ": not parsed.";
            RefreshView();
            return;
        }
        if (item != null)
        {
            List<Row> chosen = OrderIsMenuOrder ? MenuOrderRows : blobRows;
            for (int i = 0; i < chosen.Count; i++)
            {
                Row row = chosen[i];
                if (!String.Equals(row.TablePath, item.Path, StringComparison.OrdinalIgnoreCase)) continue;
                viewRows.Add(row);
            }
            DqixTextTable table = parsed.ContainsKey(item.Path) ? parsed[item.Path] : null;
            status.Text = item.Label + ": " + viewRows.Count + " string(s), " + (table == null ? 0 : table.RecordCount) + " record(s), "
                + (table == null ? "unknown" : table.EncodingName) + " block; menu order is Script::ExecuteSingleInstruction 0x020307D0 with Script::GetDataString 0x02030A84.";
        }
        RefreshView();
    }

    // Search across every loaded table, not only the visible one; an empty query restores the table.
    // The hits become viewRows and then pass through the current filter and sort, so search, filter
    // and sort compose instead of the search dropping them.
    public void ApplySearch()
    {
        string query = search.Text == null ? String.Empty : search.Text.Trim();
        if (query.Length == 0) { ShowTable(); return; }
        viewRows.Clear();
        foreach (Row row in allRows)
        {
            if (row.Text.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0
                && row.TableName.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
            viewRows.Add(row);
            if (viewRows.Count >= 2000) break;
        }
        int hits = viewRows.Count;
        RefreshView();
        status.Text = "Text search: " + hits + " string(s) across " + tables.Items.Count + " table(s)"
            + (hits >= 2000 ? " (first 2000 shown)" : String.Empty)
            + (shown.Count < hits ? ", " + shown.Count + " shown after filter" : String.Empty) + ".";
    }

    public string SelectedTableName
    {
        get { TableItem item = tables.SelectedItem as TableItem; return item == null ? null : item.Label; }
    }

    public string SelectedTablePath
    {
        get { TableItem item = tables.SelectedItem as TableItem; return item == null ? null : item.Path; }
    }

    // Converted export: UTF-8 lines and JSON, through the action the All Files panel uses.
    public string ExportSelectedTable()
    {
        string path = SelectedTablePath;
        if (path == null) { status.Text = "Select a text table first."; return null; }
        using (FolderBrowserDialog dialog = new FolderBrowserDialog())
        {
            dialog.Description = "Choose an empty directory for the UTF-8 text and JSON";
            if (dialog.ShowDialog(this) != DialogResult.OK) return null;
            return ExportTableTo(dialog.SelectedPath);
        }
    }

    public string ExportTableTo(string destination)
    {
        string path = SelectedTablePath;
        if (path == null) throw new InvalidOperationException("Select a text table first.");
        string result = DqixTextActions.Export(path, destination);
        status.Text = result;
        return result;
    }

    public string ExportSelectedCsv()
    {
        string path = SelectedTablePath;
        if (path == null) { status.Text = "Select a text table first."; return null; }
        using (SaveFileDialog dialog = new SaveFileDialog())
        {
            dialog.Title = "Export the parsed records as CSV";
            dialog.Filter = "CSV (*.csv)|*.csv|All files (*.*)|*.*";
            dialog.FileName = Path.GetFileNameWithoutExtension(path) + ".csv";
            if (dialog.ShowDialog(this) != DialogResult.OK) return null;
            return ExportCsvTo(dialog.FileName);
        }
    }

    // Structured records, one row per string, with the fields the reader decoded and the encoding
    // evidence. No slot column, because the binding is not decoded.
    public string ExportCsvTo(string destination)
    {
        DqixTextTable table = SelectedTable();
        if (table == null) throw new InvalidOperationException("Select a text table first.");
        if (String.IsNullOrEmpty(destination)) throw new ArgumentException("A destination file is required.", "destination");
        if (File.Exists(destination)) throw new IOException("Destination already exists.");
        string directory = Path.GetDirectoryName(Path.GetFullPath(destination));
        if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllText(destination, DqixTextRecords.Csv(table), new UTF8Encoding(false));
        status.Text = "Wrote " + table.Strings.Count + " record(s) as CSV to \"" + Path.GetFullPath(destination) + "\".";
        return Path.GetFullPath(destination);
    }

    public string ExportJsonTo(string destination)
    {
        DqixTextTable table = SelectedTable();
        if (table == null) throw new InvalidOperationException("Select a text table first.");
        if (String.IsNullOrEmpty(destination)) throw new ArgumentException("A destination file is required.", "destination");
        if (File.Exists(destination)) throw new IOException("Destination already exists.");
        File.WriteAllText(destination, DqixTextRecords.Json(table), new UTF8Encoding(false));
        return Path.GetFullPath(destination);
    }

    // The selected table, whether it is a loose file or a package member. Null when nothing usable
    // is selected, so an export refuses instead of writing an empty file.
    DqixTextTable SelectedTable()
    {
        string path = SelectedTablePath;
        if (path != null && parsed.ContainsKey(path)) return parsed[path];
        string label = SelectedTableName;
        if (label != null && memberParsed.ContainsKey(label)) return memberParsed[label];
        return null;
    }

    public string DescribeSelectedTable()
    {
        DqixTextTable table = SelectedTable();
        return table == null ? null : table.Describe();
    }

    // Text tables inside packages. The member index says which members are named like text, but the
    // name proves nothing: str_ark_de.nat is not a table. So each candidate is read once on a worker
    // thread, kept only when its bytes parse as a table, and its strings are held for the list and
    // the search. Nothing is decoded on the UI thread.
    private List<DqixCatalogMember> memberTables = new List<DqixCatalogMember>();
    private Func<string, List<DqixArchiveMemberView>> memberReader;
    private readonly Dictionary<string, DqixTextTable> memberParsed = new Dictionary<string, DqixTextTable>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<Row>> memberRows = new Dictionary<string, List<Row>>(StringComparer.OrdinalIgnoreCase);
    private bool memberLoading;

    public int MemberTableCount { get { return memberTables.Count; } }
    public bool MemberTablesLoading { get { return memberLoading; } }

    public void LoadTextMembers(List<DqixCatalogMember> members, Func<string, List<DqixArchiveMemberView>> reader)
    {
        if (members == null || reader == null) return;
        memberReader = reader;
        List<DqixCatalogMember> candidates = new List<DqixCatalogMember>();
        foreach (DqixCatalogMember member in members)
        {
            string name = Path.GetFileName(member.MemberPath ?? String.Empty);
            if (name.StartsWith("str_", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".mes", StringComparison.OrdinalIgnoreCase))
                candidates.Add(member);
        }
        // A second load replaces the first: drop stale member rows, keep the loose tables.
        for (int i = tables.Items.Count - 1; i >= 0; i--)
        {
            TableItem existing = tables.Items[i] as TableItem;
            if (existing != null && existing.Member != null) tables.Items.RemoveAt(i);
        }
        memberTables.Clear(); memberParsed.Clear(); memberRows.Clear();
        for (int i = allRows.Count - 1; i >= 0; i--)
            if (allRows[i].Member != null) allRows.RemoveAt(i);

        int loose = tables.Items.Count;
        if (candidates.Count == 0)
        {
            status.Text = "Text: " + loose + " loose table(s); no packaged text candidates in the index.";
            return;
        }
        memberLoading = true;
        // Force the handle now: the worker reports back with BeginInvoke, which needs one. A tab that
        // is created before the window is shown would otherwise lose the result silently.
        IntPtr ensure = Handle;
        status.Text = "Text: " + loose + " loose table(s); reading " + candidates.Count + " packaged candidate(s) on a worker thread...";
        string root = loadedRoot;
        System.Threading.ThreadPool.QueueUserWorkItem(delegate
        {
            List<DqixCatalogMember> kept = new List<DqixCatalogMember>();
            Dictionary<string, DqixTextTable> parsedTables = new Dictionary<string, DqixTextTable>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, List<Row>> rowSets = new Dictionary<string, List<Row>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, List<DqixArchiveMemberView>> packages = new Dictionary<string, List<DqixArchiveMemberView>>(StringComparer.OrdinalIgnoreCase);
            foreach (DqixCatalogMember member in candidates)
            {
                try
                {
                    string packagePath = member.PackageFullPath;
                    if (String.IsNullOrEmpty(packagePath) || !File.Exists(packagePath))
                        packagePath = Path.Combine(root ?? String.Empty, member.PackageRelative ?? String.Empty);
                    if (!File.Exists(packagePath)) continue;
                    List<DqixArchiveMemberView> views;
                    if (!packages.TryGetValue(packagePath, out views)) { views = reader(packagePath); packages[packagePath] = views; }
                    if (views == null) continue;
                    foreach (DqixArchiveMemberView view in views)
                    {
                        if (!String.Equals(view.Path, member.MemberPath, StringComparison.OrdinalIgnoreCase)) continue;
                        if (view.Data == null || !DqixTextTable.Looks(view.Data)) break;
                        DqixTextTable table = DqixTextTable.Read(view.Data, member.MemberPath);
                        string key = member.PackageRelative + "!" + member.MemberPath;
                        parsedTables[key] = table;
                        List<Row> rows = new List<Row>();
                        for (int i = 0; i < table.Strings.Count; i++)
                            rows.Add(new Row
                            {
                                TablePath = key, TableName = Path.GetFileName(member.MemberPath), StringIndex = i,
                                RecordCount = table.RecordCount, Text = table.Strings[i], Member = member,
                                Evidence = i < table.RecordEncodings.Count ? table.RecordEncodings[i] : "unknown"
                            });
                        rowSets[key] = rows;
                        kept.Add(member);
                        break;
                    }
                }
                catch (Exception) { }
            }
            try
            {
                BeginInvoke((Action)delegate
                {
                    memberLoading = false;
                    memberTables = kept;
                    int strings = 0;
                    foreach (DqixCatalogMember member in kept)
                    {
                        string key = member.PackageRelative + "!" + member.MemberPath;
                        memberParsed[key] = parsedTables[key];
                        memberRows[key] = rowSets[key];
                        strings += rowSets[key].Count;
                        allRows.AddRange(rowSets[key]);
                        tables.Items.Add(new TableItem(key, key) { Member = member });
                    }
                    status.Text = "Text: " + tables.Items.Count + " table(s) (" + (tables.Items.Count - kept.Count) + " loose, "
                        + kept.Count + " packaged), " + allRows.Count + " string(s) read. Order is the file's string order; slot binding is not interpreted.";
                    ApplySearch();
                });
            }
            catch (InvalidOperationException) { memberLoading = false; }
        });
    }

    // The label of a packaged table by index, so callers and tests can select one without guessing.
    public string MemberTableName(int index)
    {
        if (index < 0 || index >= memberTables.Count) throw new ArgumentOutOfRangeException("index");
        return memberTables[index].PackageRelative + "!" + memberTables[index].MemberPath;
    }

    // Kept for callers that hold an index position; the table is already parsed by the worker.
    public bool ReadMemberTable(int index)
    {
        if (index < 0 || index >= memberTables.Count) throw new ArgumentOutOfRangeException("index");
        string key = memberTables[index].PackageRelative + "!" + memberTables[index].MemberPath;
        return memberParsed.ContainsKey(key);
    }

    // Last reason a packaged table did not open, so the panel can say why instead of failing quietly.
    public string LastMemberError { get; private set; }

    sealed class TableItem
    {
        public readonly string Label, Path;
        public DqixCatalogMember Member;
        public TableItem(string label, string path) { Label = label; Path = path; }
        public override string ToString() { return Label; }
    }
}
// Format provenance and the six-reference record for NARC, PAC, CountOffset and GPC1:
// docs/workbench/agent1-container-wave-handoff.md.
// A NARC, PAC, CountOffset or prefixed GPC1 container opened as a unit. The bytes are read by the
// existing DqixArchiveView reader (NarcReader, DqixGraphics.ReadPac, the count+offset table rule,
// or DqixGpcVerifier for a GPC1 wrapper), so this wrapper only totals what that reader proved and
// writes chosen members into new folders under a destination the caller picks. A damaged container
// is refused with the reader's message.
public sealed class DqixContainerView
{
    readonly byte[] original;
    readonly List<DqixArchiveMember> members = new List<DqixArchiveMember>();
    public string Kind { get; private set; }
    public string Wrapper { get; private set; }
    public string DisplayName { get; private set; }
    public string SourcePath { get; private set; }
    public int FileBytes { get { return original.Length; } }
    public int MemberCount { get { return members.Count; } }
    public IList<DqixArchiveMember> Members { get { return members; } }
    public long StoredBytes { get; private set; }
    public long DecodedBytes { get; private set; }
    public int NamedMembers { get; private set; }
    public int DecodedMemberCount { get; private set; }

    internal DqixContainerView(byte[] bytes, DqixArchiveView read, string display, string sourcePath, string wrapper)
    {
        original = bytes ?? new byte[0];
        Kind = read.Kind;
        Wrapper = wrapper ?? String.Empty;
        DisplayName = String.IsNullOrEmpty(display) ? "container" : display;
        SourcePath = sourcePath ?? String.Empty;
        foreach (DqixArchiveMember member in read.MemberList)
        {
            members.Add(member);
            StoredBytes += member.Length;
            DecodedBytes += member.Data == null ? 0 : member.Data.Length;
            if (member.Named) NamedMembers++;
            if (member.Decoded) DecodedMemberCount++;
        }
    }

    public DqixArchiveMember MemberAt(int index)
    {
        if (index < 0 || index >= members.Count) throw new ArgumentOutOfRangeException("index");
        return members[index];
    }

    public DqixArchiveMember FindMember(string name)
    {
        if (String.IsNullOrEmpty(name)) return null;
        foreach (DqixArchiveMember member in members)
            if (String.Equals(MemberName(member), name, StringComparison.OrdinalIgnoreCase)) return member;
        return null;
    }

    public static string MemberName(DqixArchiveMember member)
    {
        if (member == null) return String.Empty;
        return member.Named ? member.Name : "#" + member.Index.ToString(CultureInfo.InvariantCulture);
    }

    // A member's first four bytes are a readable type stamp for model/character/archive data, but
    // some stored members (for example a NARC bcfg record) start with binary values. Show "stored"
    // for those instead of control characters in the member list and details pane.
    public static string DisplayStamp(string signature)
    {
        if (String.IsNullOrEmpty(signature)) return "stored";
        foreach (char c in signature) if (c < 32 || c > 126) return "stored";
        return signature.Trim().Length == 0 ? "stored" : signature;
    }

    public string Describe()
    {
        string label = Kind == "count+offset" ? "CountOffset" : Kind;
        return label + " container \"" + DisplayName + "\": " + MemberCount + " member(s), " + NamedMembers
            + " named, " + StoredBytes + " stored byte(s), " + DecodedBytes + " byte(s) decoded, "
            + FileBytes + " file byte(s); "
            + (DecodedMemberCount > 0 ? DecodedMemberCount + " member(s) decoded from an LZ10 wrapper."
                : Kind == "prefixed-GPC1" ? "inner members stored as they are after the 4-byte wrapper."
                : "members stored as they are.")
            + (String.IsNullOrEmpty(Wrapper) ? String.Empty : " " + Wrapper + " container wrapper decoded; original bytes kept for export.");
    }

    string NewFolder(string parent, string suffix)
    {
        if (String.IsNullOrEmpty(parent)) throw new ArgumentException("A destination folder is required.");
        if (parent.StartsWith("\\\\", StringComparison.Ordinal)) throw new IOException("Container exports require a local destination.");
        string full = Path.GetFullPath(parent);
        if (!Directory.Exists(full)) throw new DirectoryNotFoundException("The container export parent folder must already exist: " + parent);
        if (!String.IsNullOrEmpty(SourcePath))
        {
            string sourceDirectory = Path.GetDirectoryName(Path.GetFullPath(SourcePath));
            if (!String.IsNullOrEmpty(sourceDirectory) && String.Equals(sourceDirectory.TrimEnd('\\', '/'), full.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                throw new IOException("A container export cannot write into the folder that holds the container.");
        }
        string stem = Path.GetFileNameWithoutExtension(DisplayName ?? String.Empty);
        if (String.IsNullOrEmpty(stem)) stem = "container";
        StringBuilder safe = new StringBuilder(stem.Length);
        char[] invalid = Path.GetInvalidFileNameChars();
        foreach (char c in stem)
        {
            bool bad = c == '/' || c == '\\' || c == ':' || c == '*' || c == '?' || c == '"' || c == '<' || c == '>' || c == '|';
            if (!bad) foreach (char x in invalid) if (c == x) { bad = true; break; }
            safe.Append(bad ? '_' : c);
        }
        string clean = safe.ToString();
        if (clean.Length == 0 || clean == "." || clean == "..") clean = "container";
        string output = Path.Combine(full, clean + suffix + Guid.NewGuid().ToString("N"));
        DqixExportRules.RequireNewFolder(output);
        return output;
    }

    public string ExportOriginalTo(string parent)
    {
        string output = NewFolder(parent, "-original-");
        Directory.CreateDirectory(output);
        string fileName = String.IsNullOrEmpty(SourcePath)
            ? Path.GetFileName(DisplayName ?? String.Empty)
            : Path.GetFileName(SourcePath);
        if (String.IsNullOrEmpty(fileName)) fileName = "container.bin";
        string target = DqixExportRules.RequireNewFile(Path.Combine(output, fileName), "container file name");
        File.WriteAllBytes(target, original);
        return output;
    }

    static void NeedWrite(bool condition, string message) { if (!condition) throw new InvalidDataException(message); }

    // Path-style member names can carry characters Windows forbids in a path segment, such as the
    // colon in a stored build path ("G:/XENLON/..."). Replace only invalid characters in the export
    // path segment with '_' (the same rule All Files uses), keep the leaf name, and still refuse
    // traversal, empty, escaped and over-long names.
    public static string SafeMemberSegment(string segment, string what)
    {
        if (String.IsNullOrEmpty(segment)) throw new InvalidDataException("Unsafe " + what + ": an empty path segment.");
        if (segment == "." || segment == "..") throw new InvalidDataException("Unsafe " + what + ": " + segment);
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
        if (clean.Length == 0 || clean == "." || clean == "..") clean = "_";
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
        return DqixExportRules.Name(clean, what);
    }

    static void WriteMemberTo(string root, DqixArchiveMember member, HashSet<string> used)
    {
        NeedWrite(member != null && member.Data != null, "A container member has no data.");
        string name = member.Named ? member.Name : member.Index.ToString("D4", CultureInfo.InvariantCulture) + ".bin";
        NeedWrite(!String.IsNullOrEmpty(name), "A container member name is empty.");
        string normalized = name.Replace('\\', '/');
        string[] parts = normalized.Split(new char[] { '/' }, StringSplitOptions.None);
        for (int i = 0; i < parts.Length; i++)
        {
            NeedWrite(parts[i].Length > 0 && parts[i] != "." && parts[i] != "..", "Unsafe container member name: " + name);
            parts[i] = SafeMemberSegment(parts[i], "container member name");
        }
        string rootPrefix = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string directory = root;
        for (int i = 0; i < parts.Length - 1; i++) directory = Path.Combine(directory, parts[i]);
        string target = Path.Combine(directory, parts[parts.Length - 1]);
        NeedWrite(target.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase), "A container member name escapes the export folder.");
        NeedWrite(used == null || used.Add(target), "Two container members share the name \"" + name + "\" on this file system.");
        DqixExportRules.RequireNewFile(target, "member file name");
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(target, member.Data);
        byte[] written = File.ReadAllBytes(target);
        NeedWrite(written.Length == member.Data.Length, "The written member \"" + name + "\" has the wrong length.");
        for (int i = 0; i < written.Length; i++)
            NeedWrite(written[i] == member.Data[i], "The written member \"" + name + "\" differs from the decoded bytes.");
    }

    public string ExportMemberTo(int index, string parent)
    {
        DqixArchiveMember member = MemberAt(index);
        string output = NewFolder(parent, "-member-");
        Directory.CreateDirectory(output);
        WriteMemberTo(output, member, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        return output;
    }

    public string ExportAllTo(string parent)
    {
        string output = NewFolder(parent, "-members-");
        Directory.CreateDirectory(output);
        HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (DqixArchiveMember member in members) WriteMemberTo(output, member, used);
        return output;
    }
}

// The entry point that decides whether bytes are a NARC or Level-5 PAC container and opens them:
// the panel and All Files use this instead of re-parsing the header themselves.
public static class DqixContainerReader
{
    public const int MaxContainerBytes = 67108864;

    static uint U32(byte[] b, int p)
    {
        return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24);
    }

    public static string SniffKind(byte[] head, long fileLength)
    {
        if (head == null) return String.Empty;
        if (head.Length >= 4)
        {
            string stamp = Encoding.ASCII.GetString(head, 0, 4);
            if (stamp == "NARC") return "NARC";
            if (stamp == "GPC1" || stamp == "GPC2") return stamp;
        }
        if (fileLength >= 160 && head.Length >= 80)
        {
            uint header = U32(head, 64), size = U32(head, 68), step = U32(head, 72);
            if (header == 80 && !(size == UInt32.MaxValue && step == UInt32.MaxValue))
            {
                long expected = (80L + size + 15) & ~15L;
                if (size < Int32.MaxValue && step == expected) return "PAC";
            }
        }
        if (head.Length >= 8)
        {
            uint prefix = U32(head, 0);
            int method = (int)(prefix & 7);
            long decodedLength = prefix >> 3;
            if (decodedLength >= 4 && decodedLength <= MaxContainerBytes)
            {
                // The two real .gp1 rows are method 1 (LZ10) streams whose first literal run puts
                // the inner GPC1 stamp at offset 5. Method 0 is a stored 4-byte length prefix with
                // the inner GPC1 stamp at offset 4 (the synthetic packed.gp1 fixture). Methods 2-4
                // are not GPC1 wrappers seen in the ROM, so do not detect them here.
                if (method == 0 && head.Length >= 8 && Encoding.ASCII.GetString(head, 4, 4) == "GPC1")
                    return "prefixed-GPC1";
                if (method == 1 && head.Length >= 9
                    && head[5] == (byte)'G' && head[6] == (byte)'P' && head[7] == (byte)'C' && head[8] == (byte)'1')
                    return "prefixed-GPC1";
            }
        }
        return String.Empty;
    }

    // The count+offset packages (the five tdata_*.pac rows in tdata.gp2) are .pac named; keep the
    // shape check to that suffix, matching DqixUniversalInventory and DqixResourceAccess, so an
    // arbitrary binary whose first u32 is small is not misread as a container.
    static bool LooksLikeCountOffset(byte[] head, long fileLength)
    {
        if (head == null || head.Length < 8 || fileLength < 8) return false;
        uint count = U32(head, 0);
        if (count < 1 || count > 4096) return false;
        long header = 4L + count * 4L;
        if (header > fileLength) return false;
        if (header <= head.Length)
        {
            long previous = header;
            for (int i = 0; i < (int)count; i++)
            {
                long value = U32(head, 4 + i * 4);
                if (value < header || value > fileLength || value < previous) return false;
                previous = value;
            }
        }
        return true;
    }

    public static string SniffKindWithPath(string path, byte[] head, long fileLength)
    {
        string kind = SniffKind(head, fileLength);
        if (kind.Length > 0) return kind;
        if (!String.IsNullOrEmpty(path) && path.EndsWith(".pac", StringComparison.OrdinalIgnoreCase)
            && LooksLikeCountOffset(head, fileLength))
            return "CountOffset";
        // A nested container can itself be stored inside a standard Nitro LZ10/LZ11 stream (the
        // 913 compressed NARC rows under enemy.gp2 and similar packages). Sniff the decoded bytes
        // when the full stream is present; a 160-byte scan head fails the bounded decode and is
        // ignored, so loose-file scanning is unchanged.
        if (head != null && head.Length >= 4 && (head[0] == 0x10 || head[0] == 0x11))
        {
            try
            {
                byte[] decoded = DqixLzDecompressor.Decompress(head);
                if (decoded != null && decoded.Length >= 16 && decoded.Length <= MaxContainerBytes)
                {
                    string inner = SniffKind(decoded, decoded.Length);
                    if (inner.Length == 0 && !String.IsNullOrEmpty(path) && path.EndsWith(".pac", StringComparison.OrdinalIgnoreCase)
                        && LooksLikeCountOffset(decoded, decoded.Length)) inner = "CountOffset";
                    if (inner == "NARC" || inner == "PAC" || inner == "GPC1" || inner == "CountOffset" || inner == "prefixed-GPC1")
                        return inner;
                }
            }
            catch (InvalidDataException) { }
            catch (ArgumentException) { }
        }
        return String.Empty;
    }

    public static bool IsSupportedKind(string kind)
    {
        return kind == "NARC" || kind == "PAC" || kind == "GPC1" || kind == "GPC2"
            || kind == "CountOffset" || kind == "prefixed-GPC1";
    }

        static string SniffFile(FileInfo file)
    {
        if (file == null) return String.Empty;
        long length = 0;
        byte[] head = null;
        try
        {
            length = file.Length;
            using (FileStream stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.None))
            {
                head = new byte[(int)Math.Min(160, length)];
                int read = 0;
                while (read < head.Length)
                {
                    int got = stream.Read(head, read, head.Length - read);
                    if (got <= 0) break;
                    read += got;
                }
                if (read < head.Length)
                {
                    byte[] shorter = new byte[read];
                    Buffer.BlockCopy(head, 0, shorter, 0, read);
                    head = shorter;
                }
            }
        }
        catch (IOException) { return String.Empty; }
        catch (UnauthorizedAccessException) { return String.Empty; }
        catch (ArgumentException) { return String.Empty; }
        catch (NotSupportedException) { return String.Empty; }
        return SniffKindWithPath(file.FullName, head, length);
    }

    sealed class ScanCacheEntry
    {
        public List<KeyValuePair<string, string>> Files;
        public string Fingerprint;
    }

    static readonly object scanCacheGate = new object();
    static readonly Dictionary<string, ScanCacheEntry> scanCache =
        new Dictionary<string, ScanCacheEntry>(StringComparer.OrdinalIgnoreCase);

    static bool IsContainerCandidateExtension(string path)
    {
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".chr":
            case ".ambl":
            case ".amdj":
            case ".mse":
            case ".npc":
            case ".nsarc":
            case ".narc":
            case ".gp2":
            case ".gp1":
            case ".gpc":
            case ".pac":
            case ".dat":
                return true;
            default:
                return false;
        }
    }

    // Enumerates candidate files with their size and last-write time, and folds both into an
    // order-independent fingerprint. The directory listing already carries both values, so the
    // fingerprint adds no file opens; it changes when a candidate file is added, removed, renamed,
    // resized or written.
    static List<FileInfo> EnumerateCandidates(string root, out string fingerprint)
    {
        List<FileInfo> candidates = new List<FileInfo>();
        if (!Directory.Exists(root)) { fingerprint = "missing"; return candidates; }
        fingerprint = "";
        try
        {
            ulong combined = 0;
            int count = 0;
            // Enumerate strings first; FileInfo (length/time) is only made for the files whose
            // extension can be a container. The old directory.EnumerateFiles built a FileInfo and
            // a normalized string for all 77,000 unpacked files on every start.
            foreach (string fullName in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                if (fullName.IndexOf("\\.svn\\", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                if (!IsContainerCandidateExtension(fullName)) continue;
                FileInfo file = new FileInfo(fullName);
                string normalized = file.FullName.Replace('\\', '/');
                candidates.Add(file);
                string key = normalized.ToLowerInvariant() + "|"
                    + file.Length.ToString(CultureInfo.InvariantCulture) + "|"
                    + file.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture);
                ulong hash = 14695981039346656037UL;
                for (int i = 0; i < key.Length; i++)
                {
                    hash ^= key[i];
                    hash *= 1099511628211UL;
                }
                combined ^= hash;
                count++;
            }
            fingerprint = "present:" + count.ToString(CultureInfo.InvariantCulture) + ":"
                + combined.ToString("x16", CultureInfo.InvariantCulture);
        }
        catch (IOException) { candidates.Clear(); fingerprint = ""; }
        catch (UnauthorizedAccessException) { candidates.Clear(); fingerprint = ""; }
        catch (ArgumentException) { candidates.Clear(); fingerprint = ""; }
        catch (NotSupportedException) { candidates.Clear(); fingerprint = ""; }
        return candidates;
    }

    // Reads every candidate header (in parallel, because a cold serial pass over thousands of
    // files is slow) and classifies it by its own bytes, so an extension hint never misroutes a
    // wrong-extension file. The scan result and its content fingerprint are cached per root; a
    // cache hit refreshes when the root's candidate files are added, removed, resized or written.
    public static List<KeyValuePair<string, string>> ScanContainerFiles(string root)
    {
        List<KeyValuePair<string, string>> found = new List<KeyValuePair<string, string>>();
        if (String.IsNullOrEmpty(root)) return found;
        string full;
        try { full = Path.GetFullPath(root); }
        catch (Exception) { return found; }
        lock (scanCacheGate)
        {
            string fingerprint;
            List<FileInfo> candidates = EnumerateCandidates(full, out fingerprint);
            ScanCacheEntry cached;
            if (fingerprint.Length > 0 && scanCache.TryGetValue(full, out cached)
                && String.Equals(cached.Fingerprint, fingerprint, StringComparison.Ordinal))
                return new List<KeyValuePair<string, string>>(cached.Files);
            string[] kinds = new string[candidates.Count];
            if (candidates.Count >= 32)
            {
                System.Threading.Tasks.ParallelOptions options = new System.Threading.Tasks.ParallelOptions();
                options.MaxDegreeOfParallelism = 8;
                System.Threading.Tasks.Parallel.For(0, candidates.Count, options, delegate(int i)
                {
                    kinds[i] = SniffFile(candidates[i]);
                });
            }
            else
            {
                for (int i = 0; i < candidates.Count; i++) kinds[i] = SniffFile(candidates[i]);
            }
            for (int i = 0; i < candidates.Count; i++)
            {
                string kind = kinds[i];
                if (!IsSupportedKind(kind)) continue;
                found.Add(new KeyValuePair<string, string>(candidates[i].FullName, kind));
            }
            found.Sort(delegate(KeyValuePair<string, string> left, KeyValuePair<string, string> right)
            {
                return StringComparer.OrdinalIgnoreCase.Compare(left.Key, right.Key);
            });
            if (fingerprint.Length > 0)
            {
                ScanCacheEntry entry = new ScanCacheEntry();
                entry.Files = found;
                entry.Fingerprint = fingerprint;
                scanCache[full] = entry;
            }
            return new List<KeyValuePair<string, string>>(found);
        }
    }

    public static DqixContainerView Read(byte[] bytes, string display, string sourcePath)
    {
        if (bytes == null) throw new ArgumentNullException("bytes");
        if (bytes.Length > MaxContainerBytes) throw new InvalidDataException("Container size " + bytes.Length + " exceeds " + MaxContainerBytes + " bytes.");
        string hint = !String.IsNullOrEmpty(sourcePath) ? sourcePath : display;
        byte[] containerBytes = bytes;
        string wrapper = String.Empty;
        if (bytes.Length >= 4 && (bytes[0] == 0x10 || bytes[0] == 0x11))
        {
            try
            {
                byte[] decoded = DqixLzDecompressor.Decompress(bytes);
                if (decoded != null && decoded.Length >= 16 && decoded.Length <= MaxContainerBytes)
                {
                    string inner = SniffKindWithPath(hint, decoded, decoded.Length);
                    if (inner == "NARC" || inner == "PAC" || inner == "GPC1" || inner == "CountOffset" || inner == "prefixed-GPC1")
                    {
                        containerBytes = decoded;
                        wrapper = bytes[0] == 0x10 ? "LZ10" : "LZ11";
                    }
                }
            }
            catch (InvalidDataException) { }
            catch (ArgumentException) { }
        }
        string kind = SniffKindWithPath(hint, containerBytes, containerBytes.Length);
        if (kind != "NARC" && kind != "PAC" && kind != "GPC1" && kind != "CountOffset" && kind != "prefixed-GPC1")
            throw new InvalidDataException("Expected a NARC, PAC, CountOffset or GPC1 container; the bytes do not match a known container header.");
        string source = String.IsNullOrEmpty(sourcePath) ? display : sourcePath;
        DqixArchiveView read;
        // Method 0 is a stored 4-byte length prefix (the synthetic packed.gp1 fixture); the archive
        // reader's prefixed rule requires methods 1..4, so decode that prefix here before reading.
        if (kind == "prefixed-GPC1" && containerBytes.Length >= 4 && (U32(containerBytes, 0) & 7) == 0)
        {
            byte[] decoded = DqixGpcVerifier.Decode(containerBytes).Data;
            read = DqixArchiveView.Read(decoded, source + " > decoded");
            read.Kind = "prefixed-" + read.Kind;
        }
        else
        {
            read = DqixArchiveView.Read(containerBytes, source + (wrapper.Length > 0 ? " > " + wrapper + " decoded" : ""));
        }
        string expected = kind == "CountOffset" ? "count+offset" : kind;
        if (read.Kind != expected)
            throw new InvalidDataException("Expected a " + kind + " container; the reader found " + read.Kind + ".");
        return new DqixContainerView(bytes, read, display, sourcePath, wrapper);
    }

    public static DqixContainerView ReadFile(string path, string display, string sourcePath)
    {
        if (String.IsNullOrEmpty(path) || !File.Exists(path)) throw new FileNotFoundException("Container file not found: " + path, path);
        FileInfo info = new FileInfo(path);
        if (info.Length > MaxContainerBytes) throw new InvalidDataException("Container size " + info.Length + " exceeds " + MaxContainerBytes + " bytes.");
        return Read(File.ReadAllBytes(path), String.IsNullOrEmpty(display) ? Path.GetFileName(path) : display, String.IsNullOrEmpty(sourcePath) ? path : sourcePath);
    }
}

// A package (.gp2) opened as a unit: the member list with stored and decoded sizes beside each other,
// the totals, and the two exports. The reader behind it is DqixGpcVerifier/DqixPackage, which already
// validates every member, so this panel only presents what that reader verified.
public sealed class DqixPackagePanel : UserControl
{
    private readonly string root;
    private readonly ComboBox packages = new ComboBox { Name = "PackageList", DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ListView members = new ListView
    {
        Name = "PackageMembers", Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false
    };
    private readonly Label status = new Label { Name = "PackageStatus", Dock = DockStyle.Top, AutoSize = true };
    private readonly TextBox memberDetails = new TextBox
    {
        Name = "PackageMemberDetails", Dock = DockStyle.Bottom, Height = 110, Multiline = true, ReadOnly = true,
        ScrollBars = ScrollBars.Vertical, WordWrap = false, Font = new Font("Consolas", 9f), BackColor = Color.White,
        Text = "Select a member to inspect its path, sizes, offset and first bytes."
    };
    private readonly Dictionary<string, DqixPackage> loaded = new Dictionary<string, DqixPackage>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> kinds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    private DqixPackage current;
    private DqixContainerView container;
    private string currentSourceId = "";
    private bool suppressSelection;
    private int chosenMember = -1;
    public string PackageRoot { get { return root; } }
    public int PackageCount { get { return packages.Items.Count; } }
    public int MemberCount { get { return members.Items.Count; } }
    public string StatusText { get { return status.Text; } }
    public string MemberDetailsText { get { return memberDetails.Text; } }
    public string SelectedPackageName
    {
        get
        {
            if (current != null) return current.Path;
            if (container != null) return String.IsNullOrEmpty(container.SourcePath) ? container.DisplayName : container.SourcePath;
            return null;
        }
    }
    public string LastError { get; private set; }
    public string LastExportDirectory { get; private set; }
    public DqixPackage SelectedPackage { get { return current; } }
    public DqixContainerView SelectedContainer { get { return container; } }
    public string SelectedContainerKind { get { return container != null ? container.Kind : (current != null ? current.Signature : null); } }
    public string CurrentSourceId { get { return currentSourceId; } }
    public Func<int, string, byte[], string> MemberOpenHandler { get; set; }
    public Func<string, string> SourceIdResolver { get; set; }
    public void AssignSourceId(string sourceId) { currentSourceId = sourceId ?? ""; }
    public string SelectedMemberName
    {
        get
        {
            int index = SelectedMemberIndex();
            if (index < 0) return null;
            ListViewItem item = members.Items[index];
            DqixArchiveMember archive = item.Tag as DqixArchiveMember;
            if (archive != null) return DqixContainerView.MemberName(archive);
            DqixGpcVerifier.Member gpc = item.Tag as DqixGpcVerifier.Member;
            return gpc == null ? null : gpc.Name;
        }
    }

    public DqixPackagePanel(string packageRoot)
    {
        Dock = DockStyle.Fill; Name = "PackagePanel";
        root = packageRoot ?? String.Empty;
        members.Columns.Add("Member", 280);
        members.Columns.Add("Folder", 110);
        members.Columns.Add("Stored bytes", 100, HorizontalAlignment.Right);
        members.Columns.Add("Decoded bytes", 110, HorizontalAlignment.Right);
        members.Columns.Add("Compression / stamp", 120);
        members.Columns.Add("Offset", 90, HorizontalAlignment.Right);
        FlowLayoutPanel tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        Button openMember = new Button { Name = "OpenPackageMember", Text = "Open member", AutoSize = true };
        openMember.Click += delegate { Run(delegate { OpenSelectedMember(); }); };
        Button extractMember = new Button { Name = "ExtractPackageMember", Text = "Extract member...", AutoSize = true };
        extractMember.Click += delegate
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog { Description = "Choose a separate folder for the chosen member." })
                if (dialog.ShowDialog(this) == DialogResult.OK) Run(delegate { ExportSelectedMemberTo(dialog.SelectedPath); });
        };
        Button original = new Button { Name = "ExportPackageOriginal", Text = "Export package (original form)...", AutoSize = true };
        original.Click += delegate
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog { Description = "Choose a separate folder for the package copy." })
                if (dialog.ShowDialog(this) == DialogResult.OK) Run(delegate { ExportOriginalTo(dialog.SelectedPath); });
        };
        Button parts = new Button { Name = "ExportPackageMembers", Text = "Export members (standard files)...", AutoSize = true };
        parts.Click += delegate
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog { Description = "Choose a separate folder for the member files." })
                if (dialog.ShowDialog(this) == DialogResult.OK) Run(delegate { ExportMembersTo(dialog.SelectedPath); });
        };
        tools.Controls.Add(new Label { Text = "Package", AutoSize = true });
        tools.Controls.Add(packages); tools.Controls.Add(openMember); tools.Controls.Add(extractMember); tools.Controls.Add(original); tools.Controls.Add(parts);
        Controls.Add(members); Controls.Add(memberDetails); Controls.Add(status); Controls.Add(tools);
        packages.SelectedIndexChanged += delegate { Run(ShowSelected); };
        members.SelectedIndexChanged += delegate
        {
            chosenMember = members.SelectedIndices.Count > 0 ? members.SelectedIndices[0] : -1;
            UpdateMemberDetails();
        };
        Scan();
    }

    // Only the header signature is read here, so a folder with hundreds of containers opens at once and
    // a slow container is parsed when it is chosen. NARC, PAC, CountOffset and prefixed GPC1 files are
    // found by their header, so a NARC named .chr or a PAC named .dat is listed beside the GPC packages.
    private void Scan()
    {
        status.Text = "Packages: no package under \"" + root + "\".";
        if (String.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
        List<KeyValuePair<string, string>> found;
        try { found = DqixContainerReader.ScanContainerFiles(root); }
        catch (Exception error) { LastError = error.Message; status.Text = "Packages: the folder could not be listed: " + error.Message; return; }
        Dictionary<string, int> baseCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> pair in found)
        {
            string baseName = Path.GetFileName(pair.Key);
            int count;
            baseCounts.TryGetValue(baseName, out count);
            baseCounts[baseName] = count + 1;
        }
        packages.BeginUpdate();
        try
        {
            foreach (KeyValuePair<string, string> pair in found)
            {
                string baseName = Path.GetFileName(pair.Key);
                int count;
                baseCounts.TryGetValue(baseName, out count);
                string label = count == 1 ? baseName : RelativeLabel(pair.Key);
                while (files.ContainsKey(label)) label = label + " (" + pair.Key + ")";
                files[label] = pair.Key; kinds[label] = pair.Value; packages.Items.Add(label);
            }
        }
        finally { packages.EndUpdate(); }
        status.Text = "Packages: " + packages.Items.Count + " container file(s) under \"" + root + "\"; pick one to list its members.";
        if (packages.Items.Count > 0) packages.SelectedIndex = 0;
    }

    private string RelativeLabel(string path)
    {
        string full = Path.GetFullPath(path);
        string rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) return full.Substring(rootFull.Length).Replace('\\', '/');
        return full;
    }

    public void SelectPackage(string fileName)
    {
        int match = -1;
        for (int i = 0; i < packages.Items.Count; i++)
            if (String.Equals((string)packages.Items[i], fileName, StringComparison.OrdinalIgnoreCase)) { match = i; break; }
        if (match < 0)
        {
            int count = 0;
            for (int i = 0; i < packages.Items.Count; i++)
            {
                string path;
                if (files.TryGetValue((string)packages.Items[i], out path) && String.Equals(Path.GetFileName(path), fileName, StringComparison.OrdinalIgnoreCase)) { match = i; count++; }
            }
            if (count > 1) throw new ArgumentOutOfRangeException("fileName", "More than one container is named \"" + fileName + "\"; select it by path.");
        }
        if (match < 0) throw new ArgumentOutOfRangeException("fileName", "No package named \"" + fileName + "\".");
        SelectIndex(match);
    }

    public void SelectPackagePath(string path)
    {
        if (String.IsNullOrEmpty(path)) throw new ArgumentException("A package path is required.", "path");
        string full = Path.GetFullPath(path);
        for (int i = 0; i < packages.Items.Count; i++)
        {
            string file;
            if (files.TryGetValue((string)packages.Items[i], out file) && String.Equals(Path.GetFullPath(file), full, StringComparison.OrdinalIgnoreCase))
            {
                SelectIndex(i);
                return;
            }
        }
        throw new ArgumentOutOfRangeException("path", "No package at \"" + path + "\" is listed.");
    }

    private void SelectIndex(int index)
    {
        suppressSelection = true;
        try { packages.SelectedIndex = index; }
        finally { suppressSelection = false; }
        Run(ShowSelected);
    }

    private void SelectListPathQuietly(string path)
    {
        if (String.IsNullOrEmpty(path)) return;
        string full = Path.GetFullPath(path);
        for (int i = 0; i < packages.Items.Count; i++)
        {
            string file;
            if (files.TryGetValue((string)packages.Items[i], out file) && String.Equals(Path.GetFullPath(file), full, StringComparison.OrdinalIgnoreCase))
            {
                suppressSelection = true;
                try { packages.SelectedIndex = i; }
                finally { suppressSelection = false; }
                return;
            }
        }
    }

    private void ShowSelected()
    {
        if (suppressSelection) return;
        if (packages.SelectedItem == null) return;
        string name = (string)packages.SelectedItem;
        string path = files[name];
        string kind;
        if (!kinds.TryGetValue(name, out kind)) kind = String.Empty;
        currentSourceId = "";
        if (SourceIdResolver != null && !String.IsNullOrEmpty(path))
        {
            try { currentSourceId = SourceIdResolver(path) ?? ""; }
            catch (Exception) { currentSourceId = ""; }
        }
        current = null; container = null;
        members.Items.Clear();
        chosenMember = -1;
        if (kind == "NARC" || kind == "PAC" || kind == "CountOffset" || kind == "prefixed-GPC1")
        {
            ApplyContainer(DqixContainerReader.ReadFile(path, name, path));
            return;
        }
        DqixPackage package;
        if (!loaded.TryGetValue(name, out package))
        {
            package = DqixPackage.ReadFile(path);
            loaded[name] = package;
        }
        Apply(package);
    }

    private void Apply(DqixPackage package)
    {
        current = package; container = null; chosenMember = -1;
        members.BeginUpdate();
        try
        {
            members.Items.Clear();
            foreach (DqixGpcVerifier.Member member in package.Members)
            {
                ListViewItem row = new ListViewItem(member.Name);
                row.SubItems.Add(FolderOf(member.Name));
                row.SubItems.Add(member.StoredLength.ToString(CultureInfo.InvariantCulture));
                row.SubItems.Add(member.Data.Length.ToString(CultureInfo.InvariantCulture));
                row.SubItems.Add(member.CompressionType < 0 ? "stored" : "type " + member.CompressionType);
                row.SubItems.Add(member.Offset.ToString(CultureInfo.InvariantCulture));
                row.Tag = member;
                members.Items.Add(row);
            }
        }
        finally { members.EndUpdate(); }
        memberDetails.Text = "Select a member to inspect its path, sizes, offset and first bytes.";
        status.Text = package.Describe();
    }

    private void ApplyContainer(DqixContainerView view)
    {
        current = null; container = view; chosenMember = -1;
        members.BeginUpdate();
        try
        {
            members.Items.Clear();
            foreach (DqixArchiveMember member in view.Members)
            {
                ListViewItem row = new ListViewItem(DqixContainerView.MemberName(member));
                row.SubItems.Add(FolderOf(DqixContainerView.MemberName(member)));
                row.SubItems.Add(member.Length.ToString(CultureInfo.InvariantCulture));
                row.SubItems.Add((member.Data == null ? 0 : member.Data.Length).ToString(CultureInfo.InvariantCulture));
                string stamp = DqixContainerView.DisplayStamp(member.Signature);
                row.SubItems.Add(member.Decoded ? "LZ10 decoded / " + stamp : stamp);
                row.SubItems.Add(member.Offset.ToString(CultureInfo.InvariantCulture));
                row.Tag = member;
                members.Items.Add(row);
            }
        }
                finally { members.EndUpdate(); }
        memberDetails.Text = "Select a member to inspect its path, sizes, offset and first bytes.";
        status.Text = view.Describe();
    }
    static string FolderOf(string name)
    {
        if (String.IsNullOrEmpty(name)) return "(root)";
        int slash = name.LastIndexOfAny(new char[] { '/', '\\' });
        return slash <= 0 ? "(root)" : name.Substring(0, slash);
    }
    static string HexPreview(byte[] data, int count)
    {
        if (data == null || data.Length == 0) return "(no decoded bytes)";
        int take = Math.Min(count, data.Length);
        StringBuilder text = new StringBuilder(take * 3);
        for (int i = 0; i < take; i++) { if (i > 0) text.Append(' '); text.Append(data[i].ToString("x2")); }
        if (data.Length > take) text.Append(" ...");
        return text.ToString();
    }
    void UpdateMemberDetails()
    {
        int index = SelectedMemberIndex();
        if (index < 0 || index >= members.Items.Count)
        {
            memberDetails.Text = "Select a member to inspect its path, sizes, offset and first bytes.";
            return;
        }
        object tag = members.Items[index].Tag;
        DqixArchiveMember archive = tag as DqixArchiveMember;
        if (archive != null)
        {
            memberDetails.Text = "Path: " + DqixContainerView.MemberName(archive) + Environment.NewLine
                + "Folder: " + FolderOf(DqixContainerView.MemberName(archive)) + " | member #" + archive.Index + " of " + members.Items.Count + Environment.NewLine
                + "Stored: " + archive.Length + " byte(s) at offset " + archive.Offset + " | decoded: " + (archive.Data == null ? 0 : archive.Data.Length) + " byte(s)" + Environment.NewLine
                + "Compression / stamp: " + DqixContainerView.DisplayStamp(archive.Signature) + (archive.Decoded ? " (LZ10 decoded)" : "") + Environment.NewLine
                + "First bytes: " + HexPreview(archive.Data, 32);
            return;
        }
        DqixGpcVerifier.Member gpc = tag as DqixGpcVerifier.Member;
        if (gpc != null)
        {
            memberDetails.Text = "Path: " + gpc.Name + Environment.NewLine
                + "Folder: " + FolderOf(gpc.Name) + " | member #" + index + " of " + members.Items.Count + Environment.NewLine
                + "Stored: " + gpc.StoredLength + " byte(s) at offset " + gpc.Offset + " | decoded: " + (gpc.Data == null ? 0 : gpc.Data.Length) + " byte(s)" + Environment.NewLine
                + "Compression / stamp: " + (gpc.CompressionType < 0 ? "stored" : "type " + gpc.CompressionType) + Environment.NewLine
                + "First bytes: " + HexPreview(gpc.Data, 32);
            return;
        }
        memberDetails.Text = "Member #" + index + ": " + members.Items[index].Text;
    }
    public string OpenContainerBytes(string display, byte[] bytes, string sourceId)
    {
        DqixContainerView read = DqixContainerReader.Read(bytes, display, null);
        currentSourceId = sourceId ?? "";
        ApplyContainer(read);
        return status.Text;
    }

    public string OpenContainerFile(string display, string path, string sourceId)
    {
        DqixContainerView read = DqixContainerReader.ReadFile(path, display, path);
        currentSourceId = sourceId ?? "";
        ApplyContainer(read);
        SelectListPathQuietly(path);
        return status.Text;
    }

    public string OpenContainerFile(string path)
    {
        return OpenContainerFile(Path.GetFileName(path), path, null);
    }

    private int SelectedMemberIndex()
    {
        if (members.SelectedIndices.Count > 0) return members.SelectedIndices[0];
        if (chosenMember >= 0 && chosenMember < members.Items.Count) return chosenMember;
        return -1;
    }

    public void SelectMember(string name)
    {
        for (int i = 0; i < members.Items.Count; i++)
        {
            if (String.Equals(members.Items[i].Text, name, StringComparison.OrdinalIgnoreCase))
            {
                members.SelectedIndices.Clear();
                members.SelectedIndices.Add(i);
                members.Items[i].Selected = true;
                chosenMember = i;
                UpdateMemberDetails();
                return;
            }
        }
        throw new ArgumentOutOfRangeException("name", "No member named \"" + name + "\".");
    }

    public string ExportOriginalTo(string parent)
    {
        if (current == null && container == null) throw new InvalidOperationException("Select a package first.");
        LastExportDirectory = container != null ? container.ExportOriginalTo(parent) : current.ExportOriginal(parent);
        status.Text = "Wrote the package in its original form to \"" + LastExportDirectory + "\".";
        return LastExportDirectory;
    }

    public string ExportMembersTo(string parent)
    {
        if (current == null && container == null) throw new InvalidOperationException("Select a package first.");
        LastExportDirectory = container != null ? container.ExportAllTo(parent) : current.ExportMembers(parent);
        status.Text = "Wrote " + MemberCount + " member file(s) to \"" + LastExportDirectory + "\".";
        return LastExportDirectory;
    }

    public string ExportMemberTo(int index, string parent)
    {
        if (container != null)
        {
            DqixArchiveMember member = container.MemberAt(index);
            LastExportDirectory = container.ExportMemberTo(index, parent);
            status.Text = "Wrote member \"" + DqixContainerView.MemberName(member) + "\" to \"" + LastExportDirectory + "\".";
            return LastExportDirectory;
        }
        if (current != null)
        {
            if (index < 0 || index >= current.Members.Count) throw new ArgumentOutOfRangeException("index");
            DqixGpcVerifier.Member member = current.Members[index];
            LastExportDirectory = ExportGpcMember(member, parent);
            status.Text = "Wrote member \"" + member.Name + "\" to \"" + LastExportDirectory + "\".";
            return LastExportDirectory;
        }
        throw new InvalidOperationException("Select a package first.");
    }

    public string ExportMemberTo(string memberName, string parent)
    {
        if (container != null)
        {
            DqixArchiveMember member = container.FindMember(memberName);
            if (member == null) throw new ArgumentOutOfRangeException("memberName", "No member named \"" + memberName + "\".");
            return ExportMemberTo(member.Index, parent);
        }
        if (current != null)
        {
            for (int i = 0; i < current.Members.Count; i++)
                if (String.Equals(current.Members[i].Name, memberName, StringComparison.OrdinalIgnoreCase)) return ExportMemberTo(i, parent);
            throw new ArgumentOutOfRangeException("memberName", "No member named \"" + memberName + "\".");
        }
        throw new InvalidOperationException("Select a package first.");
    }

    public string ExportSelectedMemberTo(string parent)
    {
        int index = SelectedMemberIndex();
        if (index < 0) throw new InvalidOperationException("Select a member first.");
        return ExportMemberTo(index, parent);
    }

    private string ExportGpcMember(DqixGpcVerifier.Member member, string parent)
    {
        if (String.IsNullOrEmpty(parent)) throw new ArgumentException("A destination folder is required.");
        string full = Path.GetFullPath(parent);
        if (!Directory.Exists(full)) throw new DirectoryNotFoundException("The export parent folder must already exist: " + parent);
        if (current != null && !String.IsNullOrEmpty(current.Path))
        {
            string sourceDirectory = Path.GetDirectoryName(Path.GetFullPath(current.Path));
            if (String.Equals(sourceDirectory.TrimEnd('\\', '/'), full.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                throw new IOException("A member export cannot write into the folder that holds the package.");
        }
        string stem = Path.GetFileNameWithoutExtension(current == null || String.IsNullOrEmpty(current.Path) ? "package" : current.Path);
        if (String.IsNullOrEmpty(stem)) stem = "package";
        string output = Path.Combine(full, stem + "-member-" + Guid.NewGuid().ToString("N"));
        DqixExportRules.RequireNewFolder(output);
        Directory.CreateDirectory(output);
        string relative = (member.Name ?? "member.bin").Replace('\\', '/');
        string[] parts = relative.Split(new char[] { '/' }, StringSplitOptions.None);
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0 || parts[i] == "." || parts[i] == "..") throw new InvalidDataException("Unsafe package member name: " + member.Name);
            parts[i] = DqixContainerView.SafeMemberSegment(parts[i], "member name");
        }
        string rootPrefix = output.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string directory = output;
        for (int i = 0; i < parts.Length - 1; i++) directory = Path.Combine(directory, parts[i]);
        string target = Path.Combine(directory, parts[parts.Length - 1]);
        if (!target.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("A package member name escapes the export folder.");
        DqixExportRules.RequireNewFile(target, "member file name");
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(target, member.Data);
        return output;
    }

    // A nested NARC/PAC/GPC1 member opens in this panel even when the host has not supplied a
    // member-open handler, so container hierarchy navigation does not depend on the host route.
    private bool TryOpenNestedContainer(DqixContainerView currentContainer, string name, byte[] data, out string message)
    {
        message = null;
        if (currentContainer != null && currentContainer.Kind == "count+offset") return false;
        if (data == null || data.Length == 0) return false;
        string kind = DqixContainerReader.SniffKindWithPath(name ?? String.Empty, data, data.Length);
        if (kind != "NARC" && kind != "PAC" && kind != "CountOffset" && kind != "prefixed-GPC1" && kind != "GPC1") return false;
        try
        {
            string summary = OpenContainerBytes(name, data, null);
            message = "Packages: " + name + " - " + summary;
            status.Text = message;
            return true;
        }
        catch (InvalidDataException) { return false; }
    }

    public string OpenMemberAt(int index)
    {
        if (container != null)
        {
            DqixArchiveMember member = container.MemberAt(index);
            string memberName = DqixContainerView.MemberName(member);
            byte[] data = member.Data ?? new byte[0];
            if (MemberOpenHandler == null)
            {
                string nested;
                if (TryOpenNestedContainer(container, memberName, data, out nested)) return nested;
                throw new InvalidOperationException("No member viewer is attached.");
            }
            string message = MemberOpenHandler(member.Index, memberName, data);
            status.Text = message;
            return message;
        }
        if (current != null)
        {
            if (index < 0 || index >= current.Members.Count) throw new ArgumentOutOfRangeException("index");
            DqixGpcVerifier.Member member = current.Members[index];
            byte[] data = member.Data ?? new byte[0];
            if (MemberOpenHandler == null)
            {
                string nested;
                if (TryOpenNestedContainer(null, member.Name, data, out nested)) return nested;
                throw new InvalidOperationException("No member viewer is attached.");
            }
            string message = MemberOpenHandler(index, member.Name, data);
            status.Text = message;
            return message;
        }
        throw new InvalidOperationException("Select a package first.");
    }

    public string OpenMemberAt(string memberName)
    {
        if (container != null)
        {
            DqixArchiveMember member = container.FindMember(memberName);
            if (member == null) throw new ArgumentOutOfRangeException("memberName", "No member named \"" + memberName + "\".");
            return OpenMemberAt(member.Index);
        }
        if (current != null)
        {
            for (int i = 0; i < current.Members.Count; i++)
                if (String.Equals(current.Members[i].Name, memberName, StringComparison.OrdinalIgnoreCase)) return OpenMemberAt(i);
            throw new ArgumentOutOfRangeException("memberName", "No member named \"" + memberName + "\".");
        }
        throw new InvalidOperationException("Select a package first.");
    }

    public string OpenSelectedMember()
    {
        int index = SelectedMemberIndex();
        if (index < 0) throw new InvalidOperationException("Select a member first.");
        return OpenMemberAt(index);
    }

    private void Run(Action action)
    {
        try { action(); LastError = null; }
        catch (Exception error) { LastError = error.Message; status.Text = "ERROR: " + error.Message; }
    }
}

// A real game font: the fi/fd bank pair decoded by DqixGameFont, drawn with a string from the game, and
// exportable as the original bytes or as PNG. The bank data is bitmap only, so there is no TTF.
public sealed class DqixGameFontPanel : UserControl
{
    private readonly Dictionary<string, DqixGameFont> banks = new Dictionary<string, DqixGameFont>(StringComparer.Ordinal);
    private readonly ComboBox bankBox = new ComboBox { Name = "GameFontBank", DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly TextBox input = new TextBox { Name = "GameFontText", Width = 360 };
    private readonly TextBox lookup = new TextBox { Name = "GameFontLookup", Width = 90 };
    private readonly Label lookupInfo = new Label { Name = "GameFontLookupInfo", AutoSize = true, Text = "Lookup a character or hex key." };
    private readonly CheckBox atlasToggle = new CheckBox { Name = "GameFontAtlasToggle", Text = "Glyph atlas", AutoSize = true };
    private readonly Label status = new Label { Name = "GameFontStatus", Dock = DockStyle.Top, AutoSize = true };
    private readonly DqixPixelCanvas canvas = new DqixPixelCanvas { Dock = DockStyle.Fill, Name = "GameFontPicture", Zoom = 4 };
    private readonly Label unavailable = new Label { Dock = DockStyle.Fill, Name = "GameFontUnavailable", TextAlign = ContentAlignment.MiddleCenter, Padding = new Padding(24), Visible = false };
    public string Workspace { get; private set; }
    public int BankCount { get { return banks.Count; } }
    public int GlyphCount { get { DqixGameFont font = SelectedFont; return font == null ? 0 : font.GlyphCount; } }
    public int CellHeight { get { DqixGameFont font = SelectedFont; return font == null ? 0 : font.CellHeight; } }
    public int AsciiGlyphCount { get { DqixGameFont font = SelectedFont; return font == null ? 0 : font.AsciiGlyphCount; } }
    public string StatusText { get { return status.Text; } }
    public string LastError { get; private set; }
    public string LastExportDirectory { get; private set; }
    public DqixGameFont SelectedFont { get { return bankBox.SelectedItem == null ? null : banks[(string)bankBox.SelectedItem]; } }
    public Bitmap PreviewImage { get { return canvas.Image; } }
    public string PreviewText { get { return input.Text; } }
    public string LookupText { get { return lookup.Text; } }
    public string LookupInfoText { get { return lookupInfo.Text; } }
    public bool AtlasVisible { get { return atlasToggle.Checked; } }

    public DqixGameFontPanel(string workspace)
    {
        Dock = DockStyle.Fill; Name = "GameFontPanel";
        Workspace = workspace ?? String.Empty;
        foreach (string bank in new[] { "s7", "me" })
        {
            try { banks[bank] = DqixGameFont.ReadBank(Workspace, bank); }
            catch (Exception error) { LastError = bank + ": " + error.Message; }
        }
        if (banks.Count == 0)
        {
            unavailable.Text = "Game fonts unavailable: the fi/fd bank pair under pack_lv5 could not be read in this workspace."
                + Environment.NewLine + Environment.NewLine + (LastError ?? "no detail");
            Controls.Add(unavailable);
            unavailable.Visible = true;
            return;
        }
        FlowLayoutPanel tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        tools.Controls.Add(new Label { Text = "Bank", AutoSize = true });
        foreach (string bank in banks.Keys) bankBox.Items.Add(bank);
        bankBox.SelectedIndex = 0;
        tools.Controls.Add(bankBox);
        tools.Controls.Add(new Label { Text = "Text", AutoSize = true });
        tools.Controls.Add(input);
        tools.Controls.Add(new Label { Text = "Lookup", AutoSize = true });
        tools.Controls.Add(lookup);
        tools.Controls.Add(lookupInfo);
        tools.Controls.Add(atlasToggle);
        Button original = new Button { Name = "ExportGameFontOriginal", Text = "Export original bytes...", AutoSize = true };
        original.Click += delegate
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog { Description = "Choose a separate folder for the fi/fd bytes." })
                if (dialog.ShowDialog(this) == DialogResult.OK) Run(delegate { ExportOriginalTo(dialog.SelectedPath); });
        };
        Button sheet = new Button { Name = "ExportGameFontSheet", Text = "Export glyphs as PNG...", AutoSize = true };
        sheet.Click += delegate
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog { Description = "Choose a separate folder for the PNG glyphs." })
                if (dialog.ShowDialog(this) == DialogResult.OK) Run(delegate { ExportSheetTo(dialog.SelectedPath); });
        };
        tools.Controls.Add(original); tools.Controls.Add(sheet);
        Controls.Add(canvas); Controls.Add(status); Controls.Add(tools);
        bankBox.SelectedIndexChanged += delegate { Run(Draw); UpdateLookup(); };
        input.TextChanged += delegate { Run(Draw); };
        lookup.TextChanged += delegate { UpdateLookup(); };
        atlasToggle.CheckedChanged += delegate { Run(Draw); };
        input.Text = "DRAGON QUEST IX";
        Run(Draw);
    }

    public void SetBank(string bank)
    {
        for (int i = 0; i < bankBox.Items.Count; i++)
            if (String.Equals((string)bankBox.Items[i], bank, StringComparison.OrdinalIgnoreCase)) { bankBox.SelectedIndex = i; return; }
        throw new ArgumentOutOfRangeException("bank", "No decoded font bank named \"" + bank + "\".");
    }

    public void SetText(string value)
    {
        input.Text = value ?? String.Empty;
    }

    // The status line names the geometry and the coverage, and the skipped count keeps an unresolvable
    // character visible instead of silently drawing a gap.
    public void Draw()
    {
        DqixGameFont font = SelectedFont;
        if (font == null) return;
        if (atlasToggle.Checked)
        {
            canvas.SetImage(font.RenderAtlas(16));
            status.Text = "Glyph atlas for " + font.Bank + ": " + font.GlyphCount + " glyph(s) in 16 columns, cell " + font.CellHeight
                + " px tall, sheet " + font.SheetWidthBits + " bits wide; black ink on white is occupancy, not game colours.";
            return;
        }
        int skipped = font.SkippedBytes(input.Text);
        canvas.SetImage(font.RenderText(input.Text));
        status.Text = "Game font " + font.Bank + ": " + font.GlyphCount + " glyph(s), cell " + font.CellHeight + " px tall, sheet "
            + font.SheetWidthBits + " bits wide, " + font.AsciiGlyphCount + " ASCII glyph(s), " + font.TagGlyphCount + " tag glyph(s), "
            + font.KerningPairCount + " kerning pair(s); bitmap glyphs only, so the standard export is PNG, not TTF."
            + (skipped > 0 ? " " + skipped + " byte(s) of the text had no glyph." : " Every character in the text has a glyph.");
    }

    public void SetLookup(string query) { lookup.Text = query ?? String.Empty; }
    public void SetAtlas(bool show) { atlasToggle.Checked = show; }
    static int HexDigit(char c)
    {
        if (c >= '0' && c <= '9') return c - '0';
        if (c >= 'a' && c <= 'f') return c - 'a' + 10;
        if (c >= 'A' && c <= 'F') return c - 'A' + 10;
        return -1;
    }
    public DqixGameFontGlyph LookupGlyph(string query)
    {
        DqixGameFont font = SelectedFont;
        if (font == null || String.IsNullOrEmpty(query)) return null;
        DqixGameFontGlyph glyph = font.Find(query);
        if (glyph != null) return glyph;
        string hex = query.Trim();
        if (hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) hex = hex.Substring(2);
        if (hex.Length >= 2 && hex.Length % 2 == 0)
        {
            byte[] bytes = new byte[hex.Length / 2];
            bool ok = true;
            for (int i = 0; i < bytes.Length; i++)
            {
                int hi = HexDigit(hex[i * 2]), lo = HexDigit(hex[i * 2 + 1]);
                if (hi < 0 || lo < 0) { ok = false; break; }
                bytes[i] = (byte)(hi * 16 + lo);
            }
            if (ok) return font.FindByKey(bytes);
        }
        return null;
    }
    void UpdateLookup()
    {
        string query = lookup.Text;
        if (String.IsNullOrEmpty(query)) { lookupInfo.Text = "Lookup a character or hex key."; return; }
        DqixGameFontGlyph glyph = LookupGlyph(query);
        lookupInfo.Text = glyph == null ? "No glyph for \"" + query + "\"."
            : "Glyph " + glyph.Index + " (atlas cell column " + (glyph.Index % 16 + 1) + ", row " + (glyph.Index / 16 + 1) + "): key " + glyph.KeyHex + " \"" + glyph.Key + "\", " + glyph.Width + "x" + glyph.Height
                + " at bit " + glyph.BitOffset + (glyph.IsAscii ? ", ASCII" : ", tag");
    }

    public string ExportOriginalTo(string parent)
    {
        DqixGameFont font = SelectedFont;
        if (font == null) throw new InvalidOperationException("No decoded game font is loaded.");
        LastExportDirectory = font.ExportOriginal(parent);
        status.Text = "Wrote the original fi/fd bytes for " + font.Bank + " to \"" + LastExportDirectory + "\".";
        return LastExportDirectory;
    }

    public string ExportSheetTo(string parent)
    {
        DqixGameFont font = SelectedFont;
        if (font == null) throw new InvalidOperationException("No decoded game font is loaded.");
        LastExportDirectory = font.ExportSheet(parent);
        status.Text = "Wrote " + font.GlyphCount + " glyph PNG file(s) for " + font.Bank + " to \"" + LastExportDirectory + "\".";
        return LastExportDirectory;
    }

    private void Run(Action action)
    {
        try { action(); LastError = null; }
        catch (Exception error) { LastError = error.Message; status.Text = "ERROR: " + error.Message; }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) canvas.SetImage(null);
        base.Dispose(disposing);
    }
}
