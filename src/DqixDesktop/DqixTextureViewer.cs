using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using Dqix.Data;
using Dqix.Working;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

// One context-aware Export control on the page toolbar. Every export and extract button on the
// pages moves behind it; the buttons stay in their panels (hidden) so their existing handlers,
// dialogs, default names and batch actions keep working, and the menu invokes the enabled ones
// that belong to the page and selection on screen now.
public static class DqixExportMenuCatalog
{
    // Controls removed from the page rows. Names match the existing export/extract buttons and
    // the movie export size box and its label, which move into the menu as two size items.
    static readonly HashSet<string> PageHidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "ExportOriginals", "ExportPreview", "ExportGltf", "ExportObj", "ExportGlb",
        "ExportCurrentSpritePng", "ExportAnimatedGif",
        "ExtractSelectedFiles", "ExportTextureMemberPng", "ExportTextureMemberClips", "ExportPackageZip",
        "ExportConverted",
        "GenericInspectorExtract",
        "ExportTextTable", "ExportTextCsv",
        "ExportClip", "ExportPose",
        "ExportMapImage", "ExportMapGeometry", "ExportMapScene",
        "ExportAudioWav", "ExportAudioNative", "ExportAudioMidi", "ExportAudioSequenceWav",
        "ExportAudioSequenceNative", "ExportAudioSequenceBatch", "ExportAudioSequenceMidiBatch", "ExportAudioPartsBatch",
        "ExtractPackageMember", "ExportPackageMemberPng", "ExportPackageOriginal", "ExportPackageMembers",
        "ExportGameFontOriginal", "ExportGameFontSheet", "ExportAnimationClip",
        "ExportMovieMp4", "MovieExportSize", "MovieExportSizeLabel",
        "RequestPlayerPreviewPng", "RequestPlayerPreviewGif",
        "ExportFonts", "ExportFontPreview", "MesExportPng",
        "ExportSymbols", "ExportSymbolPreview", "ExportCurrentSymbolPng",
        "ExportBcfgPng", "ExportBcfgClipList",
        "GameplayExportCsv",
        "EventScriptExportJson", "EventScriptExportText", "ScriptExportJson", "ScriptExportText",
        "BactExportCsv", "BactExportJson", "NatExportCsv", "NatExportJson",
        "BeffExportCsv", "BeffExportJson", "BeffExportRaw",
        "SoundDefinesExportCsv", "SoundDefinesExportJson", "SoundDefinesExportRaw",
        "ScriptDatExportCsv", "ScriptDatExportJson", "LooseBinExportCsv", "LooseBinExportJson",
        // The legacy archive browser is not on screen, but hiding its buttons too keeps one rule.
        "ExportRawFile", "ExportArchiveMember", "ExportArchiveMemberPng", "ExportArchiveZip",
        "ExportWholeArchive", "ExportClipJson", "ExportDialogueTable"
    };
    // The export menu owns these through its section items; a hidden button of the same action
    // must not add a second menu item.
    static readonly HashSet<string> SectionItemNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "ExportOriginals", "ExportPreview", "ExportGltf", "ExportObj", "ExportGlb",
        "ExportFontPreview", "ExportSymbolPreview", "ExportMovieMp4"
    };
    // The order a reader expects: selection and member exports first, then preview, formats,
    // audio, tables, packages, font/symbol, animation and player previews.
    static readonly string[] PreferredOrder = new string[]
    {
        "ExtractSelectedFiles", "ExportTextureMemberPng", "ExportTextureMemberClips", "ExportPackageZip",
        "ExportConverted",
        "ExtractPackageMember", "ExportPackageMemberPng", "ExportPackageOriginal", "ExportPackageMembers",
        "ExportCurrentSpritePng", "ExportAnimatedGif",
        "ExportClip", "ExportPose",
        "ExportMapImage", "ExportMapGeometry", "ExportMapScene",
        "ExportAudioWav", "ExportAudioNative", "ExportAudioMidi", "ExportAudioSequenceWav", "ExportAudioSequenceNative",
        "ExportAudioSequenceBatch", "ExportAudioSequenceMidiBatch", "ExportAudioPartsBatch",
        "ExportTextTable", "ExportTextCsv",
        "EventScriptExportJson", "EventScriptExportText", "ScriptExportJson", "ScriptExportText",
        "BactExportCsv", "BactExportJson", "NatExportCsv", "NatExportJson", "BeffExportCsv", "BeffExportJson", "BeffExportRaw",
        "SoundDefinesExportCsv", "SoundDefinesExportJson", "SoundDefinesExportRaw",
        "ScriptDatExportCsv", "ScriptDatExportJson", "LooseBinExportCsv", "LooseBinExportJson", "GameplayExportCsv",
        "ExportBcfgPng", "ExportBcfgClipList", "GenericInspectorExtract",
        "ExportFonts", "MesExportPng", "ExportSymbols", "ExportCurrentSymbolPng",
        "ExportGameFontOriginal", "ExportGameFontSheet", "ExportAnimationClip",
        "RequestPlayerPreviewPng", "RequestPlayerPreviewGif"
    };

    public static bool IsPageHidden(string name)
    {
        return !String.IsNullOrEmpty(name) && PageHidden.Contains(name);
    }

    public static bool IsExportButton(Control control)
    {
        return control is Button && IsPageHidden(control.Name);
    }

    public static string MenuLabel(string name, string text)
    {
        if (String.Equals(name, "RequestPlayerPreviewPng", StringComparison.OrdinalIgnoreCase)) return "Player preview PNG...";
        if (String.Equals(name, "RequestPlayerPreviewGif", StringComparison.OrdinalIgnoreCase)) return "Player preview GIF...";
        return text;
    }

    // Hide every page export control by name. Safe to call repeatedly: the page state never
    // depends on these controls being visible, and their Enabled and Click behaviour stays intact.
    public static void HideFromPage(Control root)
    {
        if (root == null) return;
        foreach (Control child in root.Controls)
        {
            if (IsPageHidden(child.Name)) child.Visible = false;
            HideFromPage(child);
        }
    }

    // True when the control sits on the page that is active now: every ancestor is visible and,
    // for a tab page, it is the selected page of its tab control. The export button's own visible
    // flag is skipped because that flag is false by design.
    public static bool IsOnActivePage(Control control, Control root)
    {
        Control current = control;
        while (current != null && current != root)
        {
            Control parent = current.Parent;
            if (parent == null) return false;
            if (parent is TabPage)
            {
                TabControl tabs = parent.Parent as TabControl;
                if (tabs != null && tabs.SelectedTab != parent) return false;
            }
            if (parent != root && !(parent is TabPage) && !parent.Visible) return false;
            current = parent;
        }
        return true;
    }

    public static List<Button> EnabledExportButtons(Control root)
    {
        List<Button> found = new List<Button>();
        CollectExportButtons(root, root, found);
        found.Sort(delegate(Button left, Button right) { return OrderOf(left.Name).CompareTo(OrderOf(right.Name)); });
        return found;
    }

    static void CollectExportButtons(Control parent, Control root, List<Button> found)
    {
        foreach (Control child in parent.Controls)
        {
            Button button = child as Button;
            if (button != null && IsExportButton(button) && !SectionItemNames.Contains(button.Name)
                && button.Enabled && IsOnActivePage(button, root)) found.Add(button);
            CollectExportButtons(child, root, found);
        }
    }

    static int OrderOf(string name)
    {
        for (int i = 0; i < PreferredOrder.Length; i++)
            if (String.Equals(PreferredOrder[i], name, StringComparison.OrdinalIgnoreCase)) return i;
        return PreferredOrder.Length;
    }

    public static T FindControl<T>(Control parent, string name) where T : Control
    {
        if (parent == null) return null;
        foreach (Control child in parent.Controls)
        {
            T match = child as T;
            if (match != null && String.Equals(child.Name, name, StringComparison.OrdinalIgnoreCase)) return match;
            T nested = FindControl<T>(child, name);
            if (nested != null) return nested;
        }
        return null;
    }
}

public sealed class DqixViewerAsset
{
    internal DqixCatalogRow Record;
    internal readonly List<DqixCatalogRow> Records = new List<DqixCatalogRow>();
    public DqixRow Row { get { return Record.Resolve(); } }
    public string Id, Name, Path, Category, SearchText, PixelHash, ThumbnailPath;
    public int Width, Height;
    public readonly HashSet<string> Categories = new HashSet<string>(StringComparer.Ordinal);
    public readonly HashSet<string> Subcategories = new HashSet<string>(StringComparer.Ordinal);
    public readonly HashSet<string> Sources = new HashSet<string>(StringComparer.Ordinal);
    public int OccurrenceCount { get { return Records.Count; } }
    public List<DqixRow> Occurrences { get { return DqixViewerLibrary.Resolve(Records); } }
}

public sealed class DqixViewerSource
{
    public string Source, Path, SHA256;
    public string SearchText;
    public bool WideLayoutApproved;
    internal readonly List<DqixCatalogRow> Records = new List<DqixCatalogRow>();
    public List<DqixRow> Occurrences { get { return DqixViewerLibrary.Resolve(Records); } }
    public readonly HashSet<string> Categories = new HashSet<string>(StringComparer.Ordinal);
    public readonly HashSet<string> Subcategories = new HashSet<string>(StringComparer.Ordinal);
    public readonly HashSet<string> AssetIds = new HashSet<string>(StringComparer.Ordinal);
    public readonly HashSet<int> MappedFrames = new HashSet<int>();
    public override string ToString() { return Source; }
}

public sealed class DqixAssociationOutcome
{
    public bool Matched;
    public string Target = "";
    public string Reason = "";
    public string Detail = "";
}

public sealed class DqixViewerLibrary
{
    private static readonly string[] SubcategoryFields = { "Subcategory", "SourceContextSubcategory" };
    private static readonly string[] AssetSearchFields = { "Source", "SourceTexture", "OriginalId", "Category", "Subcategory",
        "SourceContextCategory", "SourceContextSubcategory", "Kind" };
    private static readonly string[] SpriteSearchFields = { "SourceTexture", "OriginalId", "SourceContextCategory", "SourceContextSubcategory", "Subcategory" };
    private static readonly string[] ProtectedFields = { "Path", "CanonicalPath", "ImagePath", "SourcePath", "PalettePath" };
    private readonly List<DqixCatalogRow> assetRecords, occurrenceRecords;
    // FullPath runs once per manifest path at startup (assets, occurrences and the protected-path
    // walk), and the same path string repeats across those walks. The manifests are read-only, so one
    // answer per input string is the same answer every time. The build folder beside the manifests
    // is also computed once instead of once per call.
    private readonly Dictionary<string, string> fullPathCache = new Dictionary<string, string>(StringComparer.Ordinal);
    private readonly object fullPathGate = new object();
    private readonly string manifestBuildRoot;
    private readonly object reviewGate = new object();
    private Dictionary<string, string> reviewReasons;
    private readonly object sourceIndexGate = new object();
    private Dictionary<string, DqixViewerAsset> assetSourceIndex;
    private Dictionary<string, DqixViewerSource> spriteSourceIndex;
    public DqixRow[] Assets { get { return Resolve(assetRecords).ToArray(); } }
    public DqixRow[] Occurrences { get { return Resolve(occurrenceRecords).ToArray(); } }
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

    public static string Field(DqixRow row, string name)
    {
        // Same result the PowerShell property read gave: an absent field or a null value is empty text,
        // and any other value is its invariant text.
        return row == null ? "" : (row.Get(name) ?? "");
    }
    internal static string Field(DqixCatalogRow row, string name) { return row.Field(name); }
    internal static List<DqixRow> Resolve(List<DqixCatalogRow> rows)
    {
        var result = new List<DqixRow>(rows.Count);
        foreach (DqixCatalogRow row in rows) result.Add(row.Resolve());
        return result;
    }
    private static List<DqixCatalogRow> Wrap(DqixRow[] rows)
    {
        var result = new List<DqixCatalogRow>(rows.Length);
        foreach (DqixRow row in rows) result.Add(new DqixCatalogRow(row));
        return result;
    }

    public static string SourceKey(DqixRow row)
    {
        return Field(row, "Source") + "\0" + Field(row, "SourceSHA256").ToLowerInvariant();
    }
    internal static string SourceKey(DqixCatalogRow row) { return row.Field("Source") + "\0" + row.Field("SourceSHA256").ToLowerInvariant(); }

    public DqixViewerLibrary(DqixRow[] assets, DqixRow[] occurrences, string manifestDirectory, string[] wideApprovals)
        : this(Wrap(assets), Wrap(occurrences), manifestDirectory, wideApprovals, null) { }

    public DqixViewerLibrary(DqixStartupCatalog catalog, string manifestDirectory, string[] wideApprovals)
        : this(catalog.Table("assets.csv").Rows, catalog.Table("occurrences.csv").Rows, manifestDirectory, wideApprovals, catalog) { }

    private DqixViewerLibrary(List<DqixCatalogRow> assets, List<DqixCatalogRow> occurrences, string manifestDirectory, string[] wideApprovals, DqixStartupCatalog catalog)
    {
        assetRecords = assets; occurrenceRecords = occurrences; Catalog = catalog;
        ManifestDirectory = System.IO.Path.GetFullPath(manifestDirectory);
        manifestBuildRoot = System.IO.Path.GetDirectoryName(ManifestDirectory.TrimEnd('\\', '/'));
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
        lock (fullPathGate)
        {
            string cached;
            if (fullPathCache.TryGetValue(path, out cached)) return cached;
        }
        string full = ResolveFullPath(path);
        lock (fullPathGate) fullPathCache[path] = full;
        return full;
    }

    private string ResolveFullPath(string path)
    {
        string build = manifestBuildRoot;
        if (System.IO.Path.IsPathRooted(path))
        {
            string mapped = String.IsNullOrEmpty(build) ? path : Dqix.Preparation.PreparationPaths.Resolve(build, path);
            return System.IO.Path.GetFullPath(mapped);
        }
        // A library path (textures/..., thumbnails/...) is relative to the manifest folder; a
        // candidate path written by preparation is relative to the build folder that holds it.
        if (!String.IsNullOrEmpty(build))
        {
            string underBuild = System.IO.Path.GetFullPath(System.IO.Path.Combine(build, path.Replace('/', '\\')));
            if (System.IO.File.Exists(underBuild) || System.IO.Directory.Exists(underBuild)) return underBuild;
        }
        return System.IO.Path.GetFullPath(System.IO.Path.Combine(ManifestDirectory, path.Replace('/', '\\')));
    }

    // Canonical review documents are the association join for inventory rows that are not admitted
    // canonical images. TEXTURE_LIBRARY/review.csv is the curated library review; TEXTURE_METADATA/
    // review.csv is the metadata collector review. Load lazily, once, only when a row misses.
    public string ReviewReasonForRow(DqixInventoryRow row)
    {
        if (row == null) return "";
        EnsureReviewReasons();
        foreach (string candidate in DqixTextureViewer.InventorySourceCandidates(row))
        {
            string reason;
            if (reviewReasons.TryGetValue(candidate, out reason) && !String.IsNullOrEmpty(reason)) return reason;
            string slash = candidate.Replace('/', '\\');
            if (slash != candidate && reviewReasons.TryGetValue(slash, out reason) && !String.IsNullOrEmpty(reason)) return reason;
            string other = candidate.Replace('\\', '/');
            if (other != candidate && reviewReasons.TryGetValue(other, out reason) && !String.IsNullOrEmpty(reason)) return reason;
        }
        return "";
    }

    private void EnsureReviewReasons()
    {
        if (reviewReasons != null) return;
        lock (reviewGate)
        {
            if (reviewReasons != null) return;
            Dictionary<string, string> loaded = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            LoadReviewCsv(Path.Combine(ManifestDirectory, "review.csv"), loaded, true);
            string parent = Path.GetDirectoryName(ManifestDirectory);
            if (!String.IsNullOrEmpty(parent))
                LoadReviewCsv(Path.Combine(parent, "TEXTURE_METADATA", "review.csv"), loaded, false);
            reviewReasons = loaded;
        }
    }

    private static void LoadReviewCsv(string path, Dictionary<string, string> target, bool libraryReview)
    {
        if (!File.Exists(path)) return;
        try
        {
            using (StreamReader reader = new StreamReader(path, Encoding.UTF8, true))
            {
                Dictionary<string, int> columns = null;
                foreach (string[] fields in DqixViewerStartup.Csv(reader, CancellationToken.None))
                {
                    if (columns == null)
                    {
                        columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                        for (int i = 0; i < fields.Length; i++)
                        {
                            string name = fields[i].Trim();
                            if (name.Length > 0 && !columns.ContainsKey(name)) columns.Add(name, i);
                        }
                        continue;
                    }
                    string source = ReviewCell(fields, columns, "Source");
                    if (source.Length == 0) continue;
                    string reason = ReviewCell(fields, columns, "Reason").Trim();
                    string detail = ReviewCell(fields, columns, "Detail").Trim();
                    string formatted = FormatReviewReason(reason, detail, libraryReview);
                    if (formatted.Length == 0) continue;
                    string key = source.Replace('/', '\\');
                    string existing;
                    if (!target.TryGetValue(key, out existing) || (IsGenericReviewReason(existing) && !IsGenericReviewReason(formatted)))
                        target[key] = formatted;
                }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (InvalidDataException) { }
    }

    private static string ReviewCell(string[] fields, Dictionary<string, int> columns, string name)
    {
        int index;
        return columns.TryGetValue(name, out index) && index >= 0 && index < fields.Length ? fields[index] ?? "" : "";
    }

    private static string FormatReviewReason(string reason, string detail, bool libraryReview)
    {
        if (reason.Length == 0 && detail.Length == 0) return "";
        if (String.Equals(reason, "collector-review", StringComparison.OrdinalIgnoreCase))
            return detail.Length > 0 ? OneLine(detail) : "Collector review did not admit this source.";
        if (String.Equals(reason, "language-unknown-review", StringComparison.OrdinalIgnoreCase))
            return "Library review: language is unknown; withheld from the curated library." + (detail.Length > 0 ? " " + OneLine(detail) : "");
        if (String.Equals(reason, "non-English-excluded", StringComparison.OrdinalIgnoreCase))
            return "Library review: non-English candidate excluded from the curated library." + (detail.Length > 0 ? " " + OneLine(detail) : "");
        if (String.Equals(reason, "classification-unresolved", StringComparison.OrdinalIgnoreCase))
            return "Library review: classification is unresolved; withheld from the curated library." + (detail.Length > 0 ? " " + OneLine(detail) : "");
        if (reason.Length == 0) return OneLine(detail);
        if (detail.Length > 0 && !String.Equals(detail, reason, StringComparison.OrdinalIgnoreCase))
            return OneLine(reason + ": " + detail);
        return OneLine(reason);
    }

    private static string OneLine(string value)
    {
        if (String.IsNullOrEmpty(value)) return "";
        string text = value.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return text.Length <= 600 ? text : text.Substring(0, 600) + "...";
    }

    private static bool IsGenericReviewReason(string value)
    {
        if (String.IsNullOrEmpty(value)) return true;
        return value.StartsWith("Library review:", StringComparison.OrdinalIgnoreCase) ||
            value.StartsWith("Collector review did not admit", StringComparison.OrdinalIgnoreCase);
    }

    public DqixViewerAsset FindAssetBySource(string source)
    {
        if (String.IsNullOrEmpty(source)) return null;
        if (assetSourceIndex == null)
        {
            lock (sourceIndexGate)
            {
                if (assetSourceIndex == null)
                {
                    Dictionary<string, DqixViewerAsset> index = new Dictionary<string, DqixViewerAsset>(StringComparer.OrdinalIgnoreCase);
                    foreach (DqixViewerAsset item in Items)
                        foreach (string value in item.Sources)
                            if (!String.IsNullOrEmpty(value) && !index.ContainsKey(value)) index.Add(value, item);
                    assetSourceIndex = index;
                }
            }
        }
        DqixViewerAsset match;
        return assetSourceIndex.TryGetValue(source, out match) ? match : null;
    }

    public DqixViewerSource FindSpriteBySource(string source)
    {
        if (String.IsNullOrEmpty(source)) return null;
        if (spriteSourceIndex == null)
        {
            lock (sourceIndexGate)
            {
                if (spriteSourceIndex == null)
                {
                    Dictionary<string, DqixViewerSource> index = new Dictionary<string, DqixViewerSource>(StringComparer.OrdinalIgnoreCase);
                    foreach (DqixViewerSource sprite in Sprites)
                        if (!String.IsNullOrEmpty(sprite.Source) && !index.ContainsKey(sprite.Source)) index.Add(sprite.Source, sprite);
                    spriteSourceIndex = index;
                }
            }
        }
        DqixViewerSource match;
        return spriteSourceIndex.TryGetValue(source, out match) ? match : null;
    }

    public List<DqixViewerSource> FindSpritesBySha(string sha256)
    {
        List<DqixViewerSource> matches = new List<DqixViewerSource>();
        if (String.IsNullOrEmpty(sha256)) return matches;
        foreach (DqixViewerSource sprite in Sprites)
            if (String.Equals(sprite.SHA256, sha256, StringComparison.OrdinalIgnoreCase)) matches.Add(sprite);
        return matches;
    }

    public DqixViewerSource FindSpriteExact(string source, string sha256)
    {
        if (String.IsNullOrEmpty(source)) return null;
        foreach (DqixViewerSource sprite in Sprites)
            if (String.Equals(sprite.Source, source, StringComparison.OrdinalIgnoreCase) &&
                (String.IsNullOrEmpty(sha256) || String.Equals(sprite.SHA256, sha256, StringComparison.OrdinalIgnoreCase))) return sprite;
        return null;
    }

    public DqixTextureExportResult Export(string[] ids, string parent, Action<int, int, string> progress, Func<bool> requested)
    {
        if (Catalog != null) Catalog.VerifyInputs(CancellationToken.None, requested);
        var assets = new List<DqixRow>(); var occurrences = new List<DqixRow>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (string id in ids)
        {
            if (requested != null && requested()) throw new OperationCanceledException();
            DqixViewerAsset item;
            if (id == null || !ById.TryGetValue(id, out item)) throw new ArgumentException("Unknown selected canonical ID.");
            if (!seen.Add(id)) continue;
            assets.Add(item.Row); occurrences.AddRange(item.Occurrences);
        }
        var scope = new List<DqixRow>(ProtectedDirectories.Count);
        foreach (string directory in ProtectedDirectories)
        {
            var row = new DqixRow();
            // Protection only, never exported as manifest/provenance: retain ALL catalog source directories.
            row.Add("Path", System.IO.Path.Combine(directory, ".dqix-protected-scope"));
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
            var scope = new List<DqixRow>();
            foreach (string directory in ProtectedDirectories)
            {
                var row = new DqixRow(); row.Add("Path", Path.Combine(directory, ".dqix-protected-scope")); scope.Add(row);
            }
            return DqixTextureExport.ExportAssembled(assembled, metadata, source.Occurrences.ToArray(), scope.ToArray(),
                ManifestDirectory, workspace, parent, verify);
        }
    }

    public DqixRow[] FindOccurrences(string source, string layout)
    {
        var result = new List<DqixRow>();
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
    // F-25: the canvas is a named pane through the normal Windows Forms accessibility object. Do
    // not answer WM_GETOBJECT with a raw UIA provider here: that replaced the accessibility node
    // for this window and hid every control after the canvas from UI Automation (sprite tools and
    // export buttons, game font tools, shared action buttons).
    protected override AccessibleObject CreateAccessibilityInstance()
    {
        return new DqixCanvasAccessibleObject(this);
    }
}

internal sealed class DqixCanvasAccessibleObject : Control.ControlAccessibleObject
{
    private readonly Control owner;
    public DqixCanvasAccessibleObject(Control canvas) : base(canvas) { owner = canvas; }
    public override string Name { get { return String.IsNullOrEmpty(owner.AccessibleName) ? owner.Name : owner.AccessibleName; } }
    public override AccessibleRole Role { get { return AccessibleRole.Pane; } }
    public override Rectangle Bounds { get { return owner.RectangleToScreen(owner.ClientRectangle); } }
}

// One tile in a DqixTileGallery. Images are display-only derivatives and are never exported.
public sealed class DqixTileItem
{
    public object Tag;
    public string Title = "", Subtitle = "";
    public Bitmap Image;
    public bool Checked;
    public bool ShowCheck;
    public bool ShowSubtitle;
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
    private readonly int maxQueued;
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
    public DqixThumbnailStore(Control owner, int maxWidth, int maxHeight) : this(owner, maxWidth, maxHeight, MaxQueued) { }
    // A paged owner (Equipment & Items shows 100 rows per page) can size its queue to the whole
    // visible page, so a slow worker cannot drop a row that is still on screen.
    public DqixThumbnailStore(Control owner, int maxWidth, int maxHeight, int maxQueued)
    {
        this.owner = owner; this.maxWidth = maxWidth; this.maxHeight = maxHeight;
        this.maxQueued = Math.Max(1, maxQueued);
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
            while (queue.Count > maxQueued)
            {
                Work dropped = queue.Dequeue();
                pending.Remove(dropped.Key);
            }
            if (active == 0) { active = 1; drained.Reset(); ThreadPool.QueueUserWorkItem(Pump); }
        }
    }
    public int QueuedCount { get { lock (gate) return queue.Count; } }
    // Adopts a background-prewarmed bitmap that is already fitted to this store's thumbnail
    // size. Visible and pending work is never replaced, and a failed entry stays failed.
    public bool AdoptReady(string key, Bitmap thumbnail)
    {
        if (String.IsNullOrEmpty(key) || thumbnail == null) return false;
        bool added = false;
        lock (gate)
        {
            if (disposed || paused || ready.ContainsKey(key) || pending.Contains(key) || failed.Contains(key)) return false;
            ready[key] = new Bitmap(thumbnail);
            added = true;
        }
        if (added) InvalidateOwner();
        return added;
    }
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
        int line = Math.Max(14, TextRenderer.MeasureText("Agjpqy", e.Font).Height + 1);
        Color titleColor = selected ? SystemColors.HighlightText : darkRow ? Color.FromArgb(230, 232, 236) : SystemColors.ControlText;
        string second = !String.IsNullOrEmpty(subtitle) ? subtitle : error != null ? error : pending ? "preview loading..." : "";
        Color secondColor = selected ? SystemColors.HighlightText : error != null ? (darkRow ? Color.FromArgb(240, 130, 120) : Color.Firebrick) : darkRow ? Color.FromArgb(170, 175, 185) : SystemColors.GrayText;
        if (second.Length > 0 && line * 2 <= text.Height)
        {
            int bothTop = text.Y + (text.Height - line * 2) / 2;
            TextRenderer.DrawText(graphics, title ?? "", e.Font, new Rectangle(text.X, bothTop, text.Width, line), titleColor, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(graphics, second, e.Font, new Rectangle(text.X, bothTop + line, text.Width, line),
                secondColor, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        else
        {
            // The row height is shared and fixed. When two lines of this font do not fit, keep the
            // path line whole and vertically centered; never clip its descenders.
            int titleLine = Math.Min(line, text.Height);
            int titleTop = text.Y + (text.Height - titleLine) / 2;
            TextRenderer.DrawText(graphics, title ?? "", e.Font, new Rectangle(text.X, titleTop, text.Width, titleLine), titleColor, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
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
    private int CaptionLineHeight { get { return Math.Max(18, TextRenderer.MeasureText("Agjpqy", Font).Height + 1); } }
    private int CaptionBlockHeight(int line) { return showSubtitles ? line * 2 + 2 : line; }
    private int CaptionBlockHeight(int line, bool itemSubtitle) { return showSubtitles || itemSubtitle ? line * 2 + 2 : line; }
    public Size ImageArea
    {
        get
        {
            int line = CaptionLineHeight;
            return new Size(Math.Max(1, tileWidth - 10), Math.Max(1, tileHeight - 12 - CaptionBlockHeight(line)));
        }
    }
    public IList<DqixTileItem> Items { get { return items; } }
    // UI-thread shutdown boundary, including galleries fed by a different list owner
    // (maps/fonts/symbols). Detach references only; the stores still own these bitmaps.
    public static void DetachImages(Control root)
    {
        if (root == null) return;
        // Only thumbnail galleries borrow images from a store; they must be detached on the
        // thread that owns them. Unrelated controls (for example the text browser, whose handle
        // a background catalog callback can create) must not abort viewer shutdown.
        DqixTileGallery gallery = root as DqixTileGallery;
        if (gallery != null)
        {
            if (gallery.InvokeRequired) throw new InvalidOperationException("Detach thumbnail images on the owning UI thread.");
            foreach (DqixTileItem item in gallery.Items) item.Image = null;
            gallery.Invalidate();
        }
        foreach (Control child in root.Controls) DetachImages(child);
    }
    // Disposal path: marshal to the owning UI thread when teardown runs on another thread.
    // Galleries stay a strict UI-thread check; other controls are walked without that check.
    public static void DetachImagesOnOwningThread(Control root)
    {
        if (root == null) return;
        if (root.InvokeRequired)
        {
            root.Invoke((MethodInvoker)delegate { DetachImages(root); });
            return;
        }
        DetachImages(root);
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

    // F-20: one path for a tick. The mouse, Space, Enter and the accessible default action all
    // call this, so the selected count and the export change the same way from each of them.
    internal void ToggleCheck(DqixTileItem item)
    {
        if (item == null || !(showChecks && item.ShowCheck)) return;
        item.Checked = !item.Checked;
        if (CheckChanged != null) CheckChanged(item);
        Invalidate();
        int index = items.IndexOf(item);
        if (index >= 0) AccessibilityNotifyClients(AccessibleEvents.StateChange, index);
    }
    protected override AccessibleObject CreateAccessibilityInstance()
    {
        return new DqixTileGalleryAccessibleObject(this);
    }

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
    public DqixTileItem ItemAt(Point location)
    {
        int index = IndexAt(location);
        return index >= 0 && index < items.Count ? items[index] : null;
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
        int captionLine = CaptionLineHeight;
        bool classLine = (showSubtitles || item.ShowSubtitle) && !String.IsNullOrEmpty(item.Subtitle);
        Rectangle area = new Rectangle(bounds.X + 5, bounds.Y + 5, bounds.Width - 10, Math.Max(1, bounds.Height - 12 - CaptionBlockHeight(captionLine, classLine)));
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
        int captionBottom = bounds.Bottom - 5;
        int captionTop = classLine ? captionBottom - captionLine * 2 - 2 : captionBottom - captionLine;
        TextRenderer.DrawText(graphics, caption ?? "", Font, new Rectangle(bounds.X + 4, captionTop, bounds.Width - 8, captionLine),
            isSelected ? Color.White : Color.Gainsboro, TextFormatFlags.EndEllipsis | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
        if (classLine)
            TextRenderer.DrawText(graphics, item.Subtitle, Font, new Rectangle(bounds.X + 4, captionBottom - captionLine, bounds.Width - 8, captionLine),
                isSelected ? Color.White : Color.FromArgb(168, 174, 184), TextFormatFlags.EndEllipsis | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
        if (item.Error != null)
            TextRenderer.DrawText(graphics, "unavailable", Font, new Rectangle(bounds.X + 4, bounds.Y + area.Height / 2, bounds.Width - 8, captionLine),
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
            if (box.Contains(e.Location)) { ToggleCheck(item); return; }
        }
        if (ItemActivated != null) ItemActivated(item);
    }
    protected override bool IsInputKey(Keys keyData)
    {
        if (keyData == Keys.Left || keyData == Keys.Right || keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Space || keyData == Keys.Enter) return true;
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
            ToggleCheck(selected); e.Handled = true; return;
        }
        // F-20: Enter ticks the focused row, like Space, so a keyboard alone can fill a selection.
        if (e.KeyCode == Keys.Enter && selected != null)
        {
            if (showChecks && selected.ShowCheck) ToggleCheck(selected);
            else if (ItemActivated != null) ItemActivated(selected);
            e.Handled = true; return;
        }
        base.OnKeyDown(e);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) appearance.Changed -= RepaintThumbs;
        base.Dispose(disposing);
    }
}

// F-20: the gallery's accessible tree, one child per visible row. A row that can be ticked has the
// check box role, so UI Automation sees a toggle with the row's name and its on/off state, and its
// default action toggles the same flag a mouse click toggles.
internal sealed class DqixTileGalleryAccessibleObject : Control.ControlAccessibleObject
{
    private readonly DqixTileGallery gallery;
    // One object per row, not a new one per query: an accessibility client compares children by
    // identity, and a fresh object each time made a 100-row page too slow for UI Automation.
    private readonly Dictionary<DqixTileItem, DqixTileAccessibleObject> children = new Dictionary<DqixTileItem, DqixTileAccessibleObject>();
    public DqixTileGalleryAccessibleObject(DqixTileGallery owner) : base(owner) { gallery = owner; }
    public override AccessibleRole Role { get { return AccessibleRole.List; } }
    public override int GetChildCount() { return gallery.Items.Count; }
    public override AccessibleObject GetChild(int index)
    {
        if (index < 0 || index >= gallery.Items.Count) return null;
        DqixTileItem item = gallery.Items[index];
        DqixTileAccessibleObject child;
        if (!children.TryGetValue(item, out child)) { child = new DqixTileAccessibleObject(gallery, item); children[item] = child; }
        return child;
    }
    public override AccessibleObject GetFocused()
    {
        DqixTileItem item = gallery.SelectedItem;
        return item == null ? null : new DqixTileAccessibleObject(gallery, item);
    }
    public override AccessibleObject GetSelected()
    {
        DqixTileItem item = gallery.SelectedItem;
        return item == null ? null : new DqixTileAccessibleObject(gallery, item);
    }
}

internal sealed class DqixTileAccessibleObject : AccessibleObject
{
    private readonly DqixTileGallery gallery;
    private readonly DqixTileItem item;
    public DqixTileAccessibleObject(DqixTileGallery owner, DqixTileItem value) { gallery = owner; item = value; }
    private bool Ticks { get { return gallery.ShowChecks && item.ShowCheck; } }
    public override string Name { get { return String.IsNullOrEmpty(item.Subtitle) ? item.Title : item.Title + " " + item.Subtitle; } }
    public override AccessibleRole Role { get { return Ticks ? AccessibleRole.CheckButton : AccessibleRole.ListItem; } }
    public override AccessibleStates State
    {
        get
        {
            AccessibleStates state = AccessibleStates.Focusable | AccessibleStates.Selectable;
            if (item.Checked) state |= AccessibleStates.Checked;
            if (Object.ReferenceEquals(gallery.SelectedItem, item))
            {
                state |= AccessibleStates.Selected;
                if (gallery.Focused) state |= AccessibleStates.Focused;
            }
            return state;
        }
    }
    public override string Value { get { return Ticks ? (item.Checked ? "On" : "Off") : ""; } }
    public override string DefaultAction { get { return Ticks ? "Toggle" : "Select"; } }
    public override void DoDefaultAction()
    {
        if (Ticks) gallery.ToggleCheck(item);
        else gallery.SetSelected(item);
    }
    // The row says which list it belongs to, so a reader can walk up from a row to its page.
    public override AccessibleObject Parent { get { return gallery.AccessibilityObject; } }
    public override AccessibleObject Navigate(AccessibleNavigation direction)
    {
        int index = gallery.Items.IndexOf(item);
        if (direction == AccessibleNavigation.Next && index >= 0 && index + 1 < gallery.Items.Count)
            return new DqixTileAccessibleObject(gallery, gallery.Items[index + 1]);
        if (direction == AccessibleNavigation.Previous && index > 0)
            return new DqixTileAccessibleObject(gallery, gallery.Items[index - 1]);
        return base.Navigate(direction);
    }
}

// The two rules every destination picker in this window shares: where it opens, and the sentence a
// user reads when the folder already holds files. Both are display-side only; the exporters keep
// their own refusal and never overwrite an existing file.
public static class DqixExportFolder
{
    // A start folder the picker may open in. A remembered folder is used only when it is a real
    // place outside the ROM, the data workspace, the application folder and the prepared build; the
    // fallback is the user's Documents folder, then the Desktop. Never the program's own folder and
    // never the folder the ROM sits in.
    public static string Start(string remembered, DqixViewerLibrary library)
    {
        if (Usable(remembered, library)) return remembered;
        string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        if (Usable(documents, library)) return documents;
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (Usable(desktop, library)) return desktop;
        return "";
    }

    public static bool Usable(string path, DqixViewerLibrary library)
    {
        if (String.IsNullOrWhiteSpace(path)) return false;
        string full;
        try { full = Path.GetFullPath(path).TrimEnd('\\', '/'); } catch (Exception) { return false; }
        if (!Directory.Exists(full)) return false;
        List<string> guarded = new List<string>();
        guarded.Add(AppDomain.CurrentDomain.BaseDirectory);
        guarded.Add(Environment.CurrentDirectory);
        guarded.Add(Environment.SystemDirectory);
        foreach (string root in DqixExportRules.ProtectedRoots()) guarded.Add(root);
        if (library != null)
        {
            if (library.ModelOptions != null)
            {
                guarded.Add(library.ModelOptions.Workspace); guarded.Add(library.ModelOptions.CodeDirectory);
                guarded.Add(library.ModelOptions.CacheDirectory);
            }
            guarded.Add(library.ManifestDirectory);
        }
        foreach (string root in guarded)
        {
            if (String.IsNullOrEmpty(root)) continue;
            string trimmed;
            try { trimmed = Path.GetFullPath(root).TrimEnd('\\', '/'); } catch (Exception) { continue; }
            if (String.Equals(full, trimmed, StringComparison.OrdinalIgnoreCase)) return false;
            if (full.StartsWith(trimmed + "\\", StringComparison.OrdinalIgnoreCase)) return false;
            if (full.StartsWith(trimmed + "/", StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }

    // Says plainly that the folder already holds files, before the export starts, and lets the user
    // stop. An exporter that writes into a fresh subfolder never asks this.
    public static bool ConfirmEmpty(IWin32Window owner, string path, string what)
    {
        try
        {
            if (String.IsNullOrEmpty(path) || !Directory.Exists(path)) return true;
            string[] items = Directory.GetFileSystemEntries(path);
            if (items.Length == 0) return true;
            string first = Path.GetFileName(items[0]);
            MessageBox.Show(owner, what + " writes new files only and never replaces an existing one." + Environment.NewLine +
                Environment.NewLine + "The folder already holds " + items.Length + (items.Length == 1 ? " item" : " items") +
                ", starting with \"" + first + "\"." + Environment.NewLine + Environment.NewLine +
                "Choose an empty folder, or make a new folder inside this one.",
                "Folder already holds files", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        catch (Exception) { return true; }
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
    // Grid layout and dark theme are chosen from the View menu only; their on/off state is the
    // gridLayout field and theme.IsDark, and the menu check marks are read from those fields.
    private bool gridLayout;
    private DqixViewerTheme theme = DqixViewerTheme.Light;
    private DqixViewerPreferences preferences;
    private bool autoSelect3DMap;
    // The shell's own remembered layout: pane sizes, display choices, section, searches and the
    // chosen asset. It is separate from the theme store, and a bad file can only reset the layout.
    private DqixShellLayout shellLayout;
    private string shellLayoutDirectory;
    private bool playerPreviewIndexLoaded;
    private bool shellPlaceRestored;
    private string pendingAssetRestore;
    // The width the user asked the list pane to have. A narrow window clamps the pane on screen;
    // the saved file keeps the ask, and the clamp is applied again every time the panes are laid
    // out, so a restart on a wider window brings the width back instead of keeping the clamp.
    private int browserSplitAsked = -1;
    private static bool placingSplitter;
    // The width of the navigation column's labels, without the scrollbar allowance the layout adds.
    // The file stores this width, so a restart adds the allowance once and lands on the same column.
    private int appliedNavWidth;
    private int navWidthPreference = 150;
    private System.Windows.Forms.Timer nativeThemeSettle;
    private bool applyingTheme;
    private FlowLayoutPanel navigation;
    private TableLayoutPanel navigationLayout;
    private Label navigationHint;
    private bool applyingNavigationMetrics;
    private string pictureSignature;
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
    // The sprite family's Nitro form: a cell bank drawn by its own control. The list is read from the
    // prepared workspace on first use, and a bank is decoded only when it is chosen.
    private readonly ComboBox cellBank = new ComboBox { Name = "CellBank", DropDownStyle = ComboBoxStyle.DropDownList, Width = 260, AccessibleName = "Nitro cell bank" };
    // The chosen bank's first sequence, and the frame the cell view shows. Frame 0 is shown at load,
    // as before; the box steps through the frames that sequence holds.
    private readonly NumericUpDown cellFrameBox = new NumericUpDown { Name = "CellFrame", AccessibleName = "Cell frame", Width = 70, Enabled = false };
    // A UI test can press these two, so the frame the cell view draws is proved from outside the window
    // as well as by the number the box shows.
    private readonly Button cellFramePrevious = new Button { Text = "Previous frame", Name = "CellFramePrevious", AccessibleName = "Previous cell frame", AutoSize = true, Enabled = false };
    private readonly Button cellFrameNext = new Button { Text = "Next frame", Name = "CellFrameNext", AccessibleName = "Next cell frame", AutoSize = true, Enabled = false };
    private readonly Button cellPlay = new Button { Text = "Play", Name = "CellPlay", AccessibleName = "Play cell animation", AutoSize = true, Enabled = false };
    private readonly Button cellSlower = new Button { Text = "Slower", Name = "CellSlower", AccessibleName = "Slower cell animation", AutoSize = true, Enabled = false };
    private readonly Button cellFaster = new Button { Text = "Faster", Name = "CellFaster", AccessibleName = "Faster cell animation", AutoSize = true, Enabled = false };
    private readonly Button cellNormal = new Button { Text = "Normal", Name = "CellNormal", AccessibleName = "Normal cell animation speed", AutoSize = true, Enabled = false };
    private readonly Label cellSpeed = new Label { Name = "CellSpeed", AutoSize = true, Margin = new Padding(4, 8, 4, 4), Text = "1x" };
    private readonly System.Windows.Forms.Timer cellAnimation = new System.Windows.Forms.Timer();
    private readonly System.Diagnostics.Stopwatch cellClock = new System.Diagnostics.Stopwatch();
    private double cellStepTicks;
    private double cellLastRate = DqixPreviewTiming.SpriteInspectionTicksPerSecond;
    private bool cellAnimationDisposed;
    private DqixNitroSequence cellSequence;
    private string cellRelative = "";
    private bool showingCellFrame;
    // False until the saved panes have been placed on a shown window. A size change before that is the
    // window settling, not a user's resize, and the preview has not been laid out yet to measure.
    private bool panesSettled;
    private DqixNitroCellView cellView;
    // The picture control sits in a named frame. A bare UserControl exposed its window handle as the
    // identity, so a UI test could not ask for it and a screen reader said only "pane".
    private Panel cellFrame;
    private Panel spriteSurface;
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
    // A new selection cancels the decode the old one started. The token is checked between steps and
    // before any paint, and the version counter is checked again at paint time, so an old result can
    // never replace a newer one even when its decode cannot stop in the middle of a single call.
    private CancellationTokenSource nativePreviewCancellation = new CancellationTokenSource();
    private CancellationTokenSource spritePreviewCancellation = new CancellationTokenSource();
    private ComboBox nativeZoomBox, spriteZoomBox;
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
    // The one list of library sections. Every name, index and length comes from here, so adding a
    // section is one entry and no second array can fall out of step with it. SectionCheck reads this
    // list too, so the headless proof and the window can never disagree about what a section is.
    public static readonly string[] SectionNames = new string[]
    {
        "Textures", "Sprites", "Maps", "Models", "Fonts", "Symbols",
        "Audio", "Player Preview", "All Files", "Text", "Animations", "Movies"
    };
    private readonly SectionState[] sectionStates = CreateSectionStates();
    static SectionState[] CreateSectionStates()
    {
        SectionState[] states = new SectionState[SectionNames.Length];
        for (int i = 0; i < states.Length; i++) states[i] = new SectionState();
        return states;
    }
    private readonly Button[] sectionButtons = new Button[6];
    // One row per family in the navigation column, with its group header. The six original sections
    // keep their two-line measured rows; the data and research families use one-line rows so the
    // whole column stays short enough to read without a scrollbar at 1080p.
    private sealed class NavEntry
    {
        public Button Button;
        public string Label, Description, Family;
        public bool Primary;
    }
    private readonly List<NavEntry> navEntries = new List<NavEntry>();
    private readonly List<Label> navHeaders = new List<Label>();
    private Button exportGltf, exportObj, exportGlb;
    private Button playerPreviewSectionButton;
    private Button audioSectionButton;
    public DqixTextBrowser TextBrowser { get; private set; }
    // Two ways to read the text tables: the formatted line list, and the typed gameplay grid beside it.
    private TabControl textDetailTabs;
    public DqixGameplayGrid GameplayGrid { get; private set; }
    public DqixScriptPreviewPanel ScriptPreviewPanel { get; private set; }
    public DqixEventScriptPreviewPanel EventScriptPanel { get; private set; }
    public DqixBattleActionPreviewPanel BattleActionPanel { get; private set; }
    public DqixNatPreviewPanel NatPreviewPanel { get; private set; }
    public DqixBeffPreviewPanel BeffPreviewPanel { get; private set; }
    public DqixSoundDefinesPreviewPanel SoundDefinesPreviewPanel { get; private set; }
    public DqixScriptDatPreviewPanel ScriptDatPreviewPanel { get; private set; }
    public DqixScreenLayerPreviewPanel ScreenLayerPreviewPanel { get; private set; }
    public DqixLooseBinPreviewPanel LooseBinPreviewPanel { get; private set; }
    public DqixBcfgPreviewPanel BcfgPreviewPanel { get; private set; }
    public DqixTextureMemberPreviewPanel TextureMemberPanel { get; private set; }
    public DqixGenericInspectorPanel GenericInspectorPanel { get; private set; }
    public DqixEventScriptPreview LastEventScriptPreview { get; private set; }
    public DqixBattleActionPreview LastBattleActionPreview { get; private set; }
    private bool gameplayRequested, gameplayReloadPending;
    private FlowLayoutPanel sharedFilters, sharedActions, sharedExcludes;
    private Label filterSearchLabel;
    private Control categoryGroup, subcategoryGroup, sourceGroup;
    private readonly Label sectionHeading = new Label();
    private readonly Button backToAllFiles = new Button { Text = "Back to All Files", AutoSize = true, Name = "BackToAllFiles", AccessibleName = "Back to All Files", Visible = false, Margin = new Padding(12, 3, 4, 3) };
    private readonly Button backToMonsters = new Button { Text = "Back to Monsters", AutoSize = true, Name = "BackToMonsters", AccessibleName = "Back to Monsters", Visible = false, Margin = new Padding(4, 3, 4, 3) };
    private readonly Button backToEquipment = new Button { Text = "Back to Equipment && Items", AutoSize = true, Name = "BackToEquipment", AccessibleName = "Back to Equipment and Items", Visible = false, Margin = new Padding(4, 3, 4, 3) };
    private TabPage monstersTab;
    private TabPage equipmentTab;
    // One in-exe semantic index result, built off the UI thread and published to every page.
    private bool semanticBuildRunning, semanticBuildFailed;
    private string semanticWorkspace = "", semanticStatus = "";
    private DqixSemanticIndex publishedSemanticIndex;
    // Test seam: called before each selected-set file write; production leaves it null.
    public static Action<int, string> EquipmentSetWriteHook;
    private DqixModelButton detailsToggle, shellMode;
    private readonly Button relatedSprite = new Button(), relatedModels = new Button();
    private SplitContainer browserSplit;
    private TabControl inspectorTabs;
    // Application shell: one menu, one toolbar, one status and task area. The toolbar's inspector and
    // focus buttons are the two ways a preview gets more room; everything else stays out of the way.
    private MenuStrip mainMenu;
    // The one toolbar row is a wrapping flow of painted buttons in the same style as the model viewer
    // controls, so Inspector, Focus preview, Export, Refresh, Search, Mode and Details share one line
    // and wrap to a second line in a narrow window without clipping.
    private FlowLayoutPanel mainToolbar;
    private readonly List<DqixModelButton> toolbarButtons = new List<DqixModelButton>();
    private readonly List<Panel> toolbarSeparators = new List<Panel>();
    private ContextMenuStrip exportMenu;
    private StatusStrip statusStrip;
    private ToolStripStatusLabel statusMirror, taskMirror;
    private ToolStripProgressBar progressMirror;
    private DqixModelButton inspectorButton, previewButton, exportButton;
    private ToolStripMenuItem gridMenuItem, themeMenuItem, detailsMenuItem, inspectorMenuItem, navMenuItem, previewMenuItem, exportGltfMenuItem, exportObjMenuItem, exportGlbMenuItem, exportSelectedMenuItem, exportPreviewMenuItem;
    // The six top menus carry the viewer settings that used to sit in the preview panes. Each viewer
    // has its own checkable items so a choice applies to that viewer only.
        private ToolStripMenuItem checkerboardMenuItem, textMenuOrderMenuItem, textFileOrderMenuItem, gameFontAtlasMenuItem;
    private ToolStripMenuItem excludeSpriteMenuItem, excludeModelMenuItem, excludeMapMenuItem;
    private readonly ToolStripMenuItem[] textureZoomMenuItems = new ToolStripMenuItem[4];
    private readonly ToolStripMenuItem[] spriteZoomMenuItems = new ToolStripMenuItem[4];
    private readonly ToolStripMenuItem[] fontZoomMenuItems = new ToolStripMenuItem[4];
    private readonly ToolStripMenuItem[] symbolZoomMenuItems = new ToolStripMenuItem[4];
    private readonly ToolStripMenuItem[] texturePaddingMenuItems = new ToolStripMenuItem[4];
    private readonly ToolStripMenuItem[] spritePaddingMenuItems = new ToolStripMenuItem[4];
    private readonly ToolStripMenuItem[] backgroundMenuItems = new ToolStripMenuItem[4];
    private readonly Dictionary<string, ToolStripMenuItem> modelMenuToggles = new Dictionary<string, ToolStripMenuItem>(StringComparer.Ordinal);
    private ComboBox nativePadBox, spritePadBox;
    private ComboBox previewBackground;
    private Label previewBackgroundLabel;
    private TabPage researchTab;
    private bool inspectorVisible = true, previewExpanded, shellNavVisible = true;
    private readonly System.Windows.Forms.Timer taskPoll = new System.Windows.Forms.Timer();
    private DqixResearchPanel researchPanel;
    private DqixBrowserShellModel browserShell;
    private DqixResearchStore researchStore;
    private BackgroundWorker monsterPilotWorker;
    private CancellationTokenSource monsterPilotCancellation;
    private DqixMonsterNamingPilot.Result monsterPilotResult;
    private int shellRememberedTab = -1;
    private TableLayoutPanel shellFrame;
    private bool navigating, restoring, openingGameplay;
    private bool audioInventoryLoaded;
    // Guards the one-time derivation of the 3D-model image set so the error path unchecking the
    // option cannot re-enter the option's own CheckedChanged handler.
    private bool derivingModelAssets;
    private readonly HashSet<Control> deferredLayouts = new HashSet<Control>();
    private int activeSection;
    // Startup switches from the initial unrendered Textures placeholder to All Files.
    private bool nativeSectionRendered;
    public readonly Dictionary<string, double> LastNavigationTimings = new Dictionary<string, double>(StringComparer.Ordinal);
    public string ActiveSection
    {
        get
        {
            string tab = inspectorTabs != null && inspectorTabs.SelectedTab != null ? inspectorTabs.SelectedTab.Name : "";
            if (tab == "PackageTab") return "Packages";
            if (tab == "GameFontTab") return "Game fonts";
            if (tab == "ResearchTab") return "Research";
            return SectionNames[activeSection];
        }
    }
    public string ActiveQuery { get { return search.Text; } }
    public bool CanReturnToAllFiles { get { return backToAllFiles != null && backToAllFiles.Visible; } }
    public bool IsCellPlaybackPlaying { get { return cellAnimation != null && !cellAnimationDisposed && cellAnimation.Enabled; } }
    public int CellFrameIndex { get { return cellView == null ? -1 : cellView.FrameIndex; } }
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
        int index = Array.IndexOf(SectionNames, section);
        if (index < 0) throw new ArgumentException("Unknown library section.", "section");
        // Models keeps activeSection 3 while the attached Monsters or Equipment inspector tab is
        // selected, so a Models navigation must still return to the Model tab instead of doing nothing.
        bool attachedInspectorAtModels = index == 3 && inspectorTabs != null && inspectorTabs.SelectedTab != null
            && inspectorTabs.SelectedTab.Name != "ModelTab";
        if (navigating || (activeSection == index && !attachedInspectorAtModels))
        {
            // All Files keeps activeSection 8 while a table or script inspector is open, so the
            // All Files entry must still return to its page instead of doing nothing.
            if (!navigating && index == 8 && inspectorTabs != null && inspectorTabs.SelectedTab != null
                && inspectorTabs.SelectedTab.Name != "AllFilesTab") ReturnToAllFiles();
            else if (!navigating && index == 8 && AllFilesBrowser != null)
            {
                // Retry in place when the page is already shown: after a cancelled load or build
                // the File > All Files menu entry must ask the page to load again.
                if (!AllFilesBrowser.IsHandleCreated) AllFilesBrowser.CreateControl();
                AllFilesBrowser.EnsureLoaded();
                status.Text = "All Files: " + AllFilesBrowser.CatalogSummary;
                AllFilesBrowser.Focus();
            }
            return;
        }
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
    private static void AddPreviewRootWithAncestors(List<string> roots, string path, int depth)
    {
        if (String.IsNullOrWhiteSpace(path)) return;
        string cursor = path;
        for (int level = 0; level <= depth && !String.IsNullOrEmpty(cursor); level++)
        {
            string full, root;
            try
            {
                string expanded = Path.GetFullPath(cursor);
                root = Path.GetPathRoot(expanded);
                full = expanded.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (!String.IsNullOrEmpty(root) && full.Length < root.Length) full = root;
            }
            catch (Exception) { break; }
            // A drive root is never a preview workspace root; stopping here avoids a full-drive scan.
            if (!String.IsNullOrEmpty(root) && String.Equals(full, root, StringComparison.OrdinalIgnoreCase)) break;
            if (!roots.Any(p => String.Equals(p, full, StringComparison.OrdinalIgnoreCase))) roots.Add(full);
            string parent;
            try { parent = Path.GetDirectoryName(full); }
            catch (Exception) { break; }
            if (String.IsNullOrEmpty(parent) || String.Equals(parent, full, StringComparison.OrdinalIgnoreCase)) break;
            cursor = parent;
        }
    }
    // Resolves the assembled player inputs from the prepared workspace the rest of the app already
    // uses. Runs on each open until the panel is configured, so a prepared workspace made by an
    // earlier build works without re-preparation and a genuinely missing file leaves its real
    // reason in the panel. It never asks for an inventory index.
    private void EnsurePlayerPreviewEvidenceLoaded()
    {
        if (library.ModelOptions == null || String.IsNullOrEmpty(library.ModelOptions.Workspace)) return;
        if (PlayerStage0Panel != null && PlayerStage0Panel.Configured) return;
        try
        {
            string workspace = library.ModelOptions.Workspace;
            string codeDirectory = String.IsNullOrEmpty(library.ModelOptions.CodeDirectory) ? AppDomain.CurrentDomain.BaseDirectory : library.ModelOptions.CodeDirectory;
            List<string> roots = new List<string>();
            AddPreviewRootWithAncestors(roots, workspace, 5);
            AddPreviewRootWithAncestors(roots, library.ModelOptions.CodeFolder, 3);
            AddPreviewRootWithAncestors(roots, codeDirectory, 2);
            if (savedSelections != null) AddPreviewRootWithAncestors(roots, savedSelections.SelectionDirectory, 4);
            string converterPath = null;
            if (!String.IsNullOrEmpty(library.ModelOptions.ConverterPath) && File.Exists(library.ModelOptions.ConverterPath)) converterPath = library.ModelOptions.ConverterPath;
            if (converterPath == null)
            {
                try { converterPath = DqixRuntimeLayout.FindConverter(workspace, codeDirectory); }
                catch (Exception) { converterPath = null; }
            }
            string viewerData = savedSelections != null && !String.IsNullOrEmpty(savedSelections.SelectionDirectory)
                ? Path.GetDirectoryName(savedSelections.SelectionDirectory)
                : Path.Combine(workspace, "VIEWER_USER_DATA");
            DqixPlayerStage0Workspace resolved = DqixPlayerStage0Workspace.Resolve(roots, converterPath ?? "", viewerData);
            if (PlayerStage0Panel != null && !PlayerStage0Panel.Configured)
                PlayerStage0Panel.ConfigureFromWorkspace(resolved);
            // The inventory index is optional now: auto-loaded for the hidden diagnostic view when
            // present, never requested from the user and never needed for the assembled player.
            if (PlayerPreviewBrowser != null && !playerPreviewIndexLoaded && !String.IsNullOrEmpty(resolved.InventoryIndexPath) && File.Exists(resolved.InventoryIndexPath))
            {
                if (PlayerPreviewBrowser.TryLoadIndex(resolved.InventoryIndexPath)) playerPreviewIndexLoaded = true;
            }
            // Keep the optional diagnostic renderer hash-bound when converter manifests are present.
            if (PlayerPreviewBrowser != null && resolved.ManifestPaths.Count > 0)
            {
                DqixExplicitMeshProvider explicitProvider = new DqixExplicitMeshProvider();
                bool meshManifestLoaded = false;
                foreach (string manifest in resolved.ManifestPaths)
                {
                    if (String.IsNullOrEmpty(manifest) || !File.Exists(manifest)) continue;
                    try { DqixExplicitMeshManifest.LoadInto(manifest, explicitProvider); meshManifestLoaded = true; }
                    catch (Exception) { }
                }
                if (meshManifestLoaded) PlayerPreviewBrowser.SetMeshProvider(explicitProvider);
            }
        }
        catch (Exception error)
        {
            if (PlayerStage0Panel != null && !PlayerStage0Panel.Configured)
            {
                DqixPlayerStage0Workspace failed = new DqixPlayerStage0Workspace();
                failed.LookedIn.Add(library.ModelOptions.Workspace);
                failed.Missing.Add("the player preview inputs (" + error.Message + ")");
                PlayerStage0Panel.ConfigureFromWorkspace(failed);
            }
        }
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
                 UpdateSharedSearchVisibility();
             }
                          if (sharedExcludes != null) sharedExcludes.Visible = false;
            excludeSpriteTextures.Checked = state.ExcludeSpriteTextures;
            excludeSpriteTextures.Visible = index == 0;
            excludeModelTextures.Checked = state.ExcludeModelTextures;
            excludeModelTextures.Visible = index == 0;
            excludeMapTextures.Checked = state.ExcludeMapTextures;
            excludeMapTextures.Visible = index == 0;
            }
            using (DqixViewerTrace.Begin("navigation.browser-collapse"))
            { ApplyShellPanels(); }
            using (DqixViewerTrace.Begin("navigation.labels-and-actions"))
            {
            previous.Visible = next.Visible = index < 2 || index == 3;
            Controls.Find("SelectAllMatches", true)[0].Enabled = index < 2;
            relatedSprite.Visible = index == 0;
             relatedModels.Visible = index == 0;
             selectSpriteParts.Visible = index == 1;
             SetDetailsToggleText(state.Details);
             // Only the controls that act on what is on screen stay on screen. The export basket and
             // the 2D background belong to the image families; Models keeps paging and glTF.
             if (sharedActions != null)
             {
                 sharedActions.Visible = index < 2 || index == 3;
                 bool imageActions = index < 2;
                 // A page of the image grid and the glTF button of a model page are the only two that
                 // make sense outside the image families; everything else in this row is image-only.
                 foreach (Control child in sharedActions.Controls)
                     child.Visible = !DqixExportMenuCatalog.IsPageHidden(child.Name) && (imageActions || child == previous || child == next || child == exportGltf || child == exportObj || child == exportGlb);
                 // Picking the images a sprite uses only means something on the sprite family.
                 selectSpriteParts.Visible = index == 1;
             }
             detailsToggle.Visible = index < 6;
             if (previewBackground != null) previewBackground.Visible = index < 2;
             if (previewBackgroundLabel != null) previewBackgroundLabel.Visible = index < 2;
             UpdateSectionButtons();
             SetSectionHeading(SectionHeadingText(index));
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
                RefreshAudioNativeGuard();
                status.Text = "Audio: native export writes stored bytes; PCM WAV playback is bounded.";
                AudioBrowser.Focus();
            }
            else if (index == 7)
            {
                EnsurePlayerPreviewEvidenceLoaded();
                inspectorTabs.SelectedTab = inspectorTabs.TabPages["PlayerPreviewTab"];
                status.Text = PlayerStage0Panel != null && PlayerStage0Panel.Configured
                    ? "Player Preview: assembled chara_pd / chara_pc idle preview."
                    : (PlayerStage0Panel == null ? "Player Preview unavailable." : PlayerStage0Panel.Stage0StatusText);
                if (PlayerStage0Panel != null) PlayerStage0Panel.Focus(); else PlayerPreviewBrowser.Focus();
            }
            else if (index == 8)
            {
                using (DqixViewerTrace.Begin("navigation.all-files-select")) inspectorTabs.SelectedTab = inspectorTabs.TabPages["AllFilesTab"];
                using (DqixViewerTrace.Begin("navigation.all-files-handle")) { if (!AllFilesBrowser.IsHandleCreated) AllFilesBrowser.CreateControl(); }
                using (DqixViewerTrace.Begin("navigation.all-files-load")) AllFilesBrowser.EnsureLoaded();
                status.Text = "All Files: " + AllFilesBrowser.CatalogSummary;
                AllFilesBrowser.Focus();
            }
            else if (index == 9)
            {
                // The Gameplay entry only starts the workspace text walk when the Strings page is
                // really shown; starting it from the Data > Gameplay click held the window for
                // seconds and walked the whole workspace a third time (QA Q4-3P-03).
                if (!openingGameplay) EnsureTextBrowserLoad();
                using (DqixViewerTrace.Begin("navigation.text-tab-select"))
                {
                    inspectorTabs.SelectedTab = inspectorTabs.TabPages["TextTab"];
                }
                // The Text entry shows the formatted line list; the Gameplay entry switches this tab
                // to the typed grid after the section is open.
                if (textDetailTabs != null) textDetailTabs.SelectedTab = textDetailTabs.TabPages["StringsPage"];
                if (!openingGameplay)
                {
                    status.Text = TextBrowser.StatusText;
                    TextBrowser.Focus();
                }
            }
            else if (index == 10)
            {
                AnimationsBrowser.EnsureLoaded();
                inspectorTabs.SelectedTab = inspectorTabs.TabPages["AnimationsTab"];
                status.Text = "Animations: native clips with decoded summaries. A file that is not a clip is named, not skipped.";
                AnimationsBrowser.Focus();
            }
            else if (index == 11)
            {
                MoviesBrowser.EnsureLoaded();
                inspectorTabs.SelectedTab = inspectorTabs.TabPages["MoviesTab"];
                status.Text = "Movies: MODS container, in-app player and MP4 export.";
                MoviesBrowser.Focus();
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
            UpdateShellPanelControls();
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
            if (nativeZoomBox != null) nativeZoomBox.SelectedIndex = ZoomIndex(state.NativeZoom);
            if (spriteZoomBox != null) spriteZoomBox.SelectedIndex = ZoomIndex(state.SpriteZoom);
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
            // A window that is not laid out yet has no room for rows; the restore must not throw there.
            if (state.ScrollRow < grid.Rows.Count && grid.DisplayedRowCount(false) > 0) grid.FirstDisplayedScrollingRowIndex = state.ScrollRow;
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
            FocusSearchForActiveSection(); return true;
        }
        if (keyData == Keys.Escape && !(DeepActiveControl(this) is TextBoxBase))
        {
            // The obvious way back: leave focus-preview mode first, then stop a running decode. A
            // text box keeps Escape, so typing is never interrupted.
            if (previewExpanded) { SetPreviewExpanded(false); status.Text = "Focus preview closed: the asset list is back."; return true; }
            CancelPreview();
            return true;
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
    // Ctrl+F focuses the search box the section on screen actually shows. All Files and Text each
    // own a box; the shared box is used only on the sections that show it. Returns true when a
    // visible search box was found and the focus was requested.
    public bool FocusSearchForActiveSection()
    {
        if (activeSection == 8 && AllFilesBrowser != null)
        {
            Control[] boxes = AllFilesBrowser.Controls.Find("AllFilesSearch", true);
            if (boxes.Length == 1 && boxes[0] is TextBoxBase) { TextBoxBase box = (TextBoxBase)boxes[0]; box.Focus(); box.SelectAll(); return true; }
            return false;
        }
        if (activeSection == 9 && TextBrowser != null) return TextBrowser.FocusSearch();
        if (search != null && search.Visible) { search.Focus(); search.SelectAll(); return true; }
        return false;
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
    public string StatusText { get { return status.Text; } }
    public bool NonActivatingInspection { get; set; }
    protected override bool ShowWithoutActivation { get { return NonActivatingInspection; } }
    public bool InspectorReady { get { return currentAsset != null && nativeCanvas.Image != null; } }
    // Every texture and sprite control the viewer offers, named so a headless run can prove the set.
    // Frame, play, speed and background are the existing controls; zoom, fit, 1:1 and padding are the
    // display controls built by ZoomTools on the same canvas.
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
    // The sprite panel: the assembled canvas, the cell bank combo and the cell step. The cell step is
    // driven by the self-test, so its presence is part of the contract, not a hidden handler.
    public string SpriteControlReport()
    {
        List<string> names = new List<string>();
        if (!String.IsNullOrEmpty(spriteCanvas.Name)) names.Add(spriteCanvas.Name);
        if (!String.IsNullOrEmpty(cellBank.Name)) names.Add(cellBank.Name);
        names.Sort(StringComparer.Ordinal);
        return String.Join(",", names.ToArray()) + "; Zoom=True Fit=True OneToOne=True Padding=True CellStep=True";
    }
    public static readonly string[] RequiredSpriteControls = new string[]
    {
        "AssembledSpritePreview", "CellBank", "CellStep=True", "Zoom=True"
    };
    public static List<string> MissingSpriteControls(string report)
    {
        List<string> missing = new List<string>();
        foreach (string token in RequiredSpriteControls)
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
    // The Maps tab mounts the labelled collision switch on the 3D view, so the section check reads it
    // there instead of pretending the tile browser owns it.
    public bool MapCollisionLayer { get { return MapView != null && MapView.HasCollisionLayer; } }
    public DqixMapViewPanel MapView { get; private set; }

    // The two panes a user needs beside the lists: the inspector (texture preview) and the map view.
    // A fresh window used to leave both at zero height, so the work was invisible.
    SplitContainer mapSplit;
    public DqixModelBrowser ModelBrowser { get; private set; }
    public DqixModelClipPanel ModelClipPanel { get; private set; }
    public DqixPlayerPreviewBrowser PlayerPreviewBrowser { get; private set; }
    public DqixPlayerStage0Panel PlayerStage0Panel { get; private set; }
    public DqixAudioBrowser AudioBrowser { get; private set; }
    private Button audioNativeExportButton;
    private bool adjustingAudioNativeExport;
    public AllFilesPage AllFilesBrowser { get; private set; }
    // The old catalog stays constructed only to feed the Text page's member index; it is not on screen.
    public DqixAllFilesBrowser AllFilesCatalog { get; private set; }
    // Verified monster names, established fields and related-resource navigation.
    public DqixMonsterPage MonstersBrowser { get; private set; }
    public bool CanReturnToMonsters { get { return backToMonsters != null && backToMonsters.Visible; } }
    public DqixEquipmentItemPage EquipmentItemsBrowser { get; private set; }
    public bool CanReturnToEquipment { get { return backToEquipment != null && backToEquipment.Visible; } }
    // The two media sections: clip summaries and the MODS player. Both pages are ordinary tabs, so the
    // navigation column, the Navigate menu and a click on the tab reach the same page.
    public AnimationsPage AnimationsBrowser { get; private set; }
    public MoviesPage MoviesBrowser { get; private set; }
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
        DqixSymbolBrowser browser = new DqixSymbolBrowser(SymbolWorkspace ?? FontWorkspace ?? (library.ModelOptions == null ? String.Empty : library.ModelOptions.Workspace),
            SymbolPackageRelative ?? "", SymbolManifestSHA256, library);
        browser.Canvas.Appearance = previewAppearance;
        SymbolBrowser = browser;
        TabPage tab = new TabPage("Battle UI") { Name = "SymbolTab" };
        tab.Controls.Add(browser);
        // An empty battle-UI list has a reason, and the reason belongs on the panel. Without the
        // optional package the list is empty because the data is not in this workspace, not because
        // the panel failed, and the note says what the user can do about it.
        if (browser.Library == null)
        {
            Label note = new Label
            {
                Name = "SymbolsMissingNote",
                Dock = DockStyle.Top,
                Height = 76,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(10, 6, 10, 6),
                AccessibleName = "Battle UI package note",
                Text = "No Battle UI palette contexts are listed here. This workspace has no optional symbol " +
                    "evidence package, so there is nothing to list; every other section works as usual. " +
                    "To add it, prepare the workspace again with the symbol package in place and open the " +
                    "viewer with its relative path and SHA-256. See docs/workbench/completion-status.md."
            };
            // Added after the fill control and left behind it in z-order: docking reserves the top
            // band for the note first, and the browser fills what is left. Bringing it to the front
            // would make the fill control dock first and cover it.
            tab.Controls.Add(note);
        }
        HideViewerChoice(browser, "SymbolZoom");
        inspectorTabs.TabPages.Add(tab);
        theme.Apply(tab);
    }
    private void EnsureFonts()
    {
        if (FontBrowser != null) return;
        DqixFontBrowser browser = new DqixFontBrowser(FontWorkspace ?? String.Empty, library, FontManifestSHA256);
        browser.Canvas.Appearance = previewAppearance;
        FontBrowser = browser;
        HideViewerChoice(browser, "FontZoom");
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
    // A model open waits for the model index and keeps its staged file until the preview has read it.
    string pendingModelFile, pendingModelDisplay, pendingModelDirectory;
    string modelStageFile, modelStageDirectory;

    static string StageMember(DqixViewerLibrary source)
    {
        // When the host configured the workspace root, stage under its Staging folder so the startup
        // sweep removes crash leftovers. Test hosts without a configured root use the library folder.
        if (!String.IsNullOrEmpty(DqixRuntimeLayout.Workspace))
            return DqixRuntimeLayout.NewStage(DqixRuntimeLayout.MembersFolderName);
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
        // A preview worker may still hold the file for a moment; retry briefly so the folder is gone.
        for (int attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                if (!Directory.Exists(folder)) return;
                Directory.Delete(folder, true);
                return;
            }
            catch (IOException) { System.Threading.Thread.Sleep(50); }
            catch (UnauthorizedAccessException) { System.Threading.Thread.Sleep(50); }
            catch (Exception) { return; }
        }
    }

    static void ReleaseStagedMembers()
    {
        foreach (string folder in stagedMembers.ToArray()) ReleaseStage(folder);
    }

    // A member hit from the catalog opens in the panel that owns it: model and animation members in
    // Models, sound and sequence members in Audio, text members in Text. The member is copied out of
    // its package into the workspace Staging folder because no panel reads a package member directly;
    // the package and the prepared workspace are not changed.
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
        return DispatchMemberFile(file, member.MemberPath, family, directory);
    }

    // A related model opens from the prepared workspace archive first, so a Monsters related-asset
    // click never asks the resource session for a ROM path. The archive bytes are read without
    // changing the prepared workspace; the selected member is staged for the Models panel.
    string OpenModelRow(DqixInventoryRow row, string display)
    {
        string workspace = library.ModelOptions == null ? null : library.ModelOptions.Workspace;
        if (String.IsNullOrEmpty(workspace)) return "Models: no prepared workspace is attached.";
        string directory = StageExternalMember(library);
        try
        {
            string archiveRelative, memberPath;
            string file = null;
            if (TryRowArchiveMember(row, out archiveRelative, out memberPath))
            {
                string archivePath = WorkspaceArchivePath(workspace, archiveRelative);
                if (!String.IsNullOrEmpty(archivePath))
                {
                    byte[] memberBytes = TryReadArchiveMember(archivePath, memberPath);
                    if (memberBytes != null)
                    {
                        string target = Path.Combine(directory, ModelRowFileName(row, memberPath));
                        File.WriteAllBytes(target, memberBytes);
                        file = target;
                    }
                }
            }
            else
            {
                string loosePath = WorkspaceLoosePath(workspace, row);
                if (!String.IsNullOrEmpty(loosePath))
                {
                    string target = Path.Combine(directory, ModelRowFileName(row, row.OriginalPath));
                    File.Copy(loosePath, target);
                    file = target;
                }
            }
            if (String.IsNullOrEmpty(file))
            {
                string rom = AllFilesBrowser == null ? null : AllFilesBrowser.RomPath;
                if (String.IsNullOrEmpty(rom))
                {
                    ReleaseStage(directory);
                    return "Models: " + display + " was not found in the prepared workspace archive for " + row.ResourceId + "; no ROM is open to read it from the ROM.";
                }
                if (AllFilesBrowser == null)
                {
                    ReleaseStage(directory);
                    return "Models: the All Files page is not ready.";
                }
                file = AllFilesBrowser.MaterializeRow(row, directory);
            }
            return DispatchMemberFile(file, display, "model", directory);
        }
        catch (Exception)
        {
            ReleaseStage(directory);
            throw;
        }
    }

    static string ModelRowFileName(DqixInventoryRow row, string memberPath)
    {
        string name = row == null ? "" : (row.OriginalFilename ?? "");
        if (String.IsNullOrEmpty(name) || name.IndexOf('!') >= 0 || name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0)
        {
            string leaf = (memberPath ?? "").Replace('!', '/').Replace('\\', '/');
            int slash = leaf.LastIndexOf('/');
            name = slash >= 0 ? leaf.Substring(slash + 1) : leaf;
        }
        foreach (char invalid in Path.GetInvalidFileNameChars()) name = name.Replace(invalid, '_');
        if (String.IsNullOrEmpty(name) || name == "." || name == "..") name = "model.bmd";
        return name;
    }

    static byte[] TryReadArchiveMember(string archivePath, string memberPath)
    {
        if (String.IsNullOrEmpty(archivePath) || String.IsNullOrEmpty(memberPath)) return null;
        string[] parts = memberPath.Replace('!', '/').Replace('\\', '/').Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;
        byte[] bytes = null;
        try { bytes = File.ReadAllBytes(archivePath); }
        catch (Exception) { return null; }
        for (int index = 0; index < parts.Length; index++)
        {
            DqixArchiveView view;
            try { view = DqixArchiveView.Read(bytes, archivePath); }
            catch (Exception) { return null; }
            DqixArchiveMember hit = null;
            foreach (DqixArchiveMember member in view.MemberList)
            {
                string name = member.Named ? member.Name : "#" + member.Index;
                if (ArchivePathPartMatches(parts[index], name, member.Named ? -1 : member.Index)) { hit = member; break; }
            }
            if (hit == null) return null;
            bytes = hit.Data;
        }
        return bytes;
    }

    static bool ArchivePathPartMatches(string requested, string name, int unnamedIndex)
    {
        if (String.Equals(requested, name, StringComparison.OrdinalIgnoreCase)) return true;
        if (unnamedIndex < 0) return false;
        string trimmed = requested;
        if (trimmed.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)) trimmed = trimmed.Substring(0, trimmed.Length - 4);
        if (trimmed.StartsWith("#", StringComparison.Ordinal)) trimmed = trimmed.Substring(1);
        int parsed;
        return Int32.TryParse(trimmed, out parsed) && parsed == unnamedIndex;
    }

    // The same dispatch the catalog uses, extended to universal-inventory rows. The row's bytes are
    // materialized into a workspace Staging folder, so opening a member never writes into the
    // prepared build or the system TEMP folder.
    public string OpenMember(DqixInventoryRow row)
    {
        if (row == null) throw new ArgumentNullException("row");
        DqixAllFilesRouteResult route = DqixAllFilesRoute.Route(row);
        string display = String.IsNullOrEmpty(row.OriginalFilename) ? row.ResourceId : row.OriginalFilename;
        if (!route.HasViewer)
            return "No panel for this format yet (" + (String.IsNullOrEmpty(row.ResourceCategory) ? "unknown" : row.ResourceCategory) + "): " + display + " - " + route.Reason;
        if (route.Viewer == "Maps") return OpenMapRow(row, display);
        if (route.Viewer == "Textures") return OpenTextureRow(row, display);
        if (route.Viewer == "Sprites") return OpenSpriteRow(row, display);
        if (route.Viewer == "Models") return OpenModelRow(row, display);
        if (route.Viewer == "Movies") return OpenMovieRow(row, display);
        if (route.Viewer == "Packages") return OpenPackageRow(row, display);
        if (route.Viewer == "Fonts") return OpenFontRow(row, display);
        if (route.Viewer == "Game fonts") return OpenGameFontRow(row, display);
        if (route.Viewer == "Animations") return OpenAnimationRow(row, display);
        if (route.Viewer == "Cell") return OpenCellRow(row, display);
        if (route.Viewer == "Scripts") return OpenScriptRow(row, display);
        if (route.Viewer == "Event scripts") return OpenEventScriptRow(row, display);
        if (route.Viewer == "Battle actions") return OpenBattleActionRow(row, display);
        if (route.Viewer == "Data tables") return OpenDataTableRow(row, display);
        if (route.Viewer == "Effect tables") return OpenEffectTableRow(row, display);
        if (route.Viewer == "Sound defines") return OpenSoundDefinesRow(row, display);
        if (route.Viewer == "Script DAT") return OpenScriptDatRow(row, display);
        if (route.Viewer == "Screen layers") return OpenScreenLayerRow(row, display);
        if (route.Viewer == "Loose BIN") return OpenLooseBinRow(row, display);
        if (route.IsGenericInspector) return OpenGenericInspectorRow(row, display);
        if (library.ModelOptions == null || String.IsNullOrEmpty(library.ModelOptions.Workspace)) return "No prepared workspace is attached.";
        if (AllFilesBrowser == null) return "The All Files page is not ready.";
        string directory = StageExternalMember(library);
        string file;
        try { file = AllFilesBrowser.MaterializeRow(row, directory); }
        catch (Exception) { ReleaseStage(directory); throw; }
        string family = row.ResourceCategory ?? "";
        if (family != "model" && family != "animation" && family != "audio" && family != "sequence" && family != "text")
            family = DqixResourceCatalog.FamilyOf(row.OriginalFilename);
        return DispatchMemberFile(file, display, family, directory);
    }

    public static string InventorySourcePath(DqixInventoryRow row)
    {
        string path = (row == null ? "" : row.OriginalPath ?? "").Replace('/', '\\');
        if (path.StartsWith("data\\data\\", StringComparison.OrdinalIgnoreCase)) path = path.Substring(5);
        return path;
    }

    // Every source spelling the canonical manifests use: the raw member path, the two-level
    // extraction forms (` > ` and `::`), the extracted leaf beside its container, and the filename.
    public static IEnumerable<string> InventorySourceCandidates(DqixInventoryRow row)
    {
        string path = InventorySourcePath(row);
        if (path.Length > 0) yield return path;
        if (path.IndexOf('!') >= 0)
        {
            string[] parts = path.Split('!');
            if (parts.Length >= 2)
            {
                string container = parts[0];
                string leaf = parts[parts.Length - 1];
                yield return container + " > " + leaf;
                yield return container + "::" + leaf;
                if (parts.Length > 2)
                {
                    yield return container + " > " + String.Join("::", parts, 1, parts.Length - 1);
                    yield return container + "::" + String.Join("::", parts, 1, parts.Length - 1);
                }
                yield return String.Join(" > ", parts);
                yield return String.Join("::", parts);
                int slash = container.LastIndexOf('\\');
                if (slash > 0 && leaf.Length > 0)
                {
                    string directory = container.Substring(0, slash);
                    if (directory.Length > 0) yield return directory + "\\" + leaf;
                }
            }
        }
        string name = row == null ? "" : row.OriginalFilename ?? "";
        if (name.Length > 0) yield return name;
    }

    public static string RowDisplay(DqixInventoryRow row)
    {
        if (row == null) return "(null)";
        if (!String.IsNullOrEmpty(row.OriginalPath)) return row.OriginalPath;
        return String.IsNullOrEmpty(row.OriginalFilename) ? (row.ResourceId ?? "(unnamed)") : row.OriginalFilename;
    }

    static DqixViewerAsset FindTextureAsset(DqixViewerLibrary library, DqixInventoryRow row)
    {
        if (library == null || row == null) return null;
        foreach (string candidate in InventorySourceCandidates(row))
        {
            DqixViewerAsset match = library.FindAssetBySource(candidate);
            if (match != null) return match;
        }
        return null;
    }

    static string NameTextureRefusal(DqixViewerLibrary library, DqixInventoryRow row, string display)
    {
        string review = library == null ? "" : library.ReviewReasonForRow(row);
        if (!String.IsNullOrEmpty(review))
            return "Textures: " + display + " is not in the canonical image library: " + review;
        string format = (row == null ? "" : row.DetectedFormat ?? "").Trim().ToUpperInvariant();
        if (format == "BCFG") return "Textures: " + display + " is a BCFG animation-package script, not an image; use the BCFG package preview for its header and clip names.";
        if (format == "BNSC") return "Textures: " + display + " is a BNSC texture member; no canonical image matches this source in TEXTURE_LIBRARY.";
        if (format == "BNCL") return "Textures: " + display + " is a BNCL palette member; it has no standalone canonical image in TEXTURE_LIBRARY.";
        if (format == "BNCG") return "Textures: " + display + " is a BNCG texture member; no canonical image matches this source in TEXTURE_LIBRARY.";
        if (format == "NCGR") return "Textures: " + display + " is an NCGR tile member; no canonical image matches this source in TEXTURE_LIBRARY.";
        if (format == "NCLR") return "Textures: " + display + " is an NCLR palette member; it has no standalone canonical image in TEXTURE_LIBRARY.";
        if (format == "BTX0") return "Textures: " + display + " is a BTX0 texture member with no admitted canonical image (duplicate content or withheld source).";
        return "Textures: no canonical image matches " + display + " and no review entry names this source.";
    }

    public static DqixAssociationOutcome ResolveTextureAssociation(DqixViewerLibrary library, DqixInventoryRow row, string display = null)
    {
        string label = String.IsNullOrEmpty(display) ? RowDisplay(row) : display;
        DqixViewerAsset match = FindTextureAsset(library, row);
        if (match != null) return new DqixAssociationOutcome { Matched = true, Target = match.Id };
        return new DqixAssociationOutcome { Matched = false, Reason = NameTextureRefusal(library, row, label) };
    }

    string OpenTextureRow(DqixInventoryRow row, string display)
    {
        if (row != null && String.Equals((row.DetectedFormat ?? "").Trim(), "BCFG", StringComparison.OrdinalIgnoreCase))
            return OpenBcfgRow(row, display);
        if (row != null && DqixTextureMember.IsTextureMember(row.OriginalFilename))
            return OpenTextureMemberRow(row, display);
        DqixAssociationOutcome outcome = ResolveTextureAssociation(library, row, display);
        if (!outcome.Matched)
        {
            string fallback = OpenGenericInspectorRow(row, display);
            string message = outcome.Reason + " Fallback: " + fallback;
            status.Text = message;
            return message;
        }
        DqixViewerAsset match = library.ById[outcome.Target];
        NavigateTo("Textures");
        Inspect(match);
        status.Text = "Textures: " + match.Name + " (" + match.Id + ")";
        return "Textures: " + match.Name;
    }

    public static DqixAssociationOutcome ResolveSpriteAssociation(DqixViewerLibrary library, DqixInventoryRow row, string display = null)
    {
        string label = String.IsNullOrEmpty(display) ? RowDisplay(row) : display;
        if (library != null && row != null)
        {
            foreach (string candidate in InventorySourceCandidates(row))
            {
                DqixViewerSource match = library.FindSpriteBySource(candidate);
                if (match != null) return new DqixAssociationOutcome { Matched = true, Target = match.Source, Detail = match.SHA256 };
            }
            string sha = (row.SHA256 ?? "").Trim();
            if (sha.Length > 0)
            {
                List<DqixViewerSource> bySha = library.FindSpritesBySha(sha);
                if (bySha.Count == 1) return new DqixAssociationOutcome { Matched = true, Target = bySha[0].Source, Detail = bySha[0].SHA256 };
                if (bySha.Count > 1)
                    return new DqixAssociationOutcome { Matched = false, Reason = "Sprites: " + label + " matches " + bySha.Count + " assembled sprite sources by SHA-256, so no single association is bound." };
            }
            string review = library.ReviewReasonForRow(row);
            if (!String.IsNullOrEmpty(review))
                return new DqixAssociationOutcome { Matched = false, Reason = "Sprites: " + label + " is not in the assembled sprite library: " + review };
        }
        return new DqixAssociationOutcome { Matched = false, Reason = "Sprites: no assembled sprite source matches " + label + "." };
    }

    string OpenSpriteRow(DqixInventoryRow row, string display)
    {
        DqixAssociationOutcome outcome = ResolveSpriteAssociation(library, row, display);
        if (!outcome.Matched)
        {
            string fallback = OpenGenericInspectorRow(row, display);
            string message = outcome.Reason + " Fallback: " + fallback;
            status.Text = message;
            return message;
        }
        DqixViewerSource match = library.FindSpriteExact(outcome.Target, outcome.Detail);
        if (match == null) match = library.FindSpriteBySource(outcome.Target);
        if (match == null) return "Sprites: no assembled sprite source matches " + display + ".";
        NavigateTo("Sprites");
        InspectSprite(match);
        status.Text = "Sprites: " + match.Source;
        return "Sprites: " + match.Source;
    }

    public static IEnumerable<string> MapCandidateIds(DqixInventoryRow row)
    {
        if (row == null) yield break;
        List<string> seeds = new List<string>();
        string path = InventorySourcePath(row);
        int bang = path.IndexOf('!');
        if (bang > 0)
        {
            string container = path.Substring(0, bang);
            string leaf = Path.GetFileName(container);
            if (!String.IsNullOrEmpty(leaf)) seeds.Add(Path.GetFileNameWithoutExtension(leaf));
        }
        string stem = Path.GetFileNameWithoutExtension(row.OriginalFilename ?? "");
        if (!String.IsNullOrEmpty(stem))
        {
            seeds.Add(stem);
            if (stem.Length > 6) seeds.Add(stem.Substring(0, 6));
            if (stem.Length > 3) seeds.Add(stem.Substring(0, 3));
        }
        HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string seed in seeds)
        {
            if (String.IsNullOrEmpty(seed)) continue;
            if (seen.Add(seed)) yield return seed;
            // O00/O01 share O00.ambl but have AMDJ scene variants O00a/O00b and O01a/O01b.
            if (seed.Length == 3)
            {
                string a = seed + "a", b = seed + "b";
                if (seen.Add(a)) yield return a;
                if (seen.Add(b)) yield return b;
            }
        }
    }

    public static DqixAssociationOutcome ResolveMapAssociation(IEnumerable<string> mapIds, DqixInventoryRow row, string display = null)
    {
        string label = String.IsNullOrEmpty(display) ? RowDisplay(row) : display;
        HashSet<string> available = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (mapIds != null) foreach (string id in mapIds) if (!String.IsNullOrEmpty(id)) available.Add(id);
        foreach (string candidate in MapCandidateIds(row))
            if (available.Contains(candidate)) return new DqixAssociationOutcome { Matched = true, Target = candidate };
        return new DqixAssociationOutcome { Matched = false, Reason = "Maps: no 3D map matches " + label + "." };
    }

    string OpenMapRow(DqixInventoryRow row, string display)
    {
        string category = (row.ResourceCategory ?? "").Trim().ToLowerInvariant();
        string format = (row.DetectedFormat ?? "").Trim().ToUpperInvariant();
        // Category first: only an empty or unknown category may fall back to the format name.
        bool map2d = category == "minimap";
        if (String.IsNullOrEmpty(category) || category == "unknown") map2d = format == "OBG";
        if (map2d)
        {
            if (MapBrowser == null) return "Maps: no 2D map index is attached.";
            foreach (string candidate in InventorySourceCandidates(row))
            {
                try
                {
                    MapBrowser.SelectSource(candidate);
                    NavigateTo("Maps");
                    status.Text = "Maps: " + candidate;
                    return "Maps: " + candidate;
                }
                catch (ArgumentException) { }
            }
            return "Maps: no 2D map source matches " + display + ".";
        }
        if (MapView == null) return "Maps: no 3D map view is attached.";
        if (category == "collision")
        {
            string collisionPath = InventorySourcePath(row);
            int bangAt = collisionPath.IndexOf('!');
            string container = bangAt > 0 ? collisionPath.Substring(0, bangAt) : null;
            string areaId = String.IsNullOrEmpty(container) ? null : Path.GetFileNameWithoutExtension(container);
            if (String.IsNullOrEmpty(areaId))
                return "Maps: collision row names no area archive: " + display + ".";
            if (!MapView.HasAnyMap(areaId))
                return "Maps: no 3D map area matches collision " + display + " (area " + areaId + ").";
            if (library.ModelOptions == null || String.IsNullOrEmpty(library.ModelOptions.Workspace))
                return "Maps: no prepared workspace is attached.";
            if (AllFilesBrowser == null) return "Maps: the All Files page is not ready.";
            string directory = StageExternalMember(library);
            try
            {
                string file = AllFilesBrowser.MaterializeRow(row, directory);
                byte[] bytes = File.ReadAllBytes(file);
                string source = row.OriginalPath ?? display;
                if (MapView.SelectCollisionMember(areaId, display, bytes, source))
                {
                    NavigateTo("Maps");
                    status.Text = "Maps: 3D " + areaId + " collision " + display + " selected.";
                    return "Maps: 3D " + areaId + " collision " + display + " selected.";
                }
                return "Maps: no 3D map area matches collision " + display + ".";
            }
            catch (Exception error)
            {
                string message = "Maps: collision " + display + " refused: " + error.Message;
                status.Text = message;
                return message;
            }
            finally { ReleaseStage(directory); }
        }
        // A 2D minimap can restrict the 3D map picker to its linked areas. An explicit All Files
        // 3D map open widens the picker back to every prepared area before it looks for a match.
        MapView.ShowAllMaps();
        foreach (string candidate in MapCandidateIds(row))
        {
            if (!MapView.HasAnyMap(candidate)) continue;
            if (MapView.SelectMap(candidate))
            {
                string chosen = String.IsNullOrEmpty(MapView.SelectedMapId) ? candidate : MapView.SelectedMapId;
                NavigateTo("Maps");
                status.Text = "Maps: 3D " + chosen;
                return "Maps: 3D " + chosen;
            }
        }
        return "Maps: no 3D map matches " + display + ".";
    }

    string OpenMovieRow(DqixInventoryRow row, string display)
    {
        if (MoviesBrowser == null) return "Movies: the Movies page is not ready.";
        NavigateTo("Movies");
        MoviesBrowser.EnsureLoaded();
        string moviePath = String.IsNullOrEmpty(row.OriginalPath) ? row.OriginalFilename : row.OriginalPath;
        if (MoviesBrowser.SelectMoviePath(moviePath))
        {
            status.Text = "Movies: " + display;
            return "Movies: " + display;
        }
        if (MoviesBrowser.HasPendingSelection)
        {
            status.Text = "Movies: loading catalog for " + display + "...";
            return "Movies: loading catalog for " + display;
        }
        return "Movies: no catalog row matches " + display + ".";
    }

    string OpenAnimationRow(DqixInventoryRow row, string display)
    {
        if (AnimationsBrowser == null) return "Animations: the Animations page is not ready.";
        NavigateTo("Animations");
        AnimationsBrowser.EnsureLoaded();
        string message = AnimationsBrowser.SelectClip(row, display);
        status.Text = message;
        return message;
    }

    string OpenPackageRow(DqixInventoryRow row, string display)
    {
        if (PackageView == null) return "Packages: the package panel is not attached.";
        string workspace = library.ModelOptions == null ? null : library.ModelOptions.Workspace;
        if (String.IsNullOrEmpty(workspace)) return "Packages: no prepared workspace is attached.";
        string format = (row.DetectedFormat ?? "").Trim().ToUpperInvariant();
        bool containerRow = format == "NARC" || format == "PAC" || format == "COUNTOFFSET" || format == "GPC1";
        OpenFamily("Packages");
        if (!containerRow)
        {
            string loosePackage = WorkspaceLoosePath(workspace, row);
            try
            {
                if (!String.IsNullOrEmpty(loosePackage)) { try { PackageView.SelectPackagePath(loosePackage); } catch (ArgumentOutOfRangeException) { PackageView.SelectPackage(row.OriginalFilename); } }
                else PackageView.SelectPackage(row.OriginalFilename);
            }
            catch (ArgumentOutOfRangeException) { return "Packages: no package named " + display + " is listed."; }
            PackageView.AssignSourceId(row.ResourceId);
            status.Text = "Packages: " + display;
            return "Packages: " + display;
        }
        try
        {
            string message;
            string loose = WorkspaceLoosePath(workspace, row);
            if (!String.IsNullOrEmpty(loose))
                message = PackageView.OpenContainerFile(display, loose, row.ResourceId);
            else
            {
                if (AllFilesBrowser == null) return "Packages: the All Files page is not ready.";
                string directory = StageExternalMember(library);
                try
                {
                    string file = AllFilesBrowser.MaterializeRow(row, directory);
                    message = PackageView.OpenContainerBytes(display, File.ReadAllBytes(file), row.ResourceId);
                }
                finally { ReleaseStage(directory); }
            }
            status.Text = "Packages: " + display + " - " + message;
            return "Packages: " + display + " - " + message;
        }
        catch (Exception error)
        {
            string message = "Packages: " + display + " could not be read: " + error.Message;
            status.Text = message;
            return message;
        }
    }

    // A member chosen inside the Packages panel opens like its own All Files row when that row is
    // known, so nested PAC/NARC members reach the same viewer as the inventory route. A nested
    // container reopens in the same panel; a container opened from the folder list falls back to
    // the content family the existing member dispatch already supports.
    string OpenPackageMember(int index, string name, byte[] data)
    {
        if (PackageView != null && !String.IsNullOrEmpty(PackageView.CurrentSourceId) && AllFilesBrowser != null)
        {
            Dqix.Working.DqixUniversalInventory inventory = AllFilesBrowser.Inventory;
            if (inventory != null)
            {
                DqixInventoryRow child = inventory.Find(PackageView.CurrentSourceId + "!" + index.ToString(CultureInfo.InvariantCulture));
                if (child != null)
                {
                    try { return OpenMember(child); }
                    catch (Exception error) { return "Packages: " + name + " could not be opened: " + error.Message; }
                }
            }
        }
        if (PackageView != null && PackageView.SelectedContainer != null && PackageView.SelectedContainer.Kind == "count+offset")
            return "Packages: " + name + " - " + DqixAllFilesRoute.TdataSectionReason;
        byte[] bytes = data ?? new byte[0];
        if (PackageView != null && DqixTextureMember.IsImageMember(name))
        {
            EnsureReportPanels();
            DqixTextureMemberPreview preview = DqixTextureMember.Read(bytes, name, PackageView.TextureMemberSources());
            TextureMemberPanel.ShowPreview(preview);
            TabControl tabs = (TabControl)Controls.Find("InspectorTabs", true)[0];
            if (tabs != null && tabs.TabPages["TextureMemberTab"] != null) tabs.SelectedTab = tabs.TabPages["TextureMemberTab"];
            UpdateShellPanelControls();
            string message = "Texture members: " + preview.Describe();
            status.Text = message;
            return message;
        }
        if (PackageView != null && String.Equals(DqixTextureMember.ExtensionOf(name), ".bcfg", StringComparison.OrdinalIgnoreCase))
        {
            EnsureReportPanels();
            DqixBcfgPreview preview = BcfgPreviewPanel.ShowBytes(bytes, name);
            TabControl tabs = (TabControl)Controls.Find("InspectorTabs", true)[0];
            if (tabs != null && tabs.TabPages["BcfgTab"] != null) tabs.SelectedTab = tabs.TabPages["BcfgTab"];
            UpdateShellPanelControls();
            string message = "BCFG packages: " + preview.Describe();
            status.Text = message;
            return message;
        }
        string kind = DqixContainerReader.SniffKindWithPath(name ?? String.Empty, bytes, bytes.Length);
        if (kind == "GPC2") return "Packages: " + name + " is a nested GPC2 package; open its inventory row instead.";
        if (kind == "NARC" || kind == "PAC" || kind == "CountOffset" || kind == "prefixed-GPC1" || kind == "GPC1")
        {
            if (PackageView == null) return "Packages: the package panel is not attached.";
            try
            {
                string summary = PackageView.OpenContainerBytes(name, bytes, null);
                return "Packages: " + name + " - " + summary;
            }
            catch (Exception error) { return "Packages: " + name + " could not be opened: " + error.Message; }
        }
        if (library.ModelOptions == null || String.IsNullOrEmpty(library.ModelOptions.Workspace)) return "No prepared workspace is attached.";
        string directory = StageExternalMember(library);
        try
        {
            string file = Path.Combine(directory, SafeMemberFileName(name));
            File.WriteAllBytes(file, bytes);
            string family = DqixResourceCatalog.FamilyOf(name ?? String.Empty, bytes, bytes.Length);
            return DispatchMemberFile(file, name, family, directory);
        }
        catch (Exception error)
        {
            ReleaseStage(directory);
            return "Packages: " + name + " could not be opened: " + error.Message;
        }
    }

    static string SafeMemberFileName(string name)
    {
        string leaf = Path.GetFileName((name ?? String.Empty).Replace('/', '\\'));
        if (String.IsNullOrEmpty(leaf)) leaf = "member.bin";
        char[] invalid = Path.GetInvalidFileNameChars();
        StringBuilder clean = new StringBuilder(leaf.Length);
        foreach (char c in leaf)
        {
            bool bad = c < 32;
            for (int i = 0; !bad && i < invalid.Length; i++) if (invalid[i] == c) bad = true;
            clean.Append(bad ? '_' : c);
        }
        string result = clean.ToString().Trim();
        if (result.Length == 0 || result == "." || result == "..") result = "member.bin";
        return result;
    }

    private void EnsureScripts()
    {
        if (ScriptPreviewPanel != null && EventScriptPanel != null && BattleActionPanel != null) return;
        TabControl tabs = (TabControl)Controls.Find("InspectorTabs", true)[0];
        if (ScriptPreviewPanel == null)
        {
            ScriptPreviewPanel = new DqixScriptPreviewPanel { Dock = DockStyle.Fill, Name = "ScriptPanel" };
            TabPage scriptTab = new TabPage("Scripts") { Name = "ScriptTab" };
            scriptTab.Controls.Add(ScriptPreviewPanel);
            tabs.TabPages.Add(scriptTab);
            theme.Apply(scriptTab);
        }
        if (EventScriptPanel == null)
        {
            EventScriptPanel = new DqixEventScriptPreviewPanel { Dock = DockStyle.Fill, Name = "EventScriptPanel" };
            TabPage eventTab = new TabPage("Event scripts") { Name = "EventScriptTab" };
            eventTab.Controls.Add(EventScriptPanel);
            tabs.TabPages.Add(eventTab);
            theme.Apply(eventTab);
        }
        if (BattleActionPanel == null)
        {
            BattleActionPanel = new DqixBattleActionPreviewPanel { Dock = DockStyle.Fill, Name = "BattleActionPanel" };
            TabPage battleTab = new TabPage("Battle actions") { Name = "BattleActionTab" };
            battleTab.Controls.Add(BattleActionPanel);
            tabs.TabPages.Add(battleTab);
            theme.Apply(battleTab);
        }
    }

    private void EnsureReportPanels()
    {
        if (NatPreviewPanel != null && BeffPreviewPanel != null && SoundDefinesPreviewPanel != null
            && ScriptDatPreviewPanel != null && ScreenLayerPreviewPanel != null && LooseBinPreviewPanel != null
            && BcfgPreviewPanel != null && TextureMemberPanel != null && GenericInspectorPanel != null) return;
        TabControl tabs = (TabControl)Controls.Find("InspectorTabs", true)[0];
        if (NatPreviewPanel == null)
        {
            NatPreviewPanel = new DqixNatPreviewPanel { Dock = DockStyle.Fill, Name = "NatPreviewPanel" };
            TabPage tab = new TabPage("Data tables") { Name = "DataTableTab" };
            tab.Controls.Add(NatPreviewPanel);
            tabs.TabPages.Add(tab);
            theme.Apply(tab);
        }
        if (BeffPreviewPanel == null)
        {
            BeffPreviewPanel = new DqixBeffPreviewPanel { Dock = DockStyle.Fill, Name = "BeffPreviewPanel" };
            TabPage tab = new TabPage("Effect tables") { Name = "EffectTableTab" };
            tab.Controls.Add(BeffPreviewPanel);
            tabs.TabPages.Add(tab);
            theme.Apply(tab);
        }
        if (SoundDefinesPreviewPanel == null)
        {
            SoundDefinesPreviewPanel = new DqixSoundDefinesPreviewPanel { Dock = DockStyle.Fill, Name = "SoundDefinesPreviewPanel" };
            TabPage tab = new TabPage("Sound defines") { Name = "SoundDefinesTab" };
            tab.Controls.Add(SoundDefinesPreviewPanel);
            tabs.TabPages.Add(tab);
            theme.Apply(tab);
        }
        if (ScriptDatPreviewPanel == null)
        {
            ScriptDatPreviewPanel = new DqixScriptDatPreviewPanel { Dock = DockStyle.Fill, Name = "ScriptDatPreviewPanel" };
            TabPage tab = new TabPage("Script DAT") { Name = "ScriptDatTab" };
            tab.Controls.Add(ScriptDatPreviewPanel);
            tabs.TabPages.Add(tab);
            theme.Apply(tab);
        }
        if (ScreenLayerPreviewPanel == null)
        {
            ScreenLayerPreviewPanel = new DqixScreenLayerPreviewPanel { Dock = DockStyle.Fill, Name = "ScreenLayerPreviewPanel" };
            TabPage tab = new TabPage("Screen layers") { Name = "ScreenLayerTab" };
            tab.Controls.Add(ScreenLayerPreviewPanel);
            tabs.TabPages.Add(tab);
            theme.Apply(tab);
        }
        if (LooseBinPreviewPanel == null)
        {
            LooseBinPreviewPanel = new DqixLooseBinPreviewPanel { Dock = DockStyle.Fill, Name = "LooseBinPreviewPanel" };
            TabPage tab = new TabPage("Loose BIN") { Name = "LooseBinTab" };
            tab.Controls.Add(LooseBinPreviewPanel);
            tabs.TabPages.Add(tab);
            theme.Apply(tab);
        }
        if (BcfgPreviewPanel == null)
        {
            BcfgPreviewPanel = new DqixBcfgPreviewPanel { Dock = DockStyle.Fill, Name = "BcfgPreviewPanel" };
            TabPage tab = new TabPage("BCFG packages") { Name = "BcfgTab" };
            tab.Controls.Add(BcfgPreviewPanel);
            tabs.TabPages.Add(tab);
            theme.Apply(tab);
        }
        if (TextureMemberPanel == null)
        {
            TextureMemberPanel = new DqixTextureMemberPreviewPanel { Dock = DockStyle.Fill, Name = "TextureMemberPanel" };
            TabPage tab = new TabPage("Texture members") { Name = "TextureMemberTab" };
            tab.Controls.Add(TextureMemberPanel);
            tabs.TabPages.Add(tab);
            theme.Apply(tab);
        }
        if (GenericInspectorPanel == null)
        {
            GenericInspectorPanel = new DqixGenericInspectorPanel { Dock = DockStyle.Fill, Name = "GenericInspectorPanel" };
            TabPage tab = new TabPage("Generic inspector") { Name = "GenericInspectorTab" };
            tab.Controls.Add(GenericInspectorPanel);
            tabs.TabPages.Add(tab);
            theme.Apply(tab);
        }
    }

    string OpenBcfgRow(DqixInventoryRow row, string display)
    {
        return OpenTablePanelRow(row, display, "BCFG package", "BcfgTab",
            delegate(string archive, string member)
            { DqixBcfgPreview preview = BcfgPreviewPanel.ShowMember(archive, member); return "BCFG packages: " + preview.Describe(); },
            delegate(byte[] bytes, string name)
            { DqixBcfgPreview preview = BcfgPreviewPanel.ShowBytes(bytes, name); return "BCFG packages: " + preview.Describe(); });
    }

    string OpenTextureMemberRow(DqixInventoryRow row, string display)
    {
        return OpenTablePanelRow(row, display, "Texture member", "TextureMemberTab",
            delegate(string archive, string member)
            { DqixTextureMemberPreview preview = TextureMemberPanel.ShowMember(archive, member); return "Texture members: " + preview.Describe(); },
            delegate(byte[] bytes, string name)
            { DqixTextureMemberPreview preview = TextureMemberPanel.ShowBytes(bytes, name); return "Texture members: " + preview.Describe(); });
    }

    string OpenGenericInspectorRow(DqixInventoryRow row, string display)
    {
        EnsureReportPanels();
        if (GenericInspectorPanel == null) return "Generic inspector: panel is not available.";
        try
        {
            string rom = AllFilesBrowser == null ? "" : AllFilesBrowser.RomPath;
            if (String.IsNullOrEmpty(rom))
            {
                rom = Environment.GetEnvironmentVariable("DQIX_ROM");
                if (String.IsNullOrEmpty(rom)) rom = Environment.GetEnvironmentVariable("DQIX_ROM_PATH");
            }
            string workspace = library.ModelOptions == null ? "" : (library.ModelOptions.Workspace ?? "");
            DqixAllFilesRouteResult route = DqixAllFilesRoute.Route(row);
            string reason = route == null ? "" : (route.Reason ?? "");
            string message = GenericInspectorPanel.ShowRow(row, rom, workspace, reason);
            TabControl tabs = (TabControl)Controls.Find("InspectorTabs", true)[0];
            if (tabs != null && tabs.TabPages["GenericInspectorTab"] != null) tabs.SelectedTab = tabs.TabPages["GenericInspectorTab"];
            UpdateShellPanelControls();
            status.Text = message;
            return message;
        }
        catch (Exception error)
        {
            string message = "Generic inspector: " + display + " refused: " + error.Message;
            status.Text = message;
            return message;
        }
    }

    // Splits an inventory archive member path into the top-level archive and the member path
    // inside it, so nested members keep their `!`/`/` form for the panel member lookup.
    static bool TryRowArchiveMember(DqixInventoryRow row, out string archiveRelative, out string memberPath)
    {
        archiveRelative = ""; memberPath = "";
        string path = (row == null ? "" : row.OriginalPath ?? "").Replace('\\', '/');
        int bang = path.IndexOf('!');
        if (bang > 0)
        {
            archiveRelative = path.Substring(0, bang);
            memberPath = path.Substring(bang + 1);
            return true;
        }
        return false;
    }

    string OpenTablePanelRow(DqixInventoryRow row, string display, string label, string tabName,
        Func<string, string, string> showMember, Func<byte[], string, string> showBytes)
    {
        string workspace = library.ModelOptions == null ? null : library.ModelOptions.Workspace;
        if (String.IsNullOrEmpty(workspace)) return label + ": no prepared workspace is attached.";
        EnsureReportPanels();
        string directory = null;
        try
        {
            string archiveRelative, memberPath;
            string message;
            if (TryRowArchiveMember(row, out archiveRelative, out memberPath))
            {
                string archivePath = WorkspaceArchivePath(workspace, archiveRelative);
                if (!String.IsNullOrEmpty(archivePath)) message = showMember(archivePath, memberPath);
                else message = showStagedRow(row, display, label, showBytes, ref directory);
            }
            else
            {
                string loosePath = WorkspaceLoosePath(workspace, row);
                if (!String.IsNullOrEmpty(loosePath)) message = showBytes(File.ReadAllBytes(loosePath), display);
                else message = showStagedRow(row, display, label, showBytes, ref directory);
            }
            TabControl tabs = (TabControl)Controls.Find("InspectorTabs", true)[0];
            if (tabs != null && tabs.TabPages[tabName] != null) tabs.SelectedTab = tabs.TabPages[tabName];
            UpdateShellPanelControls();
            status.Text = message;
            return message;
        }
        catch (Exception error)
        {
            string message = label + ": " + display + " refused: " + error.Message;
            status.Text = message;
            return message;
        }
        finally { if (directory != null) ReleaseStage(directory); }
    }

    string showStagedRow(DqixInventoryRow row, string display, string label, Func<byte[], string, string> showBytes, ref string directory)
    {
        if (AllFilesBrowser == null) return label + ": the All Files page is not ready.";
        directory = StageExternalMember(library);
        string file = AllFilesBrowser.MaterializeRow(row, directory);
        return showBytes(File.ReadAllBytes(file), display);
    }

    string OpenDataTableRow(DqixInventoryRow row, string display)
    {
        return OpenTablePanelRow(row, display, "Data tables", "DataTableTab",
            delegate(string archive, string member)
            { DqixNatPreview preview = NatPreviewPanel.ShowMember(archive, member); return "Data tables: " + preview.Describe(); },
            delegate(byte[] bytes, string name)
            { DqixNatPreview preview = NatPreviewPanel.ShowNat(bytes, name); return "Data tables: " + preview.Describe(); });
    }

    string OpenEffectTableRow(DqixInventoryRow row, string display)
    {
        return OpenTablePanelRow(row, display, "Effect tables", "EffectTableTab",
            delegate(string archive, string member)
            { DqixBeffPreview preview = BeffPreviewPanel.ShowMember(archive, member); return "Effect tables: " + preview.Describe(); },
            delegate(byte[] bytes, string name)
            { DqixBeffPreview preview = BeffPreviewPanel.ShowBeff(bytes, name); return "Effect tables: " + preview.Describe(); });
    }

    string OpenSoundDefinesRow(DqixInventoryRow row, string display)
    {
        return OpenTablePanelRow(row, display, "Sound defines", "SoundDefinesTab",
            delegate(string archive, string member)
            { DqixSoundDefinesPreview preview = SoundDefinesPreviewPanel.ShowMember(archive, member); return "Sound defines: " + preview.Describe(); },
            delegate(byte[] bytes, string name)
            { DqixSoundDefinesPreview preview = SoundDefinesPreviewPanel.ShowSoundDefines(bytes, name); return "Sound defines: " + preview.Describe(); });
    }

    string OpenScriptDatRow(DqixInventoryRow row, string display)
    {
        return OpenTablePanelRow(row, display, "Script DAT", "ScriptDatTab",
            delegate(string archive, string member)
            { DqixScriptDatPreview preview = ScriptDatPreviewPanel.ShowMember(archive, member); return "Script DAT: " + preview.Describe(); },
            delegate(byte[] bytes, string name)
            { DqixScriptDatPreview preview = ScriptDatPreviewPanel.ShowDat(bytes, name); return "Script DAT: " + preview.Describe(); });
    }

    string OpenScreenLayerRow(DqixInventoryRow row, string display)
    {
        return OpenTablePanelRow(row, display, "Screen layers", "ScreenLayerTab",
            delegate(string archive, string member)
            { DqixScreenLayerPreview preview = ScreenLayerPreviewPanel.ShowMember(archive, member); return "Screen layers: " + preview.Describe(); },
            delegate(byte[] bytes, string name)
            { DqixScreenLayerPreview preview = ScreenLayerPreviewPanel.ShowLayers(bytes, name); return "Screen layers: " + preview.Describe(); });
    }

    string OpenLooseBinRow(DqixInventoryRow row, string display)
    {
        return OpenTablePanelRow(row, display, "Loose BIN", "LooseBinTab",
            delegate(string archive, string member)
            { DqixLooseBinPreview preview = LooseBinPreviewPanel.ShowMember(archive, member); return preview.Describe(); },
            delegate(byte[] bytes, string name)
            { DqixLooseBinPreview preview = LooseBinPreviewPanel.ShowBin(bytes, name); return preview.Describe(); });
    }

    static string RowContainerPath(DqixInventoryRow row)
    {
        string container = (row == null ? "" : row.SourceContainer ?? "").Trim();
        if (container.Length == 0)
        {
            string path = (row == null ? "" : row.OriginalPath ?? "");
            int bang = path.IndexOf('!');
            if (bang > 0) container = path.Substring(0, bang);
        }
        return container;
    }

    static string RowMemberName(DqixInventoryRow row)
    {
        string path = (row == null ? "" : row.OriginalPath ?? "");
        int bang = path.LastIndexOf('!');
        if (bang >= 0 && bang + 1 < path.Length) return path.Substring(bang + 1);
        return row == null ? "" : (row.OriginalFilename ?? "");
    }

    static string WorkspaceArchivePath(string workspace, string container)
    {
        if (String.IsNullOrEmpty(workspace) || String.IsNullOrEmpty(container)) return null;
        string relative = container.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        foreach (string root in new string[] { Path.Combine(workspace, "UNPACKED"), workspace })
        {
            string candidate = Path.Combine(root, relative);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    static string WorkspaceLoosePath(string workspace, DqixInventoryRow row)
    {
        string path = (row == null ? "" : row.OriginalPath ?? "");
        if (String.IsNullOrEmpty(workspace) || String.IsNullOrEmpty(path) || path.IndexOf('!') >= 0) return null;
        string relative = path.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
        foreach (string root in new string[] { Path.Combine(workspace, "UNPACKED"), workspace })
        {
            string candidate = Path.Combine(root, relative);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    string OpenScriptRow(DqixInventoryRow row, string display)
    {
        string workspace = library.ModelOptions == null ? null : library.ModelOptions.Workspace;
        if (String.IsNullOrEmpty(workspace)) return "Scripts: no prepared workspace is attached.";
        if (AllFilesBrowser == null) return "Scripts: the All Files page is not ready.";
        EnsureScripts();
        string container = RowContainerPath(row);
        string memberName = RowMemberName(row);
        string archivePath = WorkspaceArchivePath(workspace, container);
        string directory = null;
        try
        {
            DqixScriptPreview preview;
            if (!String.IsNullOrEmpty(archivePath))
                preview = ScriptPreviewPanel.ShowMember(archivePath, memberName);
            else
            {
                string loosePath = WorkspaceLoosePath(workspace, row);
                if (!String.IsNullOrEmpty(loosePath))
                    preview = ScriptPreviewPanel.ShowScript(File.ReadAllBytes(loosePath), display);
                else
                {
                    directory = StageExternalMember(library);
                    string file = AllFilesBrowser.MaterializeRow(row, directory);
                    preview = ScriptPreviewPanel.ShowScript(File.ReadAllBytes(file), display);
                }
            }
            TabControl tabs = (TabControl)Controls.Find("InspectorTabs", true)[0];
            if (tabs != null && tabs.TabPages["ScriptTab"] != null) tabs.SelectedTab = tabs.TabPages["ScriptTab"];
            string message = preview.Status == "parsed"
                ? "Scripts: " + display + " - " + preview.Instructions.Count + " instruction(s)."
                : "Scripts: " + display + " refused: " + preview.Reason;
            status.Text = message;
            return message;
        }
        catch (Exception error)
        {
            string message = "Scripts: " + display + " refused: " + error.Message;
            status.Text = message;
            return message;
        }
        finally { if (directory != null) ReleaseStage(directory); }
    }

    string OpenEventScriptRow(DqixInventoryRow row, string display)
    {
        string workspace = library.ModelOptions == null ? null : library.ModelOptions.Workspace;
        if (String.IsNullOrEmpty(workspace)) return "Event scripts: no prepared workspace is attached.";
        if (AllFilesBrowser == null) return "Event scripts: the All Files page is not ready.";
        EnsureScripts();
        string container = RowContainerPath(row);
        string memberName = RowMemberName(row);
        string archivePath = WorkspaceArchivePath(workspace, container);
        string directory = null;
        try
        {
            byte[] native = null;
            if (!String.IsNullOrEmpty(archivePath))
            {
                try
                {
                    DqixArchiveView view = DqixArchiveView.Read(File.ReadAllBytes(archivePath), archivePath);
                    foreach (DqixArchiveMember member in view.MemberList)
                        if (String.Equals(member.Name, memberName, StringComparison.OrdinalIgnoreCase)) { native = member.Data; break; }
                }
                catch (Exception) { native = null; }
            }
            if (native == null)
            {
                string loosePath = WorkspaceLoosePath(workspace, row);
                byte[] bytes = loosePath == null ? null : File.ReadAllBytes(loosePath);
                if (bytes == null)
                {
                    directory = StageExternalMember(library);
                    string file = AllFilesBrowser.MaterializeRow(row, directory);
                    bytes = File.ReadAllBytes(file);
                }
                native = bytes;
                if (bytes.Length >= 4 && (bytes[0] == 0x10 || bytes[0] == 0x11))
                {
                    try { native = DqixLzDecompressor.Decompress(bytes); }
                    catch (Exception) { native = bytes; }
                }
            }
            DqixEventScriptPreview preview = EventScriptPanel.ShowScript(native, display);
            LastEventScriptPreview = preview;
            TabControl tabs = (TabControl)Controls.Find("InspectorTabs", true)[0];
            if (tabs != null && tabs.TabPages["EventScriptTab"] != null) tabs.SelectedTab = tabs.TabPages["EventScriptTab"];
            UpdateShellPanelControls();
            string message = "Event scripts: " + preview.Describe();
            status.Text = message;
            return message;
        }
        catch (Exception error)
        {
            string message = "Event scripts: " + display + " refused: " + error.Message;
            status.Text = message;
            return message;
        }
        finally { if (directory != null) ReleaseStage(directory); }
    }

    string OpenBattleActionRow(DqixInventoryRow row, string display)
    {
        string workspace = library.ModelOptions == null ? null : library.ModelOptions.Workspace;
        if (String.IsNullOrEmpty(workspace)) return "Battle actions: no prepared workspace is attached.";
        if (AllFilesBrowser == null) return "Battle actions: the All Files page is not ready.";
        EnsureScripts();
        string container = RowContainerPath(row);
        string memberName = RowMemberName(row);
        string archivePath = WorkspaceArchivePath(workspace, container);
        string directory = null;
        try
        {
            byte[] native = null;
            if (!String.IsNullOrEmpty(archivePath))
            {
                try
                {
                    DqixArchiveView view = DqixArchiveView.Read(File.ReadAllBytes(archivePath), archivePath);
                    foreach (DqixArchiveMember member in view.MemberList)
                        if (String.Equals(member.Name, memberName, StringComparison.OrdinalIgnoreCase)) { native = member.Data; break; }
                }
                catch (Exception) { native = null; }
            }
            if (native == null)
            {
                string loosePath = WorkspaceLoosePath(workspace, row);
                byte[] bytes = loosePath == null ? null : File.ReadAllBytes(loosePath);
                if (bytes == null)
                {
                    directory = StageExternalMember(library);
                    string file = AllFilesBrowser.MaterializeRow(row, directory);
                    bytes = File.ReadAllBytes(file);
                }
                native = bytes;
            }
            DqixBattleActionPreview preview = BattleActionPanel.ShowBact(native, display);
            LastBattleActionPreview = preview;
            TabControl tabs = (TabControl)Controls.Find("InspectorTabs", true)[0];
            if (tabs != null && tabs.TabPages["BattleActionTab"] != null) tabs.SelectedTab = tabs.TabPages["BattleActionTab"];
            UpdateShellPanelControls();
            string message = "Battle actions: " + preview.Describe();
            status.Text = message;
            return message;
        }
        catch (Exception error)
        {
            string message = "Battle actions: " + display + " refused: " + error.Message;
            status.Text = message;
            return message;
        }
        finally { if (directory != null) ReleaseStage(directory); }
    }

    string OpenGameFontRow(DqixInventoryRow row, string display)
    {
        string bank = DqixAllFilesRoute.GameFontBank(row);
        if (String.IsNullOrEmpty(bank)) return "Game fonts: " + display + " is not a fi/fd font bank.";
        OpenFamily("Game fonts");
        if (GameFontView == null || GameFontView.BankCount == 0)
        {
            string unavailable = "Game fonts: the Game fonts panel has no decoded fi/fd bank in this workspace.";
            status.Text = unavailable;
            return unavailable;
        }
        try
        {
            GameFontView.SetBank(bank);
            string message = "Game fonts: " + display + " shows bank " + bank + ".";
            status.Text = message;
            return message;
        }
        catch (Exception error)
        {
            string message = "Game fonts: " + display + " refused: " + error.Message;
            status.Text = message;
            return message;
        }
    }

    string OpenFontRow(DqixInventoryRow row, string display)
    {
        NavigateTo("Fonts");
        if (FontBrowser == null) return "Fonts: the Fonts panel is not ready.";
        if (library.ModelOptions == null || String.IsNullOrEmpty(library.ModelOptions.Workspace))
            return "Fonts: no prepared workspace is attached.";
        if (AllFilesBrowser == null) return "Fonts: the All Files page is not ready.";
        string directory = StageExternalMember(library);
        try
        {
            string file = AllFilesBrowser.MaterializeRow(row, directory);
            byte[] bytes = File.ReadAllBytes(file);
            string message = FontBrowser.OpenMes(bytes, display);
            status.Text = "Fonts: " + message;
            return "Fonts: " + message;
        }
        catch (Exception error)
        {
            string message = "Fonts: " + display + " refused: " + error.Message;
            status.Text = message;
            return message;
        }
        finally { ReleaseStage(directory); }
    }

    sealed class CellSourceRow
    {
        public string Source, Parent, Member, Path;
    }

    sealed class CellPairing
    {
        public string Ncer, Ncgr, Nclr, Nanr, Error;
    }

    static readonly object cellIndexGate = new object();
    static string cellIndexFilePath;
    static DateTime cellIndexWriteTime;
    static Dictionary<string, List<CellSourceRow>> cellIndexBySource;

    public static DqixAssociationOutcome ResolveCellAssociation(string workspace, DqixInventoryRow row, string display = null)
    {
        string label = String.IsNullOrEmpty(display) ? RowDisplay(row) : display;
        if (String.IsNullOrEmpty(workspace) || !Directory.Exists(workspace))
            return new DqixAssociationOutcome { Matched = false, Reason = "Cell: no prepared workspace is attached." };
        string error;
        string target = FindCellSourceFile(workspace, row, out error);
        if (String.IsNullOrEmpty(target))
            return new DqixAssociationOutcome { Matched = false, Reason = String.IsNullOrEmpty(error) ? "Cell: no workspace cell bank matches " + label + "." : "Cell: " + label + " refused: " + error };
        CellPairing pairing = ResolveCellPairing(target);
        if (!String.IsNullOrEmpty(pairing.Error))
            return new DqixAssociationOutcome { Matched = false, Reason = "Cell: " + label + " refused: " + pairing.Error };
        return new DqixAssociationOutcome
        {
            Matched = true, Target = pairing.Ncer,
            Detail = "NCGR=" + pairing.Ncgr + ";NCLR=" + pairing.Nclr + ";NANR=" + (pairing.Nanr ?? "")
        };
    }

    static string CellField(string[] fields, Dictionary<string, int> columns, string name)
    {
        int index;
        return columns.TryGetValue(name, out index) && index >= 0 && index < fields.Length ? fields[index] ?? "" : "";
    }

    static Dictionary<string, List<CellSourceRow>> CellIndex(string workspace)
    {
        string file = Path.Combine(Path.Combine(workspace, "TEXTURE_2D"), "files.csv");
        if (!File.Exists(file)) return null;
        DateTime stamp = File.GetLastWriteTimeUtc(file);
        lock (cellIndexGate)
        {
            if (cellIndexBySource != null && String.Equals(cellIndexFilePath, file, StringComparison.OrdinalIgnoreCase) && cellIndexWriteTime == stamp)
                return cellIndexBySource;
            Dictionary<string, List<CellSourceRow>> index = new Dictionary<string, List<CellSourceRow>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (StreamReader reader = new StreamReader(file, Encoding.UTF8, true))
                {
                    Dictionary<string, int> columns = null;
                    foreach (string[] fields in DqixViewerStartup.Csv(reader, CancellationToken.None))
                    {
                        if (columns == null)
                        {
                            columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                            for (int i = 0; i < fields.Length; i++)
                            {
                                string name = fields[i].Trim();
                                if (name.Length > 0 && !columns.ContainsKey(name)) columns.Add(name, i);
                            }
                            continue;
                        }
                        string member = CellField(fields, columns, "Member");
                        string extension = Path.GetExtension(member).ToLowerInvariant();
                        if (extension != ".ncer" && extension != ".nanr") continue;
                        CellSourceRow mapped = new CellSourceRow
                        {
                            Source = CellField(fields, columns, "Source").Replace('/', '\\'),
                            Parent = CellField(fields, columns, "Parent").Trim(),
                            Member = member.Trim(),
                            Path = CellField(fields, columns, "Path").Trim()
                        };
                        if (mapped.Source.Length == 0) continue;
                        List<CellSourceRow> list;
                        if (!index.TryGetValue(mapped.Source, out list)) { list = new List<CellSourceRow>(); index.Add(mapped.Source, list); }
                        list.Add(mapped);
                    }
                }
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (InvalidDataException) { return null; }
            cellIndexFilePath = file; cellIndexWriteTime = stamp; cellIndexBySource = index;
            return index;
        }
    }

    static List<string> CellFilesNamed(string directory, string name)
    {
        List<string> hits = new List<string>();
        if (String.IsNullOrEmpty(directory) || String.IsNullOrEmpty(name) || !Directory.Exists(directory)) return hits;
        foreach (string path in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            if (String.Equals(Path.GetFileName(path), name, StringComparison.OrdinalIgnoreCase)) hits.Add(path);
        hits.Sort(StringComparer.OrdinalIgnoreCase);
        return hits;
    }

    static string ResolveMappedCellPath(string workspace, CellSourceRow mapped, string fileName, out string error)
    {
        error = "";
        if (!String.IsNullOrEmpty(mapped.Parent))
        {
            string package = Path.Combine(Path.Combine(Path.Combine(workspace, "TEXTURE_2D"), "pac"), mapped.Parent);
            if (!Directory.Exists(package)) { error = "package folder TEXTURE_2D\\pac\\" + mapped.Parent + " is missing."; return null; }
            string member = mapped.Member.Length > 0 ? mapped.Member : fileName;
            List<string> hits = CellFilesNamed(package, member);
            if (hits.Count == 1) return hits[0];
            if (hits.Count > 1) { error = "package TEXTURE_2D\\pac\\" + mapped.Parent + " holds " + hits.Count + " files named " + member + "."; return null; }
            error = "package TEXTURE_2D\\pac\\" + mapped.Parent + " has no file named " + member + ".";
            return null;
        }
        if (!String.IsNullOrEmpty(mapped.Path))
        {
            string loose = Path.IsPathRooted(mapped.Path) ? mapped.Path : Path.Combine(workspace, mapped.Path);
            if (File.Exists(loose)) return loose;
        }
        if (!String.IsNullOrEmpty(mapped.Source))
        {
            string relative = mapped.Source.Replace('\\', Path.DirectorySeparatorChar);
            string unpacked = Path.Combine(Path.Combine(Path.Combine(workspace, "UNPACKED"), "data"), "data");
            string loose = Path.Combine(unpacked, relative);
            if (File.Exists(loose)) return loose;
        }
        if (!String.IsNullOrEmpty(fileName))
        {
            List<string> hits = CellFilesNamed(workspace, fileName);
            if (hits.Count == 1) return hits[0];
        }
        error = "loose cell file is missing: " + (String.IsNullOrEmpty(mapped.Path) ? mapped.Source : mapped.Path) + ".";
        return null;
    }

    static string FindCellSourceFile(string workspace, DqixInventoryRow row, out string error)
    {
        error = "";
        string extension = Path.GetExtension(row == null ? "" : row.OriginalFilename ?? "").ToLowerInvariant();
        string fileName = row == null ? "" : row.OriginalFilename ?? "";
        Dictionary<string, List<CellSourceRow>> index = CellIndex(workspace);
        if (index != null && row != null)
        {
            foreach (string candidate in InventorySourceCandidates(row))
            {
                List<CellSourceRow> list;
                if (!index.TryGetValue(candidate, out list) || list == null || list.Count == 0) continue;
                CellSourceRow chosen = null;
                foreach (CellSourceRow item in list)
                {
                    if (fileName.Length > 0 && item.Member.Length > 0 && !String.Equals(item.Member, fileName, StringComparison.OrdinalIgnoreCase)) continue;
                    if (chosen != null && !String.Equals(chosen.Parent, item.Parent, StringComparison.OrdinalIgnoreCase))
                    {
                        error = "TEXTURE_2D\\files.csv maps " + RowDisplay(row) + " to more than one package.";
                        return null;
                    }
                    chosen = item;
                }
                if (chosen == null) chosen = list.Count == 1 ? list[0] : null;
                if (chosen == null) continue;
                string path = ResolveMappedCellPath(workspace, chosen, fileName, out error);
                if (!String.IsNullOrEmpty(path)) return path;
                if (!String.IsNullOrEmpty(error)) return null;
            }
        }
        // Fallback for workspaces without TEXTURE_2D/files.csv: SHA-256 first, then exact leaf name.
        bool animation = extension == ".nanr";
        string pattern = animation ? "*.NANR" : "*.NCER";
        List<string> files = new List<string>(Directory.GetFiles(workspace, pattern, SearchOption.AllDirectories));
        files.Sort(StringComparer.OrdinalIgnoreCase);
        List<string> matches = new List<string>();
        string sha = row == null ? "" : (row.SHA256 ?? "").Trim();
        if (sha.Length > 0)
            foreach (string path in files)
            {
                try { if (String.Equals(FileSha256Hex(path), sha, StringComparison.OrdinalIgnoreCase)) matches.Add(path); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        if (matches.Count > 1 && fileName.Length > 0)
        {
            List<string> named = new List<string>();
            foreach (string path in matches)
                if (String.Equals(Path.GetFileName(path), fileName, StringComparison.OrdinalIgnoreCase)) named.Add(path);
            if (named.Count > 0) matches = named;
        }
        if (matches.Count == 0 && fileName.Length > 0)
            foreach (string path in files)
                if (String.Equals(Path.GetFileName(path), fileName, StringComparison.OrdinalIgnoreCase)) matches.Add(path);
        if (matches.Count == 1) return matches[0];
        if (matches.Count > 1) error = matches.Count + " workspace files match " + (sha.Length > 0 ? "SHA-256 " + sha : fileName) + ", so no single cell bank is bound.";
        else error = "no workspace cell bank matches " + RowDisplay(row) + ".";
        return null;
    }

    static List<string> CellFilesWithStem(List<string> files, string stem)
    {
        List<string> hits = new List<string>();
        foreach (string file in files)
            if (String.Equals(Path.GetFileNameWithoutExtension(file), stem, StringComparison.OrdinalIgnoreCase)) hits.Add(file);
        return hits;
    }

    static bool ShareLeadingTokens(string left, string right, int minimum)
    {
        string[] a = (left ?? "").Split('_'), b = (right ?? "").Split('_');
        int count = 0;
        while (count < a.Length && count < b.Length && String.Equals(a[count], b[count], StringComparison.OrdinalIgnoreCase)) count++;
        return count >= minimum;
    }

    static CellPairing ResolveCellPairing(string targetPath)
    {
        CellPairing result = new CellPairing();
        string extension = Path.GetExtension(targetPath).ToLowerInvariant();
        bool animation = extension == ".nanr";
        string parentDirectory = Path.GetDirectoryName(targetPath);
        string parentName = Path.GetFileName(parentDirectory);
        string package = !String.IsNullOrEmpty(parentName) && parentName.StartsWith("entry_", StringComparison.OrdinalIgnoreCase)
            ? Path.GetDirectoryName(parentDirectory) : parentDirectory;
        if (String.IsNullOrEmpty(package) || !Directory.Exists(package))
        {
            result.Error = "the cell package folder is missing: " + (package ?? "");
            return result;
        }
        List<string> ncgr = new List<string>(), nclr = new List<string>(), ncer = new List<string>(), nanr = new List<string>();
        foreach (string file in Directory.EnumerateFiles(package, "*", SearchOption.AllDirectories))
        {
            switch (Path.GetExtension(file).ToLowerInvariant())
            {
                case ".ncgr": ncgr.Add(file); break;
                case ".nclr": nclr.Add(file); break;
                case ".ncer": ncer.Add(file); break;
                case ".nanr": nanr.Add(file); break;
            }
        }
        ncgr.Sort(StringComparer.OrdinalIgnoreCase); nclr.Sort(StringComparer.OrdinalIgnoreCase);
        ncer.Sort(StringComparer.OrdinalIgnoreCase); nanr.Sort(StringComparer.OrdinalIgnoreCase);
        if (ncgr.Count == 1 && nclr.Count == 1 && ncer.Count == 1 && nanr.Count <= 1)
        {
            result.Ncer = animation ? ncer[0] : targetPath;
            result.Ncgr = ncgr[0]; result.Nclr = nclr[0]; result.Nanr = nanr.Count == 1 ? nanr[0] : null;
            return result;
        }
        // Loose workspace files keep one stem per complete set: stem.NCER, .NCGR, .NCLR, .NANR.
        string stem = Path.GetFileNameWithoutExtension(targetPath);
        List<string> stemNcgr = CellFilesWithStem(ncgr, stem), stemNclr = CellFilesWithStem(nclr, stem);
        List<string> stemNcer = CellFilesWithStem(ncer, stem), stemNanr = CellFilesWithStem(nanr, stem);
        if (stemNcgr.Count == 1 && stemNclr.Count == 1 && stemNcer.Count == 1 && stemNanr.Count <= 1)
        {
            result.Ncer = stemNcer[0]; result.Ncgr = stemNcgr[0]; result.Nclr = stemNclr[0]; result.Nanr = stemNanr.Count == 1 ? stemNanr[0] : null;
            return result;
        }
        // A package can hold two complete sets (for example cell_cm mainscr and subscr). The package
        // stores each set as four consecutive members (NCGR, NCLR, NCER, NANR), so pair only when
        // every block validates to one of each extension and the names share the set prefix.
        if (ncgr.Count > 1 && ncgr.Count == nclr.Count && ncgr.Count == ncer.Count && ncgr.Count == nanr.Count)
        {
            List<string> all = new List<string>();
            all.AddRange(ncgr); all.AddRange(nclr); all.AddRange(ncer); all.AddRange(nanr);
            all.Sort(StringComparer.OrdinalIgnoreCase);
            bool entries = true;
            foreach (string file in all)
                if (!Path.GetFileName(Path.GetDirectoryName(file)).StartsWith("entry_", StringComparison.OrdinalIgnoreCase)) { entries = false; break; }
            if (entries && all.Count == ncgr.Count * 4)
            {
                int targetIndex = -1;
                string targetFull = Path.GetFullPath(targetPath);
                for (int i = 0; i < all.Count; i++)
                    if (String.Equals(Path.GetFullPath(all[i]), targetFull, StringComparison.OrdinalIgnoreCase)) { targetIndex = i; break; }
                if (targetIndex >= 0)
                {
                    int start = (targetIndex / 4) * 4;
                    string blockNcgr = null, blockNclr = null, blockNcer = null, blockNanr = null;
                    bool valid = true;
                    for (int i = start; i < start + 4; i++)
                    {
                        switch (Path.GetExtension(all[i]).ToLowerInvariant())
                        {
                            case ".ncgr": if (blockNcgr != null) valid = false; blockNcgr = all[i]; break;
                            case ".nclr": if (blockNclr != null) valid = false; blockNclr = all[i]; break;
                            case ".ncer": if (blockNcer != null) valid = false; blockNcer = all[i]; break;
                            case ".nanr": if (blockNanr != null) valid = false; blockNanr = all[i]; break;
                        }
                    }
                    if (valid && blockNcgr != null && blockNclr != null && blockNcer != null && blockNanr != null)
                    {
                        string blockStem = Path.GetFileNameWithoutExtension(blockNcer);
                        if (ShareLeadingTokens(blockStem, Path.GetFileNameWithoutExtension(blockNcgr), 2) &&
                            ShareLeadingTokens(blockStem, Path.GetFileNameWithoutExtension(blockNclr), 2) &&
                            String.Equals(Path.GetFileNameWithoutExtension(blockNanr), blockStem, StringComparison.OrdinalIgnoreCase))
                        {
                            result.Ncer = blockNcer; result.Ncgr = blockNcgr; result.Nclr = blockNclr; result.Nanr = blockNanr;
                            return result;
                        }
                    }
                }
            }
        }
        result.Error = "The package holds " + ncgr.Count + " NCGR, " + nclr.Count + " NCLR, " + ncer.Count + " NCER and " + nanr.Count + " NANR, so no single pairing is bound.";
        return result;
    }

    static string FileSha256Hex(string path)
    {
        using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536))
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
    }

    string OpenCellRow(DqixInventoryRow row, string display)
    {
        string root = library.ModelOptions == null ? null : library.ModelOptions.Workspace;
        if (String.IsNullOrEmpty(root) || !Directory.Exists(root)) return "Cell: no prepared workspace is attached.";
        NavigateTo("Sprites");
        spriteStatus.Text = "Cell: looking for " + display + " in the workspace...";
        ThreadPool.QueueUserWorkItem(delegate {
            try
            {
                DqixAssociationOutcome outcome = ResolveCellAssociation(root, row, display);
                if (!outcome.Matched)
                {
                    OnUi(delegate { if (!IsDisposed && !Disposing) { spriteStatus.Text = outcome.Reason; status.Text = outcome.Reason; } });
                    return;
                }
                string match = outcome.Target;
                OnUi(delegate {
                    if (IsDisposed || Disposing) return;
                    int index = -1;
                    for (int i = 0; i < cellBank.Items.Count; i++)
                        if (String.Equals(cellBank.Items[i] as string, match, StringComparison.OrdinalIgnoreCase)) { index = i; break; }
                    if (index < 0) { cellBank.Items.Add(match); index = cellBank.Items.Count - 1; }
                    if (cellBank.SelectedIndex == index) ShowCellBank(match);
                    else cellBank.SelectedIndex = index;
                });
            }
            catch (Exception error)
            {
                string message = "Cell: " + display + " refused: " + error.Message;
                OnUi(delegate { if (!IsDisposed && !Disposing) { spriteStatus.Text = message; status.Text = message; } });
            }
        });
        status.Text = "Sprites: cell " + display;
        return "Sprites: cell " + display;
    }

    static string StageExternalMember(DqixViewerLibrary source)
    {
        // Keep temporary member copies in the workspace Staging folder, never system TEMP.
        return StageMember(source);
    }

    // The Models panel reads an opened file from its staged path while it previews and while glTF
    // export runs. Keep that copy until another model is chosen or the window closes.
    void ReleaseModelStage()
    {
        if (String.IsNullOrEmpty(modelStageDirectory)) return;
        string current = ModelBrowser == null || ModelBrowser.CurrentContext == null ? null : ModelBrowser.CurrentContext.NativePath;
        if (String.IsNullOrEmpty(current) || String.IsNullOrEmpty(modelStageFile)
            || String.Equals(Path.GetFullPath(current), Path.GetFullPath(modelStageFile), StringComparison.OrdinalIgnoreCase))
        {
            ReleaseStage(modelStageDirectory);
            modelStageDirectory = null;
            modelStageFile = null;
        }
    }

    // The model list can take a while on first use. Keep the staged file and open it when the list
    // is ready instead of failing with "Wait for model index".
    void OpenPendingModel()
    {
        if (String.IsNullOrEmpty(pendingModelFile) || ModelBrowser == null || !ModelBrowser.IndexReady) return;
        string file = pendingModelFile, display = pendingModelDisplay, directory = pendingModelDirectory;
        pendingModelFile = null; pendingModelDisplay = null; pendingModelDirectory = null;
        ModelBrowser.IndexReadyChanged -= OpenPendingModel;
        ReleaseModelStage();
        try { ModelBrowser.OpenLooseModel(file); }
        catch (Exception error)
        {
            ReleaseStage(directory);
            status.Text = "Models: opening " + display + " failed: " + error.Message;
            return;
        }
        modelStageFile = file;
        modelStageDirectory = directory;
        status.Text = "Models: " + display;
    }

    string DispatchMemberFile(string file, string display, string family, string directory)
    {
        if (family == "model" || family == "animation")
        {
            NavigateTo("Models");
            EnsureModels();
            if (!String.IsNullOrEmpty(pendingModelDirectory))
            {
                ReleaseStage(pendingModelDirectory);
                pendingModelFile = null; pendingModelDisplay = null; pendingModelDirectory = null;
                ModelBrowser.IndexReadyChanged -= OpenPendingModel;
            }
            if (ModelBrowser.IndexReady)
            {
                try { ModelBrowser.OpenLooseModel(file); }
                catch (Exception) { ReleaseStage(directory); throw; }
                ReleaseModelStage();
                modelStageFile = file;
                modelStageDirectory = directory;
                stagedMembers.Add(directory);
                return "Models: " + display;
            }
            pendingModelFile = file;
            pendingModelDisplay = display;
            pendingModelDirectory = directory;
            stagedMembers.Add(directory);
            ModelBrowser.IndexReadyChanged -= OpenPendingModel;
            ModelBrowser.IndexReadyChanged += OpenPendingModel;
            return "Models: " + display;
        }
        if (family == "audio" || family == "sequence")
        {
            NavigateTo("Audio");
            // The Audio panel keeps the path and reads it on demand, so its copy lives until the
            // window closes; the next start sweeps whatever a crash left behind.
            try { AudioBrowser.OpenFile(file); RefreshAudioNativeGuard(); }
            catch (Exception) { ReleaseStage(directory); throw; }
            stagedMembers.Add(directory);
            return "Audio: " + display;
        }
        if (family == "text")
        {
            NavigateTo("Text");
            // The text panel parses the bytes when it opens.
            try
            {
                if (TextBrowser.OpenFile(file)) return "Text: " + display;
                return "Text: " + display + " is not a text table.";
            }
            finally { ReleaseStage(directory); }
        }
        ReleaseStage(directory);
        return "No panel for this format yet (" + family + "): " + display;
    }

    private void EnsureModels()    {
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
            if (shellLayout != null) ModelBrowser.ThumbnailSizeIndex = shellLayout.ModelThumbnailSize;
            ModelBrowser.ThumbnailSizeChanged += delegate { if (shellLayout != null) shellLayout.ModelThumbnailSize = ModelBrowser.ThumbnailSizeIndex; };
            ModelBrowser.QueryChanged += delegate(string value) { SyncQuery(3, value); };
            ModelBrowser.PageChanged += UpdateModelPaging;
            ModelBrowser.IndexReadyChanged += delegate
            {
                ConnectPlayerPreviewProvider(); UpdateGltfExportState(); if (activeSection == 3) UpdateModelPaging();
                // Equipment & Items tiles depend on the model index; re-request rows that failed earlier.
                if (EquipmentItemsBrowser != null) EquipmentItemsBrowser.RefreshThumbnails();
            };
            while (tab.Controls.Count > 0) tab.Controls[0].Dispose();
            tab.Controls.Clear(); tab.Controls.Add(ModelBrowser);
            // Model view settings now live under 3D > Models. The controls stay in the browser so
            // the existing handlers and self-tests still drive the same state.
            foreach (string settingName in new string[] { "ModelAnimationsPanel", "DsScreenToggle", "ModelLighting", "ModelWireframe", "ModelSkeleton", "ModelTextures", "ModelBounds", "SmoothMotion", "MaterialAnimation", "AmbientTint", "CrossContainer" })
            {
                CheckBox settingBox = FindCheckBox(ModelBrowser, settingName);
                if (settingBox != null) settingBox.Visible = false;
            }
            Control[] rebuildButtons = ModelBrowser.Controls.Find("RebuildModelIndex", true);
            if (rebuildButtons.Length > 0) rebuildButtons[0].Visible = false;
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
            ModelBrowser.AnimationsPanelChanged += delegate { RefreshModelClips(); };
            // The glTF control depends on the loaded model, so it refreshes when a load finishes,
            // not only on a section switch or after an export.
                        ModelBrowser.ModelLoaded += delegate { UpdateGltfExportState(); };
            theme.Apply(tab);
            ModelBrowser.ApplyBrowserTheme(theme);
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
        ModelClipPanel.Height = Math.Max(180, Math.Min(240, height / 2));
    }
    // The clip panel follows the model browser: the selected context supplies the model file the pose
    // is built on and the animations attached to it, so a clip and a frame can be tried on the model
    // the user is actually looking at instead of on a file name typed somewhere else.
    private void RefreshModelClips()
    {
        if (ModelClipPanel == null || ModelBrowser == null) return;
        TabPage tab = ModelClipPanel.Parent as TabPage;
        // Optional panel: hidden until the Models-tab checkbox asks for it. A hidden panel is
        // not loaded or described on selection, so selection does not decode clips or relayout.
        if (!ModelBrowser.ShowAnimationsPanel)
        {
            if (ModelClipPanel.Visible) { ModelClipPanel.Visible = false; if (tab != null) tab.PerformLayout(); }
            return;
        }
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
        bool becameVisible = !ModelClipPanel.Visible;
        if (becameVisible) ModelClipPanel.Visible = true;
        if (tab != null)
        {
            CapClipPanel(tab);
            if (becameVisible) tab.PerformLayout();
        }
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
            SourceIndexPath = Path.Combine(Path.Combine(code,"data"),"dqix-monster-naming-pilot-sources.json"),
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
    // The repair/reconnect dialog is in this application, so it needs no script. It re-plans
    // read-only and writes nothing: the viewer already opens a moved workspace, and project
    // sources are connected or cleared in the Research tab, which owns the project lease.
    private void OpenSourceRepairDialog()
    {
        if (library == null || library.ModelOptions == null || String.IsNullOrEmpty(library.ModelOptions.Workspace))
            throw new InvalidOperationException("The prepared workspace location is unavailable; the source repair dialog was not opened.");
        var session = researchPanel == null ? null : researchPanel.Session;
        string project = session == null ? null : session.ProjectDirectory;
        using (Dqix.Working.SourceRepairDialog dialog = new Dqix.Working.SourceRepairDialog(library.ModelOptions.Workspace, project)) dialog.ShowDialog();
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
    public sealed class SelfTestStep
    {
        public string Panel, Detail;
        public bool Passed;
        // A step that did not run. It is named with its reason, and it is never counted as a pass or
        // as a failure.
        public bool Skipped;
    }

    /// <summary>
    /// Walks the main panels of a constructed window, waits for each one to draw, and saves a picture
    /// of the window for each panel. -SelfTest uses it so a user can check the app without a ROM.
    /// </summary>
    public List<SelfTestStep> RunSelfTest(string screenshotDirectory)
    {
        return RunSelfTest(screenshotDirectory, null);
    }

    // modelPath: optional native model to open in the Models tab, so a self-test run can photograph one
    // model that the texture library binds from another archive.
    public List<SelfTestStep> RunSelfTest(string screenshotDirectory, string modelPath)
    {
        List<SelfTestStep> steps = new List<SelfTestStep>();
        Directory.CreateDirectory(screenshotDirectory);
        if (!Visible)
        {
            // Create the control handles before the window is shown, so no paint on a splitter starts
            // before the window has a device context.
            CreateControl();
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-20000, -20000);
            Show();
        }
        Pump(400);

        NavigateTo("Textures");
        bool listed = PumpUntil(delegate { return grid != null && grid.Rows.Count > 0; }, 60000, "the asset grid to show its first row");
        steps.Add(new SelfTestStep
        {
            Panel = "Texture list",
            Passed = listed,
            Detail = (grid == null ? "no grid" : grid.Rows.Count.ToString(CultureInfo.InvariantCulture) + " row(s) listed")
        });
        Capture(Path.Combine(screenshotDirectory, "01-library.png"));

        bool previewed = false;
        string asset = "no texture picked";
        if (listed)
        {
            try
            {
                grid.ClearSelection();
                grid.CurrentCell = grid.Rows[0].Cells[grid.Columns.Count > 1 ? 1 : 0];
                grid.Rows[0].Selected = true;
            }
            catch (Exception) { }
            previewed = PumpUntil(delegate { return InspectorReady; }, 60000, "the inspector to show the chosen asset");
            if (currentAsset != null)
                asset = currentAsset.Name + " (" + currentAsset.Width.ToString(CultureInfo.InvariantCulture) + "x" +
                    currentAsset.Height.ToString(CultureInfo.InvariantCulture) + ") " + currentAsset.Id;
            if (previewed && nativeCanvas.Image != null)
                asset += "; drawn " + nativeCanvas.Image.Width.ToString(CultureInfo.InvariantCulture) + "x" +
                    nativeCanvas.Image.Height.ToString(CultureInfo.InvariantCulture);
        }
        steps.Add(new SelfTestStep { Panel = "Texture preview", Passed = previewed, Detail = asset });
        // The preview canvas is not beside the list in this window layout, so a second window shot would
        // repeat the list. Draw the decoded image on a labelled panel instead: a picture of the texture
        // itself, which is what this panel is for.
        // The whole window with the preview in front, at true size and then at 2x, so the photograph
        // shows what the panel draws rather than a copy of the decoded bitmap.
        string texturePicture = Path.Combine(screenshotDirectory, "02-texture.png");
        string zoomPicture = Path.Combine(screenshotDirectory, "02b-texture-zoom2x.png");
        bool drewPicture = false;
        bool zoomRedrew = false;
        if (previewed && nativeCanvas != null && nativeCanvas.Image != null)
        {
            SetPreviewExpanded(true);
            Pump(900);
            string trueSignature = "";
            try
            {
                drewPicture = Capture(texturePicture, out trueSignature);
                TextureZoom = 2; Pump(800);
                string zoomSignature;
                Capture(zoomPicture, out zoomSignature);
                zoomRedrew = trueSignature.Length > 0 && zoomSignature.Length > 0 && zoomSignature != trueSignature;
            }
            finally { TextureZoom = 1; SetPreviewExpanded(false); Pump(500); }
        }
        if (!drewPicture) Capture(texturePicture);
        steps.Add(new SelfTestStep
        {
            Panel = "Texture zoom",
            Passed = drewPicture && zoomRedrew,
            Detail = (drewPicture ? "the whole window with the preview in front" : "the window could not be drawn") +
                (zoomRedrew ? "; 2x redrew the picture" : "; 2x did not change the picture") +
                "; pictures: 02-texture.png, 02b-texture-zoom2x.png"
        });

        // A new selection must replace the picture, never let the older decode paint over it. Two
        // images of different sizes are asked for back to back on this thread; the wait ends on
        // ready, and the picture on screen must be the second one.
        SelfTestStep selectionStep = new SelfTestStep { Panel = "Selection change" };
        try
        {
            DqixViewerAsset first = null, second = null;
            for (int i = 0; i < matches.Count && second == null; i++)
            {
                DqixViewerAsset candidate = matches[i];
                if (first == null) { first = candidate; continue; }
                if (candidate.Width != first.Width || candidate.Height != first.Height) second = candidate;
            }
            if (first == null || second == null)
            {
                selectionStep.Passed = false;
                selectionStep.Detail = "this page holds no two images of different sizes to compare";
            }
            else
            {
                Inspect(first);
                Inspect(second);
                bool ready = PumpUntil(delegate { return InspectorReady; }, 60000, "the inspector to show the chosen asset");
                bool newest = currentAsset != null && currentAsset.Id == second.Id && nativeCanvas.Image != null &&
                    nativeCanvas.Image.Width == second.Width && nativeCanvas.Image.Height == second.Height;
                selectionStep.Passed = ready && newest;
                selectionStep.Detail = "asked for " + first.Name + " then " + second.Name + "; on screen " +
                    (currentAsset == null ? "nothing" :
                        currentAsset.Name + " (" + (nativeCanvas.Image == null ? 0 : nativeCanvas.Image.Width) + "x" +
                        (nativeCanvas.Image == null ? 0 : nativeCanvas.Image.Height) + ")") +
                    (newest ? "; the newest selection is the one drawn" : "; the picture is not the newest selection");
            }
        }
        catch (Exception error)
        {
            selectionStep.Passed = false;
            selectionStep.Detail = "the selection change could not be tested: " + error.Message;
        }
        steps.Add(selectionStep);

        steps.Add(CellViewStep(Path.Combine(screenshotDirectory, "02c-cell-view.png")));

        steps.Add(PanelStep("Maps (derived preview)", "MapTab", Path.Combine(screenshotDirectory, "03-maps.png")));
        steps.Add(AudioStep(Path.Combine(screenshotDirectory, "04-audio.png")));
        steps.Add(PanelStep("All Files", "AllFilesTab", Path.Combine(screenshotDirectory, "05-all-files.png")));
        steps.Add(ModelStep(Path.Combine(screenshotDirectory, "06-models.png"), modelPath));
        steps.Add(MapExportSteps(screenshotDirectory));
        steps.Add(WindowLayoutStep(screenshotDirectory));
        steps.AddRange(ShellWorkspaceSteps(screenshotDirectory));
        return steps;
    }

    // The window and layout rows alone: the window layout on Maps, the 1920x1080 window in both themes,
    // the 1366x768 window, the 150% display simulation and the restart row. This is a partial run, for
    // a reviewer who wants those rows without the map and model steps. The caller labels it as partial
    // and names the steps it did not run; nothing here can claim a whole self-test passed.
    public List<SelfTestStep> RunWindowLayoutSelfTest(string screenshotDirectory)
    {
        List<SelfTestStep> steps = new List<SelfTestStep>();
        Directory.CreateDirectory(screenshotDirectory);
        if (!Visible)
        {
            CreateControl();
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-20000, -20000);
            Show();
        }
        Pump(400);
        // The same order as the full run: the layout row first, then the window sizes and the restart.
        steps.Add(WindowLayoutStep(screenshotDirectory));
        steps.AddRange(ShellWorkspaceSteps(screenshotDirectory, true));
        return steps;
    }

    // Drives the cell view the way the window drives it: open Sprites, choose a bank in the cell box,
    // wait for the decode, and measure the control's own picture. No mouse is needed. The expected size
    // is read from the NCER entry the bank holds, not from the control's caption, so a control that
    // draws only text cannot pass.
    SelfTestStep CellViewStep(string picturePath)
    {
        SelfTestStep step = new SelfTestStep { Panel = "Cell view" };
        try
        {
            OpenFamily("Sprites");
            Pump(900);
            if (cellBank == null) throw new InvalidOperationException("the Sprite panel has no cell bank box");
            if (cellBank.Items.Count == 0) LoadCellBanks();
            PumpUntil(delegate { return cellBank.Items.Count > 0; }, 60000, "the cell bank list to fill");
            int total = cellBank.Items.Count;
            string chosen = null;
            int chosenIndex = -1;
            List<string> refusals = new List<string>();
            for (int i = 0; i < total && chosen == null; i++)
            {
                string candidate = cellBank.Items[i] as string;
                if (String.IsNullOrEmpty(candidate)) continue;
                cellBank.SelectedIndex = i;
                bool bound = false;
                try
                {
                    bound = PumpUntil(delegate
                    {
                        return cellView != null && cellView.Visible && cellView.FrameIndex == 0 &&
                            (cellView.Status ?? "").IndexOf("shows cell", StringComparison.Ordinal) >= 0;
                    }, 30000, "the chosen cell bank to draw frame 0");
                }
                catch (TimeoutException) { bound = false; }
                if (bound) { chosen = candidate; chosenIndex = i; }
                else
                {
                    string why = spriteStatus == null ? "no reason was written" : spriteStatus.Text;
                    if (refusals.Count < 3) refusals.Add(Path.GetFileName(candidate) + ": " + why);
                }
            }
            if (chosen == null)
            {
                step.Skipped = true;
                step.Detail = "no cell bank of the " + total + " listed could be bound on this workspace" +
                    (refusals.Count == 0 ? "" : ": " + String.Join(" | ", refusals.ToArray())) +
                    "; the combo was driven, but no cell picture was drawn";
                return step;
            }
            DqixNitroResource bank = DqixNitroResource.Read(File.ReadAllBytes(chosen), chosen);
            int cellIndex = cellView.CellIndex;
            if (cellIndex < 0 || cellIndex >= bank.Cells.Count)
                throw new InvalidDataException("the shown cell " + cellIndex + " is not in the chosen bank");
            DqixNitroCellEntry cell = bank.Cells[cellIndex];
            // The control keeps its composed bitmap in a private field. The self-test reads it so the
            // picture's size comes from the control, not from the caption it prints under it.
            Bitmap drawn = null;
            System.Reflection.FieldInfo pictureField = typeof(DqixNitroCellView).GetField("picture",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (pictureField != null) drawn = pictureField.GetValue(cellView) as Bitmap;
            if (drawn == null) throw new InvalidDataException("the control holds no composed picture for frame 0");
            int opaque = 0;
            for (int y = 0; y < drawn.Height; y++)
                for (int x = 0; x < drawn.Width; x++)
                    if (drawn.GetPixel(x, y).A != 0) opaque++;
            string expected = cell.Width + "x" + cell.Height + " pixel(s)";
            bool sizeSaid = (cellView.Status ?? "").IndexOf(expected, StringComparison.Ordinal) >= 0;
            bool captured = CaptureControl(cellView, picturePath);
            // The file can be written and still hold one flat colour: the control paints the picture under
            // its own caption, so a control with no room for both shows nothing. The row says which of the
            // two happened, with the control's own size.
            bool savedFile = File.Exists(picturePath);
            string captureNote = captured ? "" : !savedFile ? "; the control picture could not be saved" :
                "; the control picture is blank in a " + cellView.Width.ToString(CultureInfo.InvariantCulture) + "x" +
                cellView.Height.ToString(CultureInfo.InvariantCulture) + " control: the picture and its caption do not fit";
            string root = library.ModelOptions == null ? "" : (library.ModelOptions.Workspace ?? "").TrimEnd('\\');
            string relative = chosen.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase) ? chosen.Substring(root.Length + 1) : chosen;
            step.Passed = captured && sizeSaid && opaque > 0 &&
                drawn.Width == cell.Width && drawn.Height == cell.Height &&
                cellView.Width >= cell.Width && cellView.Height >= cell.Height;
            step.Detail = "chose " + relative + " (" + (chosenIndex + 1).ToString(CultureInfo.InvariantCulture) +
                " of " + total.ToString(CultureInfo.InvariantCulture) + " bank(s)); frame 0 shows cell " +
                cellIndex.ToString(CultureInfo.InvariantCulture) + ", " + expected + ", " +
                opaque.ToString(CultureInfo.InvariantCulture) + " opaque pixel(s) composed in the control's " +
                drawn.Width.ToString(CultureInfo.InvariantCulture) + "x" + drawn.Height.ToString(CultureInfo.InvariantCulture) +
                " picture" + (sizeSaid ? "" : "; the status does not state that size") +
                captureNote +
                "; control " + cellView.Width.ToString(CultureInfo.InvariantCulture) + "x" + cellView.Height.ToString(CultureInfo.InvariantCulture) +
                (refusals.Count == 0 ? "" : "; " + refusals.Count.ToString(CultureInfo.InvariantCulture) + " bank(s) refused first") +
                "; picture: " + Path.GetFileName(picturePath);
        }
        catch (Exception error)
        {
            step.Passed = false;
            step.Detail = "the cell view could not be driven: " + error.Message;
        }
        return step;
    }

    // The whole window, once per major workspace, then at 1920x1080 in both themes, at 1366x768, and at
    // a 150% display scale. These are the pictures a layout change is reviewed from: a family that
    // cannot be reached, a pane left collapsed, or a control that runs off its edge fails the step and
    // shows in the photograph.
    List<SelfTestStep> ShellWorkspaceSteps(string directory)
    {
        return ShellWorkspaceSteps(directory, false);
    }

    // windowAndLayoutOnly: the window sizes and the restart row alone, without the eleven family rows.
    // The partial run uses it, so a reviewer can check the layout rows without the map and model steps.
    List<SelfTestStep> ShellWorkspaceSteps(string directory, bool windowAndLayoutOnly)
    {
        List<SelfTestStep> steps = new List<SelfTestStep>();
        Directory.CreateDirectory(directory);
        string[] families = windowAndLayoutOnly ? new string[0] : new string[] { "Textures", "Sprites", "Maps", "Models", "Fonts", "Symbols", "Audio", "Player Preview", "All Files", "Text", "Research" };
        string[] names = { "textures", "sprites", "maps", "models", "fonts", "battle-ui", "audio", "player-preview", "all-files", "text", "research" };
        // Every family, at the two window sizes the acceptance names. One clipped control leaves its
        // size out of the step, so a family cannot pass by being photographed at the larger size only.
        string[] sizeNames = { "1920x1080", "1366x768" };
        // The same size of two different workspaces must not be the same picture: that is what proves
        // the navigation actually changed the screen. A blank picture fails here, not in a viewer's eye.
        Dictionary<string, string> previousSignature = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < families.Length; i++)
        {
            SelfTestStep step = new SelfTestStep { Panel = "Workspace " + families[i] };
            List<string> pictures = new List<string>();
            List<string> problems = new List<string>();
            bool drawn = true;
            try
            {
                OpenFamily(families[i]);
                WindowState = FormWindowState.Normal;
                Pump(1500);
                foreach (string sizeName in sizeNames)
                {
                    string[] parts = sizeName.Split('x');
                    Size = new Size(Int32.Parse(parts[0], CultureInfo.InvariantCulture), Int32.Parse(parts[1], CultureInfo.InvariantCulture));
                    Pump(1000);
                    string picture = Path.Combine(directory, "20-workspace-" + (i + 1).ToString("00", CultureInfo.InvariantCulture) + "-" + names[i] + "-" + sizeName + ".png");
                    string signature;
                    bool holdsDrawing = Capture(picture, out signature);
                    drawn = holdsDrawing && drawn;
                    pictures.Add(Path.GetFileName(picture));
                    if (!holdsDrawing)
                        problems.Add(sizeName + ": the picture is blank");
                    else if (new FileInfo(picture).Length <= 5000)
                        problems.Add(sizeName + ": the picture is too small to hold the whole window");
                    else
                    {
                        string before;
                        if (previousSignature.TryGetValue(sizeName, out before) && before == signature)
                            problems.Add(sizeName + ": the picture is identical to the previous workspace, so the screen did not change");
                        previousSignature[sizeName] = signature;
                    }
                    string found = ShellLayoutProblems();
                    if (found != "no clipping found") problems.Add(sizeName + ": " + found);
                }
                step.Passed = drawn && problems.Count == 0;
                step.Detail = "opened through the one navigation surface at " + String.Join(" and ", sizeNames) +
                    (problems.Count == 0 ? "; no clipping found" : "; " + String.Join("; ", problems.ToArray())) +
                    "; pictures: " + String.Join(", ", pictures.ToArray());
            }
            catch (Exception error)
            {
                step.Passed = false;
                step.Detail = families[i] + " could not be opened: " + error.Message;
            }
            steps.Add(step);
        }

        bool darkWasOn = theme.IsDark;
        SelfTestStep fullWindow = new SelfTestStep { Panel = "Window 1920x1080" };
        try
        {
            if (browserShell != null && browserShell.IsResearchMode) SetShellMode(DqixBrowserShellMode.Explore);
            OpenFamily("Textures");
            WindowState = FormWindowState.Normal;
            Size = new Size(1920, 1080);
            Pump(1200);
            string light = Path.Combine(directory, "21-window-1920-light.png");
            bool lightDrawn = Capture(light);
            SetDarkMode(true); Pump(800);
            string dark = Path.Combine(directory, "22-window-1920-dark.png");
            bool darkDrawn = Capture(dark);
            // A drop-down is its own window, so it needs its own picture. The menu must keep the theme
            // and stay readable, and the renderer is the thing that decides both.
            // Every top-level menu is photographed too, so each one can be checked by eye.
            foreach (string menuName in new string[] { "FileMenu", "TwoDMenu", "ThreeDMenu", "DataMenu", "TextMenu", "ViewMenu" })
            {
                foreach (ToolStripItem item in mainMenu.Items)
                {
                    ToolStripMenuItem menu = item as ToolStripMenuItem;
                    if (menu == null || menu.Name != menuName) continue;
                    menu.ShowDropDown();
                    Pump(400);
                    CaptureControl(menu.DropDown, Path.Combine(directory, "22c-window-1920-dark-" + menuName.ToLowerInvariant() + ".png"));
                    menu.HideDropDown();
                    Pump(200);
                }
            }
            ToolStripMenuItem viewMenu = null;
            foreach (ToolStripItem item in mainMenu.Items) if (item.Name == "ViewMenu") viewMenu = item as ToolStripMenuItem;
            string menuPicture = Path.Combine(directory, "22b-window-1920-dark-menu.png");
            bool menuDrawn = false;
            bool menuThemed = false;
            if (viewMenu != null)
            {
                viewMenu.ShowDropDown();
                Pump(500);
                menuDrawn = CaptureControl(viewMenu.DropDown, menuPicture);
                menuThemed = mainMenu.Renderer is DqixMenuRenderer && viewMenu.DropDown.Renderer is DqixMenuRenderer;
                viewMenu.HideDropDown();
                Pump(200);
            }
            SetDarkMode(darkWasOn); Pump(400);
            string problems = ShellLayoutProblems();
            fullWindow.Passed = lightDrawn && darkDrawn && menuDrawn && menuThemed && problems == "no clipping found";
            fullWindow.Detail = "light and dark at 1920x1080; " +
                (menuThemed ? "the menu keeps the theme" : "the menu did not take the dark renderer") + "; " + problems +
                "; pictures: " + Path.GetFileName(light) + ", " + Path.GetFileName(dark) + ", " + Path.GetFileName(menuPicture);
        }
        catch (Exception error)
        {
            fullWindow.Passed = false;
            fullWindow.Detail = "the 1920x1080 window could not be drawn: " + error.Message;
        }
        steps.Add(fullWindow);

        SelfTestStep smallWindow = new SelfTestStep { Panel = "Window 1366x768" };
        try
        {
            Size = new Size(1366, 768);
            Pump(1000);
            string picture = Path.Combine(directory, "23-window-1366-light.png");
            bool drawn = Capture(picture);
            string problems = ShellLayoutProblems();
            smallWindow.Passed = drawn && problems == "no clipping found";
            smallWindow.Detail = "1366x768; " + problems + "; picture: " + Path.GetFileName(picture);
        }
        catch (Exception error)
        {
            smallWindow.Passed = false;
            smallWindow.Detail = "the 1366x768 window could not be drawn: " + error.Message;
        }
        steps.Add(smallWindow);

        // A 1280x720 window scaled by 1.5 draws at 1920x1080: the same pixels a 1080p screen shows at
        // 150% display scaling. This is a layout simulation, not a claim about a physical monitor.
        SelfTestStep scaled = new SelfTestStep { Panel = "Window 150% scale" };
        try
        {
            Size = new Size(1280, 720);
            Pump(600);
            Scale(new SizeF(1.5f, 1.5f));
            Application.DoEvents();
            Pump(1500);
            string picture = Path.Combine(directory, "24-window-dpi150.png");
            bool drawn = Capture(picture);
            string problems = ShellLayoutProblems();
            scaled.Passed = drawn && problems == "no clipping found";
            scaled.Detail = "1280x720 scaled by 1.5 (a 1080p screen at 150%); " + problems + "; picture: " + Path.GetFileName(picture);
        }
        catch (Exception error)
        {
            scaled.Passed = false;
            scaled.Detail = "the scaled window could not be drawn: " + error.Message;
        }
        finally
        {
            // The simulation changed the form's scale, and that is global state: a later Size
            // assignment is multiplied by it (1500x900 landed as 1500x955). A step that simulates a
            // display scale puts the form back the way it found it before the next step runs.
            try
            {
                Scale(new SizeF(1f / 1.5f, 1f / 1.5f));
                Application.DoEvents();
                Pump(400);
            }
            catch (Exception) { }
        }
        steps.Add(scaled);

        // The layout after a restart. The close path's own save writes the file, and a second process
        // opens the same workspace and reports what it restored. This is the file and a new window,
        // not a value read back from the form that wrote it. The current layout opens on All Files
        // with the six top menus and the left navigation hidden; the saved Textures place is checked
        // by a third process that opens Textures, where the list, search and asset belong.
        SelfTestStep restart = new SelfTestStep { Panel = "Layout after restart" };
        string layoutFile = String.IsNullOrEmpty(shellLayoutDirectory) ? null : Path.Combine(shellLayoutDirectory, DqixShellLayout.FileNameOnly);
        byte[] layoutBefore = layoutFile != null && File.Exists(layoutFile) ? File.ReadAllBytes(layoutFile) : null;
        Size sizeBefore = Size;
        string sectionBefore = ActiveSection;
        bool gridBefore = gridLayout;
        try
        {
            if (layoutFile == null) throw new InvalidOperationException("the viewer has no preference directory to save a layout in");
            Size = new Size(1500, 900);
            Pump(800);
            OpenFamily("Textures");
            Pump(800);
            // A search and a chosen asset, so the second process has to bring both back.
            search.Text = "en_f000";
            Pump(1200);
            if (grid.Rows.Count > 0)
            {
                grid.ClearSelection();
                grid.CurrentCell = grid.Rows[0].Cells[grid.Columns.Count > 1 ? 1 : 0];
                grid.Rows[0].Selected = true;
                Pump(800);
            }
            SetGridLayout(true);
            Pump(300);
            browserSplit.SplitterDistance = 700;
            Pump(300);
            // The setter can refuse part of the ask at the current pane minimums, and then the file holds
            // what the split really had. That value, not the ask, is what a restart has to bring back.
            int asked = 700;
            int held = browserSplit.SplitterDistance;
            CaptureShellLayout();
            // Read the file back the way the next launch reads it, so a write failure and a restore
            // failure cannot look the same in the report.
            DqixShellLayout written = DqixShellLayout.Open(shellLayoutDirectory);
            string fileState = File.Exists(layoutFile) ? new FileInfo(layoutFile).Length + " bytes" : "no file";
            string readBack = "file " + fileState + ", section " + written.Section + ", list " + written.BrowserSplitWidth +
                (String.IsNullOrEmpty(written.LastError) ? "" : ", error: " + written.LastError);

            string restartPictures = Path.Combine(directory, "restart");
            Directory.CreateDirectory(restartPictures);
            // The second process must open the same workspace this window opened, or it reads another
            // preference folder. That workspace is the parent of the state folder, not the prepared
            // build the library happens to sit in.
            string workspace = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(shellLayoutDirectory)));
            if (String.IsNullOrEmpty(workspace)) workspace = library.ModelOptions == null ? null : library.ModelOptions.Workspace;
            int exit = -1, textureExit = -1;
            string output = RunRestartProbe(workspace, restartPictures, "", out exit);
            string textureOutput = RunRestartProbe(workspace, Path.Combine(restartPictures, "textures"), "Textures", out textureExit);
            bool sizeRestored = output.Contains("Window 1500x900");
            bool openingPage = output.Contains("section All Files");
            bool listCollapsed = output.Contains("List pane collapsed");
            bool navHidden = output.Contains("Navigation visible: no");
            bool sixMenus = output.Contains("Top menus: 6 (File, 2D, 3D, Data, Text, View)");
            bool defaultPlace = output.Contains("Restored place: search '', asset ''");
            bool sectionRestored = textureOutput.Contains("section Textures");
            bool splitRestored = textureOutput.Contains("List pane " + written.BrowserSplitWidth + " px");
            string queryWritten = "";
            written.Queries.TryGetValue("Textures", out queryWritten);
            bool searchRestored = !String.IsNullOrEmpty(queryWritten) && textureOutput.Contains("search '" + queryWritten + "'");
            bool assetRestored = !String.IsNullOrEmpty(written.AssetId) && textureOutput.Contains("asset '" + written.AssetId + "'");
            restart.Passed = exit == 0 && textureExit == 0 && sizeRestored && openingPage && listCollapsed && navHidden && sixMenus && defaultPlace &&
                sectionRestored && splitRestored && searchRestored && assetRestored;
            restart.Detail = "saved by the close path at 1500x900 with the list at 700 px on Textures, then a second process opened the workspace: exit " + exit +
                ", " + (sizeRestored ? "window 1500x900" : "window size not restored") +
                ", " + (openingPage ? "section All Files" : "All Files opening page not shown") +
                ", " + (listCollapsed ? "list collapsed on All Files" : "list pane was not collapsed on All Files") +
                ", " + (navHidden ? "left navigation hidden" : "left navigation was visible") +
                ", " + (sixMenus ? "six top menus" : "top menus did not match the six current menus") +
                ", " + (defaultPlace ? "default place restored" : "default place not restored") +
                (exit == 0 ? "" : "; second process problems: " + ProbeProblems(output)) +
                "; a third process opened Textures: exit " + textureExit +
                ", " + (sectionRestored ? "section Textures" : "section not restored") +
                ", " + (splitRestored ? "list " + written.BrowserSplitWidth + " px" : "list width " + written.BrowserSplitWidth + " not restored") +
                " (asked " + asked + ", the split held " + held + " at save)" +
                (textureExit == 0 ? "" : "; second process problems: " + ProbeProblems(textureOutput)) +
                ", " + (searchRestored ? "search '" + queryWritten + "'" : "search '" + queryWritten + "' not restored") +
                ", " + (assetRestored ? "asset '" + written.AssetId + "'" : "asset '" + written.AssetId + "' not restored") +
                "; saved " + readBack + "; pictures: restart/probe-1500x900.png, restart/textures/probe-1500x900.png";
        }
        catch (Exception error)
        {
            restart.Passed = false;
            restart.Detail = "the layout could not be checked after a restart: " + error.Message;
        }
        finally
        {
            // The self-test uses the real preference folder, so the layout it had before this step is
            // put back byte for byte. A test run leaves no user state behind.
            try
            {
                if (layoutFile != null)
                {
                    if (layoutBefore != null) File.WriteAllBytes(layoutFile, layoutBefore);
                    else if (File.Exists(layoutFile)) File.Delete(layoutFile);
                }
            }
            catch (Exception) { }
            try
            {
                SetGridLayout(gridBefore);
                Size = sizeBefore;
                search.Text = "";
                if (sectionBefore != ActiveSection) OpenFamily(sectionBefore);
                Pump(500);
            }
            catch (Exception) { }
        }
        steps.Add(restart);
        return steps;
    }

    // The same window at a requested size, measured. Used by -ShellProbe so a layout change can be
    // checked in seconds without opening a window on the user's desktop.
    public string ShellProbeReport(int width, int height, string picture)
    {
        return ShellProbeReport(width, height, picture, false);
    }

    public string ShellProbeReport(int width, int height, string picture, bool dark)
    {
        if (dark != theme.IsDark) SetDarkMode(dark);
        // A probe may ask for a display scale, so a 150% screen is measured on a 100% desktop.
        // Every control is scaled by the same factor the display would apply; the window keeps the
        // logical size the product asks for.
        float scale = 1f;
        string scaleText = Environment.GetEnvironmentVariable("DQIX_PROBE_SCALE");
        if (!String.IsNullOrEmpty(scaleText))
        {
            float parsed;
            if (Single.TryParse(scaleText, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed) && parsed > 0) scale = parsed / 100f;
        }
        if (scale != 1f) { AutoScaleMode = AutoScaleMode.None; Scale(new SizeF(scale, scale)); }
        WindowState = FormWindowState.Normal;
        if (Environment.GetEnvironmentVariable("DQIX_PROBE_MIN") == "0") MinimumSize = Size.Empty;
        int pictureWidth = (int)Math.Round(width * scale), pictureHeight = (int)Math.Round(height * scale);
        Size = new Size(pictureWidth, pictureHeight);
        Pump(900);
        // A form may not grow past the desktop it sits on. When a scale was asked for, the window is
        // moved to the size the scale needs, so the picture is the size the user's screen would show.
        if (Width != pictureWidth || Height != pictureHeight)
        {
            SetWindowPos(Handle, IntPtr.Zero, Left, Top, pictureWidth, pictureHeight, 0x0004 | 0x0010);
            Pump(300);
        }
        // A probe may ask for a resize, so a window that grew or shrank into a size can be measured
        // against a window created at that size. A column or a pane that depends on the order of the
        // sizes the window has been through shows up here as a different number.
        string resizeProbe = Environment.GetEnvironmentVariable("DQIX_PROBE_RESIZE");
        if (!String.IsNullOrEmpty(resizeProbe))
        {
            string[] resizeParts = resizeProbe.Split('x');
            int resizeWidth, resizeHeight;
            if (resizeParts.Length == 2 && Int32.TryParse(resizeParts[0], out resizeWidth) && Int32.TryParse(resizeParts[1], out resizeHeight)
                && resizeWidth > 0 && resizeHeight > 0)
            {
                Size = new Size(resizeWidth, resizeHeight);
                Pump(1500);
            }
        }
        // A probe may ask for a section, so the same window can be measured on Textures and on Models.
        // The saved section is restored while the window is shown, so it is switched after the first pump.
        string probeSection = Environment.GetEnvironmentVariable("DQIX_PROBE_SECTION");
        if (!String.IsNullOrEmpty(probeSection) && probeSection != ActiveSection) { OpenFamily(probeSection); Pump(1200); }
        StringBuilder text = new StringBuilder();
        text.AppendLine("Window " + width + "x" + height + " at " + (int)Math.Round(scale * 100) + "% (picture " + Width + "x" + Height + ", client " + ClientSize.Width + "x" + ClientSize.Height + ")");
        text.AppendLine("  Navigation column " + navigationLayout.ColumnStyles[0].Width.ToString("0.0", CultureInfo.InvariantCulture) +
            ", control " + navigation.Width + "x" + navigation.Height + ", client " + navigation.ClientSize.Width + "x" + navigation.ClientSize.Height +
            ", content " + navigation.DisplayRectangle.Width + "x" + navigation.DisplayRectangle.Height +
            ", first row " + (navEntries.Count == 0 ? "none" : navEntries[0].Button.Width + "x" + navEntries[0].Button.Height));
        text.AppendLine("  Navigation visible: " + (navigation != null && navigation.Visible ? "yes" : "no"));
        List<string> topMenuNames = new List<string>();
        foreach (ToolStripItem item in mainMenu.Items) { ToolStripMenuItem menu = item as ToolStripMenuItem; if (menu != null) topMenuNames.Add(menu.Text.Replace("&", "")); }
        text.AppendLine("  Top menus: " + topMenuNames.Count + " (" + String.Join(", ", topMenuNames.ToArray()) + ")");
        text.AppendLine("  Scrollbars: vertical " + navigation.VerticalScroll.Visible + ", horizontal " + navigation.HorizontalScroll.Visible);
        NavEntry widest = null;
        foreach (NavEntry entry in navEntries) if (widest == null || entry.Button.Width > widest.Button.Width) widest = entry;
        text.AppendLine("  Widest row " + (widest == null ? "none" : widest.Label + " at " + widest.Button.Width + " px"));
        text.AppendLine("  Toolbar items " + mainToolbar.Controls.Count + ", toolbar height " + mainToolbar.Height + ", status area " + statusStrip.Height + " px");
        text.AppendLine("  List pane " + (browserSplit.Panel1Collapsed ? "collapsed" : browserSplit.Panel1.Width + " px") + ", inspector " + (browserSplit.Panel2Collapsed ? "collapsed" : browserSplit.Panel2.Width + " px"));
        if (!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("DQIX_PROBE_RESIZE")))
            text.AppendLine("  Split facts: settled " + panesSettled + ", asked " + browserSplitAsked + ", distance " +
                browserSplit.SplitterDistance + ", split " + browserSplit.Width);
        text.AppendLine("  Preview canvas " + nativeCanvas.Width + "x" + nativeCanvas.Height + " in a visible page of " +
            VisiblePageHeight() + " px, section " + ActiveSection);
        // What the restore put back, so a second process can prove the search and the chosen asset
        // came from the layout file rather than from this window's memory.
        text.AppendLine("  Restored place: search '" + (search.Text ?? "") + "', asset '" + (InspectedAssetId ?? "") + "'");
        // Where the frames land in the picture, so a light edge can be named to its control.
        Point origin = Bounds.Location;
        Point tabsScreen = inspectorTabs.PointToScreen(Point.Empty);
        Point canvasScreen = nativeCanvas.PointToScreen(Point.Empty);
        text.AppendLine("  Frames: tabs " + inspectorTabs.GetType().Name + " at y=" + (tabsScreen.Y - origin.Y) + " h=" + inspectorTabs.Height +
            " display " + (inspectorTabs.DisplayRectangle.Y + tabsScreen.Y - origin.Y) + "+" + inspectorTabs.DisplayRectangle.Height +
            ", canvas " + nativeCanvas.GetType().Name + " at y=" + (canvasScreen.Y - origin.Y) + " h=" + nativeCanvas.Height);
        // F-20: the tick and its export, driven without a mouse. A failed assertion lands in the
        // Problems line, which is also what makes the probe process return 1.
        List<string> tickFailures = new List<string>();
        string tickFolder = Environment.GetEnvironmentVariable("DQIX_PROBE_F20");
        if (!String.IsNullOrEmpty(tickFolder)) ProbeTickTest(text, tickFolder, tickFailures);
        string layoutProblems = ShellLayoutProblems();
        if (tickFailures.Count > 0)
            layoutProblems = (layoutProblems == "no clipping found" ? "" : layoutProblems + "; ") + String.Join("; ", tickFailures.ToArray());
        if (AllFilesBrowser != null)
            text.AppendLine("  All Files status: " + AllFilesBrowser.StatusText + " | build offer " + AllFilesBrowser.BuildInventoryVisible);
        text.AppendLine("  Problems: " + layoutProblems);
        string filterProbe = Environment.GetEnvironmentVariable("DQIX_PROBE_FILTER");
        if (!String.IsNullOrEmpty(filterProbe)) ProbeFilterTest(text, filterProbe, picture);
        if (Environment.GetEnvironmentVariable("DQIX_PROBE_DUMP") == "1") DumpProbeTree(text);
        if (!String.IsNullOrEmpty(picture)) Capture(picture);
        return text.ToString();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    // The named controls and their rectangles, so a layout problem can be pointed at a control
    // instead of guessed from a picture. Off unless DQIX_PROBE_DUMP=1.
    void DumpProbeTree(StringBuilder text)
    {
        DumpProbeControl(text, this, 0);
    }

    void DumpProbeControl(StringBuilder text, Control parent, int depth)
    {
        foreach (Control child in parent.Controls)
        {
            if (!String.IsNullOrEmpty(child.Name))
            {
                Rectangle screen = child.RectangleToScreen(child.ClientRectangle);
                text.AppendLine("  Control " + new string(' ', Math.Min(depth, 12)) + child.GetType().Name + " '" + child.Name +
                    "' at " + screen.X + "," + screen.Y + " " + child.Width + "x" + child.Height +
                    " visible " + child.Visible + " enabled " + child.Enabled +
                    " parent " + (child.Parent == null ? "none" : child.Parent.Name) +
                    (child is FlowLayoutPanel ? " wrap " + ((FlowLayoutPanel)child).WrapContents : ""));
            }
            if (depth < 14) DumpProbeControl(text, child, depth + 1);
        }
    }

    // The rectangle of the preview canvas a user can actually see: inside its page, inside the tab
    // control's display area, and inside this window.
    Rectangle VisiblePreviewRect()
    {
        if (nativeCanvas == null || nativeCanvas.IsDisposed) return Rectangle.Empty;
        Control page = nativeCanvas.Parent;
        while (page != null && !(page is TabPage)) page = page.Parent;
        Rectangle shown = nativeCanvas.RectangleToScreen(nativeCanvas.ClientRectangle);
        if (page != null) shown = Rectangle.Intersect(shown, page.RectangleToScreen(page.ClientRectangle));
        TabControl tabs = page == null ? null : page.Parent as TabControl;
        if (tabs != null) shown = Rectangle.Intersect(shown, tabs.RectangleToScreen(tabs.DisplayRectangle));
        shown = Rectangle.Intersect(shown, RectangleToScreen(ClientRectangle));
        return shown;
    }

    int VisiblePreviewHeight()
    {
        Rectangle shown = VisiblePreviewRect();
        return shown.IsEmpty ? 0 : shown.Height;
    }

    // The height of the preview's page that is in sight. A page pushed behind the action bar or past
    // the tab control's edge reports less here than its own Height.
    int VisiblePageHeight()
    {
        if (nativeCanvas == null || nativeCanvas.IsDisposed) return 0;
        Control page = nativeCanvas.Parent;
        while (page != null && !(page is TabPage)) page = page.Parent;
        if (page == null || !page.Visible) return 0;
        Rectangle shown = page.RectangleToScreen(page.ClientRectangle);
        TabControl tabs = page.Parent as TabControl;
        if (tabs != null) shown = Rectangle.Intersect(shown, tabs.RectangleToScreen(tabs.DisplayRectangle));
        shown = Rectangle.Intersect(shown, RectangleToScreen(ClientRectangle));
        return shown.IsEmpty ? 0 : shown.Height;
    }

    // What a user would call clipped: a navigation row wider than its column, a scrollbar competing
    // with the labels, an inspector too narrow to read, or a preview with no height.
    string ShellLayoutProblems()
    {
        List<string> problems = new List<string>();
        if (navigation != null && navigation.Visible)
        {
            if (navigation.HorizontalScroll.Visible)
                problems.Add("the navigation has a horizontal scrollbar (content " + navigation.DisplayRectangle.Width +
                    ", client " + navigation.ClientSize.Width + ", vertical " + navigation.VerticalScroll.Visible + ")");
            foreach (NavEntry entry in navEntries)
                if (entry.Button.Width > navigation.ClientSize.Width) problems.Add(entry.Label + " is wider than the navigation column");
        }
        if (browserSplit != null && !browserSplit.Panel2Collapsed && browserSplit.Panel2.Width > 0 && browserSplit.Panel2.Width < 300)
            problems.Add("the inspector is " + browserSplit.Panel2.Width + " px wide");
        if (activeSection == 0 && nativeCanvas != null && !browserSplit.Panel2Collapsed)
        {
            // The canvas reports its own height even when the page that holds it is mostly off screen,
            // behind the action bar or scrolled. This asks how much of the page a user can see, and how
            // much of the canvas is inside that, so a 160 px canvas in a hidden place does not pass.
            int preview = VisiblePreviewHeight();
            if (preview < 160)
                problems.Add("only " + preview + " px of the texture preview is on screen (canvas " +
                    nativeCanvas.Height + " px tall, page " + VisiblePageHeight() + " px)");
        }
        if (statusStrip != null)
        {
            int statusTextHeight = TextRenderer.MeasureText("Ag", statusStrip.Font ?? Font).Height;
            if (statusStrip.Height <= 0) problems.Add("the status area has no height");
            else if (statusStrip.Height < statusTextHeight + 4) problems.Add("the status area is " + statusStrip.Height + " px tall for text that needs " + (statusTextHeight + 4) + " px");
            else if (statusMirror != null && statusMirror.GetPreferredSize(Size.Empty).Height > statusStrip.Height) problems.Add("the status text is clipped by the status area");
        }
        if (sharedFilters != null)
            foreach (Control child in sharedFilters.Controls)
                if (child.Visible && child.Right > sharedFilters.ClientSize.Width + 1)
                    problems.Add("the filter row cuts off " + (String.IsNullOrEmpty(child.Text) ? child.Name : child.Text));
        if (mainToolbar != null)
            foreach (Control child in mainToolbar.Controls)
                if (child.Visible && (child.Right > mainToolbar.ClientSize.Width + 1 || child.Bottom > mainToolbar.ClientSize.Height + 1))
                    problems.Add("the toolbar row cuts off " + (String.IsNullOrEmpty(child.Text) ? child.Name : child.Text));
        Control modelStatus = Controls.Find("ModelStatus", true).Length == 0 ? null : Controls.Find("ModelStatus", true)[0];
        if (modelStatus != null && modelStatus.Visible && modelStatus.Height <= 0) problems.Add("the model status line has no height");
        return problems.Count == 0 ? "no clipping found" : String.Join("; ", problems.ToArray());
    }

    // Waits for the map panel to publish a picture or to report why it has none. Returns an empty
    // string when the picture arrived, and the panel's own sentence when the decode failed or the bound
    // ran out. A panel that reports a failure ends the wait at once, so a missing tool is named in
    // seconds instead of after a long wait.
    string WaitForMapPanel(int timeoutMilliseconds)
    {
        DateTime end = DateTime.UtcNow.AddMilliseconds(timeoutMilliseconds);
        while (DateTime.UtcNow < end)
        {
            if (MapView.Ready) return "";
            if (MapView.Failed) return MapView.LastError;
            Application.DoEvents();
            System.Threading.Thread.Sleep(50);
        }
        if (MapView.Ready) return "";
        return MapView.Failed ? MapView.LastError
            : "the map view reported neither a picture nor an error within " + (timeoutMilliseconds / 1000).ToString(CultureInfo.InvariantCulture) +
                " s; its line says: " + MapView.StatusLine;
    }

    // A picture of the whole window on the Maps tab, after the default layout gives the map view room.
    // This is the picture a user would see on a fresh start, not a picture of the panel alone.
    SelfTestStep WindowLayoutStep(string screenshotDirectory)
    {
        SelfTestStep step = new SelfTestStep { Panel = "Window layout" };
        Control[] found = Controls.Find("InspectorTabs", true);
        TabControl pages = found.Length > 0 ? found[0] as TabControl : null;
        if (pages != null) foreach (TabPage candidate in pages.TabPages) if (candidate.Name == "MapTab") { pages.SelectedTab = candidate; break; }
        Pump(900);
        ArrangeDefaultPanes();
        PerformLayout();
        Pump(900);
        // Measured through the splitter, so a panel left undocked by an earlier picture cannot pass.
        int mapPane = mapSplit == null ? 0 : mapSplit.Panel2.Height;
        int inspectorPane = browserSplit == null ? 0 : browserSplit.Panel2.Width;
        string picture = Path.Combine(screenshotDirectory, "10-window-layout.png");
        Capture(picture);
        step.Passed = mapPane >= 150 && MapView != null && MapView.Parent == mapSplit.Panel2;
        step.Detail = "map view " + mapPane.ToString(CultureInfo.InvariantCulture) + " px tall, inspector " +
            inspectorPane.ToString(CultureInfo.InvariantCulture) + " px wide; picture: " + picture;
        return step;
    }

    // The map panel's own lines, photographed: the standing line that says collision is not decoded, the
    // line after a good export, and the line a second export into the same folder gets.
    SelfTestStep MapExportSteps(string screenshotDirectory)
    {
        SelfTestStep step = new SelfTestStep { Panel = "Map geometry export" };
        if (MapView == null) { step.Detail = "the map panel is not present in this window"; return step; }
        Control[] found = Controls.Find("InspectorTabs", true);
        TabControl pages = found.Length > 0 ? found[0] as TabControl : null;
        if (pages != null) foreach (TabPage candidate in pages.TabPages) if (candidate.Name == "MapTab") { pages.SelectedTab = candidate; break; }
        Pump(1200);
        // The same default layout a user gets: map list on top, map view with its export lines below.
        ArrangeDefaultPanes();
        MapView.Visible = true;
        PerformLayout(); Pump(700);
        string mapError = "";
        int maps = MapView.MapCount;
        string standing = MapView.StatusLine;
        if (!CaptureMapPanel(Path.Combine(screenshotDirectory, "07-maps-standing.png"))) Capture(Path.Combine(screenshotDirectory, "07-maps-standing.png"));
        if (!MapView.Ready)
        {
            Control[] pickers = MapView.Controls.Find("MapId", true);
            ComboBox picker = pickers.Length > 0 ? pickers[0] as ComboBox : null;
            // The picker fills from the workspace when the panel is made, so its count is known now. A
            // panel with no map ids cannot draw one, and that is reported instead of waited for.
            if (picker == null || picker.Items.Count == 0)
                mapError = "the map panel lists no map ids, so there is nothing to draw; its line says: " + MapView.StatusLine;
            else
            {
                picker.SelectedIndex = 0;
                // The panel draws on its own worker and reports either a picture or the reason it has none.
                // This waits for either, so a decode that fails is named at once instead of after a timeout.
                mapError = WaitForMapPanel(120000);
                // A chosen id that cannot be decoded may still leave a known map to try. The panel's own
                // sentence for the failed one is kept only when this second attempt succeeds, so the row
                // names the last thing that went wrong.
                if (!MapView.Ready)
                {
                    string firstError = mapError;
                    mapError = "";
                    try { MapView.Start("B01M05"); } catch (Exception error) { mapError = "starting B01M05 failed: " + error.Message; }
                    if (mapError.Length == 0) mapError = WaitForMapPanel(120000);
                    if (MapView.Ready) mapError = "";
                    else if (firstError.Length > 0 && mapError.Length == 0) mapError = firstError;
                }
            }
        }
        // Outside the workspace on purpose: the export guards refuse a destination inside the ROM, the data
        // workspace, the application folder or a prepared build, and the self-test must meet that guard the
        // way a user does. The folder is created, named on the report line, and holds what the export wrote.
        string tempBase = Path.GetTempPath();
        foreach (string protectedRoot in DqixExportRules.ProtectedRoots())
            if (Dqix.Working.WorkspaceLocator.IsInside(tempBase, protectedRoot))
            {
                tempBase = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DQIXAssetExplorer", "self-test");
                break;
            }
        string folder = Path.Combine(tempBase, "dqix-selftest-map-export-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(folder);
        string success = "";
        string refusal = "";
        if (MapView.Ready)
        {
            try { MapView.ExportGeometryTo(folder); success = MapView.StatusLine; }
            catch (Exception error) { success = "export failed: " + error.Message; }
            if (!CaptureMapPanel(Path.Combine(screenshotDirectory, "08-maps-export.png"))) Capture(Path.Combine(screenshotDirectory, "08-maps-export.png"));
            try { MapView.ExportGeometryTo(folder); refusal = "the second export into the same folder was allowed"; }
            catch (Exception error) { refusal = error.Message; }
            if (!CaptureMapPanel(Path.Combine(screenshotDirectory, "09-maps-refusal.png"))) Capture(Path.Combine(screenshotDirectory, "09-maps-refusal.png"));
        }
        List<string> files = new List<string>();
        foreach (string path in Directory.GetFiles(folder)) files.Add(Path.GetFileName(path) + " (" + new FileInfo(path).Length.ToString("N0", CultureInfo.InvariantCulture) + " bytes)");
        files.Sort(StringComparer.Ordinal);
        string wrote = files.Count == 0 ? "nothing" : String.Join(", ", files.ToArray());
        step.Passed = MapView.Ready && standing.Contains("collision") && success.StartsWith("Exported") && refusal.Contains("already holds");
        // The folder exists only for this capture. Remove it after the file list is recorded so a
        // self-test run leaves no temporary export folder behind.
        string cleanup;
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            cleanup = "removed after capture";
        }
        catch (Exception error) { cleanup = "left at " + folder + " (" + error.Message + ")"; }
        step.Detail = (MapView.Ready ? "map " + MapView.CurrentMap + "; " : "no map loaded; " + maps.ToString(CultureInfo.InvariantCulture) + " map(s) listed; status: " + MapView.StatusLine + (mapError.Length > 0 ? " | start error: " + mapError : "") + "; ") + "standing: " + standing + " | export: " + success + " | again: " + refusal +
            " | wrote into " + folder + ": " + wrote + " | cleanup: " + cleanup;
        return step;
    }

    // Without -Model there is nothing to open, so the step is named as skipped with its reason. A bare
    // run is a serviceable run, but the model path is not proven by it.
    SelfTestStep ModelStep(string file, string modelPath)
    {
        SelfTestStep step = ModelStepBody(file, modelPath);
        if (String.IsNullOrEmpty(modelPath) || !File.Exists(modelPath))
        {
            step.Skipped = true;
            step.Passed = false;
            step.Detail = (String.IsNullOrEmpty(modelPath)
                ? "not run: no -Model argument was given, so the tab opened no model"
                : "not run: -Model file not found: " + modelPath) + "; " + step.Detail;
        }
        return step;
    }

    // The Models tab, and the texture binding it got: parts drawn, parts with a texture, and the panel's own
    // status line. Passing here means the tab path bound a texture, not only the helper API.
    SelfTestStep ModelStepBody(string file, string modelPath)
    {
        SelfTestStep step = new SelfTestStep { Panel = "Models (texture binding)" };
        if (ModelBrowser == null) { try { EnsureModels(); } catch (Exception error) { step.Detail = "the model panel did not start: " + error.Message; return step; } }
        if (ModelBrowser == null) { step.Detail = "the model panel is not present in this window"; return step; }
        Control[] found = Controls.Find("InspectorTabs", true);
        TabControl pages = found.Length > 0 ? found[0] as TabControl : null;
        TabPage page = null;
        if (pages != null) foreach (TabPage candidate in pages.TabPages) if (candidate.Name == "ModelTab") page = candidate;
        if (page == null) { step.Detail = "the Models tab is not present in this window"; return step; }
        // The same entry a user takes: it opens the Models section, ensures the panel, and tells the panel
        // to load. Selecting the tab alone left the index unstarted, and the wait below then had nothing
        // to arrive.
        OpenModels();
        pages.SelectedTab = page;
        // Wait for the build to end, not for a short clock: a cold rebuild of a moved build takes minutes.
        // A failed build ends the wait at once with its own error text; the long bound only guards a
        // worker that never returns.
        if (!PumpUntil(delegate { return ModelBrowser.IndexReady || ModelBrowser.IndexFailed; }, 900000, "the model index to finish")) { step.Detail = "the model index did not finish"; return step; }
        if (!ModelBrowser.IndexReady) { step.Detail = "the model index failed: " + (ModelBrowser.LastError ?? "no error text"); return step; }
        // Nothing to preview without -Model. Waiting here asked the panel for a result it was never told to
        // make, and the wait then ran out on a run that had asked for no model. ModelStep reports the row
        // as skipped and says why.
        if (String.IsNullOrEmpty(modelPath) || !File.Exists(modelPath))
        {
            step.Detail = "the Models tab opened and the index finished (" + ModelBrowser.IndexSource + ", " +
                ModelBrowser.VisibleContextCount.ToString(CultureInfo.InvariantCulture) + " entries); no -Model was given";
            return step;
        }
        // No whole-window picture of the Models tab: three runs stopped on one, waiting for a paint
        // that never came back. The picture is skipped and the row below says so, because a hung run
        // is worse than a missing picture and the Models workspace is photographed on its own later.
        string pictureSkip = "picture: skipped - a whole-window picture of the Models tab can hang the run";
        string opened = "";
        if (!String.IsNullOrEmpty(modelPath) && File.Exists(modelPath))
        {
            try { opened = ModelBrowser.OpenLooseModel(modelPath); }
            catch (Exception error) { step.Detail = "opening " + Path.GetFileName(modelPath) + " failed: " + error.Message; return step; }
        }
        bool ready = PumpUntil(delegate { return ModelBrowser.CurrentResult != null && !ModelBrowser.IsBusy; }, 120000, "the model preview to finish");
        DqixModelResult result = ModelBrowser.CurrentResult;
        int parts = ModelBrowser.SceneMaterialCount;
        int textured = result == null ? 0 : result.TexturedMaterials;
        string status = ModelBrowser.StatusText;
        // The 3D render on its own, so the bound texture is visible and not only reported in text.
        string render = "";
        if (ready && textured > 0)
        {
            try
            {
                string written = ModelBrowser.CapturePreview("model-render.png");
                if (!String.IsNullOrEmpty(written) && File.Exists(written))
                {
                    render = Path.Combine(Path.GetDirectoryName(file), "06-models-render.png");
                    File.Copy(written, render, true);
                }
            }
            catch (Exception error) { render = "render not saved: " + error.Message; }
        }
        int flat = result == null ? 0 : result.FlatColorMaterials;
        // A loose export model carries no TEX0 of its own, so its folder holds no NSBTX and there is no
        // texture to bind. That is not a fault of the app and not a pass either: the row is named with
        // what the source lacks. A model whose folder does hold a texture keeps the strict rule below,
        // so a real binding failure still fails.
        bool textureInSource = false;
        try
        {
            string folder = Path.GetDirectoryName(modelPath);
            textureInSource = !String.IsNullOrEmpty(folder) && File.Exists(modelPath) &&
                Directory.GetFiles(folder, "*.nsbtx", SearchOption.TopDirectoryOnly).Length > 0;
        }
        catch (Exception) { }
        if (ready && result != null && !textureInSource && parts > 0 && textured == 0)
        {
            string asked = "";
            if (result.Mesh != null && result.Mesh.Parts != null)
            {
                List<string> names = new List<string>();
                foreach (DqixModelPart part in result.Mesh.Parts)
                {
                    string name = String.IsNullOrEmpty(part.MaterialName) ? "an unnamed material" : part.MaterialName;
                    if (names.Contains(name)) continue;
                    names.Add(name);
                    if (names.Count == 4) break;
                }
                asked = String.Join(", ", names.ToArray());
            }
            step.Skipped = true;
            step.Detail = "no texture present in the source: " + Path.GetFileName(modelPath) + " opened and drew " +
                parts.ToString(CultureInfo.InvariantCulture) + " part(s), but its folder holds no NSBTX, so " +
                textured.ToString(CultureInfo.InvariantCulture) + " of them could bind a texture; the materials ask for " +
                (String.IsNullOrEmpty(asked) ? "a texture the source does not hold" : asked) +
                ". The texture work was not skipped: there is nothing in this source to bind. status: " +
                (status.Length > 120 ? status.Substring(0, 120) + "..." : status) + "; " + pictureSkip;
            return step;
        }
        step.Passed = ready && textured > 0;
        step.Detail = (opened.Length > 0 ? "opened " + Path.GetFileName(modelPath) + "; " : "") + parts.ToString(CultureInfo.InvariantCulture) +
            " part(s), " + textured.ToString(CultureInfo.InvariantCulture) + " with a texture, " +
            flat.ToString(CultureInfo.InvariantCulture) + " flat; status: " +
            (status.Length > 160 ? status.Substring(0, 160) + "..." : status) + (render.Length > 0 ? "; render: " + render : "") + "; index: " + ModelBrowser.IndexNote + "; list: " + ModelBrowser.MatchingContextCount.ToString(CultureInfo.InvariantCulture) + " model file(s); " + pictureSkip;
        return step;
    }

    SelfTestStep PanelStep(string label, string tabName, string file)
    {
        SelfTestStep step = new SelfTestStep { Panel = label };
        Control[] found = Controls.Find("InspectorTabs", true);
        TabControl pages = found.Length > 0 ? found[0] as TabControl : null;
        if (pages == null) { step.Detail = "no panel tabs in this window"; return step; }
        TabPage page = null;
        foreach (TabPage candidate in pages.TabPages) if (candidate.Name == tabName) page = candidate;
        if (page == null)
        {
            step.Detail = "panel is not present in this window";
            return step;
        }
        // Through the real navigation, so the heading and the navigation column name this panel and
        // not the one that was open before it.
        if (tabName == "MapTab") OpenFamily("Maps");
        else if (tabName == "AllFilesTab") OpenFamily("All Files");
        pages.SelectedTab = page;
        Pump(2500);
        int rows = RowCount(page);
        string line = FirstText(page);
        bool drewSomething = Capture(file);
        // A list panel must hold rows and a real drawing; a blank picture is not a pass.
        step.Passed = drewSomething && (rows > 0 || line.Length > 0);
        step.Detail = (rows > 0 ? rows.ToString(CultureInfo.InvariantCulture) + " row(s) drawn" : "list drawn") +
            (line.Length > 0 ? "; " + (line.Length > 90 ? line.Substring(0, 90) + "..." : line) : "") +
            (drewSomething ? "" : "; the panel drew nothing");
        return step;
    }

    /// <summary>
    /// The audio panel, plus the facts a user asks for: streams, the instrument banks and the length
    /// of the first sound. It also proves that a selection change stops preview playback.
    /// </summary>
    SelfTestStep AudioStep(string file)
    {
        SelfTestStep step = new SelfTestStep { Panel = "Audio" };
        Control[] found = Controls.Find("InspectorTabs", true);
        TabControl pages = found.Length > 0 ? found[0] as TabControl : null;
        TabPage page = null;
        if (pages != null) foreach (TabPage candidate in pages.TabPages) if (candidate.Name == "AudioTab") page = candidate;
        if (page == null || AudioBrowser == null) { step.Detail = "panel is not present in this window"; return step; }
        // Through the real navigation, so the heading, the navigation column and the panel agree in
        // the picture, exactly as they do when a user clicks Audio.
        OpenFamily("Audio");
        pages.SelectedTab = page;
        AudioBrowser.SelectFirstEntry();
        Pump(1200);
        AudioBrowser.SelectFirstPart();
        Pump(600);
        string part = AudioBrowser.SelectedPartLabel;
        string detail = AudioBrowser.EntryCount.ToString(CultureInfo.InvariantCulture) + " archive(s); " +
            AudioBrowser.StreamCount.ToString(CultureInfo.InvariantCulture) + " stream(s), " +
            AudioBrowser.SampleCount.ToString(CultureInfo.InvariantCulture) + " sample(s), " +
            AudioBrowser.BankCount.ToString(CultureInfo.InvariantCulture) + " bank(s)";
        if (!String.IsNullOrEmpty(part)) detail += "; first: " + part;
        string banks = AudioBrowser.BankSummary();
        if (!String.IsNullOrEmpty(banks)) detail += "; banks: " + (banks.Length > 120 ? banks.Substring(0, 120) + "..." : banks);
        bool ready = false;
        try
        {
            byte[] wav = AudioBrowser.SelectedWav();
            ready = DqixAudioPreviewSession.ValidatePcmWav(wav).Success;
            detail += ready ? "; decoded PCM WAV ready" : "; WAV decode refused";
        }
        catch (Exception error) { detail += "; no playable selection: " + error.Message; }
        // A new selection must leave no audio behind.
        AudioBrowser.SelectFirstPart();
        Pump(300);
        if (AudioBrowser.IsPlaying) { detail += "; playback still running after a selection change"; ready = false; }
        else detail += "; no preview playing after a selection change";
        step.Passed = ready;
        step.Detail = detail;
        Capture(file);
        return step;
    }

    // The page rows a user counts: tiles when the gallery is showing, grid rows otherwise.
    int PageRowCount()
    {
        if (tileGallery.Visible) return tileGallery.Items.Count;
        if (grid.Visible) return grid.Rows.Count;
        return 0;
    }

    // F-16: each catalogue filter is driven through its own box, which fires the same event a
    // click on an entry fires. The value is picked from the box's own items, and the rows before
    // and after are printed with the page and the catalogue denominator. A filter that is enabled
    // and leaves the count unchanged is the failure this reports.
    void ProbeFilterTest(StringBuilder text, string which, string picture)
    {
        if (activeSection > 1) { text.AppendLine("  Filter test: section " + ActiveSection + " does not show the catalogue filters"); return; }
        string[] names = { "Category", "Subcategory", "Source" };
        ComboBox[] boxes = { category, subcategory, sourceFilter };
        string original = search.Text;
        search.Text = "";
        for (int i = 0; i < boxes.Length; i++) if (boxes[i].Items.Count > 0) boxes[i].SelectedIndex = 0;
        Pump(500);
        for (int i = 0; i < names.Length; i++)
        {
            if (!String.Equals(which, "all", StringComparison.OrdinalIgnoreCase) &&
                !String.Equals(which, names[i], StringComparison.OrdinalIgnoreCase)) continue;
            ComboBox box = boxes[i];
            int beforeRows = MatchCount, beforePage = PageRowCount();
            if (box.Items.Count <= 1)
            {
                text.AppendLine("  Filter " + names[i] + ": no values; box items " + box.Items.Count + "; catalog rows " + beforeRows);
                continue;
            }
            // The value is chosen from the filter itself, and the smallest one, so the page rows
            // change as well as the catalogue rows. The test states a value the box offers.
            int chosen = -1;
            int chosenRows = Int32.MaxValue;
            for (int k = 1; k < box.Items.Count; k++)
            {
                string candidate = (string)box.Items[k];
                int count = names[i] == "Category" ? (BrowsingSprites ? library.FilterSprites("", candidate, "", "").Count : library.Filter("", candidate, "", "").Count)
                    : names[i] == "Subcategory" ? (BrowsingSprites ? library.FilterSprites("", "", candidate, "").Count : library.Filter("", "", candidate, "").Count)
                    : (BrowsingSprites ? library.FilterSprites("", "", "", candidate).Count : library.Filter("", "", "", candidate).Count);
                if (count > 0 && count <= PageSize) { chosen = k; chosenRows = count; break; }
                if (count > 0 && chosen < 0) { chosen = k; chosenRows = count; }
            }
            if (chosen < 0)
            {
                text.AppendLine("  Filter " + names[i] + ": " + (box.Items.Count - 1) + " value(s); none changed catalog rows " + beforeRows);
                continue;
            }
            box.SelectedIndex = chosen;
            Pump(500);
            text.AppendLine("  Filter " + names[i] + ": value \"" + box.SelectedItem + "\"; catalog rows " + beforeRows + " -> " + MatchCount +
                " (" + chosenRows + " by the catalogue); page rows " + beforePage + " -> " + PageRowCount());
            text.AppendLine("    status: " + status.Text);
            if (!String.IsNullOrEmpty(picture)) Capture(picture.Replace(".png", "-" + names[i] + ".png"));
            box.SelectedIndex = 0;
            Pump(300);
        }
        search.Text = original;
    }
    // F-20: the export tick without a mouse. Focus the tile grid, send three Space presses as the
    // control's own window messages, read the count a mouse click changes, then find one ticked row
    // through UI Automation, toggle it, and export. Every number is read from a label or from disk.
    void ProbeTickTest(StringBuilder text, string folder, List<string> failures)
    {
        text.AppendLine("  Tick test (F-20): keyboard and UI Automation, no mouse; folder " + folder);
        Directory.CreateDirectory(folder);
        if (activeSection != 0) Guard(delegate { OpenFamily("Textures"); });
        Pump(500);
        SetGridLayout(true);
        Pump(800);
        tileGallery.Select();
        Pump(400);
        text.AppendLine("    grid focus: " + (tileGallery.Focused ? "focused" : "not focused") +
            "; rows " + tileGallery.Items.Count + "; ticks shown " + tileGallery.ShowChecks);
        if (!tileGallery.Focused) failures.Add("the tile grid did not take focus");
        if (tileGallery.Items.Count < 3)
        {
            failures.Add("the page has " + tileGallery.Items.Count + " row(s), fewer than three");
            return;
        }
        // First Down selects row 0, and each later Down moves one full row down.
        SendKey(Keys.Down); SendKey(Keys.Space);
        SendKey(Keys.Down); SendKey(Keys.Space);
        SendKey(Keys.Down); SendKey(Keys.Space);
        Pump(600);
        int keyboardCount = TickCount();
        text.AppendLine("    keyboard: Down, Space x3; label \"" + selectionStatus.Text + "\"; ticks " + keyboardCount);
        if (keyboardCount != 3) failures.Add("Space left " + keyboardCount + " row(s) ticked, not 3");

        // One ticked row is read and toggled through the accessibility tree the control publishes,
        // which is the tree UI Automation wraps. The row names itself, says whether it is on, and
        // its default action is the toggle, so a screen reader can read and change it without a mouse.
        AccessibleObject own = tileGallery.AccessibilityObject;
        AccessibleObject target = null;
        for (int i = 0; i < own.GetChildCount(); i++)
        {
            AccessibleObject child = own.GetChild(i);
            bool on = (child.State & AccessibleStates.Checked) == AccessibleStates.Checked;
            if (target == null && on) target = child;
        }
        if (target == null) { failures.Add("the accessibility tree shows no ticked row"); return; }
        text.AppendLine("    accessible row: \"" + target.Name + "\", role " + target.Role + ", state " + target.State +
            ", action \"" + target.DefaultAction + "\", rows " + own.GetChildCount());
        target.DoDefaultAction();
        Pump(600);
        int afterToggle = TickCount();
        text.AppendLine("    accessible toggle: default action on that row; label \"" + selectionStatus.Text + "\"; ticks " + afterToggle);
        if (afterToggle != 2) failures.Add("the accessible toggle left " + afterToggle + " row(s) ticked, not 2");

        // One ticked row is inspected so the preview export has a picture, then the preview export
        // runs with a fixed path (the folder the dialog would return) and the files are measured.
        DqixTileItem ticked = null;
        foreach (DqixTileItem candidate in tileGallery.Items) if (candidate.Checked) { ticked = candidate; break; }
        if (ticked == null) { failures.Add("no ticked texture to preview"); return; }
        ActivateTile(ticked);
        try { PumpUntil(delegate { return nativeCanvas.Image != null; }, 120000, "the preview image to appear"); }
        catch (TimeoutException) { }
        string previewFolder = Path.Combine(folder, "preview");
        Directory.CreateDirectory(previewFolder);
        string previewPath = "";
        try
        {
            List<string> roots = new List<string>(library.PreviewProtectedDirectories);
            if (savedSelections != null) roots.Add(savedSelections.SelectionDirectory);
            DqixPreviewExport.StillResult result = ExportTexturePreview(previewFolder, roots, 0, 0);
            previewPath = result.PngPath;
        }
        catch (Exception error) { failures.Add("Export preview failed: " + error.Message); }
        string[] previewFiles = Directory.GetFiles(previewFolder, "*", SearchOption.AllDirectories);
        long previewBytes = 0;
        bool previewOk = previewFiles.Length > 0;
        foreach (string file in previewFiles)
        {
            long length = new FileInfo(file).Length;
            previewBytes += length;
            if (length <= 0) previewOk = false;
        }
        text.AppendLine("    Export preview: " + previewFiles.Length + " file(s), " + previewBytes + " byte(s); " +
            (previewPath.Length > 0 ? previewPath : previewFolder));
        foreach (string file in previewFiles) text.AppendLine("      " + Path.GetFileName(file) + " " + new FileInfo(file).Length + " byte(s)");
        if (!previewOk) failures.Add("Export preview wrote no non-empty file");

        // The selected originals, the export the tick exists for.
        string selectedFolder = Path.Combine(folder, "selected");
        Directory.CreateDirectory(selectedFolder);
        try
        {
            BeginExport(selectedFolder);
            PumpUntil(delegate { return !exporting; }, 300000, "the export to finish");
        }
        catch (Exception error) { failures.Add("the selected export failed: " + error.Message); }
        string[] selectedFiles = Directory.GetFiles(selectedFolder, "*", SearchOption.AllDirectories);
        long selectedBytes = 0;
        bool selectedOk = selectedFiles.Length >= afterToggle && afterToggle > 0;
        foreach (string file in selectedFiles)
        {
            long length = new FileInfo(file).Length;
            selectedBytes += length;
            if (length <= 0) selectedOk = false;
        }
        text.AppendLine("    Export selected PNGs: " + selectedFiles.Length + " file(s), " + selectedBytes + " byte(s); status: " + status.Text);
        if (!selectedOk) failures.Add("the selected export wrote no non-empty PNG");
    }

    // The number in "Selected images: N", read from the label the page shows.
    int TickCount()
    {
        string label = selectionStatus.Text ?? "";
        int colon = label.LastIndexOf(':');
        int value;
        if (colon >= 0 && Int32.TryParse(label.Substring(colon + 1).Trim(), out value)) return value;
        return -1;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr window, int message, IntPtr first, IntPtr second);

    // A key delivered to the grid the way Windows delivers it: the control's own window messages.
    void SendKey(Keys key)
    {
        const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101;
        SendMessage(tileGallery.Handle, WM_KEYDOWN, (IntPtr)(int)key, IntPtr.Zero);
        SendMessage(tileGallery.Handle, WM_KEYUP, (IntPtr)(int)key, IntPtr.Zero);
        Application.DoEvents();
    }

    static int RowCount(Control root)



    {
        int rows = 0;
        foreach (Control child in root.Controls)
        {
            ListView list = child as ListView;
            if (list != null) rows += list.Items.Count;
            DataGridView view = child as DataGridView;
            if (view != null) rows += view.Rows.Count;
            TreeView tree = child as TreeView;
            if (tree != null) rows += tree.Nodes.Count;
            rows += RowCount(child);
        }
        return rows;
    }

    /// <summary>
    /// Saves a picture of the window and says whether it holds real drawing. A blank window is one
    /// colour over almost every pixel; a real one has many colours and a large minority that is not
    /// its background. The signature is what the self-test compares to prove a screen changed.
    /// </summary>
    // The Models tab can make a whole-window DrawToBitmap wait for ever once its list is full: the paint
    // it sends never comes back. This reads the pixels off the screen instead, which sends no paint
    // message at all, and says so when the window is not on screen.
    bool CaptureFromScreen(string path)
    {
        try
        {
            if (!Visible || WindowState == FormWindowState.Minimized) return false;
            Rectangle bounds = Bounds;
            if (bounds.Width < 200 || bounds.Height < 200) return false;
            using (var bitmap = new Bitmap(bounds.Width, bounds.Height))
            {
                using (Graphics graphics = Graphics.FromImage(bitmap))
                    graphics.CopyFromScreen(bounds.Left, bounds.Top, 0, 0, bounds.Size);
                bitmap.Save(path, ImageFormat.Png);
            }
            return true;
        }
        catch (Exception) { return false; }
    }
    bool Capture(string path) { string signature; return Capture(path, out signature); }

    bool Capture(string path, out string signature)
    {
        return CaptureCore(path, out signature, null);
    }

    // A forced paint (WM_PRINTCLIENT) can throw for a spinner whose theme handle will not open. The
    // picture is tried again with one spinner hidden at a time, and the spinner that lets the print
    // finish is named in the step detail. A skip is reported and is never counted as a pass.
    bool Capture(string path, List<string> skipped)
    {
        string signature;
        return CaptureCore(path, out signature, skipped);
    }

    bool CaptureCore(string path, out string signature, List<string> skipped)
    {
        signature = "";
        if (Width <= 0 || Height <= 0) return false;
        List<Control> all = new List<Control>();
        CollectControls(this, all);
        List<Control> spinners = new List<Control>();
        foreach (Control control in all)
            if (control is UpDownBase && control.Visible && control.IsHandleCreated) spinners.Add(control);
        string failure;
        try { bool drawn = DrawWindow(path); signature = pictureSignature; return drawn; }
        catch (Exception error) { failure = error.GetType().Name + ": " + error.Message; }
        foreach (Control control in spinners)
        {
            control.Visible = false;
            bool drawn;
            try { drawn = DrawWindow(path); }
            catch (Exception) { control.Visible = true; continue; }
            control.Visible = true;
            signature = pictureSignature;
            if (skipped != null) skipped.Add(ControlLabel(control) + " (paint failed: " + failure + ")");
            return drawn;
        }
        // A control with no window handle has nothing to print, so it is named rather than hidden.
        if (skipped != null)
            foreach (Control control in all)
                if (control.Visible && !control.IsHandleCreated) skipped.Add(ControlLabel(control) + " (no window handle)");
        throw new InvalidOperationException("The window picture failed, and hiding each spinner did not help: " + failure);
    }

    bool DrawWindow(string path)
    {
        using (Bitmap picture = new Bitmap(Width, Height))
        {
            DrawToBitmap(picture, new Rectangle(0, 0, Width, Height));
            picture.Save(path, ImageFormat.Png);
            pictureSignature = PictureSignature(picture);
            return HoldsDrawing(picture);
        }
    }

    static void CollectControls(Control root, List<Control> all)
    {
        foreach (Control child in root.Controls)
        {
            all.Add(child);
            CollectControls(child, all);
        }
    }

    static string ControlLabel(Control control)
    {
        string name = String.IsNullOrEmpty(control.Name) ? control.GetType().Name : control.Name;
        string text = control.Text == null ? "" : control.Text.Trim();
        return name + (text.Length > 0 && text.Length <= 40 ? " (\"" + text + "\")" : "");
    }

    /// <summary>True when the picture is not one flat colour over nearly every pixel.</summary>
    internal static bool HoldsDrawing(Bitmap picture)
    {
        if (picture == null || picture.Width <= 0 || picture.Height <= 0) return false;
        Dictionary<int, int> counts = new Dictionary<int, int>();
        int samples = 0, dominant = 0;
        for (int y = 0; y < picture.Height; y += 4)
            for (int x = 0; x < picture.Width; x += 4)
            {
                int colour = picture.GetPixel(x, y).ToArgb();
                int count;
                counts.TryGetValue(colour, out count);
                counts[colour] = count + 1;
                samples++;
                if (count + 1 > dominant) dominant = count + 1;
            }
        // A real window has dozens of colours, and its background covers well under 92% of it.
        return samples > 0 && counts.Count >= 24 && dominant * 100 / samples <= 92;
    }

    /// <summary>A stable fingerprint of what the picture holds, for "did this screen change".</summary>
    internal static string PictureSignature(Bitmap picture)
    {
        if (picture == null) return "";
        List<byte> data = new List<byte>();
        for (int y = 0; y < picture.Height; y += 8)
            for (int x = 0; x < picture.Width; x += 8)
            {
                Color colour = picture.GetPixel(x, y);
                data.Add(colour.R); data.Add(colour.G); data.Add(colour.B);
            }
        using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(data.ToArray())).Replace("-", "");
    }

    /// <summary>Saves a picture of one control. A drop-down menu is its own window, so the form's
    /// picture never shows it.</summary>
    // True when the picture was written and is not one flat colour. It used to need more than 16 colours,
    // which a 16x16 cell picture cannot have, so the row said "could not be saved" about a file that was
    // saved. The size and the pixel count are checked by the step that owns the picture.
    bool CaptureControl(Control control, string path)
    {
        if (control == null || control.Width <= 0 || control.Height <= 0) return false;
        using (Bitmap picture = new Bitmap(control.Width, control.Height))
        {
            control.DrawToBitmap(picture, new Rectangle(0, 0, control.Width, control.Height));
            picture.Save(path, ImageFormat.Png);
            if (!File.Exists(path)) return false;
            HashSet<int> colours = new HashSet<int>();
            for (int y = 0; y < picture.Height; y += 3)
                for (int x = 0; x < picture.Width; x += 3)
                {
                    colours.Add(picture.GetPixel(x, y).ToArgb());
                    if (colours.Count > 1) return true;
                }
            return colours.Count > 1;
        }
    }

    /// <summary>The first real line of text a panel shows, as proof that it wrote its own labels.</summary>
    static string FirstText(Control root)
    {
        foreach (Control child in root.Controls)
        {
            Label label = child as Label;
            if (label != null && label.Text != null && label.Text.Trim().Length > 12) return label.Text.Trim();
            string deeper = FirstText(child);
            if (deeper.Length > 0) return deeper;
        }
        return "";
    }

    /// <summary>
    /// Gives the inspector and the map view the room they need on a fresh window. Called when the window
    /// is first shown and by the self-test, so a user and a test see the same layout.
    /// </summary>
    internal void ArrangeDefaultPanes()
    {
        try
        {
            if (browserSplit != null && browserSplit.Width > 700 && !browserSplit.Panel2Collapsed)
            {
                browserSplit.Panel1MinSize = 350; browserSplit.Panel2MinSize = 320;
                // The preview gets half the width by default: the list needs one readable column of
                // thumbnails, and the picture is the reason the window is open.
                int wanted = Math.Max(360, Math.Min(browserSplit.Width - 380, browserSplit.Width * 48 / 100));
                // The default split is this code's own layout, not a width the user chose, so it
                // never becomes the remembered ask.
                if (wanted > browserSplit.Panel1MinSize && wanted < browserSplit.Width - 20)
                {
                    placingSplitter = true;
                    try { browserSplit.SplitterDistance = wanted; }
                    finally { placingSplitter = false; }
                }
            }
        }
        catch (Exception) { }
        try
        {
            if (mapSplit != null && mapSplit.Height > 300 && !mapSplit.Panel2Collapsed)
            {
                mapSplit.Panel1MinSize = 160; mapSplit.Panel2MinSize = 160;
                int wanted = Math.Max(160, mapSplit.Height * 40 / 100);
                if (wanted < mapSplit.Height - 20) mapSplit.SplitterDistance = wanted;
            }
        }
        catch (Exception) { }
    }

    // A picture of the map panel at a readable size. The panel lives under a splitter that a fresh window
    // leaves collapsed, so it is undocked and given a fixed size first; the export status line is at its
    // bottom and must be readable in the picture.
    bool CaptureMapPanel(string file)
    {
        if (MapView == null) return false;
        // Taking the panel out of its splitter is the only way to draw it at a readable size here, so its
        // dock, bounds and visibility go back afterwards. The window picture that follows must show the
        // real layout, not a panel left floating over the tab.
        DockStyle dock = MapView.Dock;
        Rectangle bounds = MapView.Bounds;
        bool visible = MapView.Visible;
        bool saved = false;
        try
        {
            MapView.Dock = DockStyle.None;
            MapView.Bounds = new Rectangle(0, 0, 1100, 520);
            MapView.Visible = true;
            MapView.PerformLayout();
            Pump(500);
            using (Bitmap bitmap = new Bitmap(MapView.Width, MapView.Height))
            {
                MapView.DrawToBitmap(bitmap, new Rectangle(0, 0, MapView.Width, MapView.Height));
                bitmap.Save(file, System.Drawing.Imaging.ImageFormat.Png);
            }
            saved = true;
        }
        finally
        {
            MapView.Dock = dock;
            MapView.Bounds = bounds;
            MapView.Visible = visible;
            MapView.PerformLayout();
        }
        return saved && File.Exists(file);
    }

    static void Pump(int milliseconds)
    {
        DateTime end = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (DateTime.UtcNow < end) { Application.DoEvents(); System.Threading.Thread.Sleep(20); }
    }

    // A wait that can sit forever is a defect even when its cause is temporary: when the condition does
    // not arrive inside the bound, this throws with the condition it wanted and the bound in the message,
    // the run log records it and the process exits non-zero. No path here can wait without end, and a
    // failure names what was awaited instead of only the number of milliseconds.
    static bool PumpUntil(Func<bool> ready, int timeoutMilliseconds, string wanted)
    {
        DateTime end = DateTime.UtcNow.AddMilliseconds(timeoutMilliseconds);
        while (DateTime.UtcNow < end)
        {
            if (ready()) return true;
            Application.DoEvents();
            System.Threading.Thread.Sleep(50);
        }
        if (ready()) return true;
        throw new TimeoutException("Waited " + timeoutMilliseconds + " ms for " + wanted +
            ", and it did not arrive.");
    }

    public void AttachMaps(DqixRow[] sources)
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
        // The unpacked ROM lives inside the prepared build, not at the workspace root.
        string mapFolder = library.ModelOptions == null ? null : DqixAreaScenes.MapFolder(library.ModelOptions.Workspace);
        MapView = new DqixMapViewPanel(library.ModelOptions, mapFolder);
        MapView.ExportAction = delegate(string parent) { return ExportMapView(parent, null); };
        // Capture the selected day phase, collision setting, map and texture choices on the UI thread,
        // then return the worker task without blocking the click handler. The panel awaits the task and
        // passes a real cancellation token that it cancels when the panel closes.
        MapView.GeometryTaskAction = delegate(string mapId, string parent, CancellationToken token)
        {
            int phase = MapView.SelectedTimeOfDay;
            bool includeCollision = MapView.IncludeCollision;
            IDictionary<string, string> choices = DqixAreaScenes.ExportTextureChoices(mapId);
            DqixModelOptions options = library.ModelOptions;
            int? requestedPhase = phase;
            return System.Threading.Tasks.Task.Run(delegate
            {
                return DqixMapGeometryExport.Export(options, mapId, parent, token, includeCollision, requestedPhase, choices);
            }, token);
        };
        MapView.SceneTaskAction = delegate(string mapId, string parent, CancellationToken token)
        {
            int phase = MapView.SelectedTimeOfDay;
            bool includeCollision = MapView.IncludeCollision;
            IDictionary<string, string> choices = DqixAreaScenes.ExportTextureChoices(mapId);
            DqixModelOptions options = library.ModelOptions;
            int? requestedPhase = phase;
            return System.Threading.Tasks.Task.Run(delegate
            {
                return DqixMapGeometryExport.ExportScene(options, mapId, parent, token, includeCollision, requestedPhase, choices);
            }, token);
        };
        autoSelect3DMap = preferences != null && preferences.MapAreaAutoSelect;
        MapBrowser.AutoSelect3DMap = autoSelect3DMap;
        MapView.AutoSelectFrom2DMap = autoSelect3DMap;
        MapBrowser.AreaLinkResolved += delegate(DqixAreaAssociationReader.MapLink link) { ApplyAreaLink(link); };
        MapView.AutoSelectFrom2DMapChanged += delegate(bool on) { OnAutoSelect3DMapChanged(on); };
        mapSplit = new DqixThemedSplit { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
        mapSplit.Panel1.Controls.Add(MapBrowser);
        mapSplit.Panel2.Controls.Add(MapView);
        TabPage tab = new TabPage("Maps (derived preview)") { Name = "MapTab" };
        tab.Controls.Add(mapSplit); tabs.TabPages.Add(tab);
        using (DqixViewerTrace.Begin("startup.map-control-handles")) MapBrowser.PrepareControls();
        theme.Apply(tab);
    }
    public DqixPackagePanel PackageView { get; private set; }
    Dictionary<string, string> packageSourceIdsByPath;
    Dqix.Working.DqixUniversalInventory packageSourceIdsInventory;
    // The package view: one .gp2 opened as a unit, its members and both exports. Attached only when a
    // prepared workspace exists, so a metadata-only window keeps its current tabs.
    public void AttachPackages(string packageRoot)
    {
        if (PackageView != null) return;
        TabControl tabs = (TabControl)Controls.Find("InspectorTabs", true)[0];
        PackageView = new DqixPackagePanel(packageRoot);
        PackageView.MemberOpenHandler = OpenPackageMember;
        PackageView.SourceIdResolver = ResolvePackageSourceId;
        TabPage tab = new TabPage("Packages") { Name = "PackageTab" };
        tab.Controls.Add(PackageView); tabs.TabPages.Add(tab);
        theme.Apply(tab);
    }
    // A package opened from the folder list has no row passed in, so map its workspace path back to
    // the top-level inventory row. Without this id, a member opened from the panel cannot find its
    // child row and falls back to the small family dispatch instead of the normal viewer route.
    string ResolvePackageSourceId(string path)
    {
        if (String.IsNullOrEmpty(path) || AllFilesBrowser == null) return "";
        Dqix.Working.DqixUniversalInventory inventory = AllFilesBrowser.Inventory;
        if (inventory == null) return "";
        string workspace = library.ModelOptions == null ? null : library.ModelOptions.Workspace;
        if (String.IsNullOrEmpty(workspace)) return "";
        string full;
        try { full = Path.GetFullPath(path); } catch (Exception) { return ""; }
        string relative = null;
        foreach (string root in new string[] { Path.Combine(workspace, "UNPACKED"), workspace })
        {
            string rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase)) { relative = full.Substring(rootFull.Length).Replace('\\', '/'); break; }
        }
        if (String.IsNullOrEmpty(relative)) return "";
        if (packageSourceIdsByPath == null || !ReferenceEquals(packageSourceIdsInventory, inventory))
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (DqixInventoryRow row in inventory.Entries)
            {
                if (row.Depth != 0) continue;
                string category = (row.ResourceCategory ?? "").Trim().ToLowerInvariant();
                string format = (row.DetectedFormat ?? "").Trim().ToUpperInvariant();
                bool isPackage = category == "package" || format == "NARC" || format == "PAC" || format == "COUNTOFFSET" || format == "GPC1" || format == "GPC2";
                if (!isPackage) continue;
                string original = (row.OriginalPath ?? "").Replace('\\', '/');
                if (original.Length > 0 && !map.ContainsKey(original)) map[original] = row.ResourceId;
            }
            packageSourceIdsByPath = map;
            packageSourceIdsInventory = inventory;
        }
        string id;
        return packageSourceIdsByPath.TryGetValue(relative, out id) ? id : "";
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

    string sessionRomPath = "";

    /// <summary>Sets the one ROM chosen for this session. An explicit choice beats DQIX_ROM/DQIX_ROM_PATH.</summary>
    public string SetSessionRom(string path)
    {
        sessionRomPath = path ?? "";
        ApplySessionRom();
        return ResolveSessionRom();
    }

    string ResolveSessionRom()
    {
        if (!String.IsNullOrWhiteSpace(sessionRomPath)) return sessionRomPath.Trim();
        string rom = Environment.GetEnvironmentVariable("DQIX_ROM");
        if (String.IsNullOrEmpty(rom)) rom = Environment.GetEnvironmentVariable("DQIX_ROM_PATH");
        return String.IsNullOrEmpty(rom) ? "" : rom.Trim();
    }

    void ApplySessionRom()
    {
        if (AllFilesBrowser != null) AllFilesBrowser.SetRomPath(ResolveSessionRom());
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
        private readonly ListBox choices = new ListBox { Name = "MapList" };
        private readonly DqixTileGallery grid = new DqixTileGallery { Name = "MapTiles", Dock = DockStyle.Fill, Visible = false };
        private bool gridLayout;
        private readonly DqixThumbnailStore thumbnails;
        // The grid tiles paint at the tile's own size, so they use a second display-only store
        // sized to that area instead of reusing the 44x44 row thumbnails stretched to fit.
        private DqixThumbnailStore gridThumbnails;
        private readonly TextBox search = new TextBox { Name = "MapSearch" }, details = new TextBox { Name = "MapDetails" };
        private readonly DqixPixelCanvas canvas = new DqixPixelCanvas { Name = "MapPreview" };
        private readonly NumericUpDown tile = new NumericUpDown { Name = "MapTileNumber" };
        private readonly Button inspect = new Button { Name = "MapInspect" };
        private readonly Button openArea = new Button { Name = "MapOpenArea" };
        private readonly Label status = new Label { Name = "MapStatus" };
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
        public event Action<DqixAreaAssociationReader.MapLink> AreaLinkResolved;
        public void AppendStatus(string text) { if (!String.IsNullOrEmpty(text)) status.Text = status.Text + text; }
        // The controls this panel offers, named so a headless run can prove the set.
        public string MapControlReport()
        {
            List<string> names = new List<string>();
            foreach (Control control in new Control[] { choices, grid, search, details, canvas, tile, inspect, openArea, status })
                if (!String.IsNullOrEmpty(control.Name)) names.Add(control.Name);
            names.Sort(StringComparer.Ordinal);
            return String.Join(",", names.ToArray()) + "; GeometryExport=True CollisionExport=True";
        }
        public static readonly string[] RequiredControls = new string[]
        {
            "MapSource", "MapTiles", "MapPreview", "MapSearch", "MapDetails", "MapTile",
            "InspectMapTile", "OpenMapArea", "MapStatus", "CollisionLayer=True"
        };
        public static List<string> MissingControls(string report)
        {
            List<string> missing = new List<string>();
            foreach (string token in RequiredControls)
                if (String.IsNullOrEmpty(report) || report.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0) missing.Add(token);
            return missing;
        }
        public DqixPixelCanvas PreviewCanvas { get { return canvas; } }
        public event Action<string> QueryChanged;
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

        public DqixMapBrowser(DqixViewerLibrary library, DqixRow[] rows, Action<DqixViewerAsset> inspectNative)
            : this(library, rows, inspectNative, null) { }
        public DqixMapBrowser(DqixViewerLibrary library, DqixRow[] rows, Action<DqixViewerAsset> inspectNative, DqixModelOptions areaOptions)
            : this(library, rows, inspectNative, areaOptions, null) { }
        public DqixMapBrowser(DqixViewerLibrary library, DqixRow[] rows, Action<DqixViewerAsset> inspectNative, DqixModelOptions areaOptions, string dataRoot)
        {
            this.inspectNative = inspectNative; this.areaOptions = areaOptions;
            this.dataRoot = String.IsNullOrEmpty(dataRoot) ? null : Path.GetFullPath(dataRoot);
            Name = "MapBrowser"; Dock = DockStyle.Fill;
            Dictionary<string, Source> bySource = new Dictionary<string, Source>(StringComparer.Ordinal);
            foreach (DqixRow row in rows)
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
            SplitContainer split = new DqixThemedSplit { Width = 900, Dock = DockStyle.Fill, SplitterDistance = 300 };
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
                if (source.Identity == identity) { SelectSourceItem(source, identity); return; }
            search.Text = "";
            foreach (Source source in choices.Items)
                if (source.Identity == identity) { SelectSourceItem(source, identity); return; }
            throw new ArgumentException("Unknown map source.", "identity");
        }
        // A re-pick of the already selected source raises no SelectedIndexChanged, so load it explicitly.
        void SelectSourceItem(Source source, string identity)
        {
            if (ReferenceEquals(choices.SelectedItem, source)) LoadSelected();
            else choices.SelectedItem = source;
            SelectTile(identity);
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
        : this(library, new DqixSavedSelections(library, ResolveSavedSelectionDirectory(savedSelectionDirectory))) { }

    /// <summary>
    /// The saved-selection store refuses any entry it did not write, and the theme preference folder
    /// is created beside it. The launcher gives the store its own "selections" folder; a caller that
    /// names the shared "VIEWER_USER_DATA" folder gets the same layout here, so the preference folder
    /// can never land inside the store and stop the next launch with "unexpected file".
    /// </summary>
    static string ResolveSavedSelectionDirectory(string directory)
    {
        if (String.IsNullOrWhiteSpace(directory)) return directory;
        string full;
        try { full = Path.GetFullPath(directory); } catch (Exception) { return directory; }
        string trimmed = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string leaf = Path.GetFileName(trimmed);
        if (String.Equals(leaf, "VIEWER_USER_DATA", StringComparison.OrdinalIgnoreCase)) return Path.Combine(trimmed, "selections");
        return trimmed;
    }

    public DqixTextureViewer(DqixViewerLibrary library, DqixSavedSelections savedSelectionStore)
    {
        this.library = library; selection = new DqixViewerSelection(library);
        // Segment marks, so the constructor's cost has names when DQIX_VIEWER_PROFILE=1. Each mark
        // records the time since the previous one under its own scope name.
        System.Diagnostics.Stopwatch ctorWatch = System.Diagnostics.Stopwatch.StartNew();
        Action<string> mark = delegate(string segment)
        {
            if (DqixViewerTrace.Enabled) DqixViewerTrace.Counter("viewer." + segment, 0, 0, ctorWatch.ElapsedTicks);
            ctorWatch.Restart();
        };
        nativeCanvas.Appearance = spriteCanvas.Appearance = previewAppearance;
        if (savedSelectionStore == null) throw new ArgumentNullException("savedSelectionStore");
        savedSelections = savedSelectionStore;
        // The remembered display theme lives beside the saved-selection store. If that store is
        // unavailable the viewer still opens on the current light look without persisting.
        try { preferences = new DqixViewerPreferences(Path.Combine(Path.GetDirectoryName(savedSelections.SelectionDirectory), "preferences")); theme = DqixViewerTheme.For(preferences.Dark); }
        catch { preferences = null; theme = DqixViewerTheme.Light; }
        shellLayoutDirectory = preferences != null ? preferences.StoreDirectory : null;
        shellLayout = String.IsNullOrEmpty(shellLayoutDirectory) ? new DqixShellLayout() : DqixShellLayout.Open(shellLayoutDirectory);
        // The saved nav width is the ask, not this window's answer. It is kept as written and clamped
        // only where the column is drawn (NavigationWidthLimit), so a window that opens small and is
        // then made wide gives the same column as a window created at the wide size. Clamping the ask
        // here made the result depend on the order of the sizes the window had been through.
        navWidthPreference = shellLayout == null ? 150 : Math.Max(150, shellLayout.NavWidth);
        Text = "DQIX private library - original images and previews";
        Name = "DqixTextureViewer"; Width = 1350; Height = 850; MinimumSize = new Size(980, 650);
        ApplyShellWindowSize();
        AutoScaleMode = AutoScaleMode.Font;
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
                TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        // One compact filter row above the grid: the "hide images used by" options moved into the
        // 2D menu, so nothing sits between the search row and the thumbnails.
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize)); layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        // The search and the three catalogue filters share one row; the three "hide images used by"
        // options are a second row that only the Textures family shows. Splitting them keeps the row
        // from wrapping into a stray control with a scrollbar under it at a smaller window.
        // The search and the catalogue filters are one wrapping row; a deliberate line break puts the
        // three "hide images used by" options on their own second line, which only the Textures family
        // shows. A deliberate break measures correctly, where an accidental wrap left a tall blank gap.
        FlowLayoutPanel filters = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(6, 1, 6, 1) };
        sharedFilters = filters;
        browseMode.DropDownStyle = ComboBoxStyle.DropDownList; browseMode.Name = "BrowseMode"; browseMode.Visible = false;
        browseMode.Items.Add("Textures"); browseMode.Items.Add("Sprites"); browseMode.SelectedIndex = 0; filters.Controls.Add(browseMode);
        // The search box, the Explore/Research mode button and the Details button sit on the one
        // toolbar row above; this row keeps only the three catalogue filters.
        search.AccessibleName = "Search active section"; search.AccessibleDescription = "Control F; each section keeps its own search";
        categoryGroup = AddFilter(filters, "Category", category, library.Categories);
        subcategoryGroup = AddFilter(filters, "Subcategory", subcategory, library.Subcategories);
        sourceGroup = AddFilter(filters, "Source", sourceFilter, library.Sources); sourceFilter.Width = 170;
        category.Width = 135; subcategory.Width = 135;
        // The three "hide images used by" options get their own row, so the search and the three
        // catalogue filters stay on one line and the preview below keeps its height.
                FlowLayoutPanel excludes = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new Padding(6, 0, 6, 2), Visible = false };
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
        // F-25: the rows above and below the panes touch, so their 3 px TLP gaps are not taken from
        // the split. Together the gaps were 24 px the preview page needed at the minimum window size.
                filters.Margin = Padding.Empty; excludes.Margin = Padding.Empty;
        // The hide options live in the 2D menu now. The hidden panel keeps the three check boxes in
        // the control tree, so their state, events and saved preferences are unchanged, and an
        // invisible child takes no space in the wrapping filter row.
        filters.Controls.Add(excludes);
        layout.Controls.Add(filters, 0, 0);
        SplitContainer split = new DqixThemedSplit { Dock = DockStyle.Fill, SplitterDistance = 650, Margin = Padding.Empty };
        browserSplit = split;
        // A resize keeps the list's width, so the inspector must keep its own room. The cap below is
        // what stops a list remembered on a wide window from starving the action bar on a short one.
        split.SizeChanged += delegate { KeepInspectorRoom(); };
        split.SplitterMoved += delegate
        {
            // A move the user makes is a width to remember. A move this code makes while laying
            // panes out is the clamp, and it must not overwrite the ask with its own result.
            if (placingSplitter || split.Panel2Collapsed) return;
            // A resize also raises this with a scaled distance. Only a drag, with the button down, is
            // the user's width; otherwise an upward resize records its own new ratio as the ask and a
            // grown window would not show the panes of a window created at that size.
            if (Control.MouseButtons == MouseButtons.None) return;
            browserSplitAsked = split.SplitterDistance;
        };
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
        mark("filters-and-grids");
        TabControl tabs = new DqixThemedTabs { Dock = DockStyle.Fill, Name = "InspectorTabs", SizeMode = TabSizeMode.Fixed, ItemSize = new Size(1, 1) };
        inspectorTabs = tabs;
        tabs.TabStop = false;
        TabPage nativeTab = new TabPage("Preview"), spriteTab = new TabPage("Sprite preview"), provenanceTab = new TabPage("Details");
        nativeTab.AutoScroll = true;
        TableLayoutPanel native = InspectorLayout(nativeStatus, nativeCanvas);
        nativeCanvas.Name = "OriginalImagePreview"; spriteCanvas.Name = "AssembledSpritePreview";
        FlowLayoutPanel nativeTools = ZoomTools(nativeCanvas, out nativeZoomBox);
        nativePadBox = (ComboBox)nativeTools.Controls.Find("TexturePadding", false)[0];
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
                (nativeTools.Visible ? nativeTools.GetPreferredSize(new Size(width, 0)).Height : 0) + 18;
            int canvasHeight = Math.Max(160, nativeTab.ClientSize.Height - chrome);
            if (native.RowStyles[0].Height != canvasHeight) native.RowStyles[0].Height = canvasHeight;
        };
        // The Sprite page is a scroll area, as the native preview page is. Before this, its only flexible
        // row was the one that holds the cell view, and on a short page the status and tool rows took the
        // whole height, so the cell view was laid out 1 px tall and painted nothing. The row keeps a real
        // height and the page scrolls when the rows above and below need more than the window has.
        TableLayoutPanel sprite = new TableLayoutPanel { Dock = DockStyle.None, Location = Point.Empty,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1, RowCount = 8 };
        sprite.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int row = 0; row < 8; row++) sprite.RowStyles.Add(new RowStyle(row == 5 ? SizeType.Absolute : SizeType.AutoSize, row == 5 ? 200 : 0));
        spriteSource.Dock = DockStyle.Fill; spriteSource.DropDownStyle = ComboBoxStyle.DropDownList; spriteSource.Name = "SpriteSource";
        sprite.Controls.Add(spriteSource, 0, 0); ConfigureLabel(spriteStatus); sprite.Controls.Add(spriteStatus, 0, 1);
        spriteSurface = new Panel { Dock = DockStyle.Fill, Name = "SpriteSurface" };
        spriteSurface.Controls.Add(spriteCanvas);
        // The cell bank sits above the preview surface, as direct children of this table. Rows below the
        // surface were absent from the accessibility tree, so neither a screen reader nor a UI test could
        // reach the box, although it was on the page and visible.
        Label cellBankLabel = new Label { Text = "Cell bank", AutoSize = true, Name = "CellBankLabel" };
        ConfigureLabel(cellBankLabel);
        cellBank.Dock = DockStyle.None; cellBank.Margin = new Padding(4, 0, 4, 4);
        sprite.Controls.Add(cellBankLabel, 0, 2);
        sprite.Controls.Add(cellBank, 0, 3);
        // One frame of the chosen cell, step by step. Frame 0 is drawn when the bank loads.
        FlowLayoutPanel cellFrameTools = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Name = "CellFrameTools", WrapContents = true };
        AddLabel(cellFrameTools, "Cell frame");
        cellFrameBox.Margin = new Padding(4, 6, 4, 4);
        cellFrameTools.Controls.Add(cellFrameBox);
        cellFrameTools.Controls.Add(cellFramePrevious);
        cellFrameTools.Controls.Add(cellFrameNext);
        cellFrameTools.Controls.Add(cellPlay);
        foreach (Button button in new Button[] { cellSlower, cellFaster, cellNormal }) cellFrameTools.Controls.Add(button);
        cellFrameTools.Controls.Add(cellSpeed);
        sprite.Controls.Add(cellFrameTools, 0, 4);
        sprite.Controls.Add(spriteSurface, 0, 5); spriteCanvas.Dock = DockStyle.Fill;
        FlowLayoutPanel spriteTools = ZoomTools(spriteCanvas, out spriteZoomBox);
        spritePadBox = (ComboBox)spriteTools.Controls.Find("TexturePadding", false)[0];
        // The 2D display choices live in the 2D menu; this row keeps only the playback controls.
        foreach (Control hiddenTool in spriteTools.Controls) hiddenTool.Visible = false;
        AddLabel(spriteTools, "Animation");
        spriteTools.Controls.Add(exportCurrentSprite);
        spriteTools.Controls.Add(exportAnimatedSprite);
        // The 138 cell banks cost a directory walk, so the list is filled when the box is first opened.
        cellBank.DropDown += delegate { if (cellBank.Items.Count == 0) Guard(LoadCellBanks); };
        cellBank.SelectedIndexChanged += delegate { Guard(delegate { ShowCellBank(cellBank.SelectedItem as string); }); };
        // A frame the user picks is drawn from the sequence of the chosen bank. The status line under
        // the box carries the same sentence the cell view writes, so the frame number is visible.
        cellFrameBox.ValueChanged += delegate { ShowCellFrame((int)cellFrameBox.Value); };
        cellFramePrevious.Click += delegate { ShowCellFrame((int)cellFrameBox.Value - 1); };
        cellFrameNext.Click += delegate { ShowCellFrame((int)cellFrameBox.Value + 1); };
        cellPlay.Click += delegate { if (cellAnimation.Enabled) PauseCellPlayback(); else StartCellPlayback(); };
        cellSlower.Click += delegate { speed.Value = Math.Max(speed.Minimum, speed.Value / 2); };
        cellFaster.Click += delegate { speed.Value = Math.Min(speed.Maximum, speed.Value * 2); };
        cellNormal.Click += delegate { speed.Value = (decimal)DqixPreviewTiming.SpriteInspectionTicksPerSecond; };
        cellAnimation.Tick += delegate { Guard(AdvanceCellAnimation); };
        clip.Width = 160; clip.DropDownStyle = ComboBoxStyle.DropDownList; clip.Name = "Clip"; spriteTools.Controls.Add(clip);
        play.Text = "Play"; play.AutoSize = true; play.Enabled = false; play.Name = "PlayAnimation"; play.AccessibleName = "Play animation"; spriteTools.Controls.Add(play);
        slower.Text = "Slower"; faster.Text = "Faster"; normalSpeed.Text = "Normal";
        slower.Name = "SlowerAnimation"; faster.Name = "FasterAnimation"; normalSpeed.Name = "NormalAnimation";
        slower.AccessibleName = "Slower animation"; faster.AccessibleName = "Faster animation"; normalSpeed.AccessibleName = "Normal animation speed";
        foreach (Button button in new Button[] { slower, faster, normalSpeed }) { button.AutoSize = true; spriteTools.Controls.Add(button); }
        previewSpeed.AutoSize = true; previewSpeed.Margin = new Padding(4, 8, 4, 4); spriteTools.Controls.Add(previewSpeed);
        advancedToggle.Text = "Advanced..."; advancedToggle.AutoSize = true; advancedToggle.Name = "AdvancedAnimation"; advancedToggle.AccessibleName = "Advanced animation options"; spriteTools.Controls.Add(advancedToggle);
        sprite.Controls.Add(spriteTools, 0, 6);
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
        sprite.Controls.Add(advancedAnimation, 0, 7);
        spriteTab.AutoScroll = true;
        spriteTab.Controls.Add(sprite);
        spriteTab.Layout += delegate
        {
            int width = Math.Max(1, spriteTab.ClientSize.Width - (spriteTab.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0));
            sprite.Width = width;
            int chrome = spriteSource.GetPreferredSize(new Size(width, 0)).Height +
                spriteStatus.GetPreferredSize(new Size(width, 0)).Height +
                spriteTools.GetPreferredSize(new Size(width, 0)).Height +
                (advancedAnimation.Visible ? advancedAnimation.GetPreferredSize(new Size(width, 0)).Height : 0) + 24;
            int viewHeight = Math.Max(200, spriteTab.ClientSize.Height - chrome);
            if (sprite.RowStyles[2].Height != viewHeight) sprite.RowStyles[2].Height = viewHeight;
        };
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
        researchTab = new TabPage("Research") { Name = "ResearchTab", AutoScroll = true };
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
        ConnectAudioNativeGuard();
        tabs.TabPages.Add(audioTab);
        TabPage animationsTab = new TabPage("Animations") { Name = "AnimationsTab" };
        AnimationsBrowser = new AnimationsPage();
        animationsTab.Controls.Add(AnimationsBrowser);
        tabs.TabPages.Add(animationsTab);
        TabPage moviesTab = new TabPage("Movies") { Name = "MoviesTab" };
        MoviesBrowser = new MoviesPage();
        MoviesBrowser.LayoutDirectory = shellLayoutDirectory;
        moviesTab.Controls.Add(MoviesBrowser);
        tabs.TabPages.Add(moviesTab);
        if (library.ModelOptions != null && !String.IsNullOrEmpty(library.ModelOptions.Workspace))
        {
            AnimationsBrowser.SetWorkspace(library.ModelOptions.Workspace);
            MoviesBrowser.SetWorkspace(library.ModelOptions.Workspace);
        }
        AnimationsBrowser.ClipOpened += delegate(string message) { if (activeSection == 10) status.Text = message; };
        // A click on the tab itself scans once, exactly like the navigation entry does.
        animationsTab.Enter += delegate { AnimationsBrowser.EnsureLoaded(); };
        moviesTab.Enter += delegate { MoviesBrowser.EnsureLoaded(); };
        // P1-03: every prepared-workspace file in one read-only surface.
        TabPage allFilesTab = new TabPage("All Files") { Name = "AllFilesTab" };
        // The old catalog is kept off screen only for the Text page's package member index.
        AllFilesCatalog = new DqixAllFilesBrowser();
        AllFilesCatalog.ClipSummaryProvider = DqixAnimationClipActions.Summary;
        AllFilesCatalog.ClipExporter = DqixAnimationClipActions.Export;
        AllFilesCatalog.ArchiveSummaryProvider = DqixArchiveActions.Summary;
        AllFilesCatalog.ArchiveExporter = DqixArchiveActions.Export;
        AllFilesCatalog.ArchiveMemberProvider = DqixArchiveMemberActions.Members;
        AllFilesCatalog.ArchiveMemberExporter = DqixArchiveMemberActions.Export;
        AllFilesCatalog.MemberIndexReader = DqixArchiveMemberActions.ListMembers;
        AllFilesBrowser = new Dqix.Working.AllFilesPage();
        AllFilesBrowser.OpenHandler = delegate(DqixInventoryRow row) { return OpenMember(row); };
        AllFilesBrowser.InventoryBuilder = delegate(string targetWorkspace, CancellationToken token, Action<string> progress)
        {
            string rom = AllFilesBrowser == null ? "" : AllFilesBrowser.RomPath;
            if (String.IsNullOrEmpty(rom)) rom = ResolveSessionRom();
            if (String.IsNullOrEmpty(rom) || !File.Exists(rom)) throw new InvalidDataException("The inventory build needs the ROM chosen in this session.");
            string sha = DqixRomImport.Read(rom).SHA256;
            return Dqix.Preparation.PrepareService.RunSingleStage(targetWorkspace, AppDomain.CurrentDomain.BaseDirectory, sha, "inventory", progress, token, rom);
        };
        AllFilesBrowser.SummaryChanged += delegate
        {
            if (activeSection == 8) status.Text = "All Files: " + AllFilesBrowser.CatalogSummary;
            if (EquipmentItemsBrowser != null) EquipmentItemsBrowser.RefreshThumbnails();
        };
        allFilesTab.Controls.Add(AllFilesBrowser);
        if (library.ModelOptions != null && !String.IsNullOrEmpty(library.ModelOptions.Workspace))
        {
            AllFilesBrowser.SetWorkspace(library.ModelOptions.Workspace);
            AllFilesCatalog.LoadFromRootAsync(library.ModelOptions.Workspace);
            AllFilesCatalog.LoadMemberIndex(library.ModelOptions.Workspace);
        }
        ApplySessionRom();
        AllFilesBrowser.CheckInventoryAtStartup();
        allFilesTab.Enter += delegate { AllFilesBrowser.EnsureLoaded(); };
        tabs.TabPages.Add(allFilesTab);
        // Readable text: the tables, their strings with per-record encoding evidence, search and export.
        TabPage textTab = new TabPage("Text") { Name = "TextTab" };
        // Two readings of the same tables, side by side so the old formatted line stays as it was:
        // Strings is the list view, Typed rows is the grid with one column per typed field.
        textDetailTabs = new TabControl { Dock = DockStyle.Fill, Name = "TextViews" };
        TabPage stringsPage = new TabPage("Strings") { Name = "StringsPage" };
        TabPage typedPage = new TabPage("Typed rows") { Name = "GameplayPage" };
        TextBrowser = new DqixTextBrowser();
        Control textOrderChoice = TextBrowser.Controls.Find("TextOrder", true)[0];
        if (textOrderChoice != null) textOrderChoice.Visible = false;
        stringsPage.Controls.Add(TextBrowser);
        GameplayGrid = new DqixGameplayGrid { Dock = DockStyle.Fill };
        typedPage.Controls.Add(GameplayGrid);
        textDetailTabs.TabPages.Add(stringsPage);
        textDetailTabs.TabPages.Add(typedPage);
        textDetailTabs.SelectedIndexChanged += delegate
        {
            RefreshExportMenu();
            if (textDetailTabs.SelectedTab != null && textDetailTabs.SelectedTab.Name == "StringsPage") EnsureTextBrowserLoad();
        };
        textTab.Controls.Add(textDetailTabs);
        if (library.ModelOptions != null && !String.IsNullOrEmpty(library.ModelOptions.Workspace))
        {
            // The tables are read when the Text or Gameplay entry first opens, on a worker, so the
            // window comes up without waiting for the directory walk.
            TextBrowser.LoadTextMembers(AllFilesCatalog.MemberIndexSnapshot(), DqixArchiveMemberActions.Members);
            // The index may still be building when the tab is created; collect its tables when it lands.
            AllFilesCatalog.MemberIndexReady += delegate
            {
                Action apply = delegate
                {
                    Guard(delegate { TextBrowser.LoadTextMembers(AllFilesCatalog.MemberIndexSnapshot(), DqixArchiveMemberActions.Members); });
                    Guard(delegate { OnMemberIndexReadyForGameplay(); });
                };
                // The catalog build reports from a worker thread; create or touch the controls
                // on the viewer's UI thread only.
                if (InvokeRequired)
                {
                    try { if (IsHandleCreated) BeginInvoke(apply); }
                    catch (InvalidOperationException) { }
                    return;
                }
                apply();
            };
        }
        tabs.TabPages.Add(textTab);
        TabPage playerPreviewTab = new TabPage("Player Preview") { Name = "PlayerPreviewTab" };
        PlayerPreviewBrowser = new DqixPlayerPreviewBrowser();
        PlayerStage0Panel = new DqixPlayerStage0Panel();
        PlayerPreviewBrowser.SetStage0Panel(PlayerStage0Panel);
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
        Shown += delegate { Guard(delegate { EnsureSemanticIndex(false); }); };
        // Monsters: verified in-game names, established stats, sorting and filtering, and related
        // resources opened in the existing viewers. The tab is appended last so every existing
        // section and tab index stays where it was.
        monstersTab = new TabPage("Monsters") { Name = "MonstersTab" };
        MonstersBrowser = new DqixMonsterPage();
        MonstersBrowser.OpenResourceHandler = OpenMonsterResource;
        MonstersBrowser.ResourceOpened += delegate { if (backToMonsters != null) backToMonsters.Visible = true; };
        monstersTab.Controls.Add(MonstersBrowser);
        tabs.TabPages.Add(monstersTab);
        monstersTab.Enter += delegate { Guard(delegate { EnsureMonstersLoaded(); }); };
        // Equipment & Items: verified names, index-only sort/filter and related navigation. Appended
        // after Monsters so every existing tab index is unchanged; the Monsters tab is untouched.
        equipmentTab = new TabPage("Equipment & Items") { Name = "EquipmentItemsTab" };
        EquipmentItemsBrowser = new DqixEquipmentItemPage();
        EquipmentItemsBrowser.OpenResourceHandler = OpenEquipmentResource;
        EquipmentItemsBrowser.ExportSetHandler = ExportEquipmentSet;
        EquipmentItemsBrowser.ThumbnailResolver = EquipmentItemThumbnail;
        EquipmentItemsBrowser.ThumbnailProvider = delegate(DqixSemanticEntity entity)
        {
            DqixEquipmentThumbnail outcome = EquipmentItemThumbnail(entity);
            return outcome == null ? null : outcome.Image;
        };
        EquipmentItemsBrowser.ResourceOpened += delegate { if (backToEquipment != null) backToEquipment.Visible = true; };
        equipmentTab.Controls.Add(EquipmentItemsBrowser);
        tabs.TabPages.Add(equipmentTab);
        equipmentTab.Enter += delegate { Guard(delegate { EnsureEquipmentLoaded(); }); };
        tabs.SelectedIndexChanged += delegate {
            // Preview pause follows the actual tab selection, including section navigation.
            UpdatePreviewPauseState();
            UpdateSharedSearchVisibility();
             // Remember the newest non-Research tab so Explore mode can always restore it.
             if (tabs.SelectedTab != researchTab) shellRememberedTab = tabs.SelectedIndex;
             UpdateSectionButtons();
             UpdateShellPanelControls();
             if (navigating) return;
            if (tabs.SelectedTab == modelTab) Guard(delegate { NavigateTo("Models"); });
            else if (tabs.SelectedTab == tabs.TabPages["MapTab"]) NavigateTo("Maps");
            else if (tabs.SelectedTab == monstersTab) { Guard(delegate { EnsureMonstersLoaded(); }); if (backToMonsters != null) backToMonsters.Visible = false; }
            else if (tabs.SelectedTab == equipmentTab) { Guard(delegate { EnsureEquipmentLoaded(); }); if (backToEquipment != null) backToEquipment.Visible = false; }
            else if (ModelBrowser != null) ModelBrowser.Suspend();
            // Reaching the Research tab directly keeps the shared shell mode honest.
            if (tabs.SelectedTab == researchTab)
            {
                SetSectionHeading(ResearchHeading);
                status.Text = "Research: notes, citations and code references. Drafts stay in this workspace.";
                if (browserShell != null && browserShell.IsExploreMode) { browserShell.SetMode(DqixBrowserShellMode.Research); UpdateShellModeControl(); }
            }
            // Leaving an attached tab or Research returns the heading to the section on screen.
            else if (tabs.SelectedTab == null || !SetAttachedTabHeading(tabs.SelectedTab.Name))
                SetSectionHeading(SectionHeadingText(activeSection));
        };
                split.Panel2.Controls.Add(tabs); layout.Controls.Add(split, 0, 1);
        FlowLayoutPanel controls = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(6), Margin = Padding.Empty };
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
        exportObj = new Button { Text = "Export OBJ...", AutoSize = true, Name = "ExportObj", AccessibleName = "Export textured OBJ bundle", Enabled = false };
        exportObj.Click += delegate { Guard(delegate { RunObjExport(); }); };
        controls.Controls.Add(exportObj);
        exportGlb = new Button { Text = "Export GLB...", AutoSize = true, Name = "ExportGlb", AccessibleName = "Export binary glTF", Enabled = false };
        exportGlb.Click += delegate { Guard(delegate { RunGlbExport(); }); };
        controls.Controls.Add(exportGlb);
        controls.Controls.Add(export); controls.Controls.Add(cancelExport); controls.Controls.Add(exportPreview); ConfigureLabel(selectionStatus); controls.Controls.Add(selectionStatus);
        controls.SetFlowBreak(selectionStatus, true);
        AddLabel(controls, "Saved selection"); savedGroup.Width = 160; savedGroup.Name = "SavedSelection"; controls.Controls.Add(savedGroup);
        Button saveGroup = MakeButton("Sa&ve selection", delegate { Guard(SaveNamedSelection); }); saveGroup.Name = "SaveSelection"; controls.Controls.Add(saveGroup);
        Button loadGroup = MakeButton("L&oad selection", delegate { Guard(LoadNamedSelection); }); loadGroup.Name = "LoadSelection"; controls.Controls.Add(loadGroup);
        ReloadSavedGroups("");
                layout.Controls.Add(controls, 0, 2);
        TableLayoutPanel shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150)); shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        navigationLayout = shell;
        navigation = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(6), BackColor = Color.FromArgb(244, 246, 249), Name = "AssetNavigation", AccessibleName = "Asset navigation" };
        // One navigation surface: every implemented family, in one scrolling column, grouped by what
        // the user is looking for. The measurements below size the column from the runtime font, so a
        // DPI or font change cannot clip a label; the same rule already governed the six sections.
        BuildNavigation();
        navigation.ClientSizeChanged += delegate { ApplySectionNavigationMetrics(); };
        // The working area changes with the window, and a scrollbar that appears late must be paid for
        // by the column, not by a second scrollbar under the labels.
        ClientSizeChanged += delegate { ApplySectionNavigationMetrics(); };
        // Last word on width: after the panel has decided about its own scrollbars, a row that is still
        // wider than the client is narrowed to it. A horizontal scrollbar under a column of labels is
        // never useful, so it is prevented rather than shown.
        navigation.Layout += delegate { FitNavigationRows(); };
        // The left navigation column is retired: the six top menus now route every viewer, and the
        // working area gets the full width. The hidden control stays only so the saved layout and
        // the headless section checks keep reading the same fields.
        shellNavVisible = false;
        navigation.Visible = false;
        ApplySectionNavigationMetrics();
        mark("navigation-column");
        shell.Controls.Add(navigation, 0, 0); shell.Controls.Add(layout, 1, 0);
        inspectorVisible = !shellLayout.InspectorCollapsed;
        previewExpanded = shellLayout.PreviewExpanded;
        // The window is one frame: menu, toolbar, the working area, then one status and task area.
        // Nothing else is docked at the form level, so no panel competes with the asset navigation.
        mainMenu = BuildMainMenu();
        mark("menu");
        mainToolbar = BuildToolbar();
        mark("toolbar");
        statusStrip = BuildStatusStrip();
        mark("status-strip");
        shellFrame = new TableLayoutPanel { Dock = DockStyle.Fill, Name = "ShellFrame", ColumnCount = 1, RowCount = 4 };
        shellFrame.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shellFrame.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        shellFrame.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        shellFrame.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        // Fixed status height: showing or hiding the task/progress mirrors must not resize the frame.
        shellFrame.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        shellFrame.Controls.Add(mainMenu, 0, 0);
        shellFrame.Controls.Add(mainToolbar, 0, 1);
        shellFrame.Controls.Add(shell, 0, 2);
        shellFrame.Controls.Add(statusStrip, 0, 3);
        MainMenuStrip = mainMenu;
        Controls.Add(shellFrame);
        FitStatusAreaHeight();
        mark("shell-frame");
        FlowLayoutPanel headingTools = new FlowLayoutPanel { Name = "InspectorHeading", Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4) };
        sectionHeading.AutoSize = true; sectionHeading.Text = "Textures - original images"; sectionHeading.Name = "SectionHeading";
        headingTools.Controls.Add(sectionHeading);
        backToAllFiles.Click += delegate { Guard(ReturnToAllFiles); };
        headingTools.Controls.Add(backToAllFiles);
        backToMonsters.Click += delegate { Guard(ReturnToMonsters); };
        headingTools.Controls.Add(backToMonsters);
        backToEquipment.Click += delegate { Guard(ReturnToEquipment); };
        headingTools.Controls.Add(backToEquipment);
        previewBackgroundLabel = new Label { Text = "2D background (preview only)", AutoSize = true, Margin = new Padding(12, 6, 3, 0) };
        // F-25: these preview controls belong to the preview page, so they scroll with its tools and
        // the inspector heading stays one line. Standing in a row above the pages, they wrapped to three
        // or four rows on a short window and took the height the picture needs.
        nativeTools.Controls.Add(previewBackgroundLabel);
        ComboBox background = previewBackground = new ComboBox { Name = "PreviewBackground", DropDownStyle = ComboBoxStyle.DropDownList, Width = 115,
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
        nativeTools.Controls.Add(background);
        background.Parent.Controls.Add(checkerboardToggle);
        relatedSprite.Text = "Show related sprite"; relatedSprite.Name = "RelatedSpritePreview"; relatedSprite.AutoSize = true; relatedSprite.AccessibleName = "Show related sprite";
        relatedSprite.Click += delegate { tabs.SelectedIndex = 1; };
        relatedModels.Text = "Show related models"; relatedModels.Name = "RelatedModels"; relatedModels.AutoSize = true; relatedModels.AccessibleName = "Show related models";
        relatedModels.Click += delegate { Guard(OpenModels); };
        nativeTools.Controls.Add(relatedSprite); nativeTools.Controls.Add(relatedModels);
        // Every control this row held is now in the 2D menu (zoom, padding, background, relations).
        nativeTools.Visible = false;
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
            UpdateCellPlaybackControls();
            if (cellAnimation.Enabled) Guard(delegate { FreezeCellProgress(); ReanchorCellClock(); });
        };
        animation.Tick += delegate { Guard(AdvanceAnimation); };
        export.Click += delegate { ChooseExportFolder(); };
        exportCurrentSprite.Click += delegate {
            Pause();
            if (!String.IsNullOrEmpty(CurrentPngExportParent)) { Guard(delegate { ExportCurrentSpritePng(CurrentPngExportParent); }); return; }
            using (var dialog = new FolderBrowserDialog { Description = "Export the current native assembled SPR frame PNG with its source palette and bounds metadata; no picks required." })
            {
                dialog.SelectedPath = DqixExportFolder.Start(CurrentPngExportParent, library);
                if (dialog.ShowDialog(this) == DialogResult.OK) Guard(delegate { ExportCurrentSpritePng(dialog.SelectedPath); });
            }
        };
        exportAnimatedSprite.Click += delegate {
            Pause();
            using (var dialog = new FolderBrowserDialog { Description = "Choose a destination for the animated sprite GIF export." })
            {
                dialog.SelectedPath = DqixExportFolder.Start(CurrentPngExportParent, library);
                if (dialog.ShowDialog(this) == DialogResult.OK) Guard(delegate {
                    var r = ExportSpriteAnimatedPreview(dialog.SelectedPath, new System.Collections.Generic.List<string>(), 0, 0, 0);
                    status.Text = "Animated exported: " + r.FilePath + " (" + r.FrameCount + " frames)";
                });
            }
        };
        selectSpriteParts.Click += delegate { Guard(SelectCurrentSpriteTextures); };
        cancelExport.Click += delegate { cancelRequested = true; cancelExport.Enabled = false; status.Text = "Cancellation requested; the partial folder will be removed."; };
        VisibleChanged += delegate(object sender, EventArgs e) { V1Trace("VisibleChanged visible=" + Visible); };
        FormClosing += delegate(object sender, FormClosingEventArgs e) {
            V1Trace("FormClosing reason=" + e.CloseReason + " cancel=" + e.Cancel);
            if (exporting) { e.Cancel = true; cancelRequested = true; status.Text = "Waiting for export cancellation before closing. Close again when it finishes."; }
            else if (!PrepareThumbnailClose()) { e.Cancel = true; }
            else if (researchPanel != null && !researchPanel.TryCloseSession()) { e.Cancel = true; V1Trace("FormClosing research lease retained"); ResumeThumbnailClose(); }
            else { if (monsterPilotCancellation != null) monsterPilotCancellation.Cancel(); loadVersion++; spriteVersion++; thumbnailVersion++; Pause(); CaptureShellLayout(); }
        };
        matches = library.Filter("", "", "", "");
        spriteMatches = library.FilterSprites("", "", "", "");
        split.Panel2.SizeChanged += delegate {
            int width = Math.Max(180, split.Panel2.ClientSize.Width - 30);
            nativeStatus.MaximumSize = spriteStatus.MaximumSize = mapping.MaximumSize = animationDetails.MaximumSize = new Size(width, 0);
        };
        Shown += delegate {
            V1Trace("Shown visible=" + Visible + " size=" + Width + "x" + Height);
            DqixWindowTheme.Apply(Handle, theme.IsDark);
            using (DqixViewerTrace.Begin("startup.theme-tree")) DqixWindowTheme.ApplyToControlTree(this, theme.IsDark);
            ScheduleNativeThemeRefresh();
            split.Panel1MinSize = 350; split.Panel2MinSize = 400;
            ArrangeDefaultPanes();
            PlaceBrowserSplitter(split, split.Width / 2);
            if (ActiveSection != "All Files") Guard(delegate { NavigateTo("All Files"); });
            if (activeSection == 0 && search.Text == "" && FilterValue(category) == "" &&
                FilterValue(subcategory) == "" && FilterValue(sourceFilter) == "") RenderPage();
            else if (activeSection < 2) RefreshMatches();
            RestoreShellPaneSizes();
            // After the saved widths are in place, a size change is a user's resize: only then may the
            // preview ask for its room back. The restore itself is not a resize and must be left alone,
            // or a short page at open time would trim the width the file asked for.
            try { BeginInvoke((Action)delegate { panesSettled = true; }); }
            catch (InvalidOperationException) { }
            RestoreShellPlace();
            SetShellNavVisible(shellNavVisible);
            ApplyShellPanels();
            if (taskPoll != null)
            {
                taskPoll.Interval = 500;
                taskPoll.Tick += delegate
                {
                    PublishTaskState();
                    if (gameplayReloadPending && GameplayGrid != null && !GameplayGrid.Worker.IsBusy)
                        Guard(delegate { StartGameplayWorkspaceLoad(); });
                };
                taskPoll.Start();
            }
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
        for (int section = 0; section < sectionStates.Length; section++)
        {
            string saved;
            if (shellLayout.Queries.TryGetValue(SectionNames[section], out saved))
                sectionStates[section].Query = saved ?? "";
        }
        // The remembered search is in the shared box before the first query runs, so the page that
        // opens is the page the user last had, not an unfiltered one that is replaced a moment later.
        search.Text = sectionStates[0].Query;
        RefreshExportMenu();
    }

    // The window size and the navigation width are the two shell measurements that decide whether
    // any control is reachable, so both are clamped to the real screen and stored back on close.
    private void ApplyShellWindowSize()
    {
        if (shellLayout == null) return;
        Rectangle area = Screen.PrimaryScreen == null ? new Rectangle(0, 0, 1920, 1080) : Screen.PrimaryScreen.WorkingArea;
        int width = Math.Max(MinimumSize.Width, Math.Min(shellLayout.WindowWidth, area.Width));
        int height = Math.Max(MinimumSize.Height, Math.Min(shellLayout.WindowHeight, area.Height));
        if (width > 0 && height > 0) Size = new Size(width, height);
    }

    // Everything the shell remembers, captured from the live controls at the moment the window
    // closes. A closed panel keeps the distance it had, so reopening restores the same proportions.
    private void CaptureShellLayout()
    {
        if (shellLayout == null || String.IsNullOrEmpty(shellLayoutDirectory)) return;
        FormWindowState state = WindowState;
        if (state == FormWindowState.Normal) { shellLayout.WindowWidth = Width; shellLayout.WindowHeight = Height; }
        shellLayout.Maximized = state == FormWindowState.Maximized;
        // The ask, not this window's clamp: a window closed while narrow must not shrink the column
        // a larger window would have given its labels.
        if (navigationLayout != null && navigationLayout.ColumnStyles.Count > 0)
            shellLayout.NavWidth = Math.Max(150, navWidthPreference > 0 ? navWidthPreference : appliedNavWidth);
        // The ask, not the clamped distance, so the next layout clamps it to the room that window has.
        // The file itself never holds a width this window could not place: the next process reads it
        // back and must be able to show it, and a width the splitter refuses would come back changed.
        if (browserSplit != null && browserSplit.Width > 0 && browserSplit.SplitterDistance > 0)
        {
            // The pane's own maximum, asked of the split itself. A limit worked out from the form
            // width misses the nav column and the splitter, and the next window then cannot hold the
            // width this file records. Placing the splitter past its maximum makes the control clamp
            // to the room the pane really has, and the distance is put back before the window closes.
            int held = browserSplit.SplitterDistance;
            int placeable = held;
            try
            {
                browserSplit.SplitterDistance = browserSplit.Width;
                placeable = browserSplit.SplitterDistance;
            }
            catch (ArgumentException) { }
            finally
            {
                try { browserSplit.SplitterDistance = held; } catch (ArgumentException) { }
            }
            int asked = Math.Max(held, browserSplitAsked);
            if (placeable > 0 && asked > placeable) asked = placeable;
            shellLayout.BrowserSplitWidth = asked;
        }
        if (mapSplit != null && mapSplit.Height > 0 && mapSplit.SplitterDistance > 0)
            shellLayout.MapSplitHeight = mapSplit.SplitterDistance;
        shellLayout.GridLayout = gridLayout;
        if (ModelBrowser != null) shellLayout.ModelThumbnailSize = ModelBrowser.ThumbnailSizeIndex;
        shellLayout.DetailsOpen = detailsToggle.Text != "Details";
        shellLayout.Section = ActiveSection;
        shellLayout.AssetId = InspectedAssetId ?? "";
        shellLayout.Queries.Clear();
        string[] names = SectionNames;
        for (int section = 0; section < sectionStates.Length && section < names.Length; section++)
            if (!String.IsNullOrEmpty(sectionStates[section].Query)) shellLayout.Queries[names[section]] = sectionStates[section].Query;
        // The box on screen is what the user sees, so it is what is saved, even when the section state
        // has not been written yet (a typed query is remembered without a navigation).
        if (activeSection >= 0 && activeSection < names.Length)
        {
            if (String.IsNullOrEmpty(search.Text)) shellLayout.Queries.Remove(names[activeSection]);
            else shellLayout.Queries[names[activeSection]] = search.Text;
        }
        shellLayout.Save(shellLayoutDirectory);
    }

    // The splitter can only sit between its two pane minimums at the width the split has now. A saved
    // width from a larger window leaves no room and the setter throws, and a window that opens narrower
    // than the two minimums together has no valid place at all. The range is measured first; when it is
    // empty both minimums come down to what the split can hold, and the list keeps a third of it.
    internal static void PlaceBrowserSplitter(SplitContainer split, int wanted)
    {
        if (split == null || split.Width <= 0) return;
        try
        {
            int lowest = Math.Max(1, split.Panel1MinSize);
            int highest = split.Width - Math.Max(1, split.Panel2MinSize) - split.SplitterWidth;
            if (highest < lowest)
            {
                split.Panel1MinSize = Math.Max(1, Math.Min(lowest, split.Width / 3));
                split.Panel2MinSize = Math.Max(1, split.Width - split.Panel1MinSize - split.SplitterWidth);
                lowest = split.Panel1MinSize;
                highest = split.Width - split.Panel2MinSize - split.SplitterWidth;
            }
            if (highest < lowest) return;
            placingSplitter = true;
            try { split.SplitterDistance = Math.Max(lowest, Math.Min(highest, wanted)); }
            finally { placingSplitter = false; }
        }
        catch (Exception) { }
    }

    // The list keeps the width it was given when the window changes size, so a window grown into a size
    // shows the same panes as one created at that size. A short window can then leave the inspector too
    // narrow: the action bar wraps and the preview is cut. When the preview is really cut, the list is
    // capped to leave the inspector the 400 px that NavigationWidthLimit reserves for it.
    private void KeepInspectorRoom()
    {
        if (!panesSettled) return;
        if (browserSplit == null || browserSplit.Panel2Collapsed || placingSplitter || IsDisposed || Disposing) return;
        if (browserSplit.Width <= 0) return;
        int lowest = browserSplit.Panel1MinSize;
        int asked = browserSplitAsked > 0 ? browserSplitAsked : browserSplit.SplitterDistance;
        if (asked < lowest) asked = lowest;
        int limit = browserSplit.Width - browserSplit.Panel2MinSize - browserSplit.SplitterWidth;
        int shown = activeSection == 0 && nativeCanvas != null && !nativeCanvas.IsDisposed ? VisiblePreviewHeight() : int.MaxValue;
        if (shown >= 0 && shown < 160)
        {
            int withRoom = browserSplit.Width - Math.Max(browserSplit.Panel2MinSize, 400) - browserSplit.SplitterWidth;
            if (withRoom >= lowest && withRoom < limit) limit = withRoom;
        }
        int want = Math.Min(asked, limit);
        if (want <= 0 || want == browserSplit.SplitterDistance) return;
        PlaceBrowserSplitter(browserSplit, want);
    }

    // The saved pane proportions, applied after the default layout so they can never leave a pane
    // smaller than its declared minimum. A value from an older or smaller window is clamped.
    private void RestoreShellPaneSizes()
    {
        if (shellLayout == null) return;
        try
        {
            if (browserSplit != null && shellLayout.BrowserSplitWidth > 0 && !browserSplit.Panel2Collapsed)
            {
                int limit = browserSplit.Width - browserSplit.Panel2MinSize - browserSplit.SplitterWidth;
                int wanted = Math.Max(browserSplit.Panel1MinSize, Math.Min(shellLayout.BrowserSplitWidth, limit));
                // The file's width is the ask. It is remembered even when this window is too narrow
                // to hold it, so a later save on this window keeps the user's width, not the clamp.
                browserSplitAsked = shellLayout.BrowserSplitWidth;
                if (wanted > 0 && wanted < limit)
                {
                    // F-25: set this only when the window is shown. Before that, the split can still
                    // report a zero splitter width, and moving it there leaves the panes unusable.
                    // The deferred set also lets the clamped nav width take effect first.
                    placingSplitter = true;
                    try
                    {
                        if (IsHandleCreated && Visible) browserSplit.SplitterDistance = wanted;
                        else Shown += delegate { try { if (!browserSplit.Panel2Collapsed) browserSplit.SplitterDistance = wanted; } catch (Exception) { } };
                    }
                    finally { placingSplitter = false; }
                }
            }
        }
        catch (Exception) { }
        try
        {
            if (mapSplit != null && shellLayout.MapSplitHeight > 0 && !mapSplit.Panel2Collapsed)
            {
                int limit = mapSplit.Height - mapSplit.Panel2MinSize - mapSplit.SplitterWidth;
                int wanted = Math.Max(mapSplit.Panel1MinSize, Math.Min(shellLayout.MapSplitHeight, limit));
                if (wanted > 0 && wanted < limit) mapSplit.SplitterDistance = wanted;
            }
        }
        catch (Exception) { }
        // The split is still narrow while the navigation column is being restored, so the saved width is
        // offered once more after this message. Without it a width the window can hold stayed at the
        // smaller value it was first clamped to.
        if (browserSplit != null && shellLayout != null && shellLayout.BrowserSplitWidth > 0 && IsHandleCreated)
        {
            int saved = shellLayout.BrowserSplitWidth;
            try
            {
                BeginInvoke((Action)delegate
                {
                    // The restored width is the width the file holds; the room rule is for a resize and
                    // must not change what a restart brings back.
                    if (!IsDisposed && browserSplit != null && !browserSplit.Panel2Collapsed)
                        PlaceBrowserSplitter(browserSplit, saved);
                });
            }
            catch (InvalidOperationException) { }
        }
    }

    // The second process is the same executable opened on the same workspace. An optional section
    // is passed through the same environment switch the probe uses, so Textures can be measured there.
    static string RunRestartProbe(string workspace, string pictures, string section, out int exit)
    {
        System.Diagnostics.ProcessStartInfo start = new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath,
            "-ShellProbe \"1500x900\" -Workspace \"" + workspace + "\" -Screenshots \"" + pictures + "\"");
        start.UseShellExecute = false;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.CreateNoWindow = true;
        if (!String.IsNullOrEmpty(section)) start.EnvironmentVariables["DQIX_PROBE_SECTION"] = section;
        string output = "";
        exit = -1;
        using (System.Diagnostics.Process probe = System.Diagnostics.Process.Start(start))
        {
            output = probe.StandardOutput.ReadToEnd() ?? "";
            probe.StandardError.ReadToEnd();
            if (!probe.WaitForExit(180000)) exit = -2; else exit = probe.ExitCode;
        }
        return output;
    }

    // The Problems line the second process printed, so a non-zero exit from it is named here instead of
    // showing only a number.
    static string ProbeProblems(string output)
    {
        foreach (string line in (output ?? "").Split(new string[] { "\r\n", "\n" }, StringSplitOptions.None))
            if (line.TrimStart().StartsWith("Problems:", StringComparison.Ordinal)) return line.Trim();
        return "none printed";
    }

    // The section, the search and the chosen asset the user had last. Runs once, after the first page
    // is ready, so it costs one navigation and no extra data read.
    private void RestoreShellPlace()
    {
        if (shellPlaceRestored || shellLayout == null) return;
        shellPlaceRestored = true;
        // The search text in the box was set before the window opened, and the page that just
        // rendered already applied it. A pending debounce would render the page a second time and
        // clear the chosen asset a moment after it was selected, so it is stopped here.
        debounce.Stop();
        if (shellLayout.GridLayout != gridLayout) SetGridLayout(shellLayout.GridLayout);
        if (ModelBrowser != null) ModelBrowser.ThumbnailSizeIndex = shellLayout.ModelThumbnailSize;
        if (!String.IsNullOrEmpty(shellLayout.LastError)) status.Text = "Layout not restored: " + shellLayout.LastError;
        // All Files is always the opening page; the saved section is kept in the layout file for
        // reference but is not restored over the default page.
        string asset = shellLayout.AssetId;
        if (String.IsNullOrEmpty(asset) || (ActiveSection != "Textures" && ActiveSection != "Sprites")) return;
        // The page may still be rendering when the window is shown, so the chosen asset is kept until
        // a rendered page holds it. Select it once, then forget it.
        pendingAssetRestore = asset;
        TryRestoreChosenAsset();
    }

    private void TryRestoreChosenAsset()
    {
        if (String.IsNullOrEmpty(pendingAssetRestore) || grid == null || grid.Rows.Count == 0) return;
        foreach (DataGridViewRow row in grid.Rows)
        {
            DqixViewerAsset item = row.Tag as DqixViewerAsset;
            if (item == null || item.Id != pendingAssetRestore) continue;
            try { grid.ClearSelection(); grid.CurrentCell = row.Cells[grid.Columns.Count > 1 ? 1 : 0]; row.Selected = true; }
            catch (Exception) { }
            // The ask is cleared only when the window really inspects the saved image, so a page
            // rendered afterwards puts the selection back instead of leaving an empty inspector.
            if (currentAsset != null && currentAsset.Id == pendingAssetRestore) pendingAssetRestore = null;
            return;
        }
    }

    // The widest the navigation column may be at the size this window has now: a third of the
    // window, and never so wide that the list and the inspector cannot hold their own minimums.
    // Those minimums are the ones the shell sets when it opens (see the Shown handler), and 150 is
    // the narrowest column that still fits one measured row.
    private int NavigationWidthLimit()
    {
        int width = ClientSize.Width > 0 ? ClientSize.Width : Width;
        if (width <= 0) return int.MaxValue;
        int splitter = browserSplit == null ? 4 : browserSplit.SplitterWidth;
        int limit = Math.Min(width / 3, width - 350 - 400 - splitter);
        return limit < 150 ? 150 : limit;
    }

    // Re-measure the two-line section labels with the font that is actually in effect.
    // The minimum 150 px column and 56 px rows preserve the 100% layout; larger fonts or
    // DPI-scaled rendering expand exactly as far as the measured text needs.
    private void ApplySectionNavigationMetrics()
    {
        if (applyingNavigationMetrics || IsDisposed || Disposing || navigationLayout == null || navigation == null || sectionButtons[0] == null) return;
        // A hidden navigation gives its column back to the working area instead of leaving a gap.
        if (!shellNavVisible) { navigationLayout.ColumnStyles[0].Width = 0; return; }
        applyingNavigationMetrics = true;
        navigationLayout.SuspendLayout();
        navigation.SuspendLayout();
        try
        {
        // Form.Scale/DPI autoscaling can scale padding and margins while the measured
        // absolute column and button sizes are recomputed. Keep these three constants
        // deterministic so measured text, not accumulated padding, decides the width.
        // A 4 px side padding keeps a 132 px row inside a 150 px column with room to spare, so a
        // vertical scrollbar never forces a horizontal one underneath the labels.
        navigation.Padding = new Padding(4);
        navigation.Margin = Padding.Empty;
        if (navigationHint != null) navigationHint.Margin = new Padding(3);
        int navWidth = Math.Max(150, navWidthPreference);
        Size[] sizes = new Size[navEntries.Count];
        for (int i = 0; i < navEntries.Count; i++)
        {
            NavEntry entry = navEntries[i];
            entry.Button.Margin = new Padding(3, entry.Primary ? 3 : 1, 3, entry.Primary ? 3 : 1);
            string text = entry.Primary ? entry.Label + "\r\n" + entry.Description : entry.Label;
            Size measured = TextRenderer.MeasureText(text, Font);
            sizes[i] = entry.Primary
                ? new Size(Math.Max(132, measured.Width + 18), Math.Max(56, measured.Height + 14))
                : new Size(Math.Max(132, measured.Width + 18), Math.Max(26, measured.Height + 8));
            navWidth = Math.Max(navWidth, sizes[i].Width + 18);
        }
        // F-25: a saved nav width from a larger window or another DPI leaves the list and the
        // inspector below their minimums; the inspector then has no height and the preview canvas
        // sits behind the action bar. Keep the nav inside the room this window has for the other
        // two panes, so the action bar cannot wrap the preview page away.
        // The measured text can need more than the saved ask, and that need belongs in the ask so a
        // restart with the same font keeps the labels whole. The window's room is not part of the ask.
        navWidthPreference = navWidth;
        navWidth = Math.Min(navWidth, NavigationWidthLimit());
        // Remember the label width, not the column: a restart adds the scrollbar allowance again.
        appliedNavWidth = navWidth;
        int buttonWidth = navWidth - 18;
        // A vertical scrollbar is needed when the measured rows no longer fit the visible
        // height. Reserve its width in the column and take it out of the buttons so the
        // labels keep their measured width and no horizontal scrollbar competes with them.
        int contentHeight = navigation.Padding.Vertical;
        for (int i = 0; i < navEntries.Count; i++) contentHeight += sizes[i].Height + navEntries[i].Button.Margin.Vertical;
        foreach (Label header in navHeaders)
        {
            header.Margin = new Padding(5, 4, 3, 1);
            contentHeight += header.GetPreferredSize(new Size(buttonWidth, 0)).Height + header.Margin.Vertical;
        }
        // The hint text is helpful, not required. It is the first thing to go when the window is
        // short, so every family stays reachable without a scrollbar and the measured labels keep
        // their width.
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
        // The scrollbar is taken out of the column, not out of the rows: a row keeps its measured
        // width and the panel never needs a second, horizontal scrollbar.
        // The scrollbar is taken out of the column, not out of the rows, with a few pixels of slack so
        // the rows can never sit exactly on the client edge and ask for a horizontal bar as well.
        int columnWidth = verticalScroll ? navWidth + SystemInformation.VerticalScrollBarWidth + 8 : navWidth;
        navigationLayout.ColumnStyles[0].Width = columnWidth;
        for (int i = 0; i < navEntries.Count; i++)
        {
            navEntries[i].Button.Width = buttonWidth;
            navEntries[i].Button.Height = sizes[i].Height;
        }
        foreach (Label header in navHeaders) header.MaximumSize = new Size(buttonWidth, 0);
        if (navigationHint != null) navigationHint.MaximumSize = new Size(buttonWidth, 0);
        navigation.PerformLayout();
        // The first pass can measure before the vertical scrollbar exists. One correction pass keeps a
        // second, horizontal scrollbar from appearing under labels that already fit.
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
    // Rows are sized from measured text in ApplySectionNavigationMetrics. This pass only corrects the
    // case where a scrollbar appeared afterwards and took width the rows had already been given.
    private void FitNavigationRows()
    {
        if (applyingNavigationMetrics || navigation == null) return;
        int available = navigation.ClientSize.Width - 14;
        if (available <= 40) return;
        bool changed = false;
        foreach (NavEntry entry in navEntries)
            if (entry.Button.Width > available) { entry.Button.Width = available; changed = true; }
        foreach (Label header in navHeaders)
            if (header.MaximumSize.Width > available) { header.MaximumSize = new Size(available, 0); changed = true; }
        if (navigationHint != null && navigationHint.MaximumSize.Width > available)
        { navigationHint.MaximumSize = new Size(available, 0); changed = true; }
        if (changed) navigation.PerformLayout();
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        ApplySectionNavigationMetrics();
        FitStatusAreaHeight();
    }
    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        ApplySectionNavigationMetrics();
        FitStatusAreaHeight();
    }
    protected override void OnShown(EventArgs e)
    {
        V1Trace("OnShown visible=" + Visible);
        base.OnShown(e);
        // The window handle now knows the real DPI and font; re-measure once after the
        // constructor-time estimate so first display at a scaled monitor is already complete.
        ApplySectionNavigationMetrics();
        FitStatusAreaHeight();
    }

    // The bottom status line must hold its full text height at 100%, 125% and 150% scaling.
    // A fixed 22 px row clipped the label once the font grew on a scaled monitor.
    private void FitStatusAreaHeight()
    {
        if (statusStrip == null || shellFrame == null || shellFrame.RowStyles.Count < 4) return;
        Font font = statusStrip.Font ?? Font;
        int textHeight = TextRenderer.MeasureText("Ag", font).Height;
        int wanted = Math.Max(22, textHeight + 8);
        if (statusStrip.Height != wanted) statusStrip.Height = wanted;
        RowStyle row = shellFrame.RowStyles[3];
        if (row.SizeType != SizeType.Absolute || (int)Math.Round(row.Height) != wanted)
            shellFrame.RowStyles[3] = new RowStyle(SizeType.Absolute, wanted);
    }

    // ---- application shell ----------------------------------------------------------------

    // The single navigation surface. Every implemented family is a row here, in the order a user
    // looks for it: pictures, the world, the interface, sound, then the data surfaces and research.
    // Those last families used to be reachable only through buttons in a heading or not at all.
    private void BuildNavigation()
    {
        navEntries.Clear(); navHeaders.Clear();
        AddNavHeader("Start", "Default catalog and viewer router");
        AddNavFamily("SectionAllFiles", "All Files", "Searchable catalog", "A&ll files", false, "All Files");
        AddNavHeader("Images", "Original pixels and assembled sprites");
        AddNavFamily("SectionTextures", "Textures", "Original images", "&Textures", true, "Textures");
        AddNavFamily("SectionSprites", "Sprites", "Assembled sprites", "&Sprites", true, "Sprites");
        AddNavHeader("World", "Maps, models and player parts");
        AddNavFamily("SectionMaps", "Maps", "Game maps", "M&aps", true, "Maps");
        AddNavFamily("SectionModels", "Models", "Static models", "M&odels", true, "Models");
        AddNavFamily("SectionPlayerPreview", "Player Preview", "Assembled player", "&Player preview", true, "Player Preview");
        AddNavHeader("Interface and sound", "Fonts, battle UI and audio");
        AddNavFamily("SectionFonts", "Fonts", "Inspection masks", "&Fonts", true, "Fonts");
        AddNavFamily("SectionSymbols", "Battle UI", "Palette contexts", "&Battle UI", true, "Symbols");
        AddNavFamily("SectionAudio", "Audio", "Bytes / PCM WAV", "&Audio", true, "Audio");
        AddNavHeader("Media", "Animation clips and movies");
        AddNavFamily("SectionAnimations", "Animations", "Native clips", "A&nimations", false, "Animations");
        AddNavFamily("SectionMovies", "Movies", "MODS player / MP4", "Mo&vies", false, "Movies");
        AddNavHeader("Data and research", "The text tables and packages");
        AddNavFamily("SectionText", "Text", "Strings with evidence", "&Text", false, "Text");
        AddNavFamily("SectionGameplay", "Gameplay", "Typed string rows", "&Gameplay", false, "Gameplay");
        AddNavFamily("SectionPackages", "Packages", "One .gp2 as a unit", "&Packages", false, "Packages");
        AddNavFamily("SectionGameFonts", "Game fonts", "Real fi/fd bank pair", "&Game fonts", false, "Game fonts");
        AddNavFamily("SectionResearch", "Research", "Notes and citations", "&Research", false, "Research");
        navigationHint = new Label { AutoSize = true, Text = "Ctrl+1 to Ctrl+6: main sections\r\nCtrl+F: search\r\nPicks stay shared; fonts and battle UI keep their own.", Margin = new Padding(4, 8, 3, 2) };
        navigation.Controls.Add(navigationHint);
    }

    private void AddNavFamily(string name, string label, string description, string mnemonic, bool primary, string family)
    {
        string text = primary && description.Length > 0 ? mnemonic + "\r\n" + description : mnemonic;
        Button button = new Button {
            Name = name, Text = text, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
            AccessibleName = label, AccessibleDescription = description, TabIndex = navEntries.Count
        };
        button.Click += delegate { Guard(delegate { OpenFamily(family); }); };
        NavEntry entry = new NavEntry { Button = button, Label = label, Description = description, Family = family, Primary = primary };
        navEntries.Add(entry);
        navigation.Controls.Add(button);
        for (int i = 0; i < sectionButtons.Length; i++)
            if (family == new string[] { "Textures", "Sprites", "Maps", "Models", "Fonts", "Symbols" }[i]) sectionButtons[i] = button;
        if (family == "Audio") audioSectionButton = button;
        if (family == "Player Preview") playerPreviewSectionButton = button;
    }

    private void AddNavHeader(string title, string description)
    {
        Label header = new Label {
            Text = title.ToUpperInvariant(), AutoSize = true, Margin = new Padding(6, 10, 3, 2),
            Font = new Font(Font.FontFamily, Math.Max(7f, Font.Size - 1f), FontStyle.Bold),
            AccessibleName = title + " group", AccessibleDescription = description
        };
        navHeaders.Add(header);
        navigation.Controls.Add(header);
    }

    // The six top menus, in order: File, 2D, 3D, Data, Text, View. The left column is gone, so every
    // viewer is reachable from here (or through All Files). Each viewer has one submenu; the deepest
    // nesting is one submenu. The actions call the existing handlers.
    private MenuStrip BuildMainMenu()
    {
        MenuStrip menu = new MenuStrip { Name = "MainMenu", Dock = DockStyle.Fill, AccessibleName = "Main menu", TabStop = false };

        ToolStripMenuItem file = new ToolStripMenuItem("&File") { Name = "FileMenu" };
        AddMenuAction(file, "All Files", "FileAllFiles", delegate { Guard(delegate { OpenFamily("All Files"); }); });
        AddMenuAction(file, "Monsters", "FileMonsters", delegate { Guard(delegate { OpenMonstersTab(); }); });
        AddMenuAction(file, "Equipment && Items", "FileEquipmentItems", delegate { Guard(delegate { OpenEquipmentItemsTab(); }); });
        AddMenuSeparator(file);
        AddMenuAction(file, "Prepare a ROM...", "FilePrepare", delegate { Guard(OpenPreparationDialog); });
        AddMenuAction(file, "Rebuild name index", "FileRebuildSemanticIndex", delegate { Guard(delegate { RebuildSemanticIndex(); }); });
        AddMenuAction(file, "Export selected PNGs...", "FileExportSelected", delegate { Guard(ChooseExportFolder); });
        AddMenuAction(file, "Export current preview...", "FileExportPreview", delegate { Guard(RunExportPreview); });
        AddMenuAction(file, "Export model as glTF...", "FileExportGltf", delegate { Guard(RunGltfExport); });
        AddMenuAction(file, "Export model as GLB...", "FileExportGlb", delegate { Guard(RunGlbExport); });
        AddMenuAction(file, "Export model as OBJ...", "FileExportObj", delegate { Guard(RunObjExport); });
        AddMenuSeparator(file);
        AddMenuAction(file, "Source and workspace repair...", "FileRepair", delegate { Guard(OpenSourceRepairDialog); });
        AddMenuSeparator(file);
        AddMenuAction(file, "Close", "FileClose", delegate { Close(); });
        menu.Items.Add(file);

        ToolStripMenuItem twoD = new ToolStripMenuItem("&2D") { Name = "TwoDMenu" };
        Build2DMenu(twoD);
        menu.Items.Add(twoD);

        ToolStripMenuItem threeD = new ToolStripMenuItem("&3D") { Name = "ThreeDMenu" };
        Build3DMenu(threeD);
        menu.Items.Add(threeD);

        ToolStripMenuItem data = new ToolStripMenuItem("&Data") { Name = "DataMenu" };
        BuildDataMenu(data);
        menu.Items.Add(data);

        ToolStripMenuItem text = new ToolStripMenuItem("&Text") { Name = "TextMenu" };
        BuildTextMenu(text);
        menu.Items.Add(text);

        ToolStripMenuItem view = new ToolStripMenuItem("&View") { Name = "ViewMenu" };
        // Grid layout and Dark theme live only in the View menu; each shows its on/off state as a
        // check mark and the mark is read back from the live viewer whenever the menu opens.
        gridMenuItem = CheckMenuItem("Grid layout", false, delegate(bool on) { SetGridLayout(on); }); gridMenuItem.Name = "ViewGridLayout";
        themeMenuItem = CheckMenuItem("Dark theme", false, delegate(bool on) { SetDarkMode(on); }); themeMenuItem.Name = "ViewDarkTheme";
        detailsMenuItem = CheckMenuItem("Details", false, delegate(bool on) { SetDetails(on); }); detailsMenuItem.Name = "ViewDetails";
        previewMenuItem = CheckMenuItem("Focus preview", false, delegate(bool on) { SetPreviewExpanded(on); }); previewMenuItem.Name = "ViewFocusPreview";
        inspectorMenuItem = CheckMenuItem("Inspector panel", true, delegate(bool on) { SetInspectorVisible(on); }); inspectorMenuItem.Name = "ViewInspector";
        view.DropDownItems.Add(gridMenuItem);
        view.DropDownItems.Add(themeMenuItem);
        view.DropDownItems.Add(new ToolStripSeparator());
        view.DropDownItems.Add(detailsMenuItem);
        view.DropDownItems.Add(previewMenuItem);
        view.DropDownItems.Add(inspectorMenuItem);
        view.DropDownItems.Add(new ToolStripSeparator());
        AddMenuAction(view, "Reset layout", "ViewResetLayout", delegate { Guard(ResetShellLayout); });
        view.DropDownItems.Add(new ToolStripSeparator());
        AddMenuAction(view, "Run self-test...", "ViewSelfTest", delegate { Guard(RunSelfTestFromMenu); });
        AddMenuAction(view, "About", "ViewAbout", delegate { ShowAbout(); });
        menu.Items.Add(view);

        foreach (ToolStripItem item in menu.Items)
        {
            ToolStripMenuItem top = item as ToolStripMenuItem;
            if (top != null) top.DropDownOpening += delegate { SyncMenuChecks(); };
        }
        SyncMenuChecks();
        return menu;
    }

    private static void AddMenuSeparator(ToolStripMenuItem parent)
    {
        parent.DropDownItems.Add(new ToolStripSeparator());
    }

    private static ToolStripMenuItem AddMenuAction(ToolStripMenuItem parent, string text, string name, Action action)
    {
        ToolStripMenuItem item = MenuItem(text, action);
        item.Name = name;
        parent.DropDownItems.Add(item);
        return item;
    }

    private static ToolStripMenuItem AddMenuSub(ToolStripMenuItem parent, string text, string name)
    {
        ToolStripMenuItem item = new ToolStripMenuItem(text) { Name = name };
        parent.DropDownItems.Add(item);
        return item;
    }

    // A check mark item whose click toggles the named state. The mark is refreshed from live state
    // every time a menu opens, so it never disagrees with the viewer.
    private static ToolStripMenuItem AddMenuCheck(ToolStripMenuItem parent, string text, string name, Action<bool> changed)
    {
        ToolStripMenuItem item = new ToolStripMenuItem(text) { Name = name };
        item.Click += delegate { changed(!item.Checked); };
        parent.DropDownItems.Add(item);
        return item;
    }

    // One item of a radio-style group (display zoom, padding, background, text order).
    private static ToolStripMenuItem AddMenuChoice(ToolStripMenuItem parent, string text, string name, Action select)
    {
        ToolStripMenuItem item = new ToolStripMenuItem(text) { Name = name };
        item.Click += delegate { select(); };
        parent.DropDownItems.Add(item);
        return item;
    }

    private void Build2DMenu(ToolStripMenuItem twoD)
    {
        int[] zooms = new int[] { 1, 2, 4, 8 };
        int[] pads = new int[] { 0, 8, 16, 32 };

        ToolStripMenuItem textures = AddMenuSub(twoD, "Textures", "TwoDTexturesMenu");
        AddMenuAction(textures, "Open Textures", "TwoDOpenTextures", delegate { Guard(delegate { OpenFamily("Textures"); }); });
        AddMenuSeparator(textures);
        for (int i = 0; i < zooms.Length; i++)
        {
            int zoom = zooms[i];
            textureZoomMenuItems[i] = AddMenuChoice(textures, "Display zoom " + zoom + "x", "TwoDTextureZoom" + zoom, delegate { SetPreviewZoom(nativeCanvas, nativeZoomBox, zoom); });
        }
        AddMenuAction(textures, "Fit to window", "TwoDTextureFit", delegate { Guard(delegate { nativeCanvas.Fit(); if (nativeZoomBox != null) nativeZoomBox.SelectedIndex = ZoomIndex(nativeCanvas.Zoom); SyncMenuChecks(); }); });
        AddMenuAction(textures, "Actual size (1:1)", "TwoDTextureOneToOne", delegate { SetPreviewZoom(nativeCanvas, nativeZoomBox, 1); });
        AddMenuSeparator(textures);
        for (int i = 0; i < pads.Length; i++)
        {
            int pad = pads[i];
            texturePaddingMenuItems[i] = AddMenuChoice(textures, "Padding " + pad + " px", "TwoDTexturePadding" + pad, delegate { SetPreviewPadding(nativeCanvas, nativePadBox, pad); });
        }
        AddMenuSeparator(textures);
        AddMenuAction(textures, "Open original file", "TwoDOpenOriginal", delegate {
            if (currentAsset != null) Guard(delegate { library.ReadNative(currentAsset).Dispose(); System.Diagnostics.Process.Start(currentAsset.Path); });
        });
        AddMenuAction(textures, "Show related sprite", "TwoDRelatedSprite", delegate { if (inspectorTabs != null) inspectorTabs.SelectedIndex = 1; });
        AddMenuAction(textures, "Show related models", "TwoDRelatedModels", delegate { Guard(OpenModels); });

        ToolStripMenuItem sprites = AddMenuSub(twoD, "Sprites", "TwoDSpritesMenu");
        AddMenuAction(sprites, "Open Sprites", "TwoDOpenSprites", delegate { Guard(delegate { OpenFamily("Sprites"); }); });
        AddMenuSeparator(sprites);
        for (int i = 0; i < zooms.Length; i++)
        {
            int zoom = zooms[i];
            spriteZoomMenuItems[i] = AddMenuChoice(sprites, "Display zoom " + zoom + "x", "TwoDSpriteZoom" + zoom, delegate { SetPreviewZoom(spriteCanvas, spriteZoomBox, zoom); });
        }
        AddMenuAction(sprites, "Fit to window", "TwoDSpriteFit", delegate { Guard(delegate { spriteCanvas.Fit(); if (spriteZoomBox != null) spriteZoomBox.SelectedIndex = ZoomIndex(spriteCanvas.Zoom); SyncMenuChecks(); }); });
        AddMenuAction(sprites, "Actual size (1:1)", "TwoDSpriteOneToOne", delegate { SetPreviewZoom(spriteCanvas, spriteZoomBox, 1); });
        AddMenuSeparator(sprites);
        for (int i = 0; i < pads.Length; i++)
        {
            int pad = pads[i];
            spritePaddingMenuItems[i] = AddMenuChoice(sprites, "Padding " + pad + " px", "TwoDSpritePadding" + pad, delegate { SetPreviewPadding(spriteCanvas, spritePadBox, pad); });
        }

        ToolStripMenuItem fonts = AddMenuSub(twoD, "Fonts", "TwoDFontsMenu");
        AddMenuAction(fonts, "Open Fonts", "TwoDOpenFonts", delegate { Guard(delegate { OpenFamily("Fonts"); }); });
        AddMenuSeparator(fonts);
        for (int i = 0; i < zooms.Length; i++)
        {
            int zoom = zooms[i];
            fontZoomMenuItems[i] = AddMenuChoice(fonts, "Display zoom " + zoom + "x", "TwoDFontZoom" + zoom, delegate { SetBrowserZoom(true, "FontZoom", zoom); });
        }

        ToolStripMenuItem symbols = AddMenuSub(twoD, "Battle UI", "TwoDSymbolsMenu");
        AddMenuAction(symbols, "Open Battle UI", "TwoDOpenSymbols", delegate { Guard(delegate { OpenFamily("Symbols"); }); });
        AddMenuSeparator(symbols);
        for (int i = 0; i < zooms.Length; i++)
        {
            int zoom = zooms[i];
            symbolZoomMenuItems[i] = AddMenuChoice(symbols, "Display zoom " + zoom + "x", "TwoDSymbolZoom" + zoom, delegate { SetBrowserZoom(false, "SymbolZoom", zoom); });
        }

        AddMenuSeparator(twoD);
        ToolStripMenuItem background = AddMenuSub(twoD, "Background", "TwoDBackgroundMenu");
        string[] backgrounds = new string[] { "Checkerboard", "White", "Black", "Gray" };
        for (int i = 0; i < backgrounds.Length; i++)
        {
            int value = i;
            backgroundMenuItems[i] = AddMenuChoice(background, backgrounds[i], "TwoDBackground" + backgrounds[i], delegate {
                previewAppearance.Background = (DqixPreviewBackground)value;
                SyncMenuChecks();
            });
        }
                checkerboardMenuItem = AddMenuCheck(twoD, "Transparency checkerboard", "TwoDCheckerboard", delegate(bool on) {
            previewAppearance.Background = on ? DqixPreviewBackground.Checkerboard : DqixPreviewBackground.Gray;
            SyncMenuChecks();
        });

        // "Hide images used by" moved here from the texture library's top band. The check marks read
        // the same three filter states as the grid, so the menu always shows what is hidden.
        ToolStripMenuItem hideImages = AddMenuSub(twoD, "Hide images used by", "TwoDHideImagesMenu");
        hideImages.ToolTipText = "Original images: hide images used by sprites, 3D models or maps. Picks, exports and manifests do not change.";
        excludeSpriteMenuItem = AddMenuCheck(hideImages, "Sprites", "TwoDHideSprites", delegate(bool on) {
            excludeSpriteTextures.Checked = on;
            SyncMenuChecks();
        });
        excludeModelMenuItem = AddMenuCheck(hideImages, "3D models", "TwoDHideModels", delegate(bool on) {
            excludeModelTextures.Checked = on;
            SyncMenuChecks();
        });
        excludeMapMenuItem = AddMenuCheck(hideImages, "Maps", "TwoDHideMaps", delegate(bool on) {
            excludeMapTextures.Checked = on;
            SyncMenuChecks();
        });
    }

    private void Build3DMenu(ToolStripMenuItem threeD)
    {
        ToolStripMenuItem maps = AddMenuSub(threeD, "Maps", "ThreeDMapsMenu");
        AddMenuAction(maps, "Open Maps", "ThreeDOpenMaps", delegate { Guard(delegate { OpenFamily("Maps"); }); });

        ToolStripMenuItem models = AddMenuSub(threeD, "Models", "ThreeDModelsMenu");
        AddMenuAction(models, "Open Models", "ThreeDOpenModels", delegate { Guard(delegate { OpenFamily("Models"); }); });
        AddMenuSeparator(models);
        AddModelMenuToggle(models, "Animations panel", "ThreeDModelAnimationsPanel", "ModelAnimationsPanel");
        AddMenuAction(models, "Rebuild index", "ThreeDModelRebuildIndex", delegate { Guard(delegate { EnsureModels(); ModelBrowser.RebuildIndex(); }); });
        AddMenuSeparator(models);
        AddModelMenuToggle(models, "DS screen (256 x 192)", "ThreeDModelDsScreen", "DsScreenToggle");
        AddModelMenuToggle(models, "Lighting", "ThreeDModelLighting", "ModelLighting");
        AddModelMenuToggle(models, "Wireframe", "ThreeDModelWireframe", "ModelWireframe");
        AddModelMenuToggle(models, "Skeleton", "ThreeDModelSkeleton", "ModelSkeleton");
        AddModelMenuToggle(models, "Textures", "ThreeDModelTextures", "ModelTextures");
        AddModelMenuToggle(models, "Bounds", "ThreeDModelBounds", "ModelBounds");
        AddMenuSeparator(models);
        AddModelMenuToggle(models, "Smooth motion", "ThreeDModelSmoothMotion", "SmoothMotion");
        AddModelMenuToggle(models, "Material animation", "ThreeDModelMaterialAnimation", "MaterialAnimation");
        AddModelMenuToggle(models, "Ambient/specular tint", "ThreeDModelAmbientTint", "AmbientTint");
        AddModelMenuToggle(models, "Cross-container animation (tentative)", "ThreeDModelCrossContainer", "CrossContainer");

        ToolStripMenuItem player = AddMenuSub(threeD, "Player Preview", "ThreeDPlayerPreviewMenu");
        AddMenuAction(player, "Open Player Preview", "ThreeDOpenPlayerPreview", delegate { Guard(delegate { OpenFamily("Player Preview"); }); });

        ToolStripMenuItem animations = AddMenuSub(threeD, "Animations", "ThreeDAnimationsMenu");
        AddMenuAction(animations, "Open Animations", "ThreeDOpenAnimations", delegate { Guard(delegate { OpenFamily("Animations"); }); });
    }

    private void BuildDataMenu(ToolStripMenuItem data)
    {
        foreach (string[] entry in new string[][] {
            new string[] { "Gameplay", "Gameplay" },
            new string[] { "Audio", "Audio" },
            new string[] { "Packages", "Packages" },
            new string[] { "Movies", "Movies" },
            new string[] { "Research", "Research" } })
        {
            string family = entry[0];
            ToolStripMenuItem sub = AddMenuSub(data, family, "Data" + family.Replace(" ", "") + "Menu");
            AddMenuAction(sub, "Open " + family, "DataOpen" + family.Replace(" ", ""), delegate { Guard(delegate { OpenFamily(family); }); });
        }
    }

    private void BuildTextMenu(ToolStripMenuItem text)
    {
        ToolStripMenuItem strings = AddMenuSub(text, "Text", "TextStringsMenu");
        AddMenuAction(strings, "Open Text", "TextOpenStrings", delegate { Guard(delegate { OpenFamily("Text"); }); });
        AddMenuSeparator(strings);
        textMenuOrderMenuItem = AddMenuChoice(strings, "Menu order (instructions)", "TextOrderMenu", delegate { SetTextOrder(true); });
        textFileOrderMenuItem = AddMenuChoice(strings, "File order (string block)", "TextOrderFile", delegate { SetTextOrder(false); });

        ToolStripMenuItem fonts = AddMenuSub(text, "Game fonts", "TextGameFontsMenu");
        AddMenuAction(fonts, "Open Game fonts", "TextOpenGameFonts", delegate { Guard(delegate { OpenFamily("Game fonts"); }); });
        AddMenuSeparator(fonts);
        gameFontAtlasMenuItem = AddMenuCheck(fonts, "Glyph atlas", "TextGameFontAtlas", delegate(bool on) { SetGameFontAtlas(on); });
    }

    private void AddModelMenuToggle(ToolStripMenuItem parent, string text, string itemName, string controlName)
    {
        modelMenuToggles[controlName] = AddMenuCheck(parent, text, itemName, delegate(bool on) { SetModelToggle(controlName, on); });
    }

    private static CheckBox FindCheckBox(Control root, string name)
    {
        if (root == null) return null;
        Control[] found = root.Controls.Find(name, true);
        return found.Length == 0 ? null : found[0] as CheckBox;
    }

    private static ComboBox FindCombo(Control root, string name)
    {
        if (root == null) return null;
        Control[] found = root.Controls.Find(name, true);
        return found.Length == 0 ? null : found[0] as ComboBox;
    }

    // A browser's own display zoom box is hidden from the pane because the 2D menu now sets it; the
    // box stays in the panel so its existing handler still does the work.
    private static void HideViewerChoice(Control root, string comboName)
    {
        ComboBox combo = FindCombo(root, comboName);
        if (combo == null) return;
        Control parent = combo.Parent;
        if (parent != null)
        {
            int index = parent.Controls.IndexOf(combo);
            if (index > 0 && parent.Controls[index - 1] is Label) parent.Controls[index - 1].Visible = false;
        }
        combo.Visible = false;
    }

    private void SetPreviewZoom(DqixPixelCanvas canvas, ComboBox box, int zoom)
    {
        canvas.Zoom = zoom;
        if (box != null) box.SelectedIndex = ZoomIndex(zoom);
        SyncMenuChecks();
    }

    private void SetPreviewPadding(DqixPixelCanvas canvas, ComboBox box, int pad)
    {
        canvas.Pad = pad;
        if (box != null)
        {
            int index = box.Items.IndexOf(pad);
            if (index >= 0) box.SelectedIndex = index;
        }
        SyncMenuChecks();
    }

    private void SetBrowserZoom(bool fonts, string comboName, int zoom)
    {
        if (fonts) { if (FontBrowser == null) EnsureFonts(); }
        else { if (SymbolBrowser == null) EnsureSymbols(); }
        ComboBox box = FindCombo(fonts ? (Control)FontBrowser : (Control)SymbolBrowser, comboName);
        if (box != null)
        {
            int index = box.Items.IndexOf(zoom);
            if (index >= 0) box.SelectedIndex = index;
        }
        SyncMenuChecks();
    }

    private void SetModelToggle(string controlName, bool on)
    {
        EnsureModels();
        CheckBox box = FindCheckBox(ModelBrowser, controlName);
        if (box != null && box.Checked != on) box.Checked = on;
        SyncMenuChecks();
    }

    private void SetTextOrder(bool menuOrder)
    {
        if (TextBrowser != null) TextBrowser.SetOrder(menuOrder);
        SyncMenuChecks();
    }

    private void SetGameFontAtlas(bool on)
    {
        if (GameFontView == null) Guard(delegate { OpenFamily("Game fonts"); });
        CheckBox box = FindCheckBox(GameFontView, "GameFontAtlasToggle");
        if (box != null && box.Checked != on) box.Checked = on;
        SyncMenuChecks();
    }

    private int BrowserZoomIndex(bool fonts, string comboName)
    {
        ComboBox box = FindCombo(fonts ? (Control)FontBrowser : (Control)SymbolBrowser, comboName);
        if (box == null || box.SelectedItem == null) return -1;
        int zoom;
        if (!Int32.TryParse(Convert.ToString(box.SelectedItem, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out zoom)) return -1;
        return ZoomIndex(zoom);
    }

    private static void MarkZoomChoice(ToolStripMenuItem[] items, int index)
    {
        for (int i = 0; i < items.Length; i++)
            if (items[i] != null) items[i].Checked = i == index;
    }

    private static void MarkPaddingChoice(ToolStripMenuItem[] items, int pad)
    {
        int[] pads = new int[] { 0, 8, 16, 32 };
        for (int i = 0; i < items.Length; i++)
            if (items[i] != null) items[i].Checked = pads[i] == pad;
    }

    // Every check mark is read from the live viewer, so a mark can never say something the viewer
    // is not doing. Runs when a top menu opens and after any change made from a menu or toolbar.
    private void SyncMenuChecks()
    {
        if (gridMenuItem != null) gridMenuItem.Checked = gridLayout;
        if (themeMenuItem != null) themeMenuItem.Checked = theme.IsDark;
        if (detailsMenuItem != null) detailsMenuItem.Checked = detailsToggle != null && detailsToggle.Selected;
        if (previewMenuItem != null) previewMenuItem.Checked = previewExpanded;
        if (inspectorMenuItem != null) inspectorMenuItem.Checked = inspectorVisible;
        for (int i = 0; i < backgroundMenuItems.Length; i++)
            if (backgroundMenuItems[i] != null) backgroundMenuItems[i].Checked = (int)previewAppearance.Background == i;
                if (checkerboardMenuItem != null) checkerboardMenuItem.Checked = previewAppearance.Background == DqixPreviewBackground.Checkerboard;
        bool texturesFamily = ActiveSection == "Textures";
        if (excludeSpriteMenuItem != null) { excludeSpriteMenuItem.Checked = excludeSpriteTextures.Checked; excludeSpriteMenuItem.Enabled = texturesFamily; }
        if (excludeModelMenuItem != null) { excludeModelMenuItem.Checked = excludeModelTextures.Checked; excludeModelMenuItem.Enabled = texturesFamily; }
        if (excludeMapMenuItem != null) { excludeMapMenuItem.Checked = excludeMapTextures.Checked; excludeMapMenuItem.Enabled = texturesFamily; }
        MarkZoomChoice(textureZoomMenuItems, ZoomIndex(nativeCanvas.Zoom));
        MarkZoomChoice(spriteZoomMenuItems, ZoomIndex(spriteCanvas.Zoom));
        MarkPaddingChoice(texturePaddingMenuItems, nativePadBox == null ? -1 : nativePadBox.SelectedIndex < 0 ? -1 : new int[] { 0, 8, 16, 32 }[Math.Min(3, nativePadBox.SelectedIndex)]);
        MarkPaddingChoice(spritePaddingMenuItems, spritePadBox == null ? -1 : spritePadBox.SelectedIndex < 0 ? -1 : new int[] { 0, 8, 16, 32 }[Math.Min(3, spritePadBox.SelectedIndex)]);
        MarkZoomChoice(fontZoomMenuItems, BrowserZoomIndex(true, "FontZoom"));
        MarkZoomChoice(symbolZoomMenuItems, BrowserZoomIndex(false, "SymbolZoom"));
        foreach (KeyValuePair<string, ToolStripMenuItem> entry in modelMenuToggles)
        {
            CheckBox box = FindCheckBox(ModelBrowser, entry.Key);
            entry.Value.Checked = box != null && box.Checked;
        }
        if (textMenuOrderMenuItem != null && textFileOrderMenuItem != null && TextBrowser != null)
        {
            bool menuOrder = TextBrowser.OrderIsMenuOrder;
            textMenuOrderMenuItem.Checked = menuOrder;
            textFileOrderMenuItem.Checked = !menuOrder;
        }
        if (gameFontAtlasMenuItem != null)
        {
            CheckBox atlas = FindCheckBox(GameFontView, "GameFontAtlasToggle");
            gameFontAtlasMenuItem.Checked = atlas != null && atlas.Checked;
        }
    }

    // The two jobs the window could not start before: preparing a workspace, and running the self-test.
    // Both use the code that already exists; neither changes native bytes.
    private string ShellWorkspaceRoot()
    {
        // A caller can name a different folder, so a preparation can be tried without touching the
        // workspace this window has open.
        string chosen = Environment.GetEnvironmentVariable("DQIX_PREPARE_WORKSPACE");
        if (!String.IsNullOrEmpty(chosen)) return chosen;
        try
        {
            string preferences = shellLayoutDirectory;
            if (String.IsNullOrEmpty(preferences)) return null;
            return Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(preferences)));
        }
        catch (Exception) { return null; }
    }

    // Test seam for the preparation child process. A test can replace Process.Start with a short
    // child that exits without preparing a ROM, while the parent still runs the real command line,
    // the real -NoOpen argument, and the real asynchronous wait.
    public static Func<System.Diagnostics.ProcessStartInfo, System.Diagnostics.Process> PreparationStartHook;

    public static System.Diagnostics.ProcessStartInfo BuildPreparationStartInfo(string romPath, string workspace)
    {
        System.Diagnostics.ProcessStartInfo start = new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath,
            "-Prepare \"" + romPath + "\" -Workspace \"" + workspace + "\" -NoOpen");
        start.UseShellExecute = false;
        return start;
    }

    // Runs the preparation child without blocking the message loop. -NoOpen keeps the child from
    // opening a second viewer, so a successful preparation leaves exactly this one responsive viewer.
    public async System.Threading.Tasks.Task RunPreparationAsync(string romPath, string workspace)
    {
        System.Diagnostics.ProcessStartInfo start = BuildPreparationStartInfo(romPath, workspace);
        Func<System.Diagnostics.ProcessStartInfo, System.Diagnostics.Process> hook = PreparationStartHook;
        using (System.Diagnostics.Process child = hook != null ? hook(start) : System.Diagnostics.Process.Start(start))
        {
            if (child == null) throw new InvalidOperationException("Preparation could not start.");
            UseWaitCursor = true;
            try
            {
                await System.Threading.Tasks.Task.Run(delegate { child.WaitForExit(); });
                status.Text = child.ExitCode == 0
                    ? "Prepared the workspace. Close and start the viewer again to open it."
                    : "Preparation stopped with exit code " + child.ExitCode.ToString(CultureInfo.InvariantCulture) + ". The report is in the workspace Diagnostics folder.";
            }
            finally { UseWaitCursor = false; }
        }
    }

    // V1.0 needs no PowerShell. Preparation runs in this same executable, in a child process, so the
    // window never searches for a script and never starts a shell.
    private async void OpenPreparationDialog()
    {
        string workspace = ShellWorkspaceRoot();
        if (String.IsNullOrEmpty(workspace)) { status.Text = "Preparation needs a workspace folder; this window has none."; return; }
        string romPath;
        using (OpenFileDialog picker = new OpenFileDialog())
        {
            picker.Title = "Choose your Dragon Quest IX (USA) ROM";
            picker.Filter = "Nintendo DS ROM (*.nds)|*.nds|All files (*.*)|*.*";
            picker.CheckFileExists = true;
            if (picker.ShowDialog(this) != DialogResult.OK) { status.Text = "Preparation closed with no new build."; return; }
            romPath = picker.FileName;
        }
        try { await RunPreparationAsync(romPath, workspace); }
        catch (Exception error) { status.Text = "Preparation failed: " + error.Message; }
    }

    private void RunSelfTestFromMenu()
    {
        string workspace = ShellWorkspaceRoot();
        if (String.IsNullOrEmpty(workspace)) { status.Text = "The self-test needs a workspace folder; this window has none."; return; }
        // The report and the pictures belong to the workspace Diagnostics folder, not to the system
        // TEMP folder.
        string folder = Path.Combine(Path.Combine(workspace, "Diagnostics"), "selftest-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(folder);
        string report = Path.Combine(folder, "report.txt");
        System.Diagnostics.ProcessStartInfo start = new System.Diagnostics.ProcessStartInfo(Application.ExecutablePath,
            "-SelfTest -Workspace \"" + workspace + "\" -Screenshots \"" + Path.Combine(folder, "shots") + "\" -Report \"" + report + "\"");
        // The self-test runs in a second process so this window stays usable. It starts with normal
        // handles from the application's own folder, because a launch with no console and an inherited
        // working folder has been seen to stall a picture step.
        start.UseShellExecute = true;
        start.WorkingDirectory = AppContext.BaseDirectory;
        System.Diagnostics.Process.Start(start);
        status.Text = "Self-test started in a second process. Its report will be " + report;
    }

    private void AddNavigationItem(ToolStripMenuItem parent, string family, string shortcut)
    {
        ToolStripMenuItem item = MenuItem(family, delegate { Guard(delegate { OpenFamily(family); }); });
        item.Name = "Nav" + family.Replace(" ", "");
        if (shortcut.Length > 0) item.ShortcutKeyDisplayString = shortcut;
        parent.DropDownItems.Add(item);
    }

    private static ToolStripMenuItem MenuItem(string text, Action action)
    {
        ToolStripMenuItem item = new ToolStripMenuItem(text);
        item.Click += delegate { action(); };
        return item;
    }

    private static ToolStripMenuItem CheckMenuItem(string text, bool initial, Action<bool> action)
    {
        ToolStripMenuItem item = new ToolStripMenuItem(text) { CheckOnClick = true, Checked = initial };
        item.Click += delegate { action(item.Checked); };
        return item;
    }

    // One toolbar row: the two view controls, the export and refresh actions, the shared search box,
    // the Explore/Research mode button and the Details button. It wraps in a narrow window and is
    // not a second navigation surface. Grid layout and dark theme are in the View menu only.
    private DqixModelButton ToolbarButton(DqixModelButtonGroup group, string text, string name, DqixModelButtonKind kind, Action action)
    {
        DqixModelButton button = new DqixModelButton { Text = text, Name = name, Kind = kind, AccessibleName = text };
        if (group != null) group.Add(button);
        if (action != null) button.Click += delegate { action(); };
        toolbarButtons.Add(button);
        return button;
    }

    private FlowLayoutPanel BuildToolbar()
    {
        FlowLayoutPanel strip = new FlowLayoutPanel { Name = "MainToolbar", Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true, FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(4, 2, 4, 2), Margin = Padding.Empty, AccessibleName = "Main toolbar" };
        DqixModelButtonGroup viewGroup = new DqixModelButtonGroup();
        DqixModelButtonGroup actionGroup = new DqixModelButtonGroup();
        DqixModelButtonGroup modeGroup = new DqixModelButtonGroup();
        inspectorButton = ToolbarButton(viewGroup, "Inspector", "ToolbarInspector", DqixModelButtonKind.Secondary, delegate { SetInspectorVisible(!inspectorVisible); });
        inspectorButton.AccessibleDescription = "Show or hide the inspector beside the asset list.";
        previewButton = ToolbarButton(viewGroup, "Focus preview", "ToolbarFocusPreview", DqixModelButtonKind.Secondary, delegate { SetPreviewExpanded(!previewExpanded); });
        previewButton.AccessibleDescription = "Give the preview the whole working area; click again to return.";
        strip.Controls.Add(inspectorButton);
        strip.Controls.Add(previewButton);
        exportMenu = new ContextMenuStrip { Name = "ToolbarExportMenu" };
        // The section items stay as fields and keep their text; each click goes through the
        // existing export button of the same action, so every item takes the one handler path.
        exportSelectedMenuItem = MenuItem("Selected PNGs...", delegate { TriggerNamedExport("ExportOriginals", ChooseExportFolder); });
        exportPreviewMenuItem = MenuItem("Current preview...", delegate { TriggerNamedExport("ExportPreview", RunExportPreview); });
        exportGltfMenuItem = MenuItem("Model as glTF...", delegate { TriggerNamedExport("ExportGltf", RunGltfExport); });
        exportGlbMenuItem = MenuItem("Model as GLB...", delegate { TriggerNamedExport("ExportGlb", RunGlbExport); });
        exportObjMenuItem = MenuItem("Model as OBJ...", delegate { TriggerNamedExport("ExportObj", RunObjExport); });
        exportGltfMenuItem.Enabled = false; exportGlbMenuItem.Enabled = false; exportObjMenuItem.Enabled = false;
        exportButton = ToolbarButton(actionGroup, "Export", "ToolbarExport", DqixModelButtonKind.Secondary, delegate { RefreshExportMenu(); if (exportMenu != null && exportMenu.Items.Count > 0) exportMenu.Show(exportButton, new Point(0, exportButton.Height)); });
        exportButton.AccessibleDescription = "Exports that apply to the section on screen.";
        DqixModelButton refreshButton = ToolbarButton(actionGroup, "Refresh", "ToolbarRefresh", DqixModelButtonKind.Secondary, delegate { Guard(RefreshMatches); });
        refreshButton.AccessibleDescription = "Run the search and filters again for the section on screen.";
        strip.Controls.Add(exportButton);
        strip.Controls.Add(refreshButton);
        Panel separator = new Panel { Name = "ToolbarSeparator", Width = 1, Height = 20, Margin = new Padding(8, 7, 8, 2), BackColor = theme.Border };
        toolbarSeparators.Add(separator);
        strip.Controls.Add(separator);
        filterSearchLabel = new Label { Text = "Searc&h", Name = "SearchLabel", AutoSize = true, Margin = new Padding(2, 8, 4, 0) };
        strip.Controls.Add(filterSearchLabel);
        search.Width = 170; search.Name = "Search"; search.Margin = new Padding(2, 5, 8, 2);
        strip.Controls.Add(search);
        shellMode = ToolbarButton(modeGroup, "Mode: Explore", "ShellMode", DqixModelButtonKind.Secondary, delegate { Guard(delegate { ToggleShellMode(); }); });
        shellMode.Margin = new Padding(10, 2, 2, 2);
        shellMode.AccessibleName = "Explore / research mode";
        shellMode.AccessibleDescription = "Switch the shared browser shell between the approachable Explore mode and the technical Research mode. Pane layout, picks, search, filters, research drafts and the loaded library do not change.";
        detailsToggle = ToolbarButton(modeGroup, "Details", "ShowDetails", DqixModelButtonKind.Secondary, delegate { Guard(delegate { SetDetails(detailsToggle.Text == "Details"); }); });
        detailsToggle.AccessibleName = "Show details";
        detailsToggle.AccessibleDescription = "Show or hide the technical details for the section on screen.";
        strip.Controls.Add(shellMode);
        strip.Controls.Add(detailsToggle);
        return strip;
    }

    // One status area. The long-standing status line is the source of truth; the strip shows it and
    // adds the one thing that was missing on screen: which background task is running right now.
    private StatusStrip BuildStatusStrip()
    {
        StatusStrip strip = new StatusStrip { Name = "StatusArea", Dock = DockStyle.Fill, SizingGrip = false, AutoSize = false, Height = 22, AccessibleName = "Status and tasks" };
        statusMirror = new ToolStripStatusLabel { Name = "StatusText", Spring = true, TextAlign = ContentAlignment.MiddleLeft, Text = "Ready." };
        taskMirror = new ToolStripStatusLabel { Name = "TaskState", BorderSides = ToolStripStatusLabelBorderSides.Left, Visible = false, Text = "" };
        progressMirror = new ToolStripProgressBar { Name = "TaskProgress", Visible = false, Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 40, Width = 90 };
        strip.Items.Add(statusMirror);
        strip.Items.Add(taskMirror);
        strip.Items.Add(progressMirror);
        status.TextChanged += delegate { if (statusMirror != null) statusMirror.Text = status.Text ?? ""; };
        return strip;
    }

    // Polls the operations that already run on workers, so the task area cannot lie about work that
    // finished or claim work that never started. Nothing here starts or stops a task.
    private void PublishTaskState()
    {
        if (taskMirror == null || IsDisposed || Disposing) return;
        string task = "";
        if (exporting) task = "Exporting selected PNGs";
        else if (ModelBrowser != null && ModelBrowser.IsBusy) task = ModelBrowser.IndexReady ? "Converting a model" : "Indexing model files";
        else if (activeSection == 2 && MapView != null && !MapView.Ready) task = "Preparing a map view";
        bool show = task.Length > 0;
        if (taskMirror.Visible != show) { taskMirror.Visible = show; progressMirror.Visible = show; }
        if (show) taskMirror.Text = task;
    }

    // Every implemented family is opened from this one place: the navigation column, the Navigate
    // menu and the toolbar all end up here.
    private void OpenFamily(string family)
    {
        switch (family)
        {
            case "Packages": OpenAttachedTab("PackageTab", "Packages are not attached: this workspace has no prepared package folder."); return;
            case "Game fonts": OpenAttachedTab("GameFontTab", "Game fonts are not attached: this workspace has no prepared font bank."); return;
            case "Research":
                if (browserShell != null && browserShell.IsExploreMode) ToggleShellMode();
                else if (researchTab != null) inspectorTabs.SelectedTab = researchTab;
                SetSectionHeading(ResearchHeading);
                status.Text = "Research: notes, citations and code references. Drafts stay in this workspace.";
                return;
            // The typed grid is the second reading of the text tables, so its entry opens the Text
            // section and then the Typed rows page inside it.
            case "Gameplay": OpenGameplayGrid(); return;
            default: NavigateTo(family); return;
        }
    }

    private void EnsureTextBrowserLoad()
    {
        if (TextBrowser == null || TextBrowser.Loaded || TextBrowser.LoadIsBusy) return;
        if (library.ModelOptions == null || String.IsNullOrEmpty(library.ModelOptions.Workspace)) return;
        Guard(delegate { TextBrowser.LoadFromDirectoryAsync(library.ModelOptions.Workspace); });
    }

    private void OpenGameplayGrid()
    {
        using (DqixViewerTrace.Begin("gameplay.open"))
        {
        if (activeSection != 9)
        {
            // NavigateSection reads the flag and does not start the TextBrowser walk on this path.
            openingGameplay = true;
            try { using (DqixViewerTrace.Begin("gameplay.open.navigate-text")) NavigateTo("Text"); }
            finally { openingGameplay = false; }
        }
        using (DqixViewerTrace.Begin("gameplay.open.tabs"))
        {
            inspectorTabs.SelectedTab = inspectorTabs.TabPages["TextTab"];
            if (textDetailTabs != null) textDetailTabs.SelectedTab = textDetailTabs.TabPages["GameplayPage"];
        }
        string root = library.ModelOptions == null ? null : library.ModelOptions.Workspace;
        // Opening the entry starts the read when nothing is shown and no read is running, so a cancelled
        // read can simply be started again from the same entry.
        gameplayRequested = true;
        if (!GameplayGrid.Worker.IsBusy && GameplayGrid.Rows.Count == 0 && !String.IsNullOrEmpty(root) && Directory.Exists(root))
        {
            try { GameplayGrid.LoadWorkspaceAsync(root, AllFilesCatalog.MemberIndexSnapshot(), DqixArchiveMemberActions.Members); }
            catch (Exception error)
            {
                status.Text = "Gameplay rows are not loaded: " + error.Message;
                return;
            }
        }
        // The grid carries its own line with the read state, so this window line never claims a read is
        // still running when it has finished.
        status.Text = "Gameplay data: typed string rows. The line under the title gives the read state.";
        // Focus lands on the next message loop turn so the menu click returns without waiting for it.
        if (IsHandleCreated)
            BeginInvoke((Action)delegate { if (GameplayGrid != null && !GameplayGrid.IsDisposed && activeSection == 9) GameplayGrid.Focus(); });
        else GameplayGrid.Focus();
        }
    }

    private void OnMemberIndexReadyForGameplay()
    {
        if (GameplayGrid == null || !gameplayRequested) return;
        if (GameplayGrid.Worker.IsBusy) { gameplayReloadPending = true; return; }
        StartGameplayWorkspaceLoad();
    }

    private void StartGameplayWorkspaceLoad()
    {
        string root = library.ModelOptions == null ? null : library.ModelOptions.Workspace;
        if (String.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
        if (GameplayGrid == null || GameplayGrid.Worker.IsBusy) { gameplayReloadPending = true; return; }
        gameplayReloadPending = false;
        GameplayGrid.LoadWorkspaceAsync(root, AllFilesCatalog.MemberIndexSnapshot(), DqixArchiveMemberActions.Members);
    }

    private const string PackagesHeading = "Packages - one .gp2 as a unit";
    private const string GameFontsHeading = "Game fonts - prepared fi/fd bank pair";
    private const string ResearchHeading = "Research - notes, citations and code references";
    private const string MonstersHeading = "Monsters - verified in-game names, established stats and related resources";
    private const string EquipmentItemsHeading = "Equipment & Items - verified names, index-only sort and filter, related resources";

    // The heading describes what is on screen. Attached family tabs and the Research tab do not go
    // through section navigation, so they set it here instead of leaving the previous section's text.
    private void SetSectionHeading(string text)
    {
        if (sectionHeading == null) return;
        string wanted = text ?? "";
        if (sectionHeading.Text != wanted) sectionHeading.Text = wanted;
    }

    private static string SectionHeadingText(int index)
    {
        switch (index)
        {
            case 5: return "Battle UI - explicit palette contexts";
            case 6: return "Audio - native export and bounded WAV";
            case 7: return "Player Preview - assembled chara_pd / chara_pc";
            case 8: return "All Files - searchable catalog and export";
            case 9: return "Text - strings with encoding evidence";
            case 10: return "Animations - native clips with decoded summaries";
            case 11: return "Movies - MODS container, player and MP4 export";
        }
        string[] names = { "original images", "assembled sprites", "game maps", "static models", "inspection masks (not game colors)", "explicit palette contexts" };
        string section = index >= 0 && index < SectionNames.Length ? SectionNames[index] : "";
        return section + " - " + (index >= 0 && index < names.Length ? names[index] : "no heading recorded");
    }

    private bool SetAttachedTabHeading(string tabName)
    {
        if (tabName == "PackageTab") { SetSectionHeading(PackagesHeading); return true; }
        if (tabName == "GameFontTab") { SetSectionHeading(GameFontsHeading); return true; }
        if (tabName == "ResearchTab") { SetSectionHeading(ResearchHeading); return true; }
        if (tabName == "MonstersTab") { SetSectionHeading(MonstersHeading); return true; }
        if (tabName == "EquipmentItemsTab") { SetSectionHeading(EquipmentItemsHeading); return true; }
        return false;
    }

    private void OpenAttachedTab(string tabName, string unavailable)
    {
        TabPage page = inspectorTabs == null ? null : inspectorTabs.TabPages[tabName];
        if (page == null) { status.Text = unavailable; return; }
        inspectorTabs.SelectedTab = page;
        SetAttachedTabHeading(tabName);
        status.Text = page.Text + " is open. Its own list, filters and exports are in the panel.";
    }

    // Details is a display choice, not a navigation: the technical fields stay one click away and
    // never occupy space during ordinary browsing.
    private void SetDetailsToggleText(bool show)
    {
        if (detailsToggle == null) return;
        detailsToggle.SetSelected(show);
        string text = show ? "Hide details" : "Details";
        if (detailsToggle.Text == text) return;
        detailsToggle.Text = text;
        if (detailsToggle.Parent != null) detailsToggle.Parent.PerformLayout();
    }

    private void SetDetails(bool show)
    {
        SetDetailsToggleText(show);
        if (activeSection == 2 && MapBrowser != null) MapBrowser.ShowDetails(show);
        else if (activeSection == 3 && ModelBrowser != null) ModelBrowser.ShowDetails(show);
        else if (activeSection == 4 && FontBrowser != null) FontBrowser.ShowDetails(show);
        else if (activeSection == 5 && SymbolBrowser != null) SymbolBrowser.ShowDetails(show);
        else if (inspectorTabs != null) inspectorTabs.SelectedIndex = show ? 2 : activeSection;
        UpdateShellPanelControls();
    }

    private void SetInspectorVisible(bool visible)
    {
        inspectorVisible = visible;
        if (visible) previewExpanded = false;
        ApplyShellPanels();
    }

    private void SetPreviewExpanded(bool expanded)
    {
        previewExpanded = expanded;
        if (expanded) inspectorVisible = true;
        ApplyShellPanels();
        status.Text = expanded ? "Preview only: the asset list is hidden. Focus preview again to bring it back." : status.Text;
    }

    private void SetShellNavVisible(bool visible)
    {
        // The left navigation column is gone; the menus are the only navigation surface.
        shellNavVisible = false;
        if (navigation != null) navigation.Visible = false;
        if (navigationLayout != null) ApplySectionNavigationMetrics();
        UpdateShellPanelControls();
    }

    // The two panes and the navigation are applied from the live section, so a collapse chosen by the
    // user survives navigation and a section that needs the whole width is never left half hidden.
    private void UpdateSharedSearchVisibility()
    {
        if (sharedFilters == null) return;
        bool inspectorAux = inspectorTabs != null && (inspectorTabs.SelectedTab == monstersTab || inspectorTabs.SelectedTab == equipmentTab);
        bool visible = activeSection < 6 && !inspectorAux;
        search.Visible = visible;
        if (filterSearchLabel != null) filterSearchLabel.Visible = visible;
    }

    private void ApplyShellPanels()
    {
        if (browserSplit == null) return;
        bool listSection = activeSection < 2;
        try
        {
            browserSplit.Panel1Collapsed = !listSection || previewExpanded;
            browserSplit.Panel2Collapsed = listSection && !inspectorVisible;
        }
        catch (Exception) { }
        UpdateShellPanelControls();
    }

    // One deferred pass, so a control whose window handle appears after the theme change still gets
    // the dark handle. It changes no value and runs once per change.
    private void ScheduleNativeThemeRefresh()
    {
        if (IsDisposed || Disposing) return;
        if (nativeThemeSettle == null)
        {
            nativeThemeSettle = new System.Windows.Forms.Timer { Interval = 250 };
            nativeThemeSettle.Tick += delegate
            {
                nativeThemeSettle.Stop();
                DqixWindowTheme.ApplyToControlTree(this, theme.IsDark);
            };
        }
        nativeThemeSettle.Stop();
        nativeThemeSettle.Start();
    }

    private bool TrySelectedTablePreview(out string label)
    {
        label = "";
        if (inspectorTabs == null || inspectorTabs.SelectedTab == null) return false;
        if (EventScriptPanel != null && inspectorTabs.SelectedTab == inspectorTabs.TabPages["EventScriptTab"] && EventScriptPanel.LastPreview != null)
        {
            label = "Event script preview..."; return true;
        }
        if (BattleActionPanel != null && inspectorTabs.SelectedTab == inspectorTabs.TabPages["BattleActionTab"] && BattleActionPanel.LastPreview != null)
        {
            label = "Battle action preview..."; return true;
        }
        return false;
    }

    private void UpdateShellPanelControls()
    {
        // A section can create its panel the first time it opens, so the native controls are given
        // the dark theme handle again here, after every section change.
        DqixWindowTheme.ApplyToControlTree(this, theme.IsDark);
        bool listSection = activeSection < 2;
        if (inspectorButton != null) { inspectorButton.Enabled = listSection; inspectorButton.SetSelected(listSection && inspectorVisible && !previewExpanded); }
        if (previewButton != null) { previewButton.Enabled = listSection; previewButton.SetSelected(listSection && previewExpanded); }
        if (inspectorMenuItem != null) { inspectorMenuItem.Enabled = listSection; inspectorMenuItem.Checked = !listSection || inspectorVisible; }
        if (previewMenuItem != null) { previewMenuItem.Enabled = listSection; previewMenuItem.Checked = listSection && previewExpanded; }
        SyncMenuChecks();
        // The one export control names only what this section can export right now.
        if (exportSelectedMenuItem != null)
        {
            exportSelectedMenuItem.Enabled = listSection && selection.Count > 0 && !exporting;
            exportSelectedMenuItem.Text = activeSection == 1 ? "Selected sprite frames..." : "Selected PNGs...";
        }
        string tablePreviewLabel;
        bool tablePreview = TrySelectedTablePreview(out tablePreviewLabel);
                 bool scriptTabSelected = inspectorTabs != null && inspectorTabs.TabPages["ScriptTab"] != null && inspectorTabs.SelectedTab == inspectorTabs.TabPages["ScriptTab"];
         if (exportPreviewMenuItem != null)
         {
             exportPreviewMenuItem.Enabled = (activeSection <= 5 || tablePreview) && !scriptTabSelected;
             exportPreviewMenuItem.Text = tablePreview ? tablePreviewLabel
                : activeSection == 2 ? "Map preview..." : activeSection == 3 ? "Model preview..."
                : activeSection == 4 ? "Font preview..." : activeSection == 5 ? "Battle UI preview..."
                : activeSection == 1 ? "Sprite preview..." : "Texture preview...";
        }
        if (backToAllFiles != null)
        {
            bool inAllFiles = activeSection == 8 && inspectorTabs != null && inspectorTabs.SelectedTab != null;
            backToAllFiles.Visible = inAllFiles && inspectorTabs.SelectedTab.Name != "AllFilesTab";
        }
        if (backToMonsters != null && inspectorTabs != null && inspectorTabs.SelectedTab == monstersTab) backToMonsters.Visible = false;
        if (backToEquipment != null && inspectorTabs != null && inspectorTabs.SelectedTab == equipmentTab) backToEquipment.Visible = false;
        UpdateSharedSearchVisibility();
        RefreshExportMenu();
    }

    // ---- verified semantic index (Monsters, Equipment & Items and All Files names) -------------
    public bool SemanticIndexBuilding { get { return semanticBuildRunning; } }
    public string SemanticIndexStatus { get { return semanticStatus ?? ""; } }
    public DqixSemanticIndex CurrentSemanticIndex { get { return publishedSemanticIndex; } }

    /// <summary>Lets the in-app rebuild action run the compiled generator and refresh every page.</summary>
    public bool RebuildSemanticIndex()
    {
        bool started = StartSemanticIndexBuild(true);
        if (!started) status.Text = "Name index: a rebuild is already running.";
        else status.Text = "Name index: rebuilding from the prepared workspace...";
        return started;
    }

    // Opening a tab with no index starts the recoverable in-exe build in the background; a good
    // loaded index is published once and never rebuilt. The generator fingerprint decides reuse.
    void EnsureSemanticIndex(bool force)
    {
        string workspace = library == null || library.ModelOptions == null ? null : library.ModelOptions.Workspace;
        if (String.IsNullOrEmpty(workspace)) return;
        if (!force && publishedSemanticIndex != null && publishedSemanticIndex.IsLoaded
            && String.Equals(semanticWorkspace, workspace, StringComparison.OrdinalIgnoreCase)) return;
        if (!force && semanticBuildFailed && String.Equals(semanticWorkspace, workspace, StringComparison.OrdinalIgnoreCase)) return;
        StartSemanticIndexBuild(force);
    }

    public bool StartSemanticIndexBuild(bool force)
    {
        string workspace = library == null || library.ModelOptions == null ? null : library.ModelOptions.Workspace;
        if (String.IsNullOrEmpty(workspace)) return false;
        if (semanticBuildRunning) return false;
        semanticBuildRunning = true;
        semanticBuildFailed = false;
        semanticWorkspace = workspace;
        semanticStatus = "building";
        if (MonstersBrowser != null && (MonstersBrowser.Index == null || !MonstersBrowser.Index.IsLoaded))
        {
            try { MonstersBrowser.SetSemanticStatus("Monsters: building the verified name index from the prepared workspace..."); } catch (Exception) { }
        }
        if (EquipmentItemsBrowser != null && (EquipmentItemsBrowser.Index == null || !EquipmentItemsBrowser.Index.IsLoaded))
        {
            try { EquipmentItemsBrowser.SetSemanticStatus("Equipment & Items: building the verified name index from the prepared workspace..."); } catch (Exception) { }
        }
        string requested = workspace;
        System.Threading.Tasks.Task.Run(delegate
        {
            string summary = "", error = null;
            DqixSemanticIndex index = null;
            try
            {
                // The service and generator are compiled into the application assembly. The
                // script-compiled test helper assembly has no generator, so this call is looked
                // up at run time and a missing service is a named recoverable error, not a load
                // failure of the viewer itself.
                Type serviceType = typeof(DqixTextureViewer).Assembly.GetType("Dqix.Working.DqixSemanticIndexService", false);
                if (serviceType == null) throw new InvalidOperationException("The in-exe semantic index service is not compiled into this build.");
                System.Reflection.MethodInfo loadMethod = serviceType.GetMethod("LoadOrEnsure", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (loadMethod == null) throw new InvalidOperationException("The in-exe semantic index service has no LoadOrEnsure method.");
                object[] callArgs = new object[] { requested, force, null };
                index = (DqixSemanticIndex)loadMethod.Invoke(null, callArgs);
                summary = Convert.ToString(callArgs[2], CultureInfo.InvariantCulture) ?? "";
            }
            catch (Exception failure)
            {
                Exception cause = failure;
                if (cause is System.Reflection.TargetInvocationException && cause.InnerException != null) cause = cause.InnerException;
                error = cause.Message;
            }
            Action finish = delegate
            {
                semanticBuildRunning = false;
                if (IsDisposed) return;
                if (error != null || index == null || !index.IsLoaded)
                {
                    semanticBuildFailed = true;
                    string reason = error != null ? error : index == null ? "the index could not be loaded." : index.StatusMessage;
                    semanticStatus = "Name index not available: " + reason;
                    string message = "Monsters: name index not available: " + reason;
                    if (MonstersBrowser != null && (publishedSemanticIndex == null || !publishedSemanticIndex.IsLoaded)) MonstersBrowser.SetSemanticStatus(message);
                    if (EquipmentItemsBrowser != null && (publishedSemanticIndex == null || !publishedSemanticIndex.IsLoaded)) EquipmentItemsBrowser.SetSemanticStatus("Equipment & Items: name index not available: " + reason);
                    status.Text = "Name index: " + reason;
                    return;
                }
                publishedSemanticIndex = index;
                semanticStatus = summary ?? "";
                PublishSemanticIndex(index);
                int verifiedResources = 0;
                foreach (DqixSemanticEntity entity in index.Entities)
                    foreach (DqixSemanticResource resource in entity.Resources)
                        if (String.Equals(resource.Confidence, "verified", StringComparison.OrdinalIgnoreCase)) verifiedResources++;
                status.Text = "Name index: verified semantic index ready (" + index.EntityCount.ToString(CultureInfo.InvariantCulture)
                    + " entities, " + verifiedResources.ToString(CultureInfo.InvariantCulture) + " verified resources).";
            };
            try
            {
                if (IsHandleCreated) BeginInvoke(finish);
                else finish();
            }
            catch (Exception) { }
        });
        return true;
    }

    /// <summary>Publishes one verified index to both tabs and the All Files labels.</summary>
    public void PublishSemanticIndex(DqixSemanticIndex index)
    {
        if (index == null || !index.IsLoaded) return;
        publishedSemanticIndex = index;
        if (MonstersBrowser != null) MonstersBrowser.SetSemanticIndex(index);
        if (EquipmentItemsBrowser != null) EquipmentItemsBrowser.SetSemanticIndex(index);
        if (AllFilesBrowser != null) AllFilesBrowser.SetSemanticIndex(index);
    }

    void OpenMonstersTab()
    {
        EnsureMonstersLoaded();
        if (monstersTab != null) inspectorTabs.SelectedTab = monstersTab;
    }

    void EnsureMonstersLoaded()
    {
        if (MonstersBrowser == null) return;
        string workspace = library.ModelOptions == null ? null : library.ModelOptions.Workspace;
        if (String.IsNullOrEmpty(workspace)) { MonstersBrowser.SetSemanticIndex(null); return; }
        if (MonstersBrowser.Index == null) MonstersBrowser.LoadForWorkspace(workspace);
        EnsureSemanticIndex(false);
        // Opening related resources needs the universal inventory rows; ask the All Files page for it.
        if (AllFilesBrowser != null && !AllFilesBrowser.IsLoaded && !AllFilesBrowser.IsLoading) AllFilesBrowser.EnsureLoaded();
    }

    // Monster to model, package, embedded textures, compatible animations and gameplay record: the
    // existing OpenMember dispatch opens the inventory row in its own viewer. The Monsters page and
    // its selection stay as they were, so the Back to Monsters button returns to the same monster.
    string OpenMonsterResource(string resourceId)
    {
        if (AllFilesBrowser == null) return "Monsters: the All Files page is not ready.";
        Dqix.Working.DqixUniversalInventory inventory = AllFilesBrowser.Inventory;
        if (inventory == null)
        {
            if (!AllFilesBrowser.IsLoading) AllFilesBrowser.EnsureLoaded();
            return "Monsters: the universal inventory is still loading; select the related item again in a moment.";
        }
        DqixInventoryRow row = inventory.Find(resourceId);
        if (row == null) return "Monsters: resource " + resourceId + " is not in the universal inventory.";
        string message = OpenMember(row);
        backToMonsters.Visible = true;
        return message;
    }

    void ReturnToMonsters()
    {
        if (inspectorTabs == null || monstersTab == null) return;
        inspectorTabs.SelectedTab = monstersTab;
        backToMonsters.Visible = false;
        if (MonstersBrowser != null) MonstersBrowser.Focus();
    }

    void OpenEquipmentItemsTab()
    {
        EnsureEquipmentLoaded();
        if (equipmentTab != null) inspectorTabs.SelectedTab = equipmentTab;
    }

    void EnsureEquipmentLoaded()
    {
        if (EquipmentItemsBrowser == null) return;
        bool hadIndex = EquipmentItemsBrowser.Index != null;
        bool createdModels = false;
        // The Equipment & Items tab loads the model browser itself on first open, so model rows
        // show pictures without a visit to the Models tab. The index-ready handler refreshes the
        // tiles when the model index arrives.
        try
        {
            if (ModelBrowser == null) { EnsureModels(); createdModels = true; }
            if (ModelBrowser != null && !ModelBrowser.IndexReady && !ModelBrowser.IsBusy && !ModelBrowser.IndexFailed) ModelBrowser.StartIndex();
        }
        catch (Exception) { }
        string workspace = library.ModelOptions == null ? null : library.ModelOptions.Workspace;
        if (String.IsNullOrEmpty(workspace)) { EquipmentItemsBrowser.SetSemanticIndex(null); return; }
        if (EquipmentItemsBrowser.Index == null)
        {
            if (EquipmentItemsBrowser.ViewStatePath == null && preferences != null)
                EquipmentItemsBrowser.ViewStatePath = Path.Combine(preferences.StoreDirectory, "equipment-item-view.json");
            EquipmentItemsBrowser.LoadForWorkspace(workspace);
        }
        EnsureSemanticIndex(false);
        if (createdModels && hadIndex) EquipmentItemsBrowser.RefreshThumbnails();
        if (AllFilesBrowser != null && !AllFilesBrowser.IsLoaded && !AllFilesBrowser.IsLoading) AllFilesBrowser.EnsureLoaded();
    }

    // Equipment/item to model (field and menu), textures, icon, gameplay record and linked equipment:
    // the existing OpenMember dispatch opens the inventory row in its own viewer. The page and its
    // selection stay as they were, so Back to Equipment & Items returns to the same entity.
    string OpenEquipmentResource(string resourceId)
    {
        if (AllFilesBrowser == null) return "Equipment & Items: the All Files page is not ready.";
        Dqix.Working.DqixUniversalInventory inventory = AllFilesBrowser.Inventory;
        if (inventory == null)
        {
            if (!AllFilesBrowser.IsLoading) AllFilesBrowser.EnsureLoaded();
            return "Equipment & Items: the universal inventory is still loading; select the related item again in a moment.";
        }
        DqixInventoryRow row = inventory.Find(resourceId);
        if (row == null) return "Equipment & Items: resource " + resourceId + " is not in the universal inventory.";
        string message = OpenMember(row);
        backToEquipment.Visible = true;
        return message;
    }

    void ReturnToEquipment()
    {
        if (inspectorTabs == null || equipmentTab == null) return;
        inspectorTabs.SelectedTab = equipmentTab;
        backToEquipment.Visible = false;
        if (EquipmentItemsBrowser != null) EquipmentItemsBrowser.Focus();
    }

    // Selected-set export for the Equipment & Items page: every entry comes from the page in its
    // current sorted and filtered order. Each related model, texture, icon or gameplay record is
    // extracted directly through the verified row service into an operation-owned staging folder;
    // the complete set and its manifest are then published together into the empty destination.
    string ExportEquipmentSet(IList<DqixEquipmentItemExportEntry> entries)
    {
        if (entries == null || entries.Count == 0) return "Equipment & Items: nothing to export.";
        if (library.ModelOptions == null || String.IsNullOrEmpty(library.ModelOptions.Workspace))
            return "Equipment & Items: no prepared workspace is attached.";
        string workspace = library.ModelOptions.Workspace;
        if (AllFilesBrowser == null) return "Equipment & Items: the All Files page is not ready.";
        Dqix.Working.DqixUniversalInventory inventory = AllFilesBrowser.Inventory;
        if (inventory == null)
        {
            if (!AllFilesBrowser.IsLoading) AllFilesBrowser.EnsureLoaded();
            return "Equipment & Items: the universal inventory is still loading; run the export again in a moment.";
        }
        using (FolderBrowserDialog folder = new FolderBrowserDialog())
        {
            folder.Description = "Choose an empty folder for the exported related resources and manifest.sha256.";
            folder.ShowNewFolderButton = true;
            folder.SelectedPath = DqixExportFolder.Start(ExportParent, library);
            if (folder.ShowDialog(this) != DialogResult.OK) return "Equipment & Items: export cancelled.";
            if (!DqixExportFolder.Usable(folder.SelectedPath, library))
                return "Equipment & Items: that folder is inside the ROM, the prepared workspace or the application folder. Exports never write there.";
            if (!DqixExportFolder.ConfirmEmpty(this, folder.SelectedPath, "The equipment selected-set export")) return "Equipment & Items: export cancelled.";
            ExportParent = folder.SelectedPath;
            return ExportEquipmentSetTo(entries, folder.SelectedPath);
        }
    }

    /// <summary>Exports the selected set into an empty destination, publishing files and manifest together.</summary>
    public string ExportEquipmentSetTo(IList<DqixEquipmentItemExportEntry> entries, string destinationFolder)
    {
        if (entries == null || entries.Count == 0) return "Equipment & Items: nothing to export.";
        if (library.ModelOptions == null || String.IsNullOrEmpty(library.ModelOptions.Workspace))
            return "Equipment & Items: no prepared workspace is attached.";
        string workspace = library.ModelOptions.Workspace;
        if (AllFilesBrowser == null) return "Equipment & Items: the All Files page is not ready.";
        Dqix.Working.DqixUniversalInventory inventory = AllFilesBrowser.Inventory;
        if (inventory == null)
        {
            if (!AllFilesBrowser.IsLoading) AllFilesBrowser.EnsureLoaded();
            return "Equipment & Items: the universal inventory is still loading; run the export again in a moment.";
        }
        if (String.IsNullOrWhiteSpace(destinationFolder)) return "Equipment & Items: no destination folder was given.";
        string destination = Path.GetFullPath(destinationFolder);
        if (!Directory.Exists(destination)) return "Equipment & Items: the destination folder is not there.";
        try
        {
            foreach (string existing in Directory.EnumerateFileSystemEntries(destination))
            {
                if (existing.Length >= 0) return "Equipment & Items: the destination folder is not empty.";
            }
        }
        catch (Exception error) { return "Equipment & Items: the destination folder cannot be read: " + error.Message; }
        string parent = Path.GetDirectoryName(destination);
        if (String.IsNullOrEmpty(parent) || !Directory.Exists(parent))
            return "Equipment & Items: the destination folder has no usable parent folder.";
        string staging = Path.Combine(parent, ".dqix-equipment-set-" + Guid.NewGuid().ToString("N"));
        List<string> staged = new List<string>();
        List<string> published = new List<string>();
        try
        {
            Directory.CreateDirectory(staging);
            List<string> manifest = new List<string>();
            HashSet<string> usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int exported = 0, missing = 0, writeIndex = 0;
            foreach (DqixEquipmentItemExportEntry entry in entries)
            {
                DqixInventoryRow row = inventory.Find(entry.ResourceId);
                if (row == null) { missing++; continue; }
                string baseName = Path.GetFileName((row.OriginalFilename ?? "").Replace('!', '_').Replace('/', '_').Replace('\\', '_'));
                if (String.IsNullOrEmpty(baseName)) baseName = "resource.bin";
                string name = entry.Kind + "_" + baseName;
                string candidate = name; int suffix = 2;
                while (!usedNames.Add(candidate)) { candidate = Path.GetFileNameWithoutExtension(name) + "_" + suffix.ToString(CultureInfo.InvariantCulture) + Path.GetExtension(name); suffix++; }
                writeIndex++;
                Action<int, string> hook = EquipmentSetWriteHook;
                if (hook != null) hook(writeIndex, candidate);
                string stagedFile = Path.Combine(staging, candidate);
                string hash = AllFilesBrowser.ExtractRowToFile(row, stagedFile);
                manifest.Add(hash + "  " + candidate);
                staged.Add(candidate);
                exported++;
            }
            // The manifest is written in staging too and moved last, so a partial set is never
            // advertised as complete in the destination.
            string manifestText = String.Join("\r\n", manifest.ToArray()) + (manifest.Count > 0 ? "\r\n" : "");
            File.WriteAllText(Path.Combine(staging, "manifest.sha256"), manifestText, new UTF8Encoding(false));
            try
            {
                foreach (string candidate in staged)
                {
                    string target = Path.Combine(destination, candidate);
                    DqixExportRules.RequireNewFile(target, "export file name");
                    File.Move(Path.Combine(staging, candidate), target);
                    published.Add(target);
                }
                string manifestTarget = Path.Combine(destination, "manifest.sha256");
                DqixExportRules.RequireNewFile(manifestTarget, "manifest file name");
                File.Move(Path.Combine(staging, "manifest.sha256"), manifestTarget);
                published.Add(manifestTarget);
            }
            catch
            {
                foreach (string path in published) { try { if (File.Exists(path)) File.Delete(path); } catch (Exception) { } }
                throw;
            }
            string message = "Equipment & Items: exported " + exported.ToString(CultureInfo.InvariantCulture) + " related resource(s), " + manifest.Count.ToString(CultureInfo.InvariantCulture) + " manifest row(s)" + (missing > 0 ? ", " + missing.ToString(CultureInfo.InvariantCulture) + " resource(s) not in the inventory" : "") + " to " + destination + ".";
            status.Text = message;
            return message;
        }
        catch (Exception error)
        {
            string message = "Equipment & Items: export failed: " + error.Message;
            status.Text = message;
            return message;
        }
        finally
        {
            try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch (Exception) { }
        }
    }

    // Equipment & Items thumbnail resolver. It runs on the page's thumbnail worker, never in a
    // scroll or repaint. A model-backed row uses the model thumbnail path (the same mesh load,
    // raster recipe and disk/memory cache as the Models tab through DqixModelBrowser). An
    // icon-backed row uses the canonical texture or assembled sprite thumbnail path from the
    // existing image library and DqixSpritePreview. A row with no usable picture returns a cause.
    DqixEquipmentThumbnail EquipmentItemThumbnail(DqixSemanticEntity entity)
    {
        if (entity == null) return DqixEquipmentThumbnail.Unavailable("The row has no semantic entity.");
        DqixSemanticResource model = null, modelFallback = null, icon = null, iconFallback = null;
        foreach (DqixSemanticResource resource in entity.Resources)
        {
            if (resource == null) continue;
            bool modelRole = String.Equals(resource.Role, "model", StringComparison.OrdinalIgnoreCase);
            bool iconRole = String.Equals(resource.Role, "icon", StringComparison.OrdinalIgnoreCase);
            bool verified = String.Equals(resource.Confidence, "verified", StringComparison.OrdinalIgnoreCase);
            if (modelRole)
            {
                if (verified && model == null) model = resource;
                else if (modelFallback == null) modelFallback = resource;
            }
            if (iconRole)
            {
                if (verified && icon == null) icon = resource;
                else if (iconFallback == null) iconFallback = resource;
            }
        }
        if (model == null) model = modelFallback;
        if (icon == null) icon = iconFallback;
        if (model != null)
        {
            string cause = "";
            Bitmap picture = null;
            if (ModelBrowser == null) cause = "The model viewer is not ready.";
            else
            {
                string source = EquipmentModelIndexSource(model.RelativePath);
                if (source.Length == 0) cause = "The model resource has no package path.";
                else picture = ModelBrowser.TryRenderResourceThumbnail(source, model.ResourceId, 48, 48, CancellationToken.None, out cause);
            }
            if (picture != null) return DqixEquipmentThumbnail.Picture(picture);
            return DqixEquipmentThumbnail.Unavailable("Model thumbnail unavailable: " + (String.IsNullOrEmpty(cause) ? "The model has no rendered picture." : cause));
        }
        if (icon != null)
        {
            string cause;
            Bitmap picture = EquipmentIconThumbnail(icon, out cause);
            if (picture != null) return DqixEquipmentThumbnail.Picture(picture);
            return DqixEquipmentThumbnail.Unavailable("Icon thumbnail unavailable: " + (String.IsNullOrEmpty(cause) ? "The icon has no rendered picture." : cause));
        }
        return DqixEquipmentThumbnail.Unavailable("No model or icon resource is attached to this equipment or item.");
    }

    static string EquipmentModelIndexSource(string relativePath)
    {
        string text = (relativePath ?? "").Replace('/', '\\').Trim();
        if (text.StartsWith("UNPACKED\\", StringComparison.OrdinalIgnoreCase)) text = text.Substring("UNPACKED\\".Length);
        if (text.StartsWith("data\\data\\", StringComparison.OrdinalIgnoreCase)) text = text.Substring("data\\".Length);
        int bang = text.IndexOf('!');
        if (bang >= 0) text = text.Substring(0, bang) + " > " + text.Substring(bang + 1);
        return text;
    }

    Bitmap EquipmentIconThumbnail(DqixSemanticResource icon, out string cause)
    {
        cause = "";
        string workspace = library == null || library.ModelOptions == null ? "" : library.ModelOptions.Workspace;
        Dqix.Working.DqixUniversalInventory inventory = AllFilesBrowser == null ? null : AllFilesBrowser.Inventory;
        if (inventory == null) { cause = "The universal inventory is still loading."; return null; }
        DqixInventoryRow row = inventory.Find(icon == null ? "" : icon.ResourceId);
        if (row == null) { cause = "The icon resource is not in the universal inventory."; return null; }
        bool emptyTexture = false, emptyFrame = false;
        DqixViewerAsset asset = FindTextureAsset(library, row);
        if (asset != null)
        {
            try
            {
                Bitmap native = library.ReadNative(asset);
                if (native != null && HasVisiblePixel(native)) return native;
                if (native != null) { native.Dispose(); emptyTexture = true; }
            }
            catch (Exception error) { cause = "The icon texture could not be read: " + error.Message; return null; }
        }
        // A canonical texture can be fully transparent (8x8 blank part). Fall through to the
        // same icon sprite frame the Sprites tab renders before giving up.
        DqixAssociationOutcome association = ResolveSpriteAssociation(library, row, row.OriginalFilename);
        DqixViewerSource sprite = null;
        if (association.Matched)
        {
            sprite = library.FindSpriteExact(association.Target, association.Detail);
            if (sprite == null) sprite = library.FindSpriteBySource(association.Target);
        }
        if (sprite != null)
        {
            try
            {
                FileInfo source = new FileInfo(sprite.Path);
                if (source.Length > 128L * 1024 * 1024) { cause = "The icon sprite exceeds the bounded sprite-preview limit."; return null; }
                DqixSpritePreviewDocument preview = DqixSpritePreview.Load(File.ReadAllBytes(sprite.Path), sprite.SHA256, sprite.WideLayoutApproved);
                using (Bitmap assembled = preview.RenderFrame(0))
                {
                    if (assembled != null && HasVisiblePixel(assembled)) return ScaleEquipmentIconThumbnail(assembled);
                    if (assembled != null) emptyFrame = true;
                }
            }
            catch (Exception error) { cause = "The icon sprite could not be decoded: " + error.Message; return null; }
        }
        string relative = (row.WorkspacePath ?? "").Replace('/', '\\');
        string path = relative.Length > 0 && workspace.Length > 0 ? Path.Combine(workspace, relative) : "";
        if (String.Equals(row.Extension, ".spr", StringComparison.OrdinalIgnoreCase) && path.Length > 0 && File.Exists(path))
        {
            try
            {
                FileInfo source = new FileInfo(path);
                if (source.Length > 128L * 1024 * 1024) { cause = "The icon sprite exceeds the bounded sprite-preview limit."; return null; }
                DqixSpritePreviewDocument preview = DqixSpritePreview.Load(File.ReadAllBytes(path), row.SHA256, false);
                using (Bitmap assembled = preview.RenderFrame(0))
                {
                    if (assembled != null && HasVisiblePixel(assembled)) return ScaleEquipmentIconThumbnail(assembled);
                    if (assembled != null) emptyFrame = true;
                }
            }
            catch (Exception error) { cause = "The icon sprite could not be decoded: " + error.Message; return null; }
        }
        if (emptyTexture && emptyFrame) cause = "The icon texture and icon sprite frame are both fully transparent.";
        else if (emptyTexture) cause = "The icon texture is fully transparent and no icon sprite frame is available.";
        else if (emptyFrame) cause = "The icon sprite frame is fully transparent and no icon texture is available.";
        else cause = association.Reason.Length > 0 ? association.Reason
            : "The icon resource is not extracted in this workspace and has no admitted image.";
        return null;
    }

    static bool HasVisiblePixel(Bitmap image)
    {
        if (image == null) return false;
        int width = image.Width, height = image.Height;
        if (width <= 0 || height <= 0) return false;
        try
        {
            BitmapData bits = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                int stride = Math.Abs(bits.Stride);
                byte[] row = new byte[stride];
                for (int y = 0; y < height; y++)
                {
                    Marshal.Copy(IntPtr.Add(bits.Scan0, y * bits.Stride), row, 0, stride);
                    for (int x = 0; x < width; x++) if (row[x * 4 + 3] != 0) return true;
                }
                return false;
            }
            finally { image.UnlockBits(bits); }
        }
        catch (ArgumentException)
        {
            try
            {
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                        if (image.GetPixel(x, y).A != 0) return true;
                return false;
            }
            catch (Exception) { return true; }
        }
        catch (Exception) { return true; }
    }

    static Bitmap ScaleEquipmentIconThumbnail(Bitmap assembled)
    {
        double scale = Math.Min(1.0, 64.0 / Math.Max(assembled.Width, assembled.Height));
        Bitmap thumbnail = new Bitmap(Math.Max(1, (int)Math.Round(assembled.Width * scale)), Math.Max(1, (int)Math.Round(assembled.Height * scale)));
        using (Graphics drawing = Graphics.FromImage(thumbnail))
        {
            drawing.CompositingMode = CompositingMode.SourceCopy;
            drawing.InterpolationMode = InterpolationMode.NearestNeighbor; drawing.PixelOffsetMode = PixelOffsetMode.Half;
            drawing.DrawImage(assembled, new Rectangle(0, 0, thumbnail.Width, thumbnail.Height), 0, 0, assembled.Width, assembled.Height, GraphicsUnit.Pixel);
        }
        return thumbnail;
    }

    // The clear way back from a table or script inspector to the All Files list. The page instance
    // is never recreated, so its page, search, filters and selected row are kept exactly as left.
    private void ReturnToAllFiles()
    {
        if (inspectorTabs == null) return;
        TabPage allFilesTab = inspectorTabs.TabPages["AllFilesTab"];
        if (allFilesTab == null) return;
        if (inspectorTabs.SelectedTab != allFilesTab)
        {
            using (DqixViewerTrace.Begin("navigation.back-to-all-files"))
                inspectorTabs.SelectedTab = allFilesTab;
        }
        if (AllFilesBrowser != null)
        {
            if (!AllFilesBrowser.IsHandleCreated) AllFilesBrowser.CreateControl();
            AllFilesBrowser.EnsureLoaded();
            status.Text = "All Files: " + AllFilesBrowser.CatalogSummary;
            AllFilesBrowser.Focus();
        }
        UpdateShellPanelControls();
    }

    // One click back to the shipped layout: window size, both panes, the navigation and the display
    // choices. It changes no asset, pick, search or export.
    private void ResetShellLayout()
    {
        shellLayout = new DqixShellLayout();
        Size = new Size(1350, 850);
        inspectorVisible = true; previewExpanded = false; shellNavVisible = false;
        if (navigation != null) navigation.Visible = false;
        SetGridLayout(false);
        SetDarkMode(false);
        SetDetails(false);
        ApplySectionNavigationMetrics();
        ArrangeDefaultPanes();
        if (browserSplit != null) PlaceBrowserSplitter(browserSplit, browserSplit.Width / 2);
        ApplyShellPanels();
        status.Text = "Layout reset: window, panes, navigation and display are back to the default.";
    }

    private void ShowAbout()
    {
        string version = typeof(DqixTextureViewer).Assembly.GetName().Version.ToString();
        MessageBox.Show(this, "DQIX Asset Explorer " + version + Environment.NewLine + Environment.NewLine +
            "Browse and export Dragon Quest IX assets from your own prepared ROM. The ROM is read only." + Environment.NewLine + Environment.NewLine +
            "Workspace: " + (library.ModelOptions == null ? "(none)" : library.ModelOptions.Workspace) + Environment.NewLine +
            "Catalog rows: " + library.Items.Count + ", sprites: " + library.Sprites.Count,
            "About DQIX Asset Explorer", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
        // F-25: the picture is the first row, so a page shows the canvas from its own top edge. The
        // status line and the zoom tools follow it: on a short page they scroll below the picture
        // instead of pushing 70 px of it off the page. The tab page is the scroll area.
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 160)); panel.RowStyles.Add(new RowStyle(SizeType.AutoSize)); panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        canvas.MinimumSize = new Size(0, 160);
        canvas.Margin = Padding.Empty;
        ConfigureLabel(label); canvas.Dock = DockStyle.Fill; panel.Controls.Add(canvas, 0, 0); panel.Controls.Add(label, 0, 1); return panel;
    }
    // The display zoom beside each preview. 1x is true size: one source pixel is one screen pixel,
    // drawn with nearest-neighbour so nothing is filtered. The box and the canvas are kept in step in
    // both directions, so restoring a section cannot leave the label saying 1x over a 4x picture.
    private FlowLayoutPanel ZoomTools(DqixPixelCanvas canvas, out ComboBox zoom)
    {
        FlowLayoutPanel controls = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        AddLabel(controls, "Display zoom (not export)");
        ComboBox box = new ComboBox { Width = 70, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Display zoom", Name = "TextureZoom" };
        foreach (int value in new int[] { 1, 2, 4, 8 }) box.Items.Add(value);
        box.SelectedIndex = 0; box.SelectedIndexChanged += delegate { canvas.Zoom = (int)box.SelectedItem; };
        controls.Controls.Add(box); zoom = box;
        Button zoomOut = new Button { Text = "-", Name = "TextureZoomOut", AutoSize = true, AccessibleName = "Zoom out" };
        zoomOut.Click += delegate { canvas.Zoom = Math.Max(1, canvas.Zoom / 2); box.SelectedIndex = Array.IndexOf(new int[] { 1, 2, 4, 8 }, canvas.Zoom); };
        controls.Controls.Add(zoomOut);
        Button zoomIn = new Button { Text = "+", Name = "TextureZoomIn", AutoSize = true, AccessibleName = "Zoom in" };
        zoomIn.Click += delegate { canvas.Zoom = Math.Min(8, canvas.Zoom * 2); box.SelectedIndex = Array.IndexOf(new int[] { 1, 2, 4, 8 }, canvas.Zoom); };
        controls.Controls.Add(zoomIn);
        Button fit = new Button { Text = "Fit", Name = "TextureFit", AutoSize = true, AccessibleName = "Fit the preview to the pane" };
        fit.Click += delegate { canvas.Fit(); box.SelectedIndex = Array.IndexOf(new int[] { 1, 2, 4, 8 }, canvas.Zoom); };
        controls.Controls.Add(fit);
        Button one = new Button { Text = "1:1", Name = "TextureOneToOne", AutoSize = true, AccessibleName = "Pixel accurate 1:1" };
        one.Click += delegate { canvas.Zoom = 1; box.SelectedIndex = 0; };
        controls.Controls.Add(one);
        AddLabel(controls, "Padding");
        ComboBox padding = new ComboBox { Width = 54, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Preview padding", Name = "TexturePadding" };
        foreach (int value in new int[] { 0, 8, 16, 32 }) padding.Items.Add(value);
        padding.SelectedIndex = 1; padding.SelectedIndexChanged += delegate { canvas.Pad = (int)padding.SelectedItem; };
        controls.Controls.Add(padding);
        return controls;
    }
    private FlowLayoutPanel ZoomTools(DqixPixelCanvas canvas)
    {
        ComboBox ignored;
        return ZoomTools(canvas, out ignored);
    }
    private static int ZoomOfIndex(int index) { return index <= 0 ? 1 : (index >= 3 ? 8 : 1 << index); }
    private static int ZoomIndex(int zoom) { return zoom >= 8 ? 3 : zoom >= 4 ? 2 : zoom >= 2 ? 1 : 0; }
    // The texture preview's display zoom, set from code (the self-test uses it); the box follows.
    public int TextureZoom
    {
        get { return nativeCanvas.Zoom; }
        set { nativeCanvas.Zoom = value; if (nativeZoomBox != null) nativeZoomBox.SelectedIndex = ZoomIndex(value); }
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
    // Starts one preview decode and cancels the one the previous selection started, so a slow read
    // stops at its next checkpoint instead of finishing work nobody will look at.
    private CancellationToken BeginPreviewWork(bool sprite)
    {
        // One token per preview surface: loading a sprite must not throw away the texture decode the
        // same selection started, and the texture must not throw away the sprite.
        CancellationTokenSource previous = sprite ? spritePreviewCancellation : nativePreviewCancellation;
        try { previous.Cancel(); previous.Dispose(); }
        catch (Exception) { }
        CancellationTokenSource next = new CancellationTokenSource();
        if (sprite) spritePreviewCancellation = next; else nativePreviewCancellation = next;
        return next.Token;
    }

    // The user's stop, from Escape or from a new selection: the running decode is cancelled, its
    // result is thrown away, and the preview area says it was cancelled instead of keeping a spinner.
    public bool CancelPreview()
    {
        try { nativePreviewCancellation.Cancel(); spritePreviewCancellation.Cancel(); } catch (Exception) { }
        bool wasLoading = (currentAsset != null && nativeCanvas.Image == null) || (currentSource != null && document == null);
        loadVersion++; spriteVersion++;
        if (!wasLoading) { status.Text = "No preview is loading right now."; return false; }
        if (currentAsset != null && nativeCanvas.Image == null)
            nativeStatus.Text = "Preview cancelled. Choose another image, or press Refresh to try again.";
        if (currentSource != null && document == null)
            spriteStatus.Text = "Sprite preview cancelled. Choose another source, or press Refresh to try again.";
        return true;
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
        ApplyResultsLayout();
        PublishShellChrome();
        SyncMenuChecks();
    }
    private void ApplyResultsLayout()
    {
        bool tiles = gridLayout && activeSection < 2;
        tileGallery.Visible = tiles;
        nativeGrid.Visible = !tiles && activeSection != 1 && activeSection < 6;
        assembledGrid.Visible = !tiles && activeSection == 1;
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
    // Tool strips paint their items directly, so the theme colors the strip and each item. In the dark
    // theme the menu and the toolbar also take a themed renderer: a drop-down inherits its owner's
    // renderer, so the menus inside a dark window are dark too, with text, arrows and check marks
    // drawn by the theme instead of the system's light palette.
    public void ApplyStripColors(ToolStrip strip)
    {
        if (strip == null) return;
        strip.BackColor = theme.ControlSurface;
        strip.ForeColor = theme.Text;
        foreach (ToolStripItem item in strip.Items) ApplyStripItemColors(item);
        if (theme.IsDark && (strip is MenuStrip || strip == exportMenu))
        {
            strip.RenderMode = ToolStripRenderMode.Professional;
            strip.Renderer = new DqixMenuRenderer(theme);
        }
        else
        {
            strip.RenderMode = ToolStripRenderMode.System;
            strip.Renderer = null;
        }
    }

    private void ApplyStripItemColors(ToolStripItem item)
    {
        if (item == null) return;
        item.BackColor = theme.ControlSurface;
        item.ForeColor = theme.Text;
        ToolStripDropDownItem dropDown = item as ToolStripDropDownItem;
        if (dropDown == null) return;
        foreach (ToolStripItem child in dropDown.DropDownItems) ApplyStripItemColors(child);
    }

    private void ApplyTheme()
    {
        applyingTheme = true;
        try
        {
                        theme.Apply(this);
            if (MapBrowser != null) MapBrowser.Theme = theme;
            if (ModelBrowser != null) ModelBrowser.ApplyBrowserTheme(theme);
            if (navigation != null) navigation.BackColor = theme.NavBackground;
            // A transparent label asks its parent to paint behind the text, and in a dark window that
            // showed as a light line at the label's edges. The two preview status labels take an
            // opaque themed surface instead, so the text sits on the same color as the panel.
            // Windows draws the tab page frame in the system window colour, so the themed tab control
            // repaints it in the window colour. This is the one-pixel bright line the dark picture showed.
            // Windows paints the title bar, the scroll bars and the edit borders itself. This asks it
            // to use its dark set for them; an older build ignores the request and keeps its colours.
            DqixWindowTheme.Apply(Handle, theme.IsDark);
            // One call per native control: Windows then draws its field, arrow and scroll bar in the
            // dark set instead of the light system colours. The walk is repeated when a section opens
            // because a panel can create its controls later.
            DqixWindowTheme.ApplyToControlTree(this, theme.IsDark);
            // A control created later, or shown later, has its window handle only then. One short
            // settle pass after the window is up gives those controls the same handle.
            ScheduleNativeThemeRefresh();
            DqixThemedTabs themedTabs = inspectorTabs as DqixThemedTabs;
            if (themedTabs != null) themedTabs.FrameColor = theme.IsDark ? theme.Window : Color.Empty;
            foreach (SplitContainer themedSplit in new SplitContainer[] { browserSplit, mapSplit })
            {
                DqixThemedSplit paint = themedSplit as DqixThemedSplit;
                if (paint != null) paint.SplitterColor = theme.IsDark ? theme.Border : Color.Empty;
            }
            foreach (Label previewLabel in new Label[] { nativeStatus, spriteStatus })
            {
                if (previewLabel == null) continue;
                previewLabel.UseCompatibleTextRendering = false;
                previewLabel.BackColor = theme.IsDark ? theme.Field : Color.Transparent;
                previewLabel.ForeColor = theme.Text;
            }
            ApplyStripColors(mainMenu);
            ApplyToolbarTheme();
            ApplyStripColors(statusStrip);
            UpdateSectionButtons();
            UpdateShellPanelControls();
            Invalidate(true);
        }
        finally { applyingTheme = false; }
    }
    // The toolbar row is painted by the viewer palette, like the model viewer controls: the strip
    // takes the control surface in both themes, and each painted button and separator is told the
    // theme so a light or dark change repaints it at once.
    private void ApplyToolbarTheme()
    {
        if (mainToolbar != null)
        {
            mainToolbar.BackColor = theme.ControlSurface;
            mainToolbar.ForeColor = theme.Text;
        }
        foreach (DqixModelButton button in toolbarButtons) button.UseTheme(theme);
        foreach (Panel separator in toolbarSeparators) separator.BackColor = theme.Border;
        if (exportMenu != null) ApplyStripColors(exportMenu);
    }
    // Every row of the one navigation column reports whether it is the surface on screen, so the
    // list and the inspector can never disagree about where the user is.
    private void UpdateSectionButtons()
    {
        Color active = theme.IsDark ? theme.Accent : Color.FromArgb(216, 233, 250);
        string tab = inspectorTabs != null && inspectorTabs.SelectedTab != null ? inspectorTabs.SelectedTab.Name : "";
        foreach (NavEntry entry in navEntries)
        {
            bool isActive;
            switch (entry.Family)
            {
                case "All Files": isActive = tab == "AllFilesTab"; break;
                case "Text": isActive = tab == "TextTab"; break;
                case "Packages": isActive = tab == "PackageTab"; break;
                case "Game fonts": isActive = tab == "GameFontTab"; break;
                case "Research": isActive = tab == "ResearchTab"; break;
                default: isActive = entry.Family == ActiveSection; break;
            }
            Button button = entry.Button;
            button.UseVisualStyleBackColor = !theme.IsDark;
            button.BackColor = isActive ? active : (theme.IsDark ? theme.ControlSurface : SystemColors.Control);
            button.ForeColor = theme.IsDark ? theme.Text : SystemColors.ControlText;
            button.AccessibleDescription = isActive ? "Active section" : entry.Description + "; selection is retained";
        }
        foreach (Label header in navHeaders) header.ForeColor = theme.IsDark ? theme.Text : SystemColors.GrayText;
    }
    private void ConnectAudioNativeGuard()
    {
        if (AudioBrowser == null) return;
        Control[] parts = AudioBrowser.Controls.Find("AudioParts", true);
        ListBox audioParts = parts.Length > 0 ? parts[0] as ListBox : null;
        if (audioParts != null) audioParts.SelectedIndexChanged += delegate { RefreshAudioNativeGuard(); };
        Control[] buttons = AudioBrowser.Controls.Find("ExportAudioNative", true);
        if (buttons.Length > 0) audioNativeExportButton = buttons[0] as Button;
        if (audioNativeExportButton != null)
            audioNativeExportButton.EnabledChanged += delegate { if (!adjustingAudioNativeExport) RefreshAudioNativeGuard(); };
        RefreshAudioNativeGuard();
    }
    private void RefreshAudioNativeGuard()
    {
        if (audioNativeExportButton == null || AudioBrowser == null || adjustingAudioNativeExport) return;
        bool metadataOnly = false;
        string label = AudioBrowser.SelectedPartLabel ?? "";
        if (label.Length > 0)
        {
            try { metadataOnly = AudioBrowser.SelectedNativeBytes().Length == 0; }
            catch (Exception) { }
        }
        adjustingAudioNativeExport = true;
        try
        {
            if (metadataOnly)
            {
                audioNativeExportButton.Text = "Export native (metadata only)";
                audioNativeExportButton.AccessibleDescription = "This part offers WAV export only. The native button is disabled because it would write an empty file.";
                audioNativeExportButton.Enabled = false;
            }
            else
            {
                audioNativeExportButton.Text = "Export native";
                audioNativeExportButton.AccessibleDescription = "Write the stored bytes.";
            }
        }
        finally { adjustingAudioNativeExport = false; }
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
        previous.Enabled = ModelBrowser.IndexReady && ModelBrowser.PageIndex > 0;
        next.Enabled = ModelBrowser.IndexReady && ModelBrowser.PageIndex + 1 < ModelBrowser.PageCount;
        if (!ModelBrowser.IndexReady)
            status.Text = ModelBrowser.IsBusy ? "Models: indexing model files..." : "Models: the model index is not ready. The Models panel has the reason.";
        else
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
        // A page rendered after the window opened may hold the asset the last session had chosen.
        TryRestoreChosenAsset();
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
    private void UpdateSelection()
    {
        selectionStatus.Text = "Selected images: " + selection.Count;
        export.Enabled = !exporting && selection.Count > 0;
        if (exportSelectedMenuItem != null) exportSelectedMenuItem.Enabled = activeSection < 2 && selection.Count > 0 && !exporting;
        RefreshExportMenu();
    }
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
        if (shellMode.Parent != null) shellMode.Parent.PerformLayout();
        shellMode.Invalidate();
        shellMode.AccessibleDescription = research
            ? "Research mode is active; the shared technical fields are disclosed. Click to return to Explore mode. Pane layout, picks, search, filters, research drafts and the loaded library do not change."
            : "Explore mode is active. Click to switch to Research mode and disclose the shared technical fields. Pane layout, picks, search, filters, research drafts and the loaded library do not change.";
    }
    private void UpdatePreviewPauseState()
    {
        // The sprite tab is TabPages[1] (Preview, Sprite preview, Details); it has no Name, so
        // compare the page itself rather than assuming a name string.
        if (inspectorTabs != null && (inspectorTabs.SelectedTab == null ||
            inspectorTabs.TabPages.Count < 2 || inspectorTabs.SelectedTab != inspectorTabs.TabPages[1]))
            PauseCellPlayback();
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
        foreach (DqixRow occurrence in item.Occurrences)
        {
            string path = DqixViewerLibrary.Field(occurrence, "PalettePath");
            if (String.IsNullOrEmpty(path)) continue;
            string fullPath;
            try { fullPath = library.FullPath(path); } catch (Exception) { fullPath = path; }
            string sourcePath = DqixViewerLibrary.Field(occurrence, "SourcePath");
            if (!String.IsNullOrEmpty(sourcePath)) { try { sourcePath = library.FullPath(sourcePath); } catch (Exception) { } }
            DqixTexturePalette palette = DqixTexturePaletteReader.Read(fullPath,
                DqixViewerLibrary.Field(occurrence, "Palette"), DqixViewerLibrary.Field(occurrence, "PaletteSource"),
                DqixViewerLibrary.Field(occurrence, "Kind"), DqixViewerLibrary.Field(occurrence, "Layout"),
                DqixViewerLibrary.Field(occurrence, "Bindings"), sourcePath, item.Name);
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
        CancellationToken previewToken = BeginPreviewWork(false);
        int shellToken = browserShell == null ? 0 : browserShell.BeginBackgroundOperation();
        PublishShellSelection(item);
        if (researchPanel != null)
            researchPanel.SelectAsset(item.Id, item.Name);
        nativeStatus.Text = "Loading - " + item.Name + " | " + item.Width + " x " + item.Height + " original pixels";
        StringBuilder text = new StringBuilder("Canonical asset: ").AppendLine(item.Id).Append("Native PNG: ").AppendLine(item.Path)
            .Append("Pixel hash: ").AppendLine(item.PixelHash)
            .AppendLine("Mapped read-only; not encoding or in-game replacement approval.").AppendLine();
        foreach (DqixRow occurrence in item.Occurrences)
        {
            foreach (KeyValuePair<string, object> property in occurrence) text.Append(property.Key).Append(": ").AppendLine(Convert.ToString(property.Value));
            text.AppendLine();
        }
        // BG member roles (NewDevelopmentLead #6: ov003 func_0216e714 via
        // data/ani/gl.gp2 + gl_<LG>.pac). Member 0 is a writable text canvas
        // (never a counted texture); member 2 uploads to main BG3 screen data.
        // Label only; never approves bg_qm.pac / bg_lv5.pac or pixel content.
        try
        {
            bool glSeen = false;
            foreach (DqixRow occurrence in item.Occurrences)
                foreach (KeyValuePair<string, object> property in occurrence)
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
        foreach (DqixRow occurrence in item.Occurrences)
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
                if (previewToken.IsCancellationRequested) return;
                bitmap = library.ReadNative(item);
                if (previewToken.IsCancellationRequested) { bitmap.Dispose(); return; }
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
            catch (Exception error)
            {
                if (bitmap != null) bitmap.Dispose();
                OnUi(delegate
                {
                    if (version != loadVersion || previewToken.IsCancellationRequested) return;
                    // A failed decode leaves a named reason, not the word "Loading" over an empty box.
                    nativeCanvas.SetImage(null);
                    nativeStatus.Text = "Preview unavailable: " + error.Message + " | " + item.Name +
                        " - no picture is shown rather than a guess.";
                    MarkShellEntryState(item.Id, DqixBrowserItemState.Unavailable, error.Message);
                    ShowError(error);
                });
            }
        });
        }
    }
    private void LoadSprite(DqixViewerSource source)
    {
        using (DqixViewerTrace.Begin("inspection.sprite"))
        {
        Pause(); spriteStepTicks = 0; int version = ++spriteVersion; document = null; currentSource = source;
        if (cellFrame != null) cellFrame.Visible = false;
        if (cellView != null) { cellView.Visible = false; cellView.Clear(); }
        spriteCanvas.Visible = true;
        CancellationToken previewToken = BeginPreviewWork(true);
        spriteCanvas.SetImage(null); spriteCanvas.FixedCanvasSize = Size.Empty; clip.Items.Clear(); frame.Enabled = false; mapping.Text = ""; animationDetails.Text = ""; selectSpriteParts.Enabled = false; UpdatePlayback();
        if (source == null) return;
        int shellToken = browserShell == null ? 0 : browserShell.BeginBackgroundOperation();
        spriteStatus.Text = "Loading - checking the sprite file and assembling its frames...";
        ThreadPool.QueueUserWorkItem(delegate {
            try
            {
                FileInfo file = new FileInfo(source.Path);
                if (file.Length > 128L * 1024 * 1024) throw new InvalidDataException("Sprite preview source exceeds the bounded input limit.");
                if (previewToken.IsCancellationRequested) return;
                DqixSpritePreviewDocument ready = DqixSpritePreview.Load(File.ReadAllBytes(source.Path), source.SHA256, source.WideLayoutApproved);
                if (previewToken.IsCancellationRequested) return;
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
            catch (Exception error) { OnUi(delegate { if (version != spriteVersion || previewToken.IsCancellationRequested) return; spriteCanvas.SetImage(null); document = null; spriteStatus.Text = "Preview unavailable: " + error.Message + " | " + source.Source + " - no picture is shown rather than a guess."; MarkShellEntryState(source.Source, DqixBrowserItemState.Unavailable, error.Message); ShowError(error); }); }
        });
        }
    }
    // Lists the cell banks of the prepared workspace. The walk runs off the UI thread and fills the
    // box once; no cell is decoded until one is chosen.
    private void LoadCellBanks()
    {
        string root = library.ModelOptions == null ? null : library.ModelOptions.Workspace;
        if (String.IsNullOrEmpty(root) || !Directory.Exists(root))
        { spriteStatus.Text = "No prepared workspace is attached, so there are no cell banks to list."; return; }
        spriteStatus.Text = "Listing cell banks under the prepared workspace...";
        ThreadPool.QueueUserWorkItem(delegate {
            List<string> found = new List<string>();
            try { found.AddRange(Directory.GetFiles(root, "*.NCER", SearchOption.AllDirectories)); }
            catch (Exception error) { OnUi(delegate { if (!IsDisposed && !Disposing) spriteStatus.Text = "Cell banks could not be listed: " + error.Message; }); return; }
            found.Sort(StringComparer.OrdinalIgnoreCase);
            OnUi(delegate {
                if (IsDisposed || Disposing) return;
                cellBank.BeginUpdate();
                try { foreach (string path in found) cellBank.Items.Add(path); }
                finally { cellBank.EndUpdate(); }
                spriteStatus.Text = found.Count + " cell bank(s) found; choose one to draw its first frame.";
            });
        });
    }
    // Draws one cell bank: its NCER cells, the paired NCGR tile bank and NCLR palette. A package
    // with one NANR binds its first sequence and frame 0. A package with no NANR draws cell 0
    // directly as a static cell and claims no timing. Loose files pair by exact stem; a multi-set
    // package pairs by its validated four-member set blocks. Any other shape is refused with the exact counts.
    private void ShowCellBank(string path)
    {
        if (String.IsNullOrEmpty(path)) return;
        PauseCellPlayback();
        cellSequence = null;
        UpdateCellPlaybackControls();
        string root = library.ModelOptions == null ? null : library.ModelOptions.Workspace;
        if (String.IsNullOrEmpty(root)) { spriteStatus.Text = "No prepared workspace is attached."; return; }
        string trim = root.TrimEnd('\\');
        string relative = path.StartsWith(trim + "\\", StringComparison.OrdinalIgnoreCase) ? path.Substring(trim.Length + 1) : path;
        spriteStatus.Text = "Loading - checking the files beside " + relative + "...";
        ThreadPool.QueueUserWorkItem(delegate {
            try
            {
                CellPairing pairing = ResolveCellPairing(path);
                if (!String.IsNullOrEmpty(pairing.Error)) throw new InvalidDataException(pairing.Error);
                DqixNitroResource bank = DqixNitroResource.Read(File.ReadAllBytes(pairing.Ncer), pairing.Ncer);
                DqixNitroResource animation = pairing.Nanr != null ? DqixNitroResource.Read(File.ReadAllBytes(pairing.Nanr), pairing.Nanr) : null;
                DqixGraphics.Tiles tiles = DqixGraphics.ReadNcgr(File.ReadAllBytes(pairing.Ncgr));
                DqixGraphics.NitroPalette palette = DqixGraphics.ReadNclr(File.ReadAllBytes(pairing.Nclr));
                DqixNitroSequence sequence = animation == null || animation.Sequences.Count == 0 ? null : animation.Sequences[0];
                OnUi(delegate {
                    if (IsDisposed || Disposing) return;
                    if (cellView == null)
                    {
                        cellFrame = new Panel { Dock = DockStyle.Fill, Visible = false, Name = "NitroCellView",
                            AccessibleName = "Nitro cell view", AccessibleRole = AccessibleRole.Graphic };
                        cellView = new DqixNitroCellView { Dock = DockStyle.Fill, Name = "NitroCellPicture" };
                        cellFrame.Controls.Add(cellView);
                        spriteSurface.Controls.Add(cellFrame);
                    }
                    spriteCanvas.Visible = false;
                    cellFrame.Visible = true;
                    cellView.Bind(bank, tiles, palette);
                    // The sprite PNG actions describe sprite frames only; a shown cell has no PNG
                    // export action yet, so those buttons stay off and refuse a stale sprite.
                    exportCurrentSprite.Enabled = false; exportAnimatedSprite.Enabled = false;
                    // Frame 0 at load, as before. The box then offers every frame the sequence holds.
                    PauseCellPlayback();
                    cellSequence = sequence;
                    cellRelative = relative;
                    showingCellFrame = true;
                    try
                    {
                        cellFrameBox.Maximum = sequence == null || sequence.Frames.Count == 0 ? 0 : sequence.Frames.Count - 1;
                        cellFrameBox.Value = 0;
                        cellFrameBox.Enabled = sequence != null && sequence.Frames.Count > 0;
                        cellFramePrevious.Enabled = false;
                        cellFrameNext.Enabled = sequence != null && sequence.Frames.Count > 1;
                    }
                    finally { showingCellFrame = false; }
                    if (sequence == null) cellView.ShowCell(0);
                    else cellView.ShowFrame(cellSequence, 0);
                    // The status is what the picture shows, so a reader hears it beside the frame.
                    cellFrame.AccessibleDescription = cellView.Status;
                    cellFrameBox.AccessibleDescription = cellView.Status;
                    spriteStatus.Text = relative + ": " + cellView.Status;
                    UpdateCellPlaybackControls();
                });
            }
            catch (Exception error) { OnUi(delegate { if (!IsDisposed && !Disposing) spriteStatus.Text = "Cell preview unavailable: " + error.Message; }); }
        });
    }

    // Draws one frame of the chosen cell. The box, the two buttons and the status line all take this
    // path, so the frame number and the picture can never disagree.
    private void ShowCellFrame(int index)
    {
        if (showingCellFrame || cellSequence == null || cellView == null) return;
        if (index < 0 || index >= cellSequence.Frames.Count) return;
        if (cellAnimation.Enabled) PauseCellPlayback();
        cellStepTicks = 0;
        ShowCellFrameCore(index);
    }

    private bool ShowCellFrameCore(int index)
    {
        if (cellSequence == null || cellView == null) return false;
        if (index < 0 || index >= cellSequence.Frames.Count) return false;
        bool shown = cellView.ShowFrame(cellSequence, index);
        // The box follows the buttons without asking for a second draw.
        if ((int)cellFrameBox.Value != index)
        {
            showingCellFrame = true;
            try { cellFrameBox.Value = index; }
            finally { showingCellFrame = false; }
        }
        cellFrame.AccessibleDescription = cellView.Status;
        cellFrameBox.AccessibleDescription = cellView.Status;
        cellFramePrevious.Enabled = index > 0;
        cellFrameNext.Enabled = index < cellSequence.Frames.Count - 1;
        spriteStatus.Text = cellRelative + ": " + cellView.Status;
        // Play/Pause and speed buttons do not change while a frame is drawn; Start, Pause and the
        // speed box already refresh them. Avoid repeating those UI property writes on every tick.
        return shown;
    }

    private void UpdateCellPlaybackControls()
    {
        bool canPlay = cellSequence != null && cellSequence.Valid && cellSequence.CellType == 1 && cellSequence.Frames.Count > 1 && cellView != null;
        bool playing = cellAnimation != null && !cellAnimationDisposed && cellAnimation.Enabled;
        // Only touch a control when its value really changes; reassigning accessibility and text
        // properties fires layout and UI Automation work.
        if (cellPlay.Enabled != canPlay) cellPlay.Enabled = canPlay;
        string text = playing ? "Pause" : "Play";
        if (cellPlay.Text != text) cellPlay.Text = text;
        string accessible = playing ? "Pause cell animation" : "Play cell animation";
        if (cellPlay.AccessibleName != accessible) cellPlay.AccessibleName = accessible;
        string speedText = SpriteUserMultiplier().ToString("0.##") + "x";
        if (cellSpeed.Text != speedText) cellSpeed.Text = speedText;
        bool slowerEnabled = canPlay && speed.Value > speed.Minimum;
        if (cellSlower.Enabled != slowerEnabled) cellSlower.Enabled = slowerEnabled;
        bool fasterEnabled = canPlay && speed.Value < speed.Maximum;
        if (cellFaster.Enabled != fasterEnabled) cellFaster.Enabled = fasterEnabled;
        if (cellNormal.Enabled != canPlay) cellNormal.Enabled = canPlay;
    }

    private double CellEffectiveRate()
    {
        return SpriteEffectiveRate();
    }

    private void FreezeCellProgress()
    {
        if (cellClock.IsRunning)
        {
            double wallSeconds = cellClock.Elapsed.TotalSeconds;
            cellClock.Stop();
            if (wallSeconds > 0) cellStepTicks += wallSeconds * cellLastRate;
            if (!(cellStepTicks >= 0)) cellStepTicks = 0;
        }
    }

    private void ReanchorCellClock()
    {
        cellLastRate = CellEffectiveRate();
        cellClock.Reset();
        cellClock.Start();
    }

    private void PauseCellPlayback()
    {
        if (cellAnimation == null) return;
        if (!cellAnimationDisposed) { try { cellAnimation.Stop(); } catch (ObjectDisposedException) { } }
        FreezeCellProgress();
        try { cellClock.Reset(); } catch (ObjectDisposedException) { }
        if (cellPlay != null)
        {
            cellPlay.Text = "Play";
            cellPlay.AccessibleName = "Play cell animation";
        }
    }

    private void StartCellPlayback()
    {
        if (cellSequence == null || cellView == null || !cellSequence.Valid || cellSequence.CellType != 1 || cellSequence.Frames.Count < 2) return;
        Guard(delegate
        {
            int index = cellView.FrameIndex;
            bool loops = cellSequence.LoopMode == 2 || cellSequence.LoopMode == 4;
            if (index < 0 || index >= cellSequence.Frames.Count) index = 0;
            if (!loops && index >= cellSequence.Frames.Count - 1) index = 0;
            ShowCellFrameCore(index);
            cellStepTicks = 0;
            ReanchorCellClock();
            cellAnimation.Interval = DqixPreviewTiming.DisplayIntervalMilliseconds;
            cellAnimation.Start();
            UpdateCellPlaybackControls();
        });
    }

    private void AdvanceCellAnimation()
    {
        if (cellSequence == null || cellView == null || !cellSequence.Valid || cellSequence.Frames.Count == 0)
        {
            PauseCellPlayback();
            return;
        }
        int index = cellView.FrameIndex;
        if (index < 0 || index >= cellSequence.Frames.Count)
        {
            ShowCellFrameCore(0);
            cellStepTicks = 0;
            ReanchorCellClock();
            return;
        }
        if (cellClock.IsRunning)
        {
            double wallSeconds = cellClock.Elapsed.TotalSeconds;
            cellClock.Reset(); cellClock.Start();
            if (wallSeconds > 0) cellStepTicks += wallSeconds * cellLastRate;
            cellLastRate = CellEffectiveRate();
        }
        else
        {
            ReanchorCellClock();
            return;
        }
        bool advanced = false;
        int guard = 0;
        int bound = Math.Max(16, cellSequence.Frames.Count * 2 + 16);
        uint duration = (uint)Math.Max(0, cellSequence.Frames[index].Duration);
        while (DqixPreviewTiming.SpriteElapsedExceedsDuration(cellStepTicks, duration))
        {
            int next = index + 1;
            if (next >= cellSequence.Frames.Count)
            {
                // Loop mode 1 and 3 stop at the last frame; 2 and 4 wrap, the same rule the
                // cell view's own Step() documents.
                if (cellSequence.LoopMode == 1 || cellSequence.LoopMode == 3)
                {
                    cellStepTicks = 0;
                    PauseCellPlayback();
                    return;
                }
                next = 0;
            }
            cellStepTicks -= ((double)duration + 1.0);
            index = next;
            advanced = true;
            if (++guard > bound) { PauseCellPlayback(); return; }
            duration = (uint)Math.Max(0, cellSequence.Frames[index].Duration);
        }
        if (advanced && !ShowCellFrameCore(index)) PauseCellPlayback();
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
    private void Pause() { FreezeSpriteProgress(); animation.Stop(); try { spriteClock.Stop(); } catch (ObjectDisposedException) { } play.Text = "Play"; PauseCellPlayback(); }
    public string ExportCurrentSpritePng(string parent)
    {
        if (cellView != null && cellView.Visible)
            throw new InvalidOperationException("The Sprite tab is showing a NITRO cell; cell PNG export is not wired yet, so no stale sprite is exported.");
        Pause();
        LastExportDirectory = null;
        try
        {
            if (activeSection >= 2 || document == null || currentSource == null || spriteCanvas.Image == null)
                throw new InvalidOperationException("Choose a ready source-bound assembled SPR frame; no blank or tile-sheet fallback is available.");
            LastExportDirectory = library.ExportSpriteFrame(currentSource, (int)frame.Value, parent,
                SymbolWorkspace ?? FontWorkspace ?? (library.ModelOptions == null ? String.Empty : library.ModelOptions.Workspace), DqixTextureExport.NativeRgbaHash(spriteCanvas.Image));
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
            folder.SelectedPath = DqixExportFolder.Start(ExportParent, library);
            if (folder.ShowDialog(this) != DialogResult.OK) return;
            if (!DqixExportFolder.Usable(folder.SelectedPath, library))
            {
                MessageBox.Show(this, "This folder is inside the ROM, the prepared workspace or the application folder. Exports never write there. Choose another folder.",
                    "Choose another folder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            ExportParent = folder.SelectedPath; BeginExport(folder.SelectedPath);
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
     // The glTF/GLB/OBJ controls follow the Models section and the loaded model: enabled only when a
    // rigged model is on screen, so a click can never export nothing.
    void UpdateGltfExportState()
    {
        if (exportGltf == null) return;
        bool ready = activeSection == 3 && ModelBrowser != null && ModelBrowser.CanExportGltf;
        exportGltf.Enabled = ready;
        if (exportObj != null) exportObj.Enabled = ready;
        if (exportGlb != null) exportGlb.Enabled = ready;
        if (exportGltfMenuItem != null) exportGltfMenuItem.Enabled = ready;
        if (exportObjMenuItem != null) exportObjMenuItem.Enabled = ready;
        if (exportGlbMenuItem != null) exportGlbMenuItem.Enabled = ready;
        string why = ModelBrowser == null ? "Models are unavailable." : (ModelBrowser.GltfUnavailableReason ?? "The selected model is not rigged.");
        exportGltf.AccessibleDescription = ready ? "Writes the loaded model and clip as glTF 2.0." : why;
        if (exportObj != null) exportObj.AccessibleDescription = ready ? "Writes the loaded model as a textured OBJ bundle with its MTL and PNG textures." : why;
        if (exportGlb != null) exportGlb.AccessibleDescription = ready ? "Writes the loaded model as one self-contained binary glTF 2.0 file." : why;
        RefreshExportMenu();
    }

    // Same destination rule as every other export: a folder the user chooses, validated by the
    // exporter itself (it refuses a folder that already holds files and never overwrites a file).
    bool ModelExportReady()
    {
        if (ModelBrowser != null && ModelBrowser.CanExportGltf) return true;
        status.Text = ModelBrowser == null ? "Models are unavailable." : (ModelBrowser.GltfUnavailableReason ?? "The selected model is not rigged.");
        UpdateGltfExportState();
        return false;
    }

    void RunGltfExport()
    {
        if (!ModelExportReady()) return;
        using (FolderBrowserDialog dialog = new FolderBrowserDialog())
        {
            dialog.Description = "Choose an empty folder for the glTF file and its binary buffer";
            dialog.SelectedPath = DqixExportFolder.Start(null, library);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            if (!DqixExportFolder.ConfirmEmpty(this, dialog.SelectedPath, "The glTF export")) return;
            DqixGltfExport.Result result = ModelBrowser.ExportGltf(dialog.SelectedPath);
            string name = Path.GetFileName(result.GltfPath);
            status.Text = name + ": " + result.Nodes + " node(s), " + result.Joints + " joint(s), " + result.AnimationChannels
                + " animation channel(s)" + (result.SkippedChannels > 0 ? ", " + result.SkippedChannels + " skipped as unsupported" : String.Empty) + ".";
        }
        UpdateGltfExportState();
    }

    void RunGlbExport()
    {
        if (!ModelExportReady()) return;
        using (FolderBrowserDialog dialog = new FolderBrowserDialog())
        {
            dialog.Description = "Choose an empty folder for the single-file GLB model";
            dialog.SelectedPath = DqixExportFolder.Start(null, library);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            if (!DqixExportFolder.ConfirmEmpty(this, dialog.SelectedPath, "The GLB export")) return;
            DqixGltfExport.Result result = ModelBrowser.ExportGlb(dialog.SelectedPath);
            string name = Path.GetFileName(result.GlbPath);
            status.Text = name + ": " + result.Nodes + " node(s), " + result.Joints + " joint(s), " + result.Images + " image(s), "
                + result.AnimationChannels + " animation channel(s)" + (result.SkippedChannels > 0 ? ", " + result.SkippedChannels + " skipped as unsupported" : String.Empty) + ".";
        }
        UpdateGltfExportState();
    }

    void RunObjExport()
    {
        if (!ModelExportReady()) return;
        using (FolderBrowserDialog dialog = new FolderBrowserDialog())
        {
            dialog.Description = "Choose an empty folder for the OBJ, MTL, texture PNGs and manifest";
            dialog.SelectedPath = DqixExportFolder.Start(null, library);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            if (!DqixExportFolder.ConfirmEmpty(this, dialog.SelectedPath, "The OBJ export")) return;
            status.Text = ModelBrowser.ExportObj(dialog.SelectedPath);
        }
        UpdateGltfExportState();
    }

    // The one Export control shows only exports that apply to the page and selection on screen.
    // The section items and the active page's enabled export buttons are rebuilt on each open, so
    // a new pick or a new tab changes the list without any extra state.
    public void RefreshExportMenu()
    {
        if (exportMenu == null) return;
        DqixExportMenuCatalog.HideFromPage(this);
        exportMenu.Items.Clear();
        int count = 0;
        if (exportSelectedMenuItem != null && exportSelectedMenuItem.Enabled) { exportMenu.Items.Add(exportSelectedMenuItem); count++; }
        if (exportPreviewMenuItem != null && exportPreviewMenuItem.Enabled) { exportMenu.Items.Add(exportPreviewMenuItem); count++; }
        if (exportGltfMenuItem != null && exportGltfMenuItem.Enabled) { exportMenu.Items.Add(exportGltfMenuItem); count++; }
        if (exportGlbMenuItem != null && exportGlbMenuItem.Enabled) { exportMenu.Items.Add(exportGlbMenuItem); count++; }
        if (exportObjMenuItem != null && exportObjMenuItem.Enabled) { exportMenu.Items.Add(exportObjMenuItem); count++; }
        foreach (Button target in DqixExportMenuCatalog.EnabledExportButtons(this))
        {
            Button captured = target;
            ToolStripMenuItem item = MenuItem(DqixExportMenuCatalog.MenuLabel(captured.Name, captured.Text), delegate { TriggerExportControl(captured); });
            item.Name = "ExportMenu_" + captured.Name;
            item.Tag = captured;
            item.ToolTipText = String.IsNullOrEmpty(captured.AccessibleDescription) ? captured.Text : captured.AccessibleDescription;
            exportMenu.Items.Add(item);
            count++;
        }
        if (AddMovieExportItems()) count += 2;
        if (count == 0)
            exportMenu.Items.Add(new ToolStripMenuItem("No export applies to the current selection.") { Name = "ExportMenu_None", Enabled = false });
        if (exportButton != null)
            exportButton.AccessibleDescription = count == 0
                ? "No export applies to " + ActiveSection + " with the current selection."
                : count + " export" + (count == 1 ? "" : "s") + " apply to " + ActiveSection + " with the current selection.";
    }

    // The Movie page's size box moves into the menu as two explicit size items. The existing MP4
    // export button keeps the dialog, default name and exporter.
    bool AddMovieExportItems()
    {
        if (MoviesBrowser == null || !DqixExportMenuCatalog.IsOnActivePage(MoviesBrowser, this)) return false;
        Button movieExport = DqixExportMenuCatalog.FindControl<Button>(MoviesBrowser, "ExportMovieMp4");
        ComboBox size = DqixExportMenuCatalog.FindControl<ComboBox>(MoviesBrowser, "MovieExportSize");
        if (movieExport == null || !movieExport.Enabled) return false;
        string[] labels = new string[] { "Movie as MP4 (256x192)...", "Movie as MP4 (768x576)..." };
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            ToolStripMenuItem item = MenuItem(labels[i], delegate {
                if (size != null && index < size.Items.Count) size.SelectedIndex = index;
                TriggerExportControl(movieExport);
            });
            item.Name = "ExportMenu_ExportMovieMp4_" + i.ToString(CultureInfo.InvariantCulture);
            item.Tag = movieExport;
            exportMenu.Items.Add(item);
        }
        return true;
    }

    // Test seam: a suite can watch which existing export control an item asks for without a
    // modal dialog. Null runs the real control handler.
    public Action<Button> ExportMenuInvoker { get; set; }

    void TriggerNamedExport(string name, Action fallback)
    {
        Button target = DqixExportMenuCatalog.FindControl<Button>(this, name);
        if (target != null) { TriggerExportControl(target); return; }
        Guard(fallback);
    }

    // Invoke the existing export button handler, the same one a click on the button ran before the
    // button moved behind the Export control.
    void TriggerExportControl(Button target)
    {
        if (target == null || !target.Enabled) return;
        try
        {
            if (ExportMenuInvoker != null) { ExportMenuInvoker(target); return; }
            System.Reflection.MethodInfo onClick = typeof(Control).GetMethod("OnClick",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (onClick == null) throw new MissingMethodException("Control.OnClick");
            onClick.Invoke(target, new object[] { EventArgs.Empty });
        }
        catch (Exception error)
        {
            Exception cause = error is System.Reflection.TargetInvocationException && error.InnerException != null ? error.InnerException : error;
            status.Text = "Export refused: " + cause.Message;
        }
        finally
        {
            try { RefreshExportMenu(); } catch (Exception) { }
        }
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
             dialog.SelectedPath = DqixExportFolder.Start(null, library);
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
                 else if (inspectorTabs != null && inspectorTabs.SelectedTab == inspectorTabs.TabPages["EventScriptTab"] && EventScriptPanel != null && EventScriptPanel.LastPreview != null)
                     result = ExportEventScriptPreview(parent, protectedRoots, 1024, 640);
                 else if (inspectorTabs != null && inspectorTabs.SelectedTab == inspectorTabs.TabPages["BattleActionTab"] && BattleActionPanel != null && BattleActionPanel.LastPreview != null)
                     result = ExportBattleActionPreview(parent, protectedRoots, 1024, 640);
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
        DqixTileGallery.DetachImagesOnOwningThread(this);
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
        string path = Environment.GetEnvironmentVariable("DQIX_VIEWER_TRACE");
        if (String.IsNullOrEmpty(path)) return;
        try
        {
            System.IO.File.AppendAllText(path,
                DateTime.Now.ToString("HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture) + " " + line + Environment.NewLine);
        }
        catch (Exception) { }
    }
    protected override void Dispose(bool disposing)
    {
        V1Trace("Dispose disposing=" + disposing);
        if (disposing)
        {
            // Stop the model preview before its staged file is removed, then release every staged copy.
            if (!WaitForThumbnailShutdown(250))
                throw new InvalidOperationException("Viewer shutdown incomplete: thumbnail workers are still running. Resources retained; retry after drain.");
            if (ModelBrowser != null) ModelBrowser.WaitForShutdown(1000);
            ReleaseStagedMembers();
            if (ModelBrowser != null) { ModelBrowser.Dispose(); ModelBrowser = null; }
            if (thumbnailCloseTimer != null) { thumbnailCloseTimer.Dispose(); thumbnailCloseTimer = null; }
            foreach (SectionState state in sectionStates) state.Dispose();
            PauseCellPlayback();
            if (cellView != null) cellView.Clear();
            if (!cellAnimationDisposed) { try { cellAnimation.Dispose(); } catch (ObjectDisposedException) { } cellAnimationDisposed = true; }
            animation.Dispose(); debounce.Dispose(); taskPoll.Dispose();
            if (paletteGrid.Rows.Count > 0) paletteGrid.Rows.Clear();
            foreach (Bitmap swatch in paletteSwatches) swatch.Dispose();
            paletteSwatches.Clear();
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
     public DqixPreviewExport.StillResult ExportEventScriptPreview(string parent, System.Collections.Generic.IEnumerable<string> protectedRoots, int width, int height)
     {
         if (EventScriptPanel == null || EventScriptPanel.LastPreview == null)
             throw new InvalidOperationException("No verified event-script preview.");
         DqixEventScriptPreview preview = EventScriptPanel.LastPreview;
         int w = width > 0 ? width : 1024, h = height > 0 ? height : 640;
         var recipe = new DqixPreviewExport.StillRecipe
         {
             Section = "Event scripts", Identity = preview.SourceName, Label = preview.SourceName,
             CaptureMode = "content", Width = w, Height = h, SizeMode = "custom",
             TimingProfileVersion = DqixPreviewTiming.ProfileVersion, SamplingMode = "static"
         };
         if (!String.IsNullOrEmpty(preview.SourceSHA256)) recipe.SourceHashes["native-sha256"] = preview.SourceSHA256;
         recipe.Limitations.Add("Decoded instruction table preview; summary text included; not an in-game replacement approval.");
         return DqixPreviewExport.ExportStill(recipe, delegate { return preview.RenderTableBitmap(w, h, 200); }, parent, protectedRoots);
     }

     public DqixPreviewExport.StillResult ExportBattleActionPreview(string parent, System.Collections.Generic.IEnumerable<string> protectedRoots, int width, int height)
     {
         if (BattleActionPanel == null || BattleActionPanel.LastPreview == null)
             throw new InvalidOperationException("No verified battle-action preview.");
         DqixBattleActionPreview preview = BattleActionPanel.LastPreview;
         int w = width > 0 ? width : 1024, h = height > 0 ? height : 640;
         var recipe = new DqixPreviewExport.StillRecipe
         {
             Section = "Battle actions", Identity = preview.SourceName, Label = preview.SourceName,
             CaptureMode = "content", Width = w, Height = h, SizeMode = "custom",
             TimingProfileVersion = DqixPreviewTiming.ProfileVersion, SamplingMode = "static"
         };
         if (!String.IsNullOrEmpty(preview.SourceSHA256)) recipe.SourceHashes["native-sha256"] = preview.SourceSHA256;
         recipe.Limitations.Add("Decoded record table preview; summary text included; not an in-game replacement approval.");
         return DqixPreviewExport.ExportStill(recipe, delegate { return preview.RenderTableBitmap(w, h, 200); }, parent, protectedRoots);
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
         if (cellView != null && cellView.Visible)
             throw new InvalidOperationException("The Sprite tab is showing a NITRO cell; cell PNG export is not wired yet, so no stale sprite is exported.");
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
            // Header borders are drawn in the system window colour, which is a bright line above a dark
            // grid; the grid lines already separate the header from the rows.
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.RowHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.DefaultCellStyle.BackColor = Field;
            grid.DefaultCellStyle.ForeColor = Text;
            grid.DefaultCellStyle.SelectionBackColor = SelectionBack;
            grid.DefaultCellStyle.SelectionForeColor = SelectionText;
            // Rows default style ranks above the grid default, so it is colored too; a row that
            // inherited a light style there would stay white in the middle of a dark window.
            grid.RowsDefaultCellStyle.BackColor = Field;
            grid.RowsDefaultCellStyle.ForeColor = Text;
            grid.RowsDefaultCellStyle.SelectionBackColor = SelectionBack;
            grid.RowsDefaultCellStyle.SelectionForeColor = SelectionText;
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
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            grid.RowHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            grid.DefaultCellStyle.BackColor = Color.Empty;
            grid.DefaultCellStyle.ForeColor = Color.Empty;
            grid.DefaultCellStyle.SelectionBackColor = Color.Empty;
            grid.DefaultCellStyle.SelectionForeColor = Color.Empty;
            grid.RowsDefaultCellStyle.BackColor = Color.Empty;
            grid.RowsDefaultCellStyle.ForeColor = Color.Empty;
            grid.RowsDefaultCellStyle.SelectionBackColor = Color.Empty;
            grid.RowsDefaultCellStyle.SelectionForeColor = Color.Empty;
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
    // The workspace that owns this folder, when one is found. Its workspace.json holds the theme.
    private readonly string workspaceRoot;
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
        workspaceRoot = FindWorkspace(directory);
        if (workspaceRoot != null)
        {
            bool? storedDark, storedMapArea;
            Dqix.Working.DqixWorkspaceContract.ReadPreferences(workspaceRoot, out storedDark, out storedMapArea);
            if (storedDark.HasValue) { Dark = storedDark.Value; LastError = null; }
            if (storedMapArea.HasValue) { MapAreaAutoSelect = storedMapArea.Value; LastError = null; }
        }
    }

    // A workspace is named by its workspace.json. The folder itself and its two parents are enough for
    // VIEWER_USER_DATA and Settings\Viewer, and nothing above them belongs to a workspace.
    private static string FindWorkspace(string start)
    {
        for (string p = start; !String.IsNullOrEmpty(p); p = Path.GetDirectoryName(p))
        {
            if (File.Exists(Path.Combine(p, Dqix.Working.DqixWorkspaceContract.FileName))) return p;
            string root = Path.GetPathRoot(p);
            if (!String.IsNullOrEmpty(root) && String.Equals(p.TrimEnd('\\'), root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return null;
        }
        return null;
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
            var serializer = new DqixJsonSerializer { MaxJsonLength = MaxBytes, RecursionLimit = 4 };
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

    public void Save(bool dark)
    {
        Save(dark, MapAreaAutoSelect);
    }

    public void Save(bool dark, bool mapAreaAutoSelect)
    {
        // Both settings live in workspace.json when the workspace has a contract file. The older
        // viewer-preferences.json is read for upgrades and written only when the workspace store is
        // unavailable, so a normal save does not leave a second copy.
        if (workspaceRoot != null)
        {
            try
            {
                if (Dqix.Working.DqixWorkspaceContract.StorePreferences(workspaceRoot, dark, mapAreaAutoSelect))
                {
                    Dark = dark; MapAreaAutoSelect = mapAreaAutoSelect; LastError = null;
                    return;
                }
            }
            catch (Exception error) { LastError = error.Message; }
        }
        WriteFile(dark, mapAreaAutoSelect);
    }

    private void WriteFile(bool dark, bool mapAreaAutoSelect)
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
    private readonly Button cancelLoad = new Button();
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
        // The read runs on a worker now, so it needs its own stop: a long directory keeps a Cancel
        // within reach instead of freezing the window until it ends.
        cancelLoad.Text = "Cancel load"; cancelLoad.AutoSize = true; cancelLoad.Name = "CancelTextLoad";
        cancelLoad.Enabled = false; cancelLoad.Click += delegate { CancelLoad(); };
        actions.Controls.Add(cancelLoad);
        Button exportText = new Button { Text = "Export UTF-8 + JSON...", AutoSize = true, Name = "ExportTextTable" };
        exportText.Click += delegate { GuardedExport(delegate { ExportSelectedTable(); }); };
        Button exportCsv = new Button { Text = "Export records CSV...", AutoSize = true, Name = "ExportTextCsv" };
        exportCsv.Click += delegate { GuardedExport(delegate { ExportSelectedCsv(); }); };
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

    public bool Loaded { get; private set; }

    public bool OrderIsMenuOrder { get { return order.SelectedIndex <= 0; } }
    public int MenuOrderCount { get { return MenuOrderRows.Count; } }
    public int SelectedMenuOrderCount { get { string p = SelectedTablePath; int n = 0; foreach (Row r in MenuOrderRows) if (p != null && String.Equals(r.TablePath, p, StringComparison.OrdinalIgnoreCase)) n++; return n; } }
    public void SetOrder(bool menuOrder) { order.SelectedIndex = menuOrder ? 0 : 1; }
    public int TableCount { get { return tables.Items.Count; } }
    public int StringCount { get { return allRows.Count; } }
    public int ShownCount { get { return shown.Count; } }
    public string StatusText { get { return status.Text; } }
    public string SearchText { get { return search.Text; } set { search.Text = value ?? String.Empty; ApplySearch(); } }

    // Ctrl+F lands on this panel's search box when the Text section holds focus. Returns true when
    // the box is visible and the focus was requested.
    public bool FocusSearch()
    {
        if (search == null || !search.Visible) return false;
        search.Focus();
        search.SelectAll();
        return true;
    }

    // Export failures stay in the status line under the records instead of escaping the click.
    void GuardedExport(Action action)
    {
        try { action(); }
        catch (Exception error) { status.Text = "Text export refused: " + error.Message; }
    }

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
        Loaded = true;
        status.Text = ScanSummary(tables.Items.Count, allRows.Count, blobRows.Count, refused, root);
    }

    private readonly DqixWorker loader = new DqixWorker();

    public bool LoadIsBusy { get { return loader.IsBusy; } }
    public void CancelLoad() { loader.Cancel(); }

    private void SetStatusFromAnyThread(string text)
    {
        if (text == null) return;
        try
        {
            if (!IsHandleCreated) { status.Text = text; return; }
            BeginInvoke((Action)delegate { status.Text = text; });
        }
        catch (InvalidOperationException) { }
    }

    private static string ScanSummary(int tableCount, int menuCount, int blobCount, int refusedCount, string root)
    {
        // An empty scan says what was looked for and where, instead of a row of zero counts.
        if (tableCount == 0)
        {
            string where = String.IsNullOrEmpty(root) ? "this workspace" : "\"" + root + "\"";
            if (refusedCount == 0)
                return "Text: no str_*.bin or *.mes text tables were found under " + where + ".";
            return "Text: no readable text table under " + where + "; " + refusedCount + " candidate file(s) were refused (they do not parse as a text table).";
        }
        return "Text: " + tableCount + " table(s), " + menuCount + " menu-order string(s),"
            + " " + blobCount + " in file order"
            + (refusedCount > 0 ? ", " + refusedCount + " refused" : String.Empty)
            + ". Menu order is Script::ExecuteSingleInstruction 0x020307D0 with Script::GetDataString 0x02030A84.";
    }

    // The same scan as LoadFromDirectory, on a worker thread, because the directory walk and the parse
    // held the window for several seconds. The tables are applied in one pass when the worker finishes;
    // a cancel leaves the current view in place and says how far it got.
    public void LoadFromDirectoryAsync(string root)
    {
        if (loader.IsBusy) throw new InvalidOperationException("A text load is already running.");
        tables.Items.Clear(); records.Items.Clear(); allRows.Clear(); MenuOrderRows.Clear(); blobRows.Clear(); viewRows.Clear(); shown.Clear(); parsed.Clear(); refused = 0;
        loadedRoot = root;
        if (String.IsNullOrEmpty(root) || !Directory.Exists(root))
        {
            status.Text = "Text unavailable: no prepared workspace directory."; return;
        }
        status.Text = "Text: reading the workspace on a worker; the window stays usable.";
        Loaded = false;
        cancelLoad.Enabled = true;
        loader.Report = delegate(string message)
        {
            bool busy = loader.IsBusy;
            Action update = delegate { if (message != null) status.Text = message; cancelLoad.Enabled = busy; };
            try { if (!IsHandleCreated) { update(); return; } BeginInvoke(update); }
            catch (InvalidOperationException) { }
        };
        loader.Start("Load text tables", delegate(CancellationToken token)
        {
            List<string> found = new List<string>();
            foreach (string path in Directory.GetFiles(root, "*.bin", SearchOption.AllDirectories))
                if (Path.GetFileName(path).StartsWith("str_", StringComparison.OrdinalIgnoreCase)) found.Add(path);
            foreach (string path in Directory.GetFiles(root, "*.mes", SearchOption.AllDirectories)) found.Add(path);
            found.Sort(StringComparer.OrdinalIgnoreCase);
            List<KeyValuePair<string, DqixTextTable>> readTables = new List<KeyValuePair<string, DqixTextTable>>();
            List<Row> readAll = new List<Row>();
            List<Row> readMenu = new List<Row>();
            List<Row> readBlob = new List<Row>();
            int refusedTables = 0;
            foreach (string path in found)
            {
                DqixWorker.ThrowIfCancelled(token);
                DqixTextTable table;
                try { table = DqixTextTable.Read(File.ReadAllBytes(path), path); }
                catch (Exception) { refusedTables++; continue; }
                readTables.Add(new KeyValuePair<string, DqixTextTable>(path, table));
                string name = Path.GetFileName(path);
                for (int i = 0; i < table.Strings.Count; i++)
                    readBlob.Add(new Row
                    {
                        TablePath = path, TableName = name, StringIndex = i,
                        RecordCount = table.RecordCount, Text = table.Strings[i],
                        Evidence = i < table.RecordEncodings.Count ? table.RecordEncodings[i] : "unknown"
                    });
                int firstMenuRow = readMenu.Count;
                for (int i = 0; i < table.MenuOrder.Count; i++)
                {
                    DqixTextTable.TextSlot slot = table.MenuOrder[i];
                    readMenu.Add(new Row
                    {
                        TablePath = path, TableName = name, StringIndex = slot.StringIndex,
                        RecordCount = table.RecordCount, Text = slot.Text ?? String.Empty,
                        Evidence = slot.Evidence, Instruction = slot.Instruction, Opcode = slot.Opcode,
                        Parameter = slot.Parameter, ByteOffset = slot.ByteOffset, MenuOrder = true
                    });
                }
                if (table.MenuOrder.Count == 0)
                    for (int i = 0; i < table.Strings.Count; i++)
                        readMenu.Add(new Row
                        {
                            TablePath = path, TableName = name, StringIndex = i,
                            RecordCount = table.RecordCount, Text = table.Strings[i],
                            Evidence = i < table.RecordEncodings.Count ? table.RecordEncodings[i] : "unknown",
                            Instruction = -1, Opcode = -1, Parameter = -1, ByteOffset = -1, MenuOrder = false
                        });
                for (int k = firstMenuRow; k < readMenu.Count; k++) readAll.Add(readMenu[k]);
            }
            DqixWorker.ThrowIfCancelled(token);
            int readCount = readTables.Count;
            int menuCount = readMenu.Count, blobCount = readBlob.Count;
            Action apply = delegate
            {
                for (int i = 0; i < readTables.Count; i++)
                {
                    parsed[readTables[i].Key] = readTables[i].Value;
                    tables.Items.Add(new TableItem(Path.GetFileName(readTables[i].Key), readTables[i].Key));
                }
                allRows.AddRange(readAll); MenuOrderRows.AddRange(readMenu); blobRows.AddRange(readBlob);
                refused = refusedTables;
                if (tables.Items.Count > 0) tables.SelectedIndex = 0;
                status.Text = ScanSummary(readCount, menuCount, blobCount, refusedTables, root);
                Loaded = true;
                cancelLoad.Enabled = false;
            };
            if (!IsHandleCreated) { apply(); return; }
            try { Invoke(apply); } catch (InvalidOperationException) { }
        });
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

    // Show one table's records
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
            dialog.SelectedPath = DqixExportFolder.Start(null, null);
            if (dialog.ShowDialog(this) != DialogResult.OK) return null;
            if (!DqixExportFolder.ConfirmEmpty(this, dialog.SelectedPath, "The text export")) return null;
            return ExportTableTo(dialog.SelectedPath);
        }
    }

    public string ExportTableTo(string destination)
    {
        string path = SelectedTablePath;
        DqixTextTable table = SelectedTable();
        if (path == null && table == null) throw new InvalidOperationException("Select a text table first.");
        // A loose table is re-read from its file. A package member has no file path (its key is
        // "package!member"), so the table already parsed for display is the export source.
        string result = table != null && (path == null || !File.Exists(path))
            ? DqixTextActions.ExportTable(table, TableExportStem(path), destination)
            : DqixTextActions.Export(path, destination);
        status.Text = result;
        return result;
    }

    // The member's own file name without its extension names the exported files, the same way a
    // loose table's file name does.
    static string TableExportStem(string key)
    {
        string leaf = key ?? String.Empty;
        int at = leaf.LastIndexOf('!');
        if (at >= 0) leaf = leaf.Substring(at + 1);
        string stem = Path.GetFileNameWithoutExtension(leaf);
        return String.IsNullOrEmpty(stem) ? "table" : stem;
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
            dialog.InitialDirectory = DqixExportFolder.Start(null, null);
            dialog.OverwritePrompt = false;
            if (dialog.ShowDialog(this) != DialogResult.OK) return null;
            if (File.Exists(dialog.FileName))
            {
                MessageBox.Show(this, "A file with that name already exists:" + Environment.NewLine + dialog.FileName + Environment.NewLine +
                    Environment.NewLine + "This export never replaces an existing file. Choose another name or another folder.",
                    "File already exists", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return null;
            }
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
        // A background catalog callback may deliver members before this control has its own
        // handle. Marshal to the owning form so the handle is created on the UI thread.
        if (InvokeRequired)
        {
            Control owner = FindForm();
            if (owner != null && owner.IsHandleCreated)
            {
                try { owner.BeginInvoke((Action)delegate { LoadTextMembers(members, reader); }); return; }
                catch (InvalidOperationException) { }
            }
        }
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
    public string SourceSHA256 { get; private set; }
    public string SourceHeaderHex { get { return DqixPackageZip.HeaderHex(original, 16); } }

    internal DqixContainerView(byte[] bytes, DqixArchiveView read, string display, string sourcePath, string wrapper)
    {
        original = bytes ?? new byte[0];
        Kind = read.Kind;
        Wrapper = wrapper ?? String.Empty;
        DisplayName = String.IsNullOrEmpty(display) ? "container" : display;
        SourcePath = sourcePath ?? String.Empty;
        SourceSHA256 = DqixGpcVerifier.Hash(original);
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
    public DqixPackageZipResult LastZipResult { get; private set; }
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
        Button exportMemberPng = new Button { Name = "ExportPackageMemberPng", Text = "Export PNG...", AutoSize = true };
        exportMemberPng.Click += delegate
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog { Description = "Choose a separate folder for the chosen member PNG." })
                if (dialog.ShowDialog(this) == DialogResult.OK) Run(delegate { ExportSelectedMemberPngTo(dialog.SelectedPath); });
        };
        Button original = new Button { Name = "ExportPackageOriginal", Text = "Export package (original form)...", AutoSize = true };
        original.Click += delegate
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog { Description = "Choose a separate folder for the package copy." })
            {
                dialog.SelectedPath = DqixExportFolder.Start(null, null);
                if (dialog.ShowDialog(this) == DialogResult.OK) Run(delegate { ExportOriginalTo(dialog.SelectedPath); });
            }
        };
        Button parts = new Button { Name = "ExportPackageMembers", Text = "Export members (standard files)...", AutoSize = true };
        parts.Click += delegate
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog { Description = "Choose a separate folder for the member files." })
            {
                dialog.SelectedPath = DqixExportFolder.Start(null, null);
                if (dialog.ShowDialog(this) == DialogResult.OK) Run(delegate { ExportMembersTo(dialog.SelectedPath); });
            }
        };
        Button zip = new Button { Name = "ExportPackageZip", Text = "Export ZIP...", AutoSize = true };
        zip.Click += delegate
        {
            if (current == null && container == null) { LastError = "Select a package first."; status.Text = LastError; return; }
            string suggested = DqixPackageZip.SafeStem(current != null ? current.Path : (String.IsNullOrEmpty(container.SourcePath) ? container.DisplayName : container.SourcePath)) + ".zip";
            using (SaveFileDialog dialog = new SaveFileDialog())
            {
                dialog.Title = "Export package as ZIP (members and manifest)";
                dialog.Filter = "ZIP archive (*.zip)|*.zip";
                dialog.FileName = suggested;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                Run(delegate { ExportZipTo(dialog.FileName); });
            }
        };
        tools.Controls.Add(new Label { Text = "Package", AutoSize = true });
        tools.Controls.Add(packages); tools.Controls.Add(openMember); tools.Controls.Add(extractMember); tools.Controls.Add(exportMemberPng); tools.Controls.Add(original); tools.Controls.Add(parts); tools.Controls.Add(zip);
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

    // A package is parsed on a worker: a large .gp2 takes long enough to freeze the window, and the
    // panel must say it is reading, then show the members or the reason it could not.
    private int loadVersion;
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
        bool isContainer = kind == "NARC" || kind == "PAC" || kind == "CountOffset" || kind == "prefixed-GPC1";
        if (!isContainer)
        {
            DqixPackage package;
            if (loaded.TryGetValue(name, out package)) { Apply(package); return; }
        }
        int request = ++loadVersion;
        members.Items.Clear();
        chosenMember = -1;
        status.Text = "Loading - reading " + name + "...";
        BackgroundWorker worker = new BackgroundWorker();
        worker.DoWork += delegate(object sender, DoWorkEventArgs e)
        {
            if (isContainer) e.Result = DqixContainerReader.ReadFile(path, name, path);
            else e.Result = DqixPackage.ReadFile(path);
        };
        worker.RunWorkerCompleted += delegate(object sender, RunWorkerCompletedEventArgs e)
        {
            worker.Dispose();
            if (IsDisposed || request != loadVersion) return;
            if (e.Error != null)
            {
                current = null; container = null; LastError = e.Error.Message;
                status.Text = "Preview unavailable: " + e.Error.Message + " | " + name + " - the member list is not shown.";
                return;
            }
            if (isContainer)
            {
                ApplyContainer((DqixContainerView)e.Result);
                return;
            }
            DqixPackage read = (DqixPackage)e.Result;
            loaded[name] = read;
            Apply(read);
        };
        worker.RunWorkerAsync();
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

    public string ExportZipTo(string destinationPath)
    {
        if (current == null && container == null)
        {
            string selectedPath = null;
            string selectedKind = "";
            if (packages.SelectedItem != null)
            {
                string label = (string)packages.SelectedItem;
                string found;
                if (files.TryGetValue(label, out found)) selectedPath = found;
                if (kinds.TryGetValue(label, out found)) selectedKind = found;
            }
            if (String.IsNullOrEmpty(selectedPath) || !File.Exists(selectedPath)) throw new InvalidOperationException("Select a package first.");
            byte[] raw = File.ReadAllBytes(selectedPath);
            DqixPackageZipSource fallbackSource = new DqixPackageZipSource();
            fallbackSource.ResourceId = currentSourceId ?? "";
            fallbackSource.OriginalPath = selectedPath;
            fallbackSource.Format = selectedKind ?? "";
            DqixPackageZipResult fallback = DqixPackageZip.ReadAndWrite(raw, Path.GetFileName(selectedPath), selectedPath, fallbackSource, destinationPath);
            LastZipResult = fallback;
            LastExportDirectory = Path.GetDirectoryName(fallback.OutputPath);
            status.Text = "Wrote package ZIP \"" + fallback.OutputPath + "\" (" + fallback.MemberCount + " member file(s), SHA256 " + fallback.ZipSHA256 + ").";
            return fallback.ZipSHA256;
        }
        DqixPackageZipSource source = new DqixPackageZipSource();
        source.ResourceId = currentSourceId ?? "";
        if (current != null)
        {
            source.OriginalPath = current.Path ?? "";
            source.Format = current.Signature ?? "";
        }
        else
        {
            source.OriginalPath = String.IsNullOrEmpty(container.SourcePath) ? container.DisplayName : container.SourcePath;
            source.Format = container.Kind == "count+offset" ? "CountOffset" : container.Kind;
        }
        DqixPackageZipResult result = current != null
            ? DqixPackageZip.WritePackage(current, source, destinationPath)
            : DqixPackageZip.WriteContainer(container, source, destinationPath);
        LastZipResult = result;
        LastExportDirectory = Path.GetDirectoryName(result.OutputPath);
        status.Text = "Wrote package ZIP \"" + result.OutputPath + "\" (" + result.MemberCount + " member file(s), SHA256 " + result.ZipSHA256 + ").";
        return result.ZipSHA256;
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

    byte[] MemberDataAt(int index)
    {
        if (container != null)
        {
            DqixArchiveMember member = container.MemberAt(index);
            return member == null ? null : member.Data;
        }
        if (current != null && index >= 0 && index < current.Members.Count) return current.Members[index].Data;
        return null;
    }

    string MemberNameAt(int index)
    {
        if (container != null)
        {
            DqixArchiveMember member = container.MemberAt(index);
            return member == null ? "" : DqixContainerView.MemberName(member);
        }
        if (current != null && index >= 0 && index < current.Members.Count) return current.Members[index].Name;
        return "";
    }

    public List<DqixTextureMemberSource> TextureMemberSources()
    {
        List<DqixTextureMemberSource> sources = new List<DqixTextureMemberSource>();
        int count = container != null ? container.Members.Count : (current != null ? current.Members.Count : 0);
        for (int i = 0; i < count; i++)
        {
            byte[] data = MemberDataAt(i);
            if (data == null) continue;
            sources.Add(new DqixTextureMemberSource(MemberNameAt(i), data));
        }
        return sources;
    }

    public DqixTextureMemberPreview ReadTextureMember(int index)
    {
        if (container == null && current == null) throw new InvalidOperationException("Select a package first.");
        if (index < 0 || index >= MemberCount) throw new ArgumentOutOfRangeException("index");
        return DqixTextureMember.Read(MemberDataAt(index), MemberNameAt(index), TextureMemberSources());
    }

    public DqixTextureMemberPreview ReadSelectedTextureMember()
    {
        int index = SelectedMemberIndex();
        if (index < 0) throw new InvalidOperationException("Select a member first.");
        return ReadTextureMember(index);
    }

    public string ExportMemberPng(int index, string destinationPath)
    {
        using (DqixTextureMemberPreview preview = ReadTextureMember(index))
        {
            if (!preview.Ok) throw new InvalidDataException(preview.Describe());
            string hash = DqixTextureMember.ExportPng(preview, destinationPath);
            status.Text = "Exported PNG " + preview.Width + "x" + preview.Height + " for \"" + preview.SourceName + "\" (PNG SHA256 " + hash + ").";
            return hash;
        }
    }

    public string ExportSelectedMemberPng(string destinationPath)
    {
        int index = SelectedMemberIndex();
        if (index < 0) throw new InvalidOperationException("Select a member first.");
        return ExportMemberPng(index, destinationPath);
    }

    public string ExportSelectedMemberPngTo(string parent)
    {
        int index = SelectedMemberIndex();
        if (index < 0) throw new InvalidOperationException("Select a member first.");
        if (String.IsNullOrEmpty(parent)) throw new ArgumentException("A destination folder is required.");
        string full = Path.GetFullPath(parent);
        if (!Directory.Exists(full)) throw new DirectoryNotFoundException("The export parent folder must already exist: " + parent);
        string pngName = DqixTextureMember.SafeStem(MemberNameAt(index)) + ".png";
        string packageStem = Path.GetFileNameWithoutExtension(current == null || String.IsNullOrEmpty(current.Path) ? "package" : current.Path);
        if (String.IsNullOrEmpty(packageStem)) packageStem = "package";
        string output = Path.Combine(full, packageStem + "-png-" + Guid.NewGuid().ToString("N"));
        DqixExportRules.RequireNewFolder(output);
        Directory.CreateDirectory(output);
        string path = Path.Combine(output, pngName);
        string hash = ExportMemberPng(index, path);
        LastExportDirectory = output;
        status.Text = "Wrote PNG \"" + path + "\" (PNG SHA256 " + hash + ").";
        return path;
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
            {
                dialog.SelectedPath = DqixExportFolder.Start(null, null);
                if (dialog.ShowDialog(this) == DialogResult.OK) Run(delegate { ExportOriginalTo(dialog.SelectedPath); });
            }
        };
        Button sheet = new Button { Name = "ExportGameFontSheet", Text = "Export glyphs as PNG...", AutoSize = true };
        sheet.Click += delegate
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog { Description = "Choose a separate folder for the PNG glyphs." })
            {
                dialog.SelectedPath = DqixExportFolder.Start(null, null);
                if (dialog.ShowDialog(this) == DialogResult.OK) Run(delegate { ExportSheetTo(dialog.SelectedPath); });
            }
        };
        tools.Controls.Add(original); tools.Controls.Add(sheet);
        Controls.Add(canvas); Controls.Add(status); Controls.Add(tools);
        bankBox.SelectedIndexChanged += delegate { RunDraw(); UpdateLookup(); };
        input.TextChanged += delegate { RunDraw(); };
        lookup.TextChanged += delegate { UpdateLookup(); };
        atlasToggle.CheckedChanged += delegate { RunDraw(); };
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

    // A draw that fails leaves a reason and no picture; an old picture under a new error would claim
    // a result the reader never produced.
    private void RunDraw()
    {
        try { Draw(); LastError = null; }
        catch (Exception error) { LastError = error.Message; canvas.SetImage(null); status.Text = "Preview unavailable: " + error.Message; }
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
public static partial class DqixPackageZip
{
    public static DqixPackageZipResult WriteContainer(DqixContainerView view, DqixPackageZipSource source, string destinationPath)
    {
        if (view == null) throw new ArgumentNullException("view");
        string kind = String.Equals(view.Kind, "count+offset", StringComparison.OrdinalIgnoreCase) ? "CountOffset" : view.Kind;
        if (view.MemberCount == 0) throw new InvalidDataException(kind + " container has 0 members and no member files to package (format id " + kind + "; header bytes " + view.SourceHeaderHex + ").");
        string sourceSha = view.SourceSHA256;
        CheckSource(sourceSha, source);
        HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        used.Add("manifest.json");
        List<PreparedMember> members = new List<PreparedMember>();
        for (int i = 0; i < view.MemberCount; i++)
        {
            DqixArchiveMember member = view.MemberAt(i);
            members.Add(Prepare(i, member.Named ? member.Name : null, member.Data, member.Length, member.Offset, member.Decoded ? 0 : -1,
                member.Decoded ? "LZ10" : "stored", member.Decoded, used));
        }
        string wrapper = view.Wrapper ?? "";
        string display = String.IsNullOrEmpty(view.DisplayName) ? (source != null ? source.OriginalPath : "container") : view.DisplayName;
        string sourcePath = !String.IsNullOrEmpty(view.SourcePath) ? view.SourcePath : (source != null ? source.OriginalPath : "");
        return WriteZip(kind, wrapper, source, display, sourcePath, sourceSha, view.FileBytes, members, destinationPath);
    }

    public static DqixPackageZipResult ReadAndWrite(byte[] bytes, string displayName, string sourcePath, DqixPackageZipSource source, string destinationPath)
    {
        if (bytes == null || bytes.Length == 0) throw new InvalidDataException("A package needs its bytes.");
        if (bytes.Length > MaxPackageBytes) throw new InvalidDataException("Package size " + bytes.Length + " exceeds " + MaxPackageBytes + " bytes.");
        string hint = !String.IsNullOrEmpty(displayName) ? displayName : sourcePath;
        if (String.IsNullOrEmpty(hint) && source != null) hint = source.OriginalPath;
        string kind = DqixContainerReader.SniffKindWithPath(hint, bytes, bytes.Length);
        if (kind.Length == 0)
            throw new InvalidDataException("Not a supported package: format id unknown; header bytes " + HeaderHex(bytes, 16) + ".");
        if (String.Equals(kind, "GPC2", StringComparison.OrdinalIgnoreCase))
        {
            DqixGpcVerifier.Archive probe = DqixGpcVerifier.Read(bytes);
            if (probe.Members.Count == 0) throw new InvalidDataException(ZeroMemberMessage(bytes, "GPC2", source));
            string display = !String.IsNullOrEmpty(displayName) ? displayName
                : (source != null && !String.IsNullOrEmpty(source.OriginalPath) ? System.IO.Path.GetFileName(source.OriginalPath) : "package.gp2");
            DqixPackage package = DqixPackage.Read(bytes, display);
            return WritePackage(package, source, destinationPath);
        }
        string name = !String.IsNullOrEmpty(displayName) ? displayName
            : (source != null && !String.IsNullOrEmpty(source.OriginalPath) ? System.IO.Path.GetFileName(source.OriginalPath) : System.IO.Path.GetFileName(hint ?? "container"));
        DqixContainerView view = DqixContainerReader.Read(bytes, name, sourcePath);
        if (view.MemberCount == 0) throw new InvalidDataException(ZeroMemberMessage(bytes, String.Equals(view.Kind, "count+offset", StringComparison.OrdinalIgnoreCase) ? "CountOffset" : view.Kind, source));
        return WriteContainer(view, source, destinationPath);
    }
}
