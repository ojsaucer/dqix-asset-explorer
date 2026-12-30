// Neutral scene file (.dqixscene) for the platform-independent rendering contract.
// Used by the benchmark exporter (existing decoder -> contract) and the GPU probe so both sides
// share one representation. Little-endian, length-prefixed UTF-8 strings, raw RGBA8888 texels.
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;

namespace Dqix.Rendering
{
    public static class RenderSceneBinary
    {
        public const string Magic = "DQIXSCN1";
        public const int Version = 1;
        // Optional trailing extension block (slice 3 Agent 1 contract gaps). Version 1 readers
        // stop after the skeleton and ignore these bytes, so old and new files stay compatible.
        public const uint ExtensionMagic = 0x32535844;
        public const int ExtensionVersion = 1;

        public static void Write(string path, RenderScene scene)
        {
            if (scene == null) throw new ArgumentNullException("scene");
            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var writer = new BinaryWriter(stream, new UTF8Encoding(false)))
            {
                writer.Write(Encoding.ASCII.GetBytes(Magic));
                writer.Write(Version);
                WriteString(writer, scene.Id);
                WriteString(writer, scene.Name);
                WriteString(writer, scene.Source);
                WriteString(writer, scene.SourceSha256);
                WriteString(writer, scene.SourceCommit);
                WriteVector3(writer, scene.BoundsCenter);
                writer.Write(scene.BoundsRadius);

                writer.Write(scene.Materials.Count);
                foreach (RenderMaterial m in scene.Materials)
                {
                    WriteString(writer, m.Name);
                    WriteString(writer, m.SourceMaterialName);
                    writer.Write(m.Texture);
                    WriteVector4(writer, m.DiffuseColor);
                    WriteVector3(writer, m.Emissive);
                    writer.Write(m.DoubleSided);
                    writer.Write((int)m.AlphaMode);
                    writer.Write(m.AlphaCutoff);
                    writer.Write(m.UvScaleX); writer.Write(m.UvScaleY);
                    writer.Write(m.UvRotation);
                    writer.Write(m.UvTranslateX); writer.Write(m.UvTranslateY);
                    WriteString(writer, m.Disposition);
                }

                writer.Write(scene.Textures.Count);
                foreach (RenderTexture t in scene.Textures)
                {
                    WriteString(writer, t.Name);
                    writer.Write(t.Width); writer.Write(t.Height);
                    byte[] pixels = t.PixelsRgba ?? Array.Empty<byte>();
                    writer.Write(pixels.Length);
                    if (pixels.Length > 0) writer.Write(pixels);
                    writer.Write(t.RepeatS); writer.Write(t.RepeatT); writer.Write(t.MirrorS); writer.Write(t.MirrorT);
                    WriteString(writer, t.Sha256);
                }

                writer.Write(scene.Parts.Count);
                foreach (RenderPart p in scene.Parts)
                {
                    WriteString(writer, p.Name);
                    WriteString(writer, p.ModelName);
                    writer.Write(p.Material);
                    writer.Write(p.DoubleSided);
                    writer.Write(p.Visible);
                    writer.Write(p.NativeOpacity);
                    writer.Write(p.Vertices.Length);
                    foreach (RenderVertex v in p.Vertices)
                    {
                        WriteVector3(writer, v.Position);
                        WriteVector3(writer, v.Normal);
                        WriteVector2(writer, v.Uv);
                        WriteVector4(writer, v.Color);
                    }
                    writer.Write(p.Indices.Length);
                    foreach (int index in p.Indices) writer.Write(index);
                    writer.Write(p.SkinJointIndices.Length);
                    foreach (int joint in p.SkinJointIndices) writer.Write(joint);
                    writer.Write(p.SkinWeights.Length);
                    foreach (float weight in p.SkinWeights) writer.Write(weight);
                }

                writer.Write(scene.Animations.Count);
                foreach (RenderAnimationClip clip in scene.Animations)
                {
                    WriteString(writer, clip.Name);
                    writer.Write(clip.DurationSeconds);
                    writer.Write(clip.Frames);
                    WriteString(writer, clip.Kind);
                }

                writer.Write(scene.Skeleton != null);
                if (scene.Skeleton != null)
                {
                    RenderSkeleton s = scene.Skeleton;
                    writer.Write(s.JointNames.Length);
                    foreach (string name in s.JointNames) WriteString(writer, name);
                    writer.Write(s.Parent.Length);
                    foreach (int parent in s.Parent) writer.Write(parent);
                    WriteMatrices(writer, s.InverseBind);
                    WriteMatrices(writer, s.RestLocal);
                }
                WriteExtension(writer, scene);
            }
        }

        public static RenderScene Read(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var reader = new BinaryReader(stream, new UTF8Encoding(false)))
            {
                string magic = Encoding.ASCII.GetString(reader.ReadBytes(Magic.Length));
                if (magic != Magic) throw new InvalidDataException("Not a .dqixscene file.");
                int version = reader.ReadInt32();
                if (version != Version) throw new InvalidDataException("Unsupported .dqixscene version " + version + ".");
                var scene = new RenderScene();
                scene.Id = ReadString(reader);
                scene.Name = ReadString(reader);
                scene.Source = ReadString(reader);
                scene.SourceSha256 = ReadString(reader);
                scene.SourceCommit = ReadString(reader);
                scene.BoundsCenter = ReadVector3(reader);
                scene.BoundsRadius = reader.ReadSingle();

                int materials = ReadCount(reader);
                for (int i = 0; i < materials; i++)
                {
                    var m = new RenderMaterial();
                    m.Name = ReadString(reader);
                    m.SourceMaterialName = ReadString(reader);
                    m.Texture = reader.ReadInt32();
                    m.DiffuseColor = ReadVector4(reader);
                    m.Emissive = ReadVector3(reader);
                    m.DoubleSided = reader.ReadBoolean();
                    m.AlphaMode = (RenderAlphaMode)reader.ReadInt32();
                    m.AlphaCutoff = reader.ReadSingle();
                    m.UvScaleX = reader.ReadSingle(); m.UvScaleY = reader.ReadSingle();
                    m.UvRotation = reader.ReadSingle();
                    m.UvTranslateX = reader.ReadSingle(); m.UvTranslateY = reader.ReadSingle();
                    m.Disposition = ReadString(reader);
                    scene.Materials.Add(m);
                }

                int textures = ReadCount(reader);
                for (int i = 0; i < textures; i++)
                {
                    var t = new RenderTexture();
                    t.Name = ReadString(reader);
                    t.Width = reader.ReadInt32(); t.Height = reader.ReadInt32();
                    int length = reader.ReadInt32();
                    if (length < 0 || length > 512 * 1024 * 1024) throw new InvalidDataException("Texture size out of bounds.");
                    t.PixelsRgba = length == 0 ? Array.Empty<byte>() : ReadExactly(reader, length);
                    t.RepeatS = reader.ReadBoolean(); t.RepeatT = reader.ReadBoolean(); t.MirrorS = reader.ReadBoolean(); t.MirrorT = reader.ReadBoolean();
                    t.Sha256 = ReadString(reader);
                    scene.Textures.Add(t);
                }

                int parts = ReadCount(reader);
                for (int i = 0; i < parts; i++)
                {
                    var p = new RenderPart();
                    p.Name = ReadString(reader);
                    p.ModelName = ReadString(reader);
                    p.Material = reader.ReadInt32();
                    p.DoubleSided = reader.ReadBoolean();
                    p.Visible = reader.ReadBoolean();
                    p.NativeOpacity = reader.ReadSingle();
                    int vertices = ReadCount(reader);
                    p.Vertices = new RenderVertex[vertices];
                    for (int v = 0; v < vertices; v++)
                    {
                        RenderVertex vertex = new RenderVertex();
                        vertex.Position = ReadVector3(reader);
                        vertex.Normal = ReadVector3(reader);
                        vertex.Uv = ReadVector2(reader);
                        vertex.Color = ReadVector4(reader);
                        p.Vertices[v] = vertex;
                    }
                    int indices = ReadCount(reader);
                    p.Indices = new int[indices];
                    for (int k = 0; k < indices; k++) p.Indices[k] = reader.ReadInt32();
                    int joints = ReadCount(reader);
                    p.SkinJointIndices = new int[joints];
                    for (int k = 0; k < joints; k++) p.SkinJointIndices[k] = reader.ReadInt32();
                    int weights = ReadCount(reader);
                    p.SkinWeights = new float[weights];
                    for (int k = 0; k < weights; k++) p.SkinWeights[k] = reader.ReadSingle();
                    scene.Parts.Add(p);
                }

                int clips = ReadCount(reader);
                for (int i = 0; i < clips; i++)
                {
                    var clip = new RenderAnimationClip();
                    clip.Name = ReadString(reader);
                    clip.DurationSeconds = reader.ReadDouble();
                    clip.Frames = reader.ReadInt32();
                    clip.Kind = ReadString(reader);
                    scene.Animations.Add(clip);
                }

                bool hasSkeleton = reader.ReadBoolean();
                if (hasSkeleton)
                {
                    var s = new RenderSkeleton();
                    int names = ReadCount(reader);
                    s.JointNames = new string[names];
                    for (int i = 0; i < names; i++) s.JointNames[i] = ReadString(reader);
                    int parents = ReadCount(reader);
                    s.Parent = new int[parents];
                    for (int i = 0; i < parents; i++) s.Parent[i] = reader.ReadInt32();
                    s.InverseBind = ReadMatrices(reader);
                    s.RestLocal = ReadMatrices(reader);
                    scene.Skeleton = s;
                }
                if (stream.Position < stream.Length) ReadExtension(reader, scene);
                return scene;
            }
        }

        static void WriteExtension(BinaryWriter writer, RenderScene scene)
        {
            writer.Write(ExtensionMagic);
            writer.Write(ExtensionVersion);
            float[] bounds = scene.DeclaredBounds ?? Array.Empty<float>();
            writer.Write(bounds.Length);
            foreach (float value in bounds) writer.Write(value);
            writer.Write(scene.UpScale);
            writer.Write(scene.NativeVersion); writer.Write(scene.NativeVertexCount);
            writer.Write(scene.NativePolygonCount); writer.Write(scene.NativeQuadCount);
            writer.Write(scene.HasEmbeddedTextures);
            WriteString(writer, scene.SiblingTexture);
            string[] paletteNames = scene.PaletteNames ?? Array.Empty<string>();
            writer.Write(paletteNames.Length);
            foreach (string value in paletteNames) WriteString(writer, value);
            int[][] palettes = scene.Palettes ?? Array.Empty<int[]>();
            writer.Write(palettes.Length);
            foreach (int[] palette in palettes)
            {
                int[] values = palette ?? Array.Empty<int>();
                writer.Write(values.Length);
                foreach (int value in values) writer.Write(value);
            }
            writer.Write(scene.TexelBlock); writer.Write(scene.PaletteBound); writer.Write(scene.PaletteConflict);
            WriteString(writer, scene.Provenance);

            writer.Write(scene.Materials.Count);
            foreach (RenderMaterial m in scene.Materials)
            {
                writer.Write(m.ApplyMaterial);
                writer.Write(m.MaterialR); writer.Write(m.MaterialG); writer.Write(m.MaterialB);
                writer.Write(m.ApplyAmbient);
                writer.Write(m.AmbientR); writer.Write(m.AmbientG); writer.Write(m.AmbientB);
                writer.Write(m.EmissionR); writer.Write(m.EmissionG); writer.Write(m.EmissionB);
                writer.Write(m.SpecularR); writer.Write(m.SpecularG); writer.Write(m.SpecularB);
                writer.Write(m.NativeAlpha); writer.Write(m.ApplyNativeOpacity); writer.Write((int)m.IntrinsicAlphaMode);
                writer.Write(m.DiffuseAmbient); writer.Write(m.SpecularEmission); writer.Write(m.PolygonAttr);
                writer.Write(m.TextureParameters); writer.Write(m.TextureMask);
                WriteString(writer, m.PaletteName); writer.Write(m.PaletteBase);
            }

            writer.Write(scene.Textures.Count);
            foreach (RenderTexture t in scene.Textures)
            {
                writer.Write(t.Format); writer.Write(t.Parameters);
                writer.Write(t.OriginalWidth); writer.Write(t.OriginalHeight);
                writer.Write(t.PaletteIndex); writer.Write(t.PaletteCount);
                WriteString(writer, t.Bank); WriteString(writer, t.Provenance);
            }

            writer.Write(scene.Parts.Count);
            foreach (RenderPart p in scene.Parts)
            {
                writer.Write(p.NativeDrawOrdinal); writer.Write(p.NativeShapeIndex);
                writer.Write(p.NativeNodeIndex); writer.Write(p.NativeMaterialIndex);
                WriteInts(writer, p.NativeDrawOrdinals);
                WriteInts(writer, p.NativeShapeIndices);
                WriteInts(writer, p.NativeNodeIndices);
            }
        }

        static void ReadExtension(BinaryReader reader, RenderScene scene)
        {
            uint magic = reader.ReadUInt32();
            if (magic != ExtensionMagic) return;
            int version = reader.ReadInt32();
            if (version != ExtensionVersion) throw new InvalidDataException("Unsupported .dqixscene extension version " + version + ".");
            int boundsCount = ReadCount(reader);
            scene.DeclaredBounds = new float[boundsCount];
            for (int i = 0; i < boundsCount; i++) scene.DeclaredBounds[i] = reader.ReadSingle();
            scene.UpScale = reader.ReadSingle();
            scene.NativeVersion = reader.ReadInt32(); scene.NativeVertexCount = reader.ReadInt32();
            scene.NativePolygonCount = reader.ReadInt32(); scene.NativeQuadCount = reader.ReadInt32();
            scene.HasEmbeddedTextures = reader.ReadBoolean();
            scene.SiblingTexture = ReadString(reader);
            int paletteNames = ReadCount(reader);
            scene.PaletteNames = new string[paletteNames];
            for (int i = 0; i < paletteNames; i++) scene.PaletteNames[i] = ReadString(reader);
            int palettes = ReadCount(reader);
            scene.Palettes = new int[palettes][];
            for (int i = 0; i < palettes; i++)
            {
                int length = ReadCount(reader);
                int[] values = new int[length];
                for (int k = 0; k < length; k++) values[k] = reader.ReadInt32();
                scene.Palettes[i] = values;
            }
            scene.TexelBlock = reader.ReadInt32(); scene.PaletteBound = reader.ReadInt32(); scene.PaletteConflict = reader.ReadInt32();
            scene.Provenance = ReadString(reader);

            int materials = ReadCount(reader);
            if (materials != scene.Materials.Count) throw new InvalidDataException("Extension material count mismatch.");
            for (int i = 0; i < materials; i++)
            {
                RenderMaterial m = scene.Materials[i];
                m.ApplyMaterial = reader.ReadBoolean();
                m.MaterialR = reader.ReadInt32(); m.MaterialG = reader.ReadInt32(); m.MaterialB = reader.ReadInt32();
                m.ApplyAmbient = reader.ReadBoolean();
                m.AmbientR = reader.ReadInt32(); m.AmbientG = reader.ReadInt32(); m.AmbientB = reader.ReadInt32();
                m.EmissionR = reader.ReadInt32(); m.EmissionG = reader.ReadInt32(); m.EmissionB = reader.ReadInt32();
                m.SpecularR = reader.ReadInt32(); m.SpecularG = reader.ReadInt32(); m.SpecularB = reader.ReadInt32();
                m.NativeAlpha = reader.ReadInt32(); m.ApplyNativeOpacity = reader.ReadBoolean(); m.IntrinsicAlphaMode = (RenderAlphaMode)reader.ReadInt32();
                m.DiffuseAmbient = reader.ReadUInt32(); m.SpecularEmission = reader.ReadUInt32(); m.PolygonAttr = reader.ReadUInt32();
                m.TextureParameters = reader.ReadUInt32(); m.TextureMask = reader.ReadUInt32();
                m.PaletteName = ReadString(reader); m.PaletteBase = reader.ReadInt32();
            }

            int textures = ReadCount(reader);
            if (textures != scene.Textures.Count) throw new InvalidDataException("Extension texture count mismatch.");
            for (int i = 0; i < textures; i++)
            {
                RenderTexture t = scene.Textures[i];
                t.Format = reader.ReadInt32(); t.Parameters = reader.ReadUInt32();
                t.OriginalWidth = reader.ReadInt32(); t.OriginalHeight = reader.ReadInt32();
                t.PaletteIndex = reader.ReadInt32(); t.PaletteCount = reader.ReadInt32();
                t.Bank = ReadString(reader); t.Provenance = ReadString(reader);
            }

            int parts = ReadCount(reader);
            if (parts != scene.Parts.Count) throw new InvalidDataException("Extension part count mismatch.");
            for (int i = 0; i < parts; i++)
            {
                RenderPart p = scene.Parts[i];
                p.NativeDrawOrdinal = reader.ReadInt32(); p.NativeShapeIndex = reader.ReadInt32();
                p.NativeNodeIndex = reader.ReadInt32(); p.NativeMaterialIndex = reader.ReadInt32();
                p.NativeDrawOrdinals = ReadInts(reader);
                p.NativeShapeIndices = ReadInts(reader);
                p.NativeNodeIndices = ReadInts(reader);
            }
        }

        static void WriteInts(BinaryWriter writer, int[] values)
        {
            values = values ?? Array.Empty<int>();
            writer.Write(values.Length);
            foreach (int value in values) writer.Write(value);
        }

        static int[] ReadInts(BinaryReader reader)
        {
            int count = ReadCount(reader);
            int[] values = new int[count];
            for (int i = 0; i < count; i++) values[i] = reader.ReadInt32();
            return values;
        }

        static int ReadCount(BinaryReader reader)
        {
            int count = reader.ReadInt32();
            if (count < 0 || count > 16 * 1024 * 1024) throw new InvalidDataException("Scene count out of bounds: " + count);
            return count;
        }

        static byte[] ReadExactly(BinaryReader reader, int length)
        {
            byte[] data = reader.ReadBytes(length);
            if (data.Length != length) throw new EndOfStreamException("Scene file ended early.");
            return data;
        }

        static void WriteString(BinaryWriter writer, string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value ?? "");
            writer.Write(bytes.Length);
            if (bytes.Length > 0) writer.Write(bytes);
        }

        static string ReadString(BinaryReader reader)
        {
            int length = ReadCount(reader);
            return length == 0 ? "" : Encoding.UTF8.GetString(ReadExactly(reader, length));
        }

        static void WriteVector2(BinaryWriter w, Vector2 v) { w.Write(v.X); w.Write(v.Y); }
        static Vector2 ReadVector2(BinaryReader r) { return new Vector2(r.ReadSingle(), r.ReadSingle()); }
        static void WriteVector3(BinaryWriter w, Vector3 v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
        static Vector3 ReadVector3(BinaryReader r) { return new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); }
        static void WriteVector4(BinaryWriter w, Vector4 v) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); w.Write(v.W); }
        static Vector4 ReadVector4(BinaryReader r) { return new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); }

        static void WriteMatrices(BinaryWriter w, Matrix4x4[] matrices)
        {
            matrices = matrices ?? Array.Empty<Matrix4x4>();
            w.Write(matrices.Length);
            foreach (Matrix4x4 m in matrices)
            {
                w.Write(m.M11); w.Write(m.M12); w.Write(m.M13); w.Write(m.M14);
                w.Write(m.M21); w.Write(m.M22); w.Write(m.M23); w.Write(m.M24);
                w.Write(m.M31); w.Write(m.M32); w.Write(m.M33); w.Write(m.M34);
                w.Write(m.M41); w.Write(m.M42); w.Write(m.M43); w.Write(m.M44);
            }
        }

        static Matrix4x4[] ReadMatrices(BinaryReader r)
        {
            int count = ReadCount(r);
            Matrix4x4[] matrices = new Matrix4x4[count];
            for (int i = 0; i < count; i++)
            {
                Matrix4x4 m = new Matrix4x4();
                m.M11 = r.ReadSingle(); m.M12 = r.ReadSingle(); m.M13 = r.ReadSingle(); m.M14 = r.ReadSingle();
                m.M21 = r.ReadSingle(); m.M22 = r.ReadSingle(); m.M23 = r.ReadSingle(); m.M24 = r.ReadSingle();
                m.M31 = r.ReadSingle(); m.M32 = r.ReadSingle(); m.M33 = r.ReadSingle(); m.M34 = r.ReadSingle();
                m.M41 = r.ReadSingle(); m.M42 = r.ReadSingle(); m.M43 = r.ReadSingle(); m.M44 = r.ReadSingle();
                matrices[i] = m;
            }
            return matrices;
        }
    }
}
