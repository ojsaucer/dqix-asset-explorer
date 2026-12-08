using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

// Explicit research/sample provider. Each row must be registered with an exact
// source hash and DAE path; no filename or prefix discovery occurs.
public sealed class DqixExplicitMeshProvider : IDqixPlayerPreviewMeshProvider
{
    private sealed class Entry { public string Hash; public string DaePath; }
    private readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Entry> resources = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);

    public void Register(string rowId, string sourceHash, string daePath)
    {
        if (String.IsNullOrEmpty(rowId) || String.IsNullOrEmpty(sourceHash) || String.IsNullOrEmpty(daePath)) throw new ArgumentException("Explicit mesh registration requires row, hash, and path.");
        if (!File.Exists(daePath)) throw new FileNotFoundException("DAE mesh source not found.", daePath);
        entries[rowId] = new Entry { Hash = sourceHash, DaePath = daePath };
    }

    public void RegisterResource(string resourcePath, string sourceHash, string daePath)
    {
        if (String.IsNullOrEmpty(resourcePath)) throw new ArgumentException("Resource path is required.");
        if (String.IsNullOrEmpty(sourceHash) || String.IsNullOrEmpty(daePath)) throw new ArgumentException("Resource registration requires hash and path.");
        if (!File.Exists(daePath)) throw new FileNotFoundException("DAE mesh source not found.", daePath);
        resources[resourcePath] = new Entry { Hash = sourceHash, DaePath = daePath };
    }

    public DqixModelMesh Resolve(DqixEquipmentInventoryRow row, CancellationToken token)
    {
        if (row == null) throw new ArgumentNullException("row");
        Entry entry;
        if (!entries.TryGetValue(row.RowId, out entry) && !resources.TryGetValue(row.ResourcePath ?? "", out entry)) return null;
        if (!String.Equals(row.SourceHash, entry.Hash, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Explicit mesh hash does not match inventory row.");
        token.ThrowIfCancellationRequested();
        DqixModelMesh mesh = DqixModelGeometry.Read(entry.DaePath, token);
        BindCoLocatedTextures(mesh, entry.DaePath, token);
        return mesh;
    }

    // The DAE reader deliberately does not treat external image paths as
    // authoritative. For explicitly registered converter output, bind only a
    // co-located PNG matching the declared material name or DAE stem/index.
    private static void BindCoLocatedTextures(DqixModelMesh mesh, string daePath, CancellationToken token)
    {
        if (mesh == null || mesh.Parts == null) return;
        string directory = Path.GetDirectoryName(Path.GetFullPath(daePath));
        string stem = Path.GetFileNameWithoutExtension(daePath);
        foreach (DqixModelPart part in mesh.Parts)
        {
            token.ThrowIfCancellationRequested();
            string[] candidates = {
                Path.Combine(directory, (part.MaterialName ?? "") + ".png"),
                Path.Combine(directory, stem + "_" + part.MaterialIndex.ToString("00") + ".png")
            };
            string texture = null;
            foreach (string candidate in candidates) if (!String.IsNullOrEmpty(candidate) && File.Exists(candidate)) { texture = candidate; break; }
            if (texture == null) continue;
            part.TexturePath = texture;
            part.BaseTexturePath = texture;
            part.TextureSHA256 = DqixModelResources.Hash(texture, token);
            part.BaseTextureSHA256 = part.TextureSHA256;
            part.Disposition = "explicit-texture";
            part.Reason = "Co-located converter texture matched to the declared material and hash-bound before render.";
        }
    }
}
