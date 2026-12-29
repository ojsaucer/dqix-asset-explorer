// Adapter: existing verified model data (DqixModelMesh / DqixModelPart / DqixModelTexture) to the
// platform-independent rendering contract, written as a .dqixscene file (see
// src/DqixRendering/RenderSceneBinary.cs for the reader and the format definition).
// Compiled inside Windows PowerShell (C# 5, .NET Framework) against the existing helper assembly,
// so it must stay C# 5 compatible and must not reference the .NET 10 contract assembly.
// It does not decode or guess anything: it copies verified values and reuses the existing shared
// alpha rule DqixExportMaterialAlpha.Classify (native alpha, alpha evidence, all-hidden-at-rest).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media.Media3D;

public sealed class DqixExportStats
{
    public int Textured, Flat, Missing, Hidden, ExportedParts, Textures, Materials, Vertices, Triangles, SkippedDegenerate, AllHiddenAtRestFallback;
}

public static class DqixRenderSceneAdapter
{
    const int Version = 1; // must match Dqix.Rendering.RenderSceneBinary.Version

    sealed class MatEntry
    {
        public string Name, SourceMaterialName, Disposition;
        public int Texture;
        public float R, G, B, A;
        public int AlphaMode; // 0 Opaque, 1 Mask, 2 Blend, 3 Hidden
    }

    sealed class TexEntry
    {
        public string Name, Sha256;
        public int Width, Height;
        public byte[] Rgba;
        public bool RepeatS, RepeatT, MirrorS, MirrorT;
    }

    sealed class PartEntry
    {
        public string Name, ModelName;
        public int Material;
        public bool DoubleSided, Visible;
        public float NativeOpacity;
        public float[] PackedVertices; // 12 floats per vertex: pos3, normal3, uv2, colour4
        public int VertexCount;
        public int[] Indices;
    }

    sealed class ClipEntry
    {
        public string Name, Kind;
        public double DurationSeconds;
        public int Frames;
    }

    sealed class PartInfo
    {
        public DqixModelPart Part;
        public DqixModelTexture Tex;
        public bool Flat, Missing, Drawable;
        public bool AnyAlpha, PartialAlpha, ZeroAlpha, Evidence;
        public float R, G, B;
    }

    public static DqixExportStats ExportScene(DqixModelMesh mesh, string id, string name, string source, string sourceSha, string commit,
        Func<DqixModelPart, DqixModelTexture> resolve, string path, DqixExportStats stats)
    {
        if (mesh == null) throw new ArgumentNullException("mesh");
        if (stats == null) stats = new DqixExportStats();
        var materials = new List<MatEntry>();
        var materialByKey = new Dictionary<string, int>(StringComparer.Ordinal);
        var textures = new List<TexEntry>();
        var textureByKey = new Dictionary<string, int>(StringComparer.Ordinal);
        var parts = new List<PartEntry>();

        // Pass 1: classify textures/alpha evidence and the all-hidden-at-rest fallback input.
        var infos = new List<PartInfo>();
        bool anyHiddenAtRest = false, anyVisibleAtRest = false;
        foreach (DqixModelPart part in mesh.Parts)
        {
            if (part == null || part.Positions == null || part.Indices == null || part.Indices.Count < 3) continue;
            var info = new PartInfo();
            info.Part = part;
            if (part.HasFlatColor)
            {
                info.Flat = true; info.Drawable = true;
                info.R = part.FlatR / 255f; info.G = part.FlatG / 255f; info.B = part.FlatB / 255f;
            }
            else
            {
                DqixModelTexture tex = null;
                if (!String.IsNullOrEmpty(part.TexturePath) && resolve != null)
                {
                    try { tex = resolve(part); } catch (Exception) { tex = null; }
                }
                if (tex != null && tex.Width > 0 && tex.Height > 0 && tex.Pixels != null && tex.Pixels.Length >= tex.Width * tex.Height * 4)
                {
                    info.Tex = tex; info.Drawable = true;
                    bool any, partial, zero;
                    DqixExportMaterialAlpha.TextureStats(tex.Pixels, out any, out partial, out zero);
                    info.AnyAlpha = any; info.PartialAlpha = partial; info.ZeroAlpha = zero;
                    info.Evidence = part.HasAlpha || tex.HasAlphaEvidence;
                }
                else
                {
                    info.Missing = true; info.Drawable = false;
                }
            }
            if (!info.Drawable) anyVisibleAtRest = true;
            else if (part.NativeAlpha == 0) anyHiddenAtRest = true;
            else anyVisibleAtRest = true;
            infos.Add(info);
        }
        bool allHiddenAtRest = anyHiddenAtRest && !anyVisibleAtRest;
        if (allHiddenAtRest) stats.AllHiddenAtRestFallback = 1;

        // Pass 2: build materials, textures and parts with the shared alpha rule.
        foreach (PartInfo info in infos)
        {
            DqixModelPart part = info.Part;
            double factor;
            DqixExportAlphaMode mode = DqixExportMaterialAlpha.Classify(info.Missing, info.Flat, part.NativeAlpha, info.Evidence,
                info.AnyAlpha, info.PartialAlpha, info.ZeroAlpha, allHiddenAtRest, out factor);
            int alphaMode;
            if (mode == DqixExportAlphaMode.Mask) alphaMode = 1;
            else if (mode == DqixExportAlphaMode.Blend) alphaMode = 2;
            else if (mode == DqixExportAlphaMode.Hidden) alphaMode = 3;
            else alphaMode = 0;
            float r, g, b, a = (float)factor;
            string disposition;
            int textureId = -1;
            if (info.Missing)
            {
                r = 1f; g = 0f; b = 1f; a = 1f; // existing missing-texture marker, never a guessed image
                disposition = "missing-texture"; stats.Missing++;
            }
            else if (info.Flat)
            {
                r = info.R; g = info.G; b = info.B;
                disposition = "flat-color"; stats.Flat++;
            }
            else
            {
                r = 1f; g = 1f; b = 1f;
                disposition = "textured"; stats.Textured++;
                string key = (part.TexturePath ?? "") + "|" + (part.TextureRepeatS ? "s1" : "s0") + (part.TextureRepeatT ? "t1" : "t0")
                    + (part.TextureMirrorS ? "ms1" : "ms0") + (part.TextureMirrorT ? "mt1" : "mt0");
                if (!textureByKey.TryGetValue(key, out textureId))
                {
                    DqixModelTexture tex = info.Tex;
                    byte[] bgra = tex.Pixels;
                    int bytes = tex.Width * tex.Height * 4;
                    byte[] rgba = new byte[bytes];
                    for (int i = 0; i < bytes; i += 4)
                    {
                        rgba[i] = bgra[i + 2]; rgba[i + 1] = bgra[i + 1]; rgba[i + 2] = bgra[i]; rgba[i + 3] = bgra[i + 3];
                    }
                    var entry = new TexEntry();
                    entry.Name = System.IO.Path.GetFileName(part.TexturePath ?? "");
                    entry.Width = tex.Width; entry.Height = tex.Height; entry.Rgba = rgba;
                    entry.RepeatS = part.TextureRepeatS; entry.RepeatT = part.TextureRepeatT;
                    entry.MirrorS = part.TextureMirrorS; entry.MirrorT = part.TextureMirrorT;
                    entry.Sha256 = part.TextureSHA256 ?? "";
                    textureId = textures.Count;
                    textures.Add(entry);
                    textureByKey[key] = textureId;
                }
            }

            string materialKey = (part.MaterialName ?? "") + "|" + textureId.ToString() + "|" + r.ToString("R") + "," + g.ToString("R") + "," +
                b.ToString("R") + "," + a.ToString("R") + "|" + alphaMode.ToString() + "|" + (part.DoubleSided ? "ds" : "ss");
            int materialIndex;
            if (!materialByKey.TryGetValue(materialKey, out materialIndex))
            {
                var material = new MatEntry();
                material.Name = part.MaterialName ?? ("material-" + materials.Count.ToString());
                material.SourceMaterialName = part.MaterialName ?? "";
                material.Texture = textureId;
                material.R = r; material.G = g; material.B = b; material.A = a;
                material.AlphaMode = alphaMode;
                material.Disposition = disposition;
                materialIndex = materials.Count;
                materials.Add(material);
                materialByKey[materialKey] = materialIndex;
            }

            int vertexCount = part.Positions.Count;
            bool hasUv = part.UV != null && part.UV.Count == vertexCount;
            bool hasNormals = part.Normals != null && part.Normals.Count == vertexCount;
            float[] packed = new float[vertexCount * 12];
            for (int i = 0; i < vertexCount; i++)
            {
                int o = i * 12;
                Point3D position = part.Positions[i];
                packed[o] = (float)position.X; packed[o + 1] = (float)position.Y; packed[o + 2] = (float)position.Z;
                if (hasNormals)
                {
                    Vector3D normal = part.Normals[i];
                    packed[o + 3] = (float)normal.X; packed[o + 4] = (float)normal.Y; packed[o + 5] = (float)normal.Z;
                }
                if (hasUv)
                {
                    Point uv = part.UV[i];
                    packed[o + 6] = (float)uv.X; packed[o + 7] = (float)uv.Y;
                }
                packed[o + 8] = 1f; packed[o + 9] = 1f; packed[o + 10] = 1f; packed[o + 11] = 1f;
            }
            int[] indices = new int[part.Indices.Count];
            int used = 0;
            for (int i = 0; i + 2 < part.Indices.Count; i += 3)
            {
                int ia = part.Indices[i], ib = part.Indices[i + 1], ic = part.Indices[i + 2];
                if (ia < 0 || ib < 0 || ic < 0 || ia >= vertexCount || ib >= vertexCount || ic >= vertexCount) continue;
                indices[used++] = ia; indices[used++] = ib; indices[used++] = ic;
            }
            if (used == 0) { stats.SkippedDegenerate++; continue; }
            if (used != indices.Length) Array.Resize(ref indices, used);
            bool visible = !part.HiddenByNodeVisibility;
            var p = new PartEntry();
            p.Name = (part.MaterialName ?? "part") + "#" + stats.ExportedParts.ToString();
            p.ModelName = part.ModelName ?? "";
            p.Material = materialIndex;
            p.DoubleSided = part.DoubleSided;
            p.Visible = visible;
            p.NativeOpacity = Math.Max(0, Math.Min(31, part.NativeAlpha)) / 31f;
            p.PackedVertices = packed;
            p.VertexCount = vertexCount;
            p.Indices = indices;
            parts.Add(p);
            stats.ExportedParts++;
            stats.Vertices += vertexCount;
            stats.Triangles += used / 3;
            if (!visible || alphaMode == 3) stats.Hidden++;
        }

        Point3D center; double radius;
        DqixModelCameraBounds.Fit(mesh, out center, out radius);

        var clips = new List<ClipEntry>();
        foreach (DqixModelClip clip in mesh.Clips)
        {
            var c = new ClipEntry();
            c.Name = clip.Name ?? ""; c.DurationSeconds = clip.Duration;
            c.Frames = (int)Math.Max(1, Math.Ceiling(clip.Duration * 60.0)); c.Kind = "skeletal";
            clips.Add(c);
        }
        foreach (DqixModelMaterialTrack track in mesh.MaterialTracks)
        {
            var c = new ClipEntry();
            c.Name = (track.Material ?? "") + (track.UV ? " (UV)" : " (colour)");
            c.DurationSeconds = track.Frames / 60.0; c.Frames = track.Frames; c.Kind = "material";
            clips.Add(c);
        }
        foreach (DqixModelPatternClip clip in mesh.PatternClips)
        {
            var c = new ClipEntry();
            c.Name = clip.Name ?? ""; c.DurationSeconds = clip.Frames / 60.0; c.Frames = clip.Frames; c.Kind = "pattern";
            clips.Add(c);
        }

        using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var writer = new BinaryWriter(stream, new UTF8Encoding(false)))
        {
            writer.Write(Encoding.ASCII.GetBytes("DQIXSCN1"));
            writer.Write(Version);
            WriteString(writer, id);
            WriteString(writer, name);
            WriteString(writer, source);
            WriteString(writer, sourceSha);
            WriteString(writer, commit);
            writer.Write((float)center.X); writer.Write((float)center.Y); writer.Write((float)center.Z);
            writer.Write((float)radius);

            writer.Write(materials.Count);
            foreach (MatEntry m in materials)
            {
                WriteString(writer, m.Name);
                WriteString(writer, m.SourceMaterialName);
                writer.Write(m.Texture);
                writer.Write(m.R); writer.Write(m.G); writer.Write(m.B); writer.Write(m.A);
                writer.Write(0f); writer.Write(0f); writer.Write(0f); // emissive
                writer.Write(false); // material.doubleSided; culling comes from the part (same as the software path)
                writer.Write(m.AlphaMode);
                writer.Write(0.5f); // alpha cutoff
                writer.Write(1f); writer.Write(1f); // uv scale
                writer.Write(0f); // uv rotation
                writer.Write(0f); writer.Write(0f); // uv translate
                WriteString(writer, m.Disposition);
            }

            writer.Write(textures.Count);
            foreach (TexEntry t in textures)
            {
                WriteString(writer, t.Name);
                writer.Write(t.Width); writer.Write(t.Height);
                writer.Write(t.Rgba.Length);
                writer.Write(t.Rgba);
                writer.Write(t.RepeatS); writer.Write(t.RepeatT); writer.Write(t.MirrorS); writer.Write(t.MirrorT);
                WriteString(writer, t.Sha256);
            }

            writer.Write(parts.Count);
            foreach (PartEntry p in parts)
            {
                WriteString(writer, p.Name);
                WriteString(writer, p.ModelName);
                writer.Write(p.Material);
                writer.Write(p.DoubleSided);
                writer.Write(p.Visible);
                writer.Write(p.NativeOpacity);
                writer.Write(p.VertexCount);
                for (int i = 0; i < p.VertexCount * 12; i++) writer.Write(p.PackedVertices[i]);
                writer.Write(p.Indices.Length);
                for (int i = 0; i < p.Indices.Length; i++) writer.Write(p.Indices[i]);
                writer.Write(0); // skin joints
                writer.Write(0); // skin weights
            }

            writer.Write(clips.Count);
            foreach (ClipEntry c in clips)
            {
                WriteString(writer, c.Name);
                writer.Write(c.DurationSeconds);
                writer.Write(c.Frames);
                WriteString(writer, c.Kind);
            }
            writer.Write(false); // no skeleton in this slice (software skinning evaluated per frame)
        }

        stats.Textures = textures.Count;
        stats.Materials = materials.Count;
        return stats;
    }

    static void WriteString(BinaryWriter writer, string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value ?? "");
        writer.Write(bytes.Length);
        if (bytes.Length > 0) writer.Write(bytes);
    }
}
