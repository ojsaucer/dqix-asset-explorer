using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Threading;
using Dqix.Rendering;

/// <summary>Builds a renderer scene from the native decoded model records without UI toolkit types.</summary>
public static class DqixNsbmdSceneBuilder
{
    private sealed class BankCandidate
    {
        public string Identity = "";
        public string MemberName = "";
        public byte[] Bytes = Array.Empty<byte>();
    }
    private static readonly object BankCacheGate = new object();
    private static readonly Dictionary<string, Tuple<long, long, List<BankCandidate>>> BankCache = new Dictionary<string, Tuple<long, long, List<BankCandidate>>>(StringComparer.OrdinalIgnoreCase);

    public static RenderScene Load(string path)
    {
        if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("A model path is required.", nameof(path));
        byte[] bytes = File.ReadAllBytes(path);
        return Build(DqixNsbmdReader.Read(bytes, path));
    }

    public static RenderScene LoadWorkspaceResource(string workspace, string semanticRelativePath)
    {
        byte[] bytes = ReadWorkspaceResourceBytes(workspace, semanticRelativePath);
        DqixNsbmdModel model = DqixNsbmdReader.Read(bytes, semanticRelativePath);
        AttachSameGp2Banks(workspace, semanticRelativePath, model);
        return Build(model);
    }

    private static void AttachSameGp2Banks(string workspace, string semanticRelativePath, DqixNsbmdModel model)
    {
        bool needsTextureBank = false;
        foreach (DqixNsbmdMaterial material in model.Materials)
            if (!String.IsNullOrEmpty(material.TextureName) && model.FindTexture(material.TextureName) == null) { needsTextureBank = true; break; }
        if (!needsTextureBank) return;
        string[] chain = semanticRelativePath.Replace('\\', '/').Split('!');
        if (chain.Length < 2 || !Path.GetExtension(chain[0]).Equals(".gp2", StringComparison.OrdinalIgnoreCase)) return;
        string outerPath = Path.IsPathRooted(chain[0]) ? chain[0] : Path.Combine(workspace, chain[0]);
        List<BankCandidate> banks = SameGp2Banks(outerPath);
        if (banks.Count == 0) return;

        foreach (DqixNsbmdMaterial material in model.Materials)
        {
            string textureName = material.TextureName ?? "";
            string paletteName = material.PaletteName ?? "";
            if (textureName.Length == 0 || paletteName.Length == 0 || model.FindTexture(textureName) != null) continue;
            string textureStem = Path.GetFileNameWithoutExtension(textureName);
            var candidates = new List<BankCandidate>();
            foreach (BankCandidate bank in banks)
            {
                if (!String.Equals(Path.GetFileNameWithoutExtension(bank.MemberName), textureStem, StringComparison.OrdinalIgnoreCase)) continue;
                if (!BankHasExactBinding(bank, textureName, paletteName)) continue;
                candidates.Add(bank);
            }
            if (candidates.Count != 1) continue;
            BankCandidate chosen = candidates[0];
            int before = model.Textures.Count;
            int attached = DqixNsbtx.AttachNames(chosen.Bytes, model, chosen.Identity, new List<string> { textureName },
                "rule-chosen same-GP2 bank; exact texture and palette names; unique member stem", 0);
            if (attached <= 0) continue;
            for (int i = before; i < model.Textures.Count; i++)
            {
                DqixNsbmdTexture texture = model.Textures[i];
                if (!String.Equals(texture.Name, textureName, StringComparison.OrdinalIgnoreCase)) continue;
                texture.BindingCandidateCount = candidates.Count;
                texture.ChosenBankIdentity = chosen.Identity;
                texture.Bank = chosen.Identity;
                texture.Provenance = "rule-chosen same-GP2 bank";
            }
        }
    }

    private static bool BankHasExactBinding(BankCandidate bank, string textureName, string paletteName)
    {
        try
        {
            DqixNsbtx header = DqixNsbtx.Read(bank.Bytes, bank.Identity);
            byte[] bytes = bank.Bytes;
            if (bytes.Length > 0 && (bytes[0] == 0x10 || bytes[0] == 0x11)) bytes = DqixLzDecompressor.Decompress(bytes);
            DqixNsbmdModel carrier = new DqixNsbmdModel();
            DqixNsbmdReader.ReadTex0(bytes, header.TexOffset, carrier, bank.Identity, false);
            return carrier.FindTexture(textureName) != null && DqixNsbmdReader.PaletteIndexOf(carrier, paletteName) >= 0;
        }
        catch (InvalidDataException) { return false; }
    }

    private static List<BankCandidate> SameGp2Banks(string path)
    {
        FileInfo info = new FileInfo(path);
        lock (BankCacheGate)
        {
            if (BankCache.TryGetValue(path, out Tuple<long, long, List<BankCandidate>> cached) && cached.Item1 == info.Length && cached.Item2 == info.LastWriteTimeUtc.Ticks)
                return cached.Item3;
        }
        var found = new List<BankCandidate>();
        byte[] bytes = File.ReadAllBytes(path);
        CollectBanks(bytes, Path.GetFileName(path), found, 0, new HashSet<string>(StringComparer.Ordinal));
        lock (BankCacheGate) BankCache[path] = Tuple.Create(info.Length, info.LastWriteTimeUtc.Ticks, found);
        return found;
    }

    private static void CollectBanks(byte[] bytes, string identity, List<BankCandidate> into, int depth, HashSet<string> ancestry)
    {
        if (bytes == null || bytes.Length < 4 || depth > 12 || !ancestry.Add(identity)) return;
        try
        {
            string signature = DqixAssetContainers.Signature(bytes);
            if (signature == "BTX0") { into.Add(new BankCandidate { Identity = identity, MemberName = Path.GetFileName(identity), Bytes = bytes }); return; }
            if (signature == "GPC1" || signature == "GPC2")
            {
                foreach (DqixGpcVerifier.Member member in DqixGpcVerifier.Read(bytes).Members)
                {
                    string child = identity + "!" + member.Name;
                    if (Path.GetExtension(member.Name).Equals(".nsbtx", StringComparison.OrdinalIgnoreCase) || DqixAssetContainers.Signature(member.Data) == "BTX0")
                        into.Add(new BankCandidate { Identity = child, MemberName = member.Name, Bytes = member.Data });
                    else CollectBanks(DecodeIfCompressed(member.Data), child, into, depth + 1, ancestry);
                }
                return;
            }
            if (signature == "NARC")
            {
                foreach (DqixNarcNamedMember member in DqixNarcNamedMemberReader.Read(bytes))
                {
                    string child = identity + "!" + (member.Name ?? ("member-" + member.Index.ToString(CultureInfo.InvariantCulture)));
                    if (!String.IsNullOrEmpty(member.Name) && Path.GetExtension(member.Name).Equals(".nsbtx", StringComparison.OrdinalIgnoreCase))
                        into.Add(new BankCandidate { Identity = child, MemberName = member.Name, Bytes = member.Bytes });
                    else CollectBanks(DecodeIfCompressed(member.Bytes), child, into, depth + 1, ancestry);
                }
                return;
            }
            if (bytes[0] == 0x10 || bytes[0] == 0x11) CollectBanks(DqixLzDecompressor.Decompress(bytes), identity + "[decoded]", into, depth + 1, ancestry);
        }
        catch (InvalidDataException) { }
        finally { ancestry.Remove(identity); }
    }

    private static byte[] DecodeIfCompressed(byte[] bytes)
    {
        return bytes != null && bytes.Length > 0 && (bytes[0] == 0x10 || bytes[0] == 0x11)
            ? DqixLzDecompressor.Decompress(bytes)
            : bytes;
    }

    public static byte[] ReadWorkspaceResourceBytes(string workspace, string semanticRelativePath)
    {
        if (String.IsNullOrWhiteSpace(workspace)) throw new ArgumentException("A prepared workspace is required.", nameof(workspace));
        if (String.IsNullOrWhiteSpace(semanticRelativePath)) throw new ArgumentException("A verified model resource path is required.", nameof(semanticRelativePath));
        string[] chain = semanticRelativePath.Replace('\\', '/').Split('!');
        if (chain.Length < 2) return File.ReadAllBytes(Path.IsPathRooted(chain[0]) ? chain[0] : Path.Combine(workspace, chain[0]));
        for (int i = 0; i < chain.Length; i++)
            if (String.IsNullOrWhiteSpace(chain[i]) || chain[i] == "." || chain[i] == "..") throw new InvalidDataException("The verified nested model path has an unsafe segment.");

        string outerPath = Path.IsPathRooted(chain[0]) ? chain[0] : Path.Combine(workspace, chain[0]);
        byte[] current = File.ReadAllBytes(outerPath);
        for (int i = 1; i < chain.Length; i++)
        {
            if (i == 1 && Path.GetExtension(chain[0]).Equals(".gp2", StringComparison.OrdinalIgnoreCase))
            {
                current = DqixGp2Extractor.ExtractFileFromGp2(current, chain[i], null, out _);
            }
            else
            {
                current = ExtractNamedMember(current, chain[i]);
            }
        }
        if (current == null || current.Length < 4 || !String.Equals(DqixAssetContainers.Signature(current), "BMD0", StringComparison.Ordinal))
            throw new InvalidDataException("The verified model relation did not resolve to a BMD0 NSBMD member.");
        return current;
    }

    private static byte[] ExtractNamedMember(byte[] bytes, string memberName)
    {
        if (bytes == null || bytes.Length < 4) throw new InvalidDataException("A nested model container has no readable signature.");
        string signature = DqixAssetContainers.Signature(bytes);
        if (signature == "NARC")
        {
            foreach (DqixNarcNamedMember member in DqixNarcNamedMemberReader.Read(bytes))
                if (String.Equals(member.Name, memberName, StringComparison.Ordinal)) return DecodeIfCompressed(member.Bytes);
            throw new InvalidDataException("The exact named member " + memberName + " is absent from NARC.");
        }
        if (signature == "GPC1" || signature == "GPC2")
        {
            DqixGpcVerifier.Archive archive = DqixGpcVerifier.Read(bytes);
            DqixGpcVerifier.Member[] matches = archive.Members.Where(item => String.Equals(item.Name, memberName, StringComparison.Ordinal)).ToArray();
            if (matches.Length != 1) throw new InvalidDataException("The exact member " + memberName + " occurs " + matches.Length + " times in " + signature + ".");
            return DecodeIfCompressed(matches[0].Data);
        }
        if (bytes[0] == 0x10 || bytes[0] == 0x11) return ExtractNamedMember(DqixLzDecompressor.Decompress(bytes), memberName);
        throw new InvalidDataException("Nested model member " + memberName + " is inside unsupported container " + signature + ".");
    }

    public static RenderScene Build(DqixNsbmdModel model)
    {
        if (model == null) throw new ArgumentNullException(nameof(model));
        if (model.RenderDraws.Count == 0) throw new InvalidDataException("The NSBMD has no verified render-script draws.");

        var scene = new RenderScene { Id = model.ModelName ?? "native-model", Name = model.ModelName ?? "Native model", Source = model.Source ?? "" };
        var textureIndices = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (DqixNsbmdTexture source in model.Textures)
        {
            if (source.Rgba == null || source.Width <= 0 || source.Height <= 0 || source.Rgba.Length != checked(source.Width * source.Height * 4)) continue;
            int index = scene.Textures.Count;
            textureIndices[source.Name ?? ""] = index;
            scene.Textures.Add(new RenderTexture
            {
                Name = source.Name ?? "texture" + source.Index,
                Width = source.Width,
                Height = source.Height,
                PixelsRgba = (byte[])source.Rgba.Clone(),
                Format = source.Format,
                Parameters = source.Parameters,
                OriginalWidth = source.OriginalWidth,
                OriginalHeight = source.OriginalHeight,
                PaletteIndex = source.PaletteIndex,
                PaletteCount = source.PaletteCount,
                Bank = source.Bank ?? "",
                Provenance = source.Provenance ?? ""
            });
        }

        var materialIndices = new Dictionary<int, int>();
        foreach (DqixNsbmdMaterial source in model.Materials.OrderBy(item => item.Index))
        {
            int texture = -1;
            if (!String.IsNullOrEmpty(source.TextureName) && textureIndices.TryGetValue(source.TextureName, out int found)) texture = found;
            materialIndices[source.Index] = scene.Materials.Count;
            scene.Materials.Add(new RenderMaterial
            {
                Name = source.Name ?? "material" + source.Index,
                SourceMaterialName = source.Name ?? "",
                Texture = texture,
                DiffuseColor = Vector4.One,
                DiffuseAmbient = source.DiffuseAmbient,
                SpecularEmission = source.SpecularEmission,
                PolygonAttr = source.PolygonAttr,
                TextureParameters = source.TextureParameters,
                TextureMask = source.TextureMask,
                PaletteName = source.PaletteName ?? "",
                PaletteBase = source.PaletteBase,
                DoubleSided = (source.PolygonAttr & (1u << 6)) != 0
            });
        }

        Dictionary<int, DqixNsbmdShape> shapes = model.Shapes.ToDictionary(shape => shape.Index);
        Dictionary<int, DqixNsbmdMaterial> materials = model.Materials.ToDictionary(material => material.Index);
        double[][] world = BuildRestWorld(model);
        var positionsForBounds = new List<Vector3>();
        foreach (DqixNsbmdDraw draw in model.RenderDraws)
        {
            if (!draw.Visible) continue;
            if (!shapes.TryGetValue(draw.ShapeIndex, out DqixNsbmdShape shape))
                throw new InvalidDataException("The render script references unknown shape " + draw.ShapeIndex + ".");
            if (!materials.TryGetValue(draw.MaterialIndex, out DqixNsbmdMaterial sourceMaterial) || !materialIndices.TryGetValue(draw.MaterialIndex, out int materialIndex))
                throw new InvalidDataException("The render script references unknown material " + draw.MaterialIndex + ".");
            if (shape.Triangles.Count == 0 || shape.Triangles.Count % 3 != 0)
                throw new InvalidDataException("Shape " + shape.Index + " has no complete triangle list.");

            int textureIndex = scene.Materials[materialIndex].Texture;
            RenderTexture texture = textureIndex >= 0 ? scene.Textures[textureIndex] : null;
            double[] transform = ShapeTransform(model, shape, world);
            var part = new RenderPart
            {
                Name = shape.Name ?? "shape" + shape.Index,
                ModelName = model.ModelName ?? "",
                Material = materialIndex,
                NativeDrawOrdinal = draw.Ordinal,
                NativeShapeIndex = draw.ShapeIndex,
                NativeNodeIndex = draw.NodeIndex,
                NativeMaterialIndex = draw.MaterialIndex,
                NativeDrawOrdinals = new[] { draw.Ordinal },
                NativeShapeIndices = new[] { draw.ShapeIndex },
                NativeNodeIndices = new[] { draw.NodeIndex },
                Indices = shape.Triangles.ToArray(),
                Vertices = new RenderVertex[shape.Positions.Count]
            };
            for (int vertex = 0; vertex < shape.Positions.Count; vertex++)
            {
                float[] p = shape.Positions[vertex];
                Vector3 position = Apply(transform, p);
                positionsForBounds.Add(position);
                float[] normal = vertex < shape.Normals.Count ? shape.Normals[vertex] : null;
                float[] uv = vertex < shape.Texcoords.Count ? shape.Texcoords[vertex] : null;
                float[] color = vertex < shape.Colors.Count ? shape.Colors[vertex] : null;
                part.Vertices[vertex] = new RenderVertex
                {
                    Position = position,
                    Normal = normal != null && normal.Length >= 3 ? new Vector3(normal[0], normal[1], normal[2]) : Vector3.UnitY,
                    Uv = uv != null && uv.Length >= 2 && texture != null ? new Vector2(uv[0] / texture.Width, uv[1] / texture.Height) : Vector2.Zero,
                    Color = color != null && color.Length >= 3 ? new Vector4(color[0], color[1], color[2], color.Length > 3 ? color[3] : 1f) : Vector4.One
                };
            }
            scene.Parts.Add(part);
        }
        if (scene.Parts.Count == 0 || positionsForBounds.Count == 0)
            throw new InvalidDataException("The NSBMD has no visible drawable geometry.");

        Vector3 minimum = positionsForBounds[0], maximum = positionsForBounds[0];
        foreach (Vector3 position in positionsForBounds)
        {
            minimum = Vector3.Min(minimum, position);
            maximum = Vector3.Max(maximum, position);
        }
        scene.BoundsCenter = (minimum + maximum) * 0.5f;
        scene.BoundsRadius = Math.Max(0.001f, (maximum - minimum).Length() * 0.5f);
        scene.DeclaredBounds = (float[])model.Bounds.Clone();
        scene.UpScale = model.UpScale;
        scene.NativeVersion = model.Version;
        scene.NativeVertexCount = model.VertexCount;
        scene.NativePolygonCount = model.PolygonCount;
        scene.NativeQuadCount = model.QuadCount;
        scene.HasEmbeddedTextures = model.HasEmbeddedTextures;
        scene.SiblingTexture = model.SiblingTexture ?? "";
        scene.PaletteNames = model.PaletteNames.ToArray();
        scene.Palettes = model.Palettes.Select(palette => (int[])palette.Clone()).ToArray();
        scene.TexelBlock = model.TexelBlock;
        scene.PaletteBound = model.PaletteBound;
        scene.PaletteConflict = model.PaletteConflict;
        scene.Provenance = "Native NSBMD data decoded from " + (model.Source ?? "the supplied bytes") + ".";
        return scene;
    }

    private static double[][] BuildRestWorld(DqixNsbmdModel model)
    {
        int count = model.Nodes.Count;
        var world = new double[count][];
        for (int i = 0; i < count; i++)
        {
            DqixNsbmdNode node = model.Nodes[i];
            double[] rotation = new double[9];
            for (int k = 0; k < 9 && node.Rotation != null && k < node.Rotation.Length; k++) rotation[k] = node.Rotation[k];
            double[] scale = { node.Scale[0], node.Scale[1], node.Scale[2] };
            double[] position = { node.Translation[0], node.Translation[1], node.Translation[2] };
            double[] matrix = new double[12];
            int parent = node.Parent;
            if (parent >= 0 && parent < count && parent < i && world[parent] != null)
            {
                double[] parentWorld = world[parent];
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 3; c++)
                    {
                        double sum = 0;
                        for (int k = 0; k < 3; k++) sum += parentWorld[r * 3 + k] * rotation[k * 3 + c] * scale[c];
                        matrix[r * 3 + c] = sum;
                    }
                for (int r = 0; r < 3; r++)
                {
                    double offset = parentWorld[9 + r];
                    for (int c = 0; c < 3; c++) offset += parentWorld[r * 3 + c] * position[c];
                    matrix[9 + r] = offset;
                }
            }
            else
            {
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 3; c++) matrix[r * 3 + c] = rotation[r * 3 + c] * scale[c];
                matrix[9] = position[0]; matrix[10] = position[1]; matrix[11] = position[2];
            }
            world[i] = matrix;
        }
        return world;
    }

    private static double[] ShapeTransform(DqixNsbmdModel model, DqixNsbmdShape shape, double[][] world)
    {
        foreach (DqixNsbmdSkin skin in model.Skins)
            if (skin.MeshIndex == shape.Index && skin.Expression != null)
                return skin.Expression.Evaluate(model, world) ?? Identity();
        return Identity();
    }

    private static double[] Identity() => new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0 };

    private static Vector3 Apply(double[] matrix, float[] point)
    {
        if (point == null || point.Length < 3) throw new InvalidDataException("A native vertex has fewer than three position values.");
        return new Vector3(
            (float)(point[0] * matrix[0] + point[1] * matrix[3] + point[2] * matrix[6] + matrix[9]),
            (float)(point[0] * matrix[1] + point[1] * matrix[4] + point[2] * matrix[7] + matrix[10]),
            (float)(point[0] * matrix[2] + point[1] * matrix[5] + point[2] * matrix[8] + matrix[11]));
    }
}
