using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

/// <summary>One verified no-mesh explanation shared by model-list rows and their tooltip.</summary>
public sealed class DqixEmptyGeometryLabel
{
    public string OriginalId { get; private set; }
    public string ContextId { get; private set; }
    public string Source { get; private set; }
    public string Sha256 { get; private set; }
    public string Family { get; private set; }
    public string Cause { get; private set; }
    public string Label { get; private set; }
    public string Offset { get; private set; }
    public int NodeCount { get; private set; }
    public string NodeNames { get; private set; }
    public int ShapeCount { get; private set; }
    public int MaterialCount { get; private set; }
    public int VertexCount { get; private set; }
    public int PolygonCount { get; private set; }
    public int TriangleCount { get; private set; }
    public int QuadCount { get; private set; }
    public int RenderShapeDraws { get; private set; }
    public int RenderMaterialBinds { get; private set; }
    public string SiblingEvidence { get; private set; }

    public string Tooltip
    {
        get
        {
            return Label + ". Source: " + Source + ". Byte offset: " + Offset
                + ". Verified NSBMD facts: " + NodeCount + " nodes (" + NodeNames + "); "
                + ShapeCount + " shapes, " + MaterialCount + " materials, " + VertexCount
                + " vertices, " + PolygonCount + " polygons, " + TriangleCount + " triangles, "
                + QuadCount + " quads; " + RenderShapeDraws + " shape draws and "
                + RenderMaterialBinds + " material binds. Same-container members: "
                + (String.IsNullOrEmpty(SiblingEvidence) ? "none recorded" : SiblingEvidence) + ".";
        }
    }

    internal DqixEmptyGeometryLabel(string[] fields)
    {
        if (fields == null || fields.Length != 20) throw new InvalidDataException("Empty-geometry label evidence row must have 20 fields.");
        OriginalId = fields[0]; ContextId = fields[1]; Source = fields[2]; Sha256 = fields[3];
        Family = fields[4]; Cause = fields[5]; Label = fields[6]; Offset = fields[7];
        NodeCount = Number(fields[8]); NodeNames = fields[9]; ShapeCount = Number(fields[10]);
        MaterialCount = Number(fields[11]); VertexCount = Number(fields[12]); PolygonCount = Number(fields[13]);
        TriangleCount = Number(fields[14]); QuadCount = Number(fields[15]);
        RenderShapeDraws = Number(fields[16]); RenderMaterialBinds = Number(fields[17]); SiblingEvidence = fields[18];
        if (!String.Equals(fields[19], "False", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("An empty-geometry label row overlaps a Monster model relation.");
        if (String.IsNullOrWhiteSpace(OriginalId) || String.IsNullOrWhiteSpace(Source) || Sha256.Length != 64
            || String.IsNullOrWhiteSpace(Label) || String.IsNullOrWhiteSpace(Offset) || NodeCount <= 0
            || ShapeCount != 0 || MaterialCount != 0 || VertexCount != 0 || PolygonCount != 0
            || TriangleCount != 0 || QuadCount != 0 || RenderShapeDraws != 0 || RenderMaterialBinds != 0)
            throw new InvalidDataException("Empty-geometry label evidence does not prove a node-only model.");
    }

    static int Number(string value)
    {
        int parsed;
        if (!Int32.TryParse(value, out parsed) || parsed < 0) throw new InvalidDataException("Empty-geometry evidence has an invalid count.");
        return parsed;
    }
}

/// <summary>
/// Exact-key lookup for the 155 verified non-Monster model contexts. Monster entities are not
/// accepted by this API; only a model context whose original id, source relation, and SHA-256 all
/// match the ROM-checked evidence can receive a label.
/// </summary>
public sealed class DqixEmptyGeometryLabelCatalog
{
    const string ResourceName = "DQIXAssetExplorer.Contract.dqix-empty-geometry-label-evidence.tsv";
    const string EvidenceFileName = "dqix-empty-geometry-label-evidence.tsv";
    readonly Dictionary<string, DqixEmptyGeometryLabel> rows = new Dictionary<string, DqixEmptyGeometryLabel>(StringComparer.OrdinalIgnoreCase);
    static readonly object embeddedLock = new object();
    static DqixEmptyGeometryLabelCatalog embedded;
    static string sourceRoot;

    public int Count { get { return rows.Count; } }

    public static DqixEmptyGeometryLabelCatalog FromText(string text)
    {
        if (text == null) throw new ArgumentNullException("text");
        DqixEmptyGeometryLabelCatalog catalog = new DqixEmptyGeometryLabelCatalog();
        string[] lines = text.TrimStart('\uFEFF').Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < lines.Length; i++)
        {
            if (i == 0 && lines[i].StartsWith("OriginalId\t", StringComparison.Ordinal)) continue;
            DqixEmptyGeometryLabel label = new DqixEmptyGeometryLabel(lines[i].Split('\t'));
            string key = Key(label.OriginalId, label.Source, label.Sha256);
            if (catalog.rows.ContainsKey(key)) throw new InvalidDataException("Duplicate empty-geometry label identity: " + label.OriginalId);
            catalog.rows.Add(key, label);
        }
        if (catalog.rows.Count != 155) throw new InvalidDataException("Empty-geometry label evidence must contain exactly 155 contexts.");
        return catalog;
    }

    public static void SetSourceRoot(string root)
    {
        if (String.IsNullOrWhiteSpace(root)) return;
        sourceRoot = Path.GetFullPath(root);
        // GetManifestResourceInfo can report a name in Add-Type host assemblies even when
        // GetManifestResourceStream cannot open it. Prefer an actually readable resource.
        using (Stream resource = typeof(DqixEmptyGeometryLabelCatalog).Assembly.GetManifestResourceStream(ResourceName))
        {
            if (resource != null) return;
        }
        string path = Path.Combine(sourceRoot, "data", EvidenceFileName);
        if (!File.Exists(path)) return;
        lock (embeddedLock)
        {
            if (embedded == null) embedded = FromText(File.ReadAllText(path));
        }
    }

    public DqixEmptyGeometryLabel Find(string originalId, string source, string sha256)
    {
        DqixEmptyGeometryLabel label;
        if (String.IsNullOrWhiteSpace(originalId) || String.IsNullOrWhiteSpace(source) || String.IsNullOrWhiteSpace(sha256)) return null;
        return rows.TryGetValue(Key(originalId, source, sha256), out label) ? label : null;
    }

    public bool ApplyTo(DqixModelContext context, DqixBrowserItemDescriptor descriptor)
    {
        if (context == null || descriptor == null || context.Loose) return false;
        DqixEmptyGeometryLabel label = Find(context.OriginalId, context.Source, context.SourceSHA256);
        if (label == null) return false;
        descriptor.State = DqixBrowserItemState.Unavailable;
        descriptor.Subtitle = label.Label;
        descriptor.UnavailableReason = label.Tooltip;
        descriptor.Capabilities = DqixBrowserCapability.MetadataOnly;
        return true;
    }

    public static bool ApplyForContext(DqixModelContext context, DqixBrowserItemDescriptor descriptor)
    {
        if (context == null || context.Loose) return false;
        return GetEmbedded().ApplyTo(context, descriptor);
    }

    public static DqixEmptyGeometryLabel FindForContext(DqixModelContext context)
    {
        if (context == null || context.Loose) return null;
        return GetEmbedded().Find(context.OriginalId, context.Source, context.SourceSHA256);
    }

    static DqixEmptyGeometryLabelCatalog GetEmbedded()
    {
        if (embedded != null) return embedded;
        lock (embeddedLock)
        {
            if (embedded == null) embedded = LoadEmbedded();
            return embedded;
        }
    }

    static string Key(string originalId, string source, string sha256)
    {
        return (originalId ?? "") + "\0" + (source ?? "").Replace('/', '\\') + "\0" + (sha256 ?? "");
    }

    static DqixEmptyGeometryLabelCatalog LoadEmbedded()
    {
        Assembly assembly = typeof(DqixEmptyGeometryLabelCatalog).Assembly;
        using (Stream stream = assembly.GetManifestResourceStream(ResourceName))
        {
            if (stream != null)
                using (StreamReader reader = new StreamReader(stream)) return FromText(reader.ReadToEnd());
        }
        // The production Desktop build embeds this file. Source-only PowerShell hosts compile
        // the helper with Add-Type, which cannot attach resources, so they read the same checked-in
        // contract from the source/build folder instead of failing model-browser tests.
        string fileName = EvidenceFileName;
        string path = null;
        string[] roots = new string[] { sourceRoot, AppDomain.CurrentDomain.BaseDirectory, Environment.CurrentDirectory };
        foreach (string root in roots)
        {
            if (String.IsNullOrWhiteSpace(root)) continue;
            string candidate = Path.Combine(root, "data", fileName);
            if (!File.Exists(candidate)) candidate = Path.Combine(root, fileName);
            if (File.Exists(candidate)) { path = candidate; break; }
        }
        if (path == null) throw new InvalidDataException("Embedded empty-geometry label evidence is missing: " + ResourceName);
        return FromText(File.ReadAllText(path));
    }
}
