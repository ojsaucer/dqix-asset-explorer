// Adapter: existing verified model data (DqixModelMesh / DqixModelPart / DqixModelTexture) to the
// platform-independent rendering contract, written as a .dqixscene file (see
// src/DqixRendering/RenderSceneBinary.cs for the reader and the format definition).
// Compiled inside Windows PowerShell (C# 5, .NET Framework) against the existing helper assembly,
// so it must stay C# 5 compatible and must not reference the .NET 10 contract assembly.
// It does not decode or guess anything: it copies verified values and reuses the existing shared
// alpha rule DqixExportMaterialAlpha.Classify (native alpha, alpha evidence, all-hidden-at-rest).
//
// Second slice additions:
//  - Skeletal skinning: skinned animated models export raw bind positions, 4 normalized joint/weight
//    influences per vertex (top 4 of up to 5), and the skeleton (names, parents, inverse bind,
//    rest local with the root "joint static above" baked in). Per-frame bone matrices come from a
//    .dqixposes file (ExportPoses) computed by DqixModelSkin.SkinMatricesToFloats, the same math
//    the software renderer uses (skin matrix . inverse bind . world, then InstanceWorld).
//  - Map scenes: ExportMapScene writes a frame-0 evaluated List<DqixModelPart> (ordinary and large
//    maps) with explicit bounds and the map texture resolver.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media.Media3D;

public sealed class DqixExportStats
{
    public int Textured, Flat, Missing, Hidden, ExportedParts, Textures, Materials, Vertices, Triangles, SkippedDegenerate, AllHiddenAtRestFallback;
    public bool Skinned;
    public int Joints, SkinnedParts, SkinnedVertices;
}

public static class DqixRenderSceneAdapter
{
    const int Version = 1; // must match Dqix.Rendering.RenderSceneBinary.Version
    const string PoseMagic = "DQIXPOS1";
    const string PoseTag = "DQIXPOS1";

    sealed class MatEntry
    {
        public string Name, SourceMaterialName, Disposition;
        public int Texture;
        public float R, G, B, A;
        public int AlphaMode; // 0 Opaque, 1 Mask, 2 Blend, 3 Hidden
        public bool ApplyMaterial, ApplyAmbient, ApplyNativeOpacity;
        public int MaterialR = 255, MaterialG = 255, MaterialB = 255;
        public int AmbientR = 255, AmbientG = 255, AmbientB = 255;
        public int EmissionR, EmissionG, EmissionB, SpecularR, SpecularG, SpecularB;
        public int NativeAlpha = 31, IntrinsicAlphaMode;
        public uint DiffuseAmbient, SpecularEmission, PolygonAttr, TextureParameters, TextureMask;
        public string PaletteName = "";
        public int PaletteBase;
    }

    sealed class TexEntry
    {
        public string Name, Sha256;
        public int Width, Height;
        public byte[] Rgba;
        public bool RepeatS, RepeatT, MirrorS, MirrorT;
        public int Format = -1, OriginalWidth, OriginalHeight, PaletteIndex = -1, PaletteCount;
        public uint Parameters;
        public string Bank = "", Provenance = "";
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
        public int[] SkinJoints;
        public float[] SkinWeights;
        public int NativeDrawOrdinal = -1, NativeShapeIndex = -1, NativeNodeIndex = -1, NativeMaterialIndex = -1;
        public int[] NativeDrawOrdinals = new int[0], NativeShapeIndices = new int[0], NativeNodeIndices = new int[0];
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
        Point3D center; double radius;
        DqixModelCameraBounds.Fit(mesh, out center, out radius);
        return ExportCore(new List<DqixModelPart>(mesh.Parts), mesh, (float)center.X, (float)center.Y, (float)center.Z, (float)radius,
            id, name, source, sourceSha, commit, resolve, path, stats);
    }

    // Map scenes: frame-0 evaluated part list (instances already placed), explicit bounds.
    public static DqixExportStats ExportMapScene(IList<DqixModelPart> parts, string id, string name, string source, string sourceSha, string commit,
        Func<DqixModelPart, DqixModelTexture> resolve, float centerX, float centerY, float centerZ, float radius, string path, DqixExportStats stats)
    {
        if (parts == null) throw new ArgumentNullException("parts");
        return ExportCore(parts, null, centerX, centerY, centerZ, radius, id, name, source, sourceSha, commit, resolve, path, stats);
    }

    // Per-frame skin matrices for GPU playback, same timing and smoothing as the software frame loop:
    // clip 0, seconds = (frame / 60) % max(0.02, duration), smooth = true. Matrices include
    // InstanceWorld, so raw bind positions map into the same world the software renderer draws.
    public static int ExportPoses(DqixModelMesh mesh, int frameCount, string path)
    {
        if (mesh == null) throw new ArgumentNullException("mesh");
        if (!DqixModelSkin.Supported(mesh)) throw new InvalidOperationException("Model has no usable skeleton for pose export.");
        int joints = mesh.JointParent.Length;
        if (joints <= 0) throw new InvalidOperationException("Model skeleton has no joints.");
        if (frameCount < 1) frameCount = 1;
        double duration = 0.02;
        if (mesh.Clips != null && mesh.Clips.Count > 0) duration = Math.Max(0.02, mesh.Clips[0].Duration);
        float[] floats = new float[joints * 16];
        using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var writer = new BinaryWriter(stream, new UTF8Encoding(false)))
        {
            writer.Write(Encoding.ASCII.GetBytes(PoseMagic));
            writer.Write(1); // version
            writer.Write(frameCount);
            writer.Write(joints);
            for (int f = 0; f < frameCount; f++)
            {
                double seconds = (f / 60.0) % duration;
                if (!DqixModelSkin.SkinMatricesToFloats(mesh, 0, seconds, true, floats))
                    throw new InvalidOperationException("SkinMatricesToFloats failed at frame " + f);
                for (int i = 0; i < floats.Length; i++) writer.Write(floats[i]);
            }
        }
        return joints;
    }

    static DqixExportStats ExportCore(IList<DqixModelPart> partList, DqixModelMesh skinSource,
        float centerX, float centerY, float centerZ, float radius,
        string id, string name, string source, string sourceSha, string commit,
        Func<DqixModelPart, DqixModelTexture> resolve, string path, DqixExportStats stats)
    {
        if (stats == null) stats = new DqixExportStats();
        var materials = new List<MatEntry>();
        var materialByKey = new Dictionary<string, int>(StringComparer.Ordinal);
        var textures = new List<TexEntry>();
        var textureByKey = new Dictionary<string, int>(StringComparer.Ordinal);
        var parts = new List<PartEntry>();

        // Pass 1: classify textures/alpha evidence and the all-hidden-at-rest fallback input.
        var infos = new List<PartInfo>();
        bool anyHiddenAtRest = false, anyVisibleAtRest = false;
        foreach (DqixModelPart part in partList)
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

        // Skeletal skin export only for animated models with a usable skeleton (maps and static
        // models draw their already positioned vertices).
        bool exportSkin = skinSource != null && skinSource.Clips != null && skinSource.Clips.Count > 0
            && skinSource.JointParent != null && skinSource.JointParent.Length > 0
            && skinSource.BindPositions != null && skinSource.InfluenceCount != null
            && skinSource.InfluenceJoint != null && skinSource.InfluenceWeight != null
            && DqixModelSkin.Supported(skinSource);
        if (exportSkin)
        {
            foreach (PartInfo info in infos)
            {
                DqixModelPart part = info.Part;
                if (part.Positions.Count != skinSource.BindPositions.Length
                    || (part.Normals != null && part.Normals.Count != 0 && part.Normals.Count != skinSource.BindPositions.Length))
                {
                    exportSkin = false;
                    break;
                }
            }
        }
        int jointCount = exportSkin ? skinSource.JointParent.Length : 0;

        // Pass 2: build materials, textures and parts with the shared alpha rule.
        foreach (PartInfo info in infos)
        {
            DqixModelPart part = info.Part;
            // Mirror DqixModelRasterizer.RenderCore exactly, because the GPU image is compared with
            // the preview software frame: drawable NativeAlpha 0 parts are skipped (the GPU blank
            // fallback then mirrors the ignore-alpha retry), native 1..30 with alpha evidence scales
            // alpha and makes the part blend, and any part.HasAlpha part blends. The export-only
            // DqixExportMaterialAlpha rules (MASK cutout, all-hidden-at-rest Opaque) are NOT the
            // preview rules and produced visible order/colour differences on complex-textured.
            int nativeAlpha = Math.Max(0, Math.Min(31, part.NativeAlpha));
            bool nativeOpacity = info.Drawable && nativeAlpha >= 1 && nativeAlpha <= 30 && info.Evidence;
            int alphaMode;
            double factor = 1.0;
            if (info.Missing) alphaMode = 0;
            else if (info.Drawable && nativeAlpha == 0) { alphaMode = 3; factor = 0.0; }
            else
            {
                bool alphaPart = part.HasAlpha || nativeOpacity;
                alphaMode = alphaPart ? 2 : 0;
                if (nativeOpacity) factor = nativeAlpha / 31.0;
            }
            // Intrinsic class without native polygon alpha scaling, used when the GPU blank
            // fallback disables native opacity: software alphaPart becomes part.HasAlpha.
            int intrinsicMode = (info.Missing ? false : part.HasAlpha) ? 2 : 0;
            bool applyNativeOpacity = nativeOpacity;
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
                    entry.Format = part.NativeTextureFormat;
                    entry.Parameters = part.NativeTextureRawParameters;
                    entry.OriginalWidth = part.NativeTextureOriginalWidth;
                    entry.OriginalHeight = part.NativeTextureOriginalHeight;
                    entry.PaletteIndex = part.NativeTexturePaletteIndex;
                    entry.PaletteCount = part.NativeTexturePaletteCount;
                    entry.Bank = part.NativeTextureBank ?? "";
                    entry.Provenance = part.NativeTextureProvenance ?? "";
                    textureId = textures.Count;
                    textures.Add(entry);
                    textureByKey[key] = textureId;
                }
            }

            string materialKey = (part.MaterialName ?? "") + "|" + textureId.ToString() + "|" + r.ToString("R") + "," + g.ToString("R") + "," +
                b.ToString("R") + "," + a.ToString("R") + "|" + alphaMode.ToString() + "|" + (part.DoubleSided ? "ds" : "ss") +
                "|" + (part.ApplyMaterial ? "am1" : "am0") + "," + part.MaterialR + "," + part.MaterialG + "," + part.MaterialB +
                "|" + (part.ApplyAmbient ? "aa1" : "aa0") + "," + part.AmbientR + "," + part.AmbientG + "," + part.AmbientB +
                "," + part.EmissionR + "," + part.EmissionG + "," + part.EmissionB +
                "," + part.SpecularR + "," + part.SpecularG + "," + part.SpecularB +
                "|" + nativeAlpha + "|" + (applyNativeOpacity ? "no1" : "no0") + "|" + intrinsicMode.ToString() +
                "|" + part.NativeDiffuseAmbient + "," + part.NativeSpecularEmission + "," + part.NativePolygonAttr +
                "," + part.NativeTextureParameters + "," + part.NativeTextureMask + "|" + (part.NativePaletteName ?? "") + "," + part.NativePaletteBase;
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
                material.ApplyMaterial = part.ApplyMaterial;
                material.MaterialR = part.MaterialR; material.MaterialG = part.MaterialG; material.MaterialB = part.MaterialB;
                material.ApplyAmbient = part.ApplyAmbient;
                material.AmbientR = part.AmbientR; material.AmbientG = part.AmbientG; material.AmbientB = part.AmbientB;
                material.EmissionR = part.EmissionR; material.EmissionG = part.EmissionG; material.EmissionB = part.EmissionB;
                material.SpecularR = part.SpecularR; material.SpecularG = part.SpecularG; material.SpecularB = part.SpecularB;
                material.NativeAlpha = nativeAlpha; material.ApplyNativeOpacity = applyNativeOpacity;
                material.IntrinsicAlphaMode = intrinsicMode;
                material.DiffuseAmbient = part.NativeDiffuseAmbient; material.SpecularEmission = part.NativeSpecularEmission;
                material.PolygonAttr = part.NativePolygonAttr; material.TextureParameters = part.NativeTextureParameters;
                material.TextureMask = part.NativeTextureMask;
                material.PaletteName = part.NativePaletteName ?? ""; material.PaletteBase = part.NativePaletteBase;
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
                Point3D position;
                if (exportSkin) position = skinSource.BindPositions[i];
                else position = part.Positions[i];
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
            p.VertexCount = vertexCount;
            p.PackedVertices = packed;
            p.Indices = indices;
            p.NativeDrawOrdinal = part.NativeDrawOrdinal;
            p.NativeShapeIndex = part.NativeShapeIndex;
            p.NativeNodeIndex = part.NativeNodeIndex;
            p.NativeMaterialIndex = part.NativeMaterialIndex;
            p.NativeDrawOrdinals = part.NativeDrawOrdinals ?? new int[0];
            p.NativeShapeIndices = part.NativeShapeIndices ?? new int[0];
            p.NativeNodeIndices = part.NativeNodeIndices ?? new int[0];
            if (exportSkin)
            {
                // Slice 3: carry all five loader influences (the loader already normalized them).
                // Slice 2 exported only the top four renormalized, which changed posed silhouettes
                // and texture positions compared with the software Pose() on five-influence models.
                int[] joints = new int[vertexCount * 5];
                float[] weights = new float[vertexCount * 5];
                for (int i = 0; i < vertexCount; i++)
                {
                    int influences = Math.Min(5, skinSource.InfluenceCount[i]);
                    int offset = i * 5;
                    for (int k = 0; k < 5; k++)
                    {
                        if (k < influences)
                        {
                            int joint = skinSource.InfluenceJoint[offset + k];
                            double w = skinSource.InfluenceWeight[offset + k];
                            joints[i * 5 + k] = (joint >= 0 && joint < jointCount && w > 0) ? joint : 0;
                            weights[i * 5 + k] = (joint >= 0 && joint < jointCount && w > 0) ? (float)w : 0f;
                        }
                        else { joints[i * 5 + k] = 0; weights[i * 5 + k] = 0f; }
                    }
                }
                p.SkinJoints = joints;
                p.SkinWeights = weights;
                stats.SkinnedParts++;
                stats.SkinnedVertices += vertexCount;
            }
            parts.Add(p);
            stats.ExportedParts++;
            stats.Vertices += vertexCount;
            stats.Triangles += indices.Length / 3;
        }

        var clips = new List<ClipEntry>();
        if (skinSource != null)
        {
            foreach (DqixModelClip clip in skinSource.Clips)
            {
                var c = new ClipEntry();
                c.Name = clip.Name ?? ""; c.DurationSeconds = clip.Duration;
                c.Frames = (int)Math.Max(1, Math.Ceiling(clip.Duration * 60.0)); c.Kind = "skeletal";
                clips.Add(c);
            }
            foreach (DqixModelMaterialTrack track in skinSource.MaterialTracks)
            {
                var c = new ClipEntry();
                c.Name = (track.Material ?? "") + (track.UV ? " (UV)" : " (colour)"); c.DurationSeconds = track.Frames / 60.0; c.Frames = track.Frames; c.Kind = "material";
                clips.Add(c);
            }
            foreach (DqixModelPatternClip clip in skinSource.PatternClips)
            {
                var c = new ClipEntry();
                c.Name = clip.Name ?? ""; c.DurationSeconds = clip.Frames / 60.0; c.Frames = clip.Frames; c.Kind = "pattern";
                clips.Add(c);
            }
        }

        stats.Skinned = exportSkin;
        stats.Joints = jointCount;

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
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
            writer.Write(centerX); writer.Write(centerY); writer.Write(centerZ);
            writer.Write(radius);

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
                int[] skinJoints = p.SkinJoints ?? new int[0];
                writer.Write(skinJoints.Length);
                for (int i = 0; i < skinJoints.Length; i++) writer.Write(skinJoints[i]);
                float[] skinWeights = p.SkinWeights ?? new float[0];
                writer.Write(skinWeights.Length);
                for (int i = 0; i < skinWeights.Length; i++) writer.Write(skinWeights[i]);
            }

            writer.Write(clips.Count);
            foreach (ClipEntry c in clips)
            {
                WriteString(writer, c.Name);
                writer.Write(c.DurationSeconds);
                writer.Write(c.Frames);
                WriteString(writer, c.Kind);
            }

            writer.Write(exportSkin);
            if (exportSkin)
            {
                int joints = jointCount;
                writer.Write(joints);
                for (int j = 0; j < joints; j++)
                    WriteString(writer, (skinSource.JointNames != null && j < skinSource.JointNames.Count) ? (skinSource.JointNames[j] ?? "") : "");
                writer.Write(joints);
                for (int j = 0; j < joints; j++) writer.Write(skinSource.JointParent[j]);
                writer.Write(joints);
                for (int j = 0; j < joints; j++) WriteMatrix3(writer, skinSource.JointInverseBind[j]);
                writer.Write(joints);
                for (int j = 0; j < joints; j++)
                {
                    Matrix3D local = skinSource.JointRestLocal[j];
                    // Root rest local carries the joint-static-above transform, same as the GPU backend
                    // expects for models without a pose.
                    if (skinSource.JointParent[j] < 0 && skinSource.JointStaticAbove != null && j < skinSource.JointStaticAbove.Length)
                        local.Append(skinSource.JointStaticAbove[j]);
                    WriteMatrix3(writer, local);
                }
            }

            // Slice 3 optional trailing extension block (matches RenderSceneBinary.WriteExtension).
            writer.Write((uint)0x32535844);
            writer.Write(1);
            float[] bounds = (skinSource != null && skinSource.NativeBounds != null) ? skinSource.NativeBounds : new float[0];
            writer.Write(bounds.Length);
            for (int i = 0; i < bounds.Length; i++) writer.Write(bounds[i]);
            writer.Write(skinSource != null ? skinSource.NativeUpScale : 1f);
            writer.Write(skinSource != null ? skinSource.NativeVersion : 0);
            writer.Write(skinSource != null ? skinSource.NativeVertexCount : 0);
            writer.Write(skinSource != null ? skinSource.NativePolygonCount : 0);
            writer.Write(skinSource != null ? skinSource.NativeQuadCount : 0);
            writer.Write(skinSource != null && skinSource.NativeHasEmbeddedTextures);
            WriteString(writer, skinSource != null ? skinSource.NativeSiblingTexture : "");
            string[] paletteNames = (skinSource != null && skinSource.NativePaletteNames != null) ? skinSource.NativePaletteNames : new string[0];
            writer.Write(paletteNames.Length);
            for (int i = 0; i < paletteNames.Length; i++) WriteString(writer, paletteNames[i]);
            int[][] palettes = (skinSource != null && skinSource.NativePalettes != null) ? skinSource.NativePalettes : new int[0][];
            writer.Write(palettes.Length);
            for (int i = 0; i < palettes.Length; i++)
            {
                int[] values = palettes[i] ?? new int[0];
                writer.Write(values.Length);
                for (int k = 0; k < values.Length; k++) writer.Write(values[k]);
            }
            writer.Write(skinSource != null ? skinSource.NativeTexelBlock : 0);
            writer.Write(skinSource != null ? skinSource.NativePaletteBound : 0);
            writer.Write(skinSource != null ? skinSource.NativePaletteConflict : 0);
            WriteString(writer, skinSource != null ? skinSource.NativeProvenance : "");

            writer.Write(materials.Count);
            for (int i = 0; i < materials.Count; i++)
            {
                MatEntry m = materials[i];
                writer.Write(m.ApplyMaterial);
                writer.Write(m.MaterialR); writer.Write(m.MaterialG); writer.Write(m.MaterialB);
                writer.Write(m.ApplyAmbient);
                writer.Write(m.AmbientR); writer.Write(m.AmbientG); writer.Write(m.AmbientB);
                writer.Write(m.EmissionR); writer.Write(m.EmissionG); writer.Write(m.EmissionB);
                writer.Write(m.SpecularR); writer.Write(m.SpecularG); writer.Write(m.SpecularB);
                writer.Write(m.NativeAlpha); writer.Write(m.ApplyNativeOpacity); writer.Write(m.IntrinsicAlphaMode);
                writer.Write(m.DiffuseAmbient); writer.Write(m.SpecularEmission); writer.Write(m.PolygonAttr);
                writer.Write(m.TextureParameters); writer.Write(m.TextureMask);
                WriteString(writer, m.PaletteName); writer.Write(m.PaletteBase);
            }

            writer.Write(textures.Count);
            for (int i = 0; i < textures.Count; i++)
            {
                TexEntry t = textures[i];
                writer.Write(t.Format); writer.Write(t.Parameters);
                writer.Write(t.OriginalWidth); writer.Write(t.OriginalHeight);
                writer.Write(t.PaletteIndex); writer.Write(t.PaletteCount);
                WriteString(writer, t.Bank); WriteString(writer, t.Provenance);
            }

            writer.Write(parts.Count);
            for (int i = 0; i < parts.Count; i++)
            {
                PartEntry p = parts[i];
                writer.Write(p.NativeDrawOrdinal); writer.Write(p.NativeShapeIndex);
                writer.Write(p.NativeNodeIndex); writer.Write(p.NativeMaterialIndex);
                WriteInts(writer, p.NativeDrawOrdinals);
                WriteInts(writer, p.NativeShapeIndices);
                WriteInts(writer, p.NativeNodeIndices);
            }
        }

        stats.Textures = textures.Count;
        stats.Materials = materials.Count;
        return stats;
    }

    static void WriteMatrix3(BinaryWriter writer, Matrix3D m)
    {
        writer.Write((float)m.M11); writer.Write((float)m.M12); writer.Write((float)m.M13); writer.Write(0f);
        writer.Write((float)m.M21); writer.Write((float)m.M22); writer.Write((float)m.M23); writer.Write(0f);
        writer.Write((float)m.M31); writer.Write((float)m.M32); writer.Write((float)m.M33); writer.Write(0f);
        writer.Write((float)m.OffsetX); writer.Write((float)m.OffsetY); writer.Write((float)m.OffsetZ); writer.Write(1f);
    }

    static void WriteInts(BinaryWriter writer, int[] values)
    {
        values = values ?? new int[0];
        writer.Write(values.Length);
        for (int i = 0; i < values.Length; i++) writer.Write(values[i]);
    }

    static void WriteString(BinaryWriter writer, string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value ?? "");
        writer.Write(bytes.Length);
        if (bytes.Length > 0) writer.Write(bytes);
    }
}
