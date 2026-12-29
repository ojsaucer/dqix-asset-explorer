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
                return scene;
            }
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
