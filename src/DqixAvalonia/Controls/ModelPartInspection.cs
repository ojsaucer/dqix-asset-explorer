using System.Globalization;
using System.Text.Json;

namespace DqixAvalonia.Controls;

public sealed record ModelPartInspectionRow(int PartIndex, string Name, int MeshId, int TriangleCount,
    int VertexCount, string Material, string Texture, bool IsVisible);

/// <summary>Shared part-row projection and one-part GLB export used by the monster part inspector.</summary>
public static class ModelPartInspection
{
    public static IReadOnlyList<ModelPartInspectionRow> Rows(DqixModelMesh? mesh, ModelPartVisibilityState state)
    {
        if (mesh?.Parts is null) return Array.Empty<ModelPartInspectionRow>();
        return mesh.Parts.Select((part, index) => new ModelPartInspectionRow(index,
            string.IsNullOrWhiteSpace(part.ModelName) ? $"Part {index + 1}" : part.ModelName,
            part.ModelIndex, (part.Indices?.Count ?? 0) / 3, part.Positions?.Count ?? 0,
            string.IsNullOrWhiteSpace(part.MaterialName) ? "(unnamed material)" : part.MaterialName,
            string.IsNullOrWhiteSpace(part.MaterialTextureName) ? "(none)" : part.MaterialTextureName,
            state.IsVisible(index))).ToArray();
    }

    public static string? ExportGlb(DqixModelPart? part, string destination, out string reason)
    {
        reason = "";
        if (part?.Positions is not { Count: >= 3 } || part.Indices is not { Count: >= 3 })
            return Refuse("Part has no complete triangle geometry.", out reason);
        if (part.Indices.Count % 3 != 0 || part.Indices.Any(i => i < 0 || i >= part.Positions.Count))
            return Refuse("Part indices do not describe valid triangles.", out reason);
        var textured = !string.IsNullOrWhiteSpace(part.MaterialTextureName);
        byte[]? texture = null;
        if (textured)
        {
            if (!part.HasTextureCoordinates || string.IsNullOrWhiteSpace(part.TexturePath) || !File.Exists(part.TexturePath))
                return Refuse("The part's verified texture or matching UV coordinates are unavailable.", out reason);
            try { texture = File.ReadAllBytes(part.TexturePath); }
            catch (Exception ex) { return Refuse("The part texture could not be read: " + ex.Message, out reason); }
            if (texture.Length == 0) return Refuse("The part texture is empty.", out reason);
        }
        if (string.IsNullOrWhiteSpace(destination)) return Refuse("Choose a GLB destination.", out reason);

        var bin = new List<byte>();
        int positionsOffset = AppendFloats(bin, part.Positions.SelectMany(p => new[] { (float)p.X, (float)p.Y, (float)p.Z }).ToArray());
        int? uvOffset = part.HasTextureCoordinates ? AppendFloats(bin, part.UV.SelectMany(p => new[] { (float)p.X, (float)p.Y }).ToArray()) : null;
        int indicesOffset = AppendUInts(bin, part.Indices.Select(i => (uint)i).ToArray());
        int? imageOffset = texture is null ? null : AppendBytes(bin, texture);
        Pad4(bin);

        using var jsonStream = new MemoryStream();
        using (var json = new Utf8JsonWriter(jsonStream))
        {
            json.WriteStartObject(); json.WriteString("assetVersion", "2.0"); json.WriteStartObject("asset"); json.WriteString("version", "2.0"); json.WriteString("generator", "DQIX Asset Explorer part inspection"); json.WriteEndObject();
            json.WriteStartArray("buffers"); json.WriteStartObject(); json.WriteNumber("byteLength", bin.Count); json.WriteEndObject(); json.WriteEndArray();
            json.WriteStartArray("bufferViews");
            WriteView(json, positionsOffset, part.Positions.Count * 12, 34962);
            if (uvOffset.HasValue) WriteView(json, uvOffset.Value, part.Positions.Count * 8, 34962);
            WriteView(json, indicesOffset, part.Indices.Count * 4, 34963);
            if (imageOffset.HasValue) WriteView(json, imageOffset.Value, texture!.Length, 0);
            json.WriteEndArray();
            json.WriteStartArray("accessors");
            json.WriteStartObject(); json.WriteNumber("bufferView", 0); json.WriteNumber("componentType", 5126); json.WriteNumber("count", part.Positions.Count); json.WriteString("type", "VEC3"); json.WriteEndObject();
            if (uvOffset.HasValue) { json.WriteStartObject(); json.WriteNumber("bufferView", 1); json.WriteNumber("componentType", 5126); json.WriteNumber("count", part.Positions.Count); json.WriteString("type", "VEC2"); json.WriteEndObject(); }
            json.WriteStartObject(); json.WriteNumber("bufferView", uvOffset.HasValue ? 2 : 1); json.WriteNumber("componentType", 5125); json.WriteNumber("count", part.Indices.Count); json.WriteString("type", "SCALAR"); json.WriteEndObject(); json.WriteEndArray();
            if (texture is not null)
            {
                var imageView = uvOffset.HasValue ? 3 : 2;
                json.WriteStartArray("images"); json.WriteStartObject(); json.WriteNumber("bufferView", imageView); json.WriteString("mimeType", StringComparer.OrdinalIgnoreCase.Equals(Path.GetExtension(part.TexturePath), ".jpg") || StringComparer.OrdinalIgnoreCase.Equals(Path.GetExtension(part.TexturePath), ".jpeg") ? "image/jpeg" : "image/png"); json.WriteEndObject(); json.WriteEndArray();
                json.WriteStartArray("textures"); json.WriteStartObject(); json.WriteNumber("source", 0); json.WriteEndObject(); json.WriteEndArray();
            }
            json.WriteStartArray("materials"); json.WriteStartObject(); json.WriteString("name", part.MaterialName ?? "Part material"); json.WriteStartObject("pbrMetallicRoughness");
            json.WriteStartArray("baseColorFactor"); json.WriteNumberValue(part.HasFlatColor ? part.FlatR / 255.0 : 1); json.WriteNumberValue(part.HasFlatColor ? part.FlatG / 255.0 : 1); json.WriteNumberValue(part.HasFlatColor ? part.FlatB / 255.0 : 1); json.WriteNumberValue(1); json.WriteEndArray();
            if (texture is not null) { json.WriteStartObject("baseColorTexture"); json.WriteNumber("index", 0); json.WriteEndObject(); }
            json.WriteNumber("metallicFactor", 0); json.WriteNumber("roughnessFactor", 1); json.WriteEndObject(); json.WriteEndObject(); json.WriteEndArray();
            json.WriteStartArray("meshes"); json.WriteStartObject(); json.WriteStartArray("primitives"); json.WriteStartObject(); json.WriteStartObject("attributes"); json.WriteNumber("POSITION", 0); if (uvOffset.HasValue) json.WriteNumber("TEXCOORD_0", 1); json.WriteEndObject(); json.WriteNumber("indices", uvOffset.HasValue ? 2 : 1); json.WriteNumber("material", 0); json.WriteEndObject(); json.WriteEndArray(); json.WriteEndObject(); json.WriteEndArray();
            json.WriteStartArray("nodes"); json.WriteStartObject(); json.WriteNumber("mesh", 0); json.WriteEndObject(); json.WriteEndArray(); json.WriteStartArray("scenes"); json.WriteStartObject(); json.WriteStartArray("nodes"); json.WriteNumberValue(0); json.WriteEndArray(); json.WriteEndObject(); json.WriteEndArray(); json.WriteNumber("scene", 0); json.WriteEndObject();
        }
        var jsonBytes = jsonStream.ToArray();
        Array.Resize(ref jsonBytes, (jsonBytes.Length + 3) & ~3);
        for (var i = jsonStream.Length; i < jsonBytes.Length; i++) jsonBytes[i] = 0x20;
        var fullPath = Path.GetFullPath(destination);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var total = 12 + 8 + jsonBytes.Length + 8 + bin.Count;
        using (var output = new FileStream(fullPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        using (var writer = new BinaryWriter(output))
        {
            writer.Write(0x46546C67u); writer.Write(2u); writer.Write((uint)total);
            writer.Write((uint)jsonBytes.Length); writer.Write(0x4E4F534Au); writer.Write(jsonBytes);
            writer.Write((uint)bin.Count); writer.Write(0x004E4942u); writer.Write(bin.ToArray());
        }
        var manifestPath = Path.ChangeExtension(fullPath, ".manifest.json");
        using (var manifestStream = new FileStream(manifestPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        using (var manifest = new Utf8JsonWriter(manifestStream))
        {
            manifest.WriteStartObject(); manifest.WriteString("file", Path.GetFileName(fullPath)); manifest.WriteNumber("meshId", part.ModelIndex); manifest.WriteString("partName", part.ModelName); manifest.WriteNumber("triangleCount", part.Indices.Count / 3); manifest.WriteNumber("vertexCount", part.Positions.Count); manifest.WriteString("material", part.MaterialName); manifest.WriteString("texture", part.MaterialTextureName); manifest.WriteString("assetId", part.AssetId); manifest.WriteEndObject();
        }
        reason = "Exported one mesh part and its manifest.";
        return fullPath;
    }

    private static string? Refuse(string message, out string reason) { reason = message; return null; }
    private static void WriteView(Utf8JsonWriter json, int offset, int length, int target) { json.WriteStartObject(); json.WriteNumber("buffer", 0); json.WriteNumber("byteOffset", offset); json.WriteNumber("byteLength", length); if (target != 0) json.WriteNumber("target", target); json.WriteEndObject(); }
    private static int AppendFloats(List<byte> bytes, float[] values) { Align4(bytes); var offset = bytes.Count; foreach (var v in values) bytes.AddRange(BitConverter.GetBytes(v)); return offset; }
    private static int AppendUInts(List<byte> bytes, uint[] values) { Align4(bytes); var offset = bytes.Count; foreach (var v in values) bytes.AddRange(BitConverter.GetBytes(v)); return offset; }
    private static int AppendBytes(List<byte> bytes, byte[] values) { Align4(bytes); var offset = bytes.Count; bytes.AddRange(values); return offset; }
    private static void Align4(List<byte> bytes) { while ((bytes.Count & 3) != 0) bytes.Add(0); }
    private static void Pad4(List<byte> bytes) => Align4(bytes);
}
