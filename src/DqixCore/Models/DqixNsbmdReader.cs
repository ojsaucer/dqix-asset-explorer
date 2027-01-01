using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

public static class DqixNsbmdReader
{
    public const int MaxBytes = 16777216;
    static void Need(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
    static int U8(byte[] b, int p) { Need(p >= 0 && p < b.Length, "Read past " + b.Length + " bytes at " + p + "."); return b[p]; }
    static int U16(byte[] b, int p) { Need(p >= 0 && p <= b.Length - 2, "Read past " + b.Length + " bytes at " + p + " (2-byte field)."); return b[p] | b[p + 1] << 8; }
    static int S16(byte[] b, int p) { return (short)U16(b, p); }
    static uint U32(byte[] b, int p) { Need(p >= 0 && p <= b.Length - 4, "Read past " + b.Length + " bytes at " + p + " (4-byte field)."); return (uint)(b[p] | b[p + 1] << 8 | b[p + 2] << 16 | b[p + 3] << 24); }
    static string Ascii(byte[] b, int p, int width)
    {
        Need(p >= 0 && p <= b.Length - width, "Name field at " + p + " runs past " + b.Length + " bytes.");
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < width; i++)
        {
            byte value = b[p + i];
            if (value == 0) break;
            text.Append(value >= 32 && value < 127 ? (char)value : '?');
        }
        return text.ToString();
    }
    static float Fix(int value, int integerBits, int fractionBits)
    {
        return (float)(value / (double)(1 << fractionBits));
    }
    static float Fix32(int value) { return (float)(value / 4096.0); }

    // The Nitro dictionary (info_block): revision, count, a Patricia tree, one data section, and a
    // 16-byte name per entry. Offsets are relative to the dictionary's own base, which differs per
    // dictionary, so the base is passed in and used for every offset followed.
    public sealed class Dictionary
    {
        public int Base, Count, EntriesAt, NamesAt, EntrySize;
        public byte[] Bytes;
        public string[] Names;
        public uint[] Offsets;
    }

    static Dictionary ReadDictionary(byte[] b, int baseOffset, string what)
    {
        Dictionary dict = new Dictionary();
        dict.Base = baseOffset; dict.Bytes = b;
        Need(baseOffset >= 0 && baseOffset <= b.Length - 16, what + " dictionary at " + baseOffset + " leaves no header inside " + b.Length + " bytes.");
        dict.Count = U8(b, baseOffset + 1);
        Need(dict.Count > 0 && dict.Count <= 256, what + " dictionary at " + baseOffset + " declares " + dict.Count + " entries.");
        int tree = baseOffset + 0x0C;
        dict.EntrySize = U16(b, tree + 4 * dict.Count);
        Need(dict.EntrySize >= 2 && dict.EntrySize <= 64, what + " dictionary at " + baseOffset + " declares " + dict.EntrySize + "-byte entries.");
        dict.EntriesAt = tree + 4 * dict.Count + 4;
        Need(dict.EntriesAt + dict.EntrySize * dict.Count <= b.Length, what + " dictionary entry table ends past " + b.Length + " bytes.");
        dict.NamesAt = dict.EntriesAt + dict.EntrySize * dict.Count;
        dict.Offsets = new uint[dict.Count];
        dict.Names = new string[dict.Count];
        for (int i = 0; i < dict.Count; i++)
        {
            // Offset dictionaries store a u32 pointer per entry; texture and palette dictionaries
            // store their fixed-size records inline, so the entry itself is the record.
            dict.Offsets[i] = dict.EntrySize == 4 ? U32(b, dict.EntriesAt + i * dict.EntrySize) : 0;
            dict.Names[i] = Ascii(b, dict.NamesAt + i * 16, 16);
        }
        return dict;
    }

    // A model's file often carries no texels and its textures live in a sibling NSBTX (a map
    // archive stores B01M0500 geometry next to B01M05T1.nsbtx). Reading the model through this
    // entry point binds that sibling when it is unambiguous, and says nothing when it is not.
    // Public so a caller (and a test) can ask what the model still cannot draw.
    public static int MissingTextureCount(DqixNsbmdModel model)
    {
        int missing = 0;
        foreach (DqixNsbmdMaterial material in model.Materials)
        {
            if (String.IsNullOrEmpty(material.TextureName)) continue;
            if (model.FindTexture(material.TextureName) == null) missing++;
        }
        return missing;
    }

    public static DqixNsbmdModel Read(byte[] bytes, string source)
    {
        return ReadCore(bytes, source, true);
    }

    // Reads model, node, shape, material, and SBC draw state without decoding TEX0. Used when the
    // loader only needs the render-script visibility state for a preview that already has textures.
    public static DqixNsbmdModel ReadGeometry(byte[] bytes, string source)
    {
        return ReadCore(bytes, source, false);
    }

    static DqixNsbmdModel ReadCore(byte[] bytes, string source, bool loadTextures)
    {
        Need(bytes != null, "Model bytes are null.");
        Need(bytes.Length >= 0x14 && bytes.Length <= MaxBytes, "Model size " + (bytes == null ? 0 : bytes.Length) + " is outside [20, " + MaxBytes + "].");
        string stamp = Encoding.ASCII.GetString(bytes, 0, 4);
        Need(stamp == "BMD0", "Signature \"" + stamp + "\" is not BMD0.");
        Need(U16(bytes, 4) == 0xFEFF, "Byte order mark at 4 is 0x" + U16(bytes, 4).ToString("X4") + ", expected 0xFEFF.");
        DqixNsbmdModel model = new DqixNsbmdModel();
        model.Source = source;
        model.Version = U16(bytes, 6);
        int headerSize = U16(bytes, 0x0C), sections = U16(bytes, 0x0E);
        Need(headerSize >= 0x10, "Header size " + headerSize + " at 12 is below 16.");
        Need(sections >= 1 && sections <= 2, "Section count " + sections + " at 14 is outside [1, 2].");
        int table = headerSize;
        Need(table + 4 * sections <= bytes.Length, "Section table at " + table + " runs past " + bytes.Length + " bytes.");
        int mdl = -1, tex = -1;
        for (int i = 0; i < sections; i++)
        {
            int offset = (int)U32(bytes, table + i * 4);
            Need(offset >= 0 && offset <= bytes.Length - 8, "Section " + i + " offset " + offset + " is outside the file.");
            string sectionStamp = Encoding.ASCII.GetString(bytes, offset, 4);
            if (sectionStamp == "MDL0") { Need(mdl < 0, "Duplicate MDL0 section at " + offset + "."); mdl = offset; }
            else if (sectionStamp == "TEX0") { Need(tex < 0, "Duplicate TEX0 section at " + offset + "."); tex = offset; }
            else throw new InvalidDataException("Section " + i + " at " + offset + " is \"" + sectionStamp + "\", not MDL0/TEX0.");
        }
        Need(mdl >= 0, "No MDL0 section in a BMD0 container.");
        ReadMdl(bytes, mdl, model);
        if (tex >= 0 && loadTextures)
        {
            model.HasEmbeddedTextures = true;
            ReadTex0(bytes, tex, model, source);
            foreach (DqixNsbmdTexture texture in model.Textures) texture.Provenance = "model TEX0";
        }
        return model;
    }

    static void ReadMdl(byte[] b, int mdl, DqixNsbmdModel model)
    {
        int size = (int)U32(b, mdl + 4);
        Need(size >= 0x18 && mdl + size <= b.Length, "MDL0 at " + mdl + " declares " + size + " bytes, past " + b.Length + ".");
        Dictionary models = ReadDictionary(b, mdl + 8, "MDL0");
        int modelOffset = (int)models.Offsets[0];
        Need(modelOffset >= 0 && mdl + modelOffset <= b.Length - 0x50, "Model 0 offset " + modelOffset + " from MDL0 " + mdl + " leaves no model header.");
        model.ModelName = models.Names[0];
        int m = mdl + modelOffset;
        int renderCommands = (int)U32(b, m + 0x04);
        int materialList = (int)U32(b, m + 0x08);
        int shapeDict = (int)U32(b, m + 0x0C);
        int nodeCount = U8(b, m + 0x17), materialCount = U8(b, m + 0x18), shapeCount = U8(b, m + 0x19);
        model.UpScale = Fix32((int)U32(b, m + 0x1C));
        for (int i = 0; i < 6; i++) model.Bounds[i] = Fix(S16(b, m + 0x2C + 2 * i), 3, 12) * model.UpScale;
        model.VertexCount = U16(b, m + 0x24);
        model.PolygonCount = U16(b, m + 0x26);
        model.TriangleCount = U16(b, m + 0x28);
        model.QuadCount = U16(b, m + 0x2A);
        Dictionary nodes = nodeCount > 0 ? ReadDictionary(b, m + 0x40, "Node") : null;
        if (nodes != null)
        {
            Need(nodes.Count == nodeCount, "Node dictionary at " + (m + 0x40) + " holds " + nodes.Count + " entries, model declares " + nodeCount + ".");
            int start = m + 0x40;
            for (int i = 0; i < nodes.Count; i++)
            {
                int at = start + (int)nodes.Offsets[i];
                DqixNsbmdNode node = new DqixNsbmdNode();
                node.Index = i; node.Name = nodes.Names[i];
                node.Flags = U16(b, at);
                int cursor = at + 4;
                if ((node.Flags & 1) == 0)
                {
                    node.Translation = new float[] { Fix32((int)U32(b, cursor)), Fix32((int)U32(b, cursor + 4)), Fix32((int)U32(b, cursor + 8)) };
                    cursor += 12;
                }
                if ((node.Flags & 2) == 0)
                {
                    if ((node.Flags & 8) != 0)
                    {
                        // Pivot rotation: bits 4-7 select one of nine sparse matrices, bits 8-10
                        // negate its 1, c and d entries, and two fx16 values give a and b.
                        int select = (node.Flags >> 4) & 15;
                        int neg = (node.Flags >> 8) & 15;
                        Need(select <= 8, "Pivot rotation form " + select + " at node " + i + " is unsupported.");
                        float a = Fix(S16(b, cursor), 0, 12);
                        float pv = Fix(S16(b, cursor + 2), 0, 12);
                        float o = (neg & 1) == 0 ? 1f : -1f;
                        float c = (neg & 2) == 0 ? pv : -pv;
                        float d = (neg & 4) == 0 ? a : -a;
                        switch (select)
                        {
                            case 0: node.Rotation = new float[] { o, 0, 0, 0, a, c, 0, pv, d }; break;
                            case 1: node.Rotation = new float[] { 0, a, c, o, 0, 0, 0, pv, d }; break;
                            case 2: node.Rotation = new float[] { 0, a, c, 0, pv, d, o, 0, 0 }; break;
                            case 3: node.Rotation = new float[] { 0, o, 0, a, 0, c, pv, 0, d }; break;
                            case 4: node.Rotation = new float[] { a, 0, c, 0, o, 0, pv, 0, d }; break;
                            case 5: node.Rotation = new float[] { a, 0, c, pv, 0, d, 0, o, 0 }; break;
                            case 6: node.Rotation = new float[] { 0, 0, o, a, c, 0, pv, d, 0 }; break;
                            case 7: node.Rotation = new float[] { a, c, 0, 0, 0, o, pv, d, 0 }; break;
                            default: node.Rotation = new float[] { a, c, 0, pv, d, 0, 0, 0, o }; break;
                        }
                        cursor += 4;
                    }
                    else
                    {
                        float m0 = Fix(S16(b, at + 2), 0, 12);
                        float[] rest = new float[8];
                        for (int k = 0; k < 8; k++) rest[k] = Fix(S16(b, cursor + k * 2), 0, 12);
                        // m0..m8 are stored column-major; export them row-major.
                        node.Rotation = new float[] { m0, rest[2], rest[5], rest[0], rest[3], rest[6], rest[1], rest[4], rest[7] };
                        cursor += 16;
                    }
                }
                if ((node.Flags & 4) == 0)
                {
                    node.Scale = new float[] { Fix32((int)U32(b, cursor)), Fix32((int)U32(b, cursor + 4)), Fix32((int)U32(b, cursor + 8)) };
                }
                model.Nodes.Add(node);
            }
        }
        model.InverseBindOffset = (int)U32(b, m + 0x10);
        int modelSize = (int)U32(b, m);
        ReadShapes(b, m, shapeDict, shapeCount, model);
        ReadMaterials(b, m, materialList, materialCount, model);
        if (renderCommands > 0)
        {
            Need(renderCommands > 0 && m + renderCommands < b.Length, "Render commands at " + (m + renderCommands) + " leave the file.");
            int limit = modelSize > 0 && m + modelSize <= b.Length ? m + modelSize : b.Length;
            ReadRenderCommands(b, m, m + renderCommands, limit, model);
            List<int> binds = new List<int>();
            foreach (DqixNsbmdSkin skin in model.Skins) skin.CollectBinds(binds);
            foreach (DqixNsbmdShape restoredShape in model.Shapes)
                foreach (DqixSkinExpression restored in restoredShape.Restored.Values)
                    if (restored != null) restored.CollectBinds(binds);
            foreach (int index in binds) EnsureInverseBind(b, m, model, index);
            int skinned = 0;
            foreach (DqixNsbmdShape shape in model.Shapes) if (model.Skins.Exists(delegate(DqixNsbmdSkin skin) { return skin.MeshIndex == shape.Index; })) skinned++;
            model.UnskinnedShapeCount = model.Shapes.Count - skinned;
        }
    }

    static void ReadShapes(byte[] b, int m, int shapeDictOffset, int shapeCount, DqixNsbmdModel model)
    {
        if (shapeCount == 0) return;
        Dictionary shapes = ReadDictionary(b, m + shapeDictOffset, "Shape");
        Need(shapes.Count == shapeCount, "Shape dictionary at " + (m + shapeDictOffset) + " holds " + shapes.Count + " entries, model declares " + shapeCount + ".");
        int start = m + shapeDictOffset;
        for (int i = 0; i < shapes.Count; i++)
        {
            int at = start + (int)shapes.Offsets[i];
            int recordSize = U16(b, at + 2);
            Need(recordSize >= 0x10, "Shape " + i + " record at " + at + " declares " + recordSize + " bytes.");
            int commands = (int)U32(b, at + 8), commandBytes = (int)U32(b, at + 0x0C);
            Need(commands > 0 && commandBytes > 0, "Shape " + i + " has no command list (offset " + commands + ", size " + commandBytes + ").");
            int list = at + commands;
            Need(list >= 0 && list <= b.Length - commandBytes, "Shape " + i + " command list at " + list + " claims " + commandBytes + " bytes past " + b.Length + ".");
            DqixNsbmdShape shape = new DqixNsbmdShape();
            shape.Index = i; shape.Name = shapes.Names[i];
            ReadPrimitives(b, list, commandBytes, shape);
            model.Shapes.Add(shape);
        }
    }

    // The GXFIFO packing the retail files use: one word of four opcodes, then each opcode's
    // parameters in opcode order, four bytes each, with no per-command padding.
    static int CommandParameterCount(int opcode)
    {
        switch (opcode)
        {
            case 0x00: return 0;
            case 0x14: return 1;
            case 0x1B: return 3;
            case 0x40: return 1;
            case 0x41: return 0;
            case 0x20: return 1;
            case 0x21: return 1;
            case 0x22: return 1;
            case 0x23: return 2;
            case 0x24: return 1;
            case 0x25: case 0x26: case 0x27: return 1;
            case 0x28: return 1;
            default: return -1;
        }
    }

    static void ReadPrimitives(byte[] b, int list, int length, DqixNsbmdShape shape)
    {
        int end = list + length;
        int position = list;
        float[] vertex = new float[] { 0, 0, 0 };
        float[] normal = null;
        float[] uv = null;
        float[] colour = null;
        int gpuSlot = -1;
        float[] gpuScale = new float[] { 1, 1, 1 };
        List<int> run = new List<int>();
        int primitive = -1;
        int highest = 0;
        while (position < end)
        {
            Need(position + 4 <= end, "Shape command group at " + position + " has no four opcode bytes inside its " + length + "-byte list.");
            int[] opcodes = new int[] { b[position], b[position + 1], b[position + 2], b[position + 3] };
            position += 4;
            foreach (int opcode in opcodes)
            {
                int count = CommandParameterCount(opcode);
                Need(count >= 0, "Shape command 0x" + opcode.ToString("X2") + " at " + (position - 4) + " is not a shape opcode.");
                Need(position + count * 4 <= end, "Shape command 0x" + opcode.ToString("X2") + " at " + position + " needs " + count + " parameter(s) past the list end " + end + ".");
                switch (opcode)
                {
                    case 0x14:
                    {
                        gpuSlot = (int)(U32(b, position) & 31);
                        shape.RestoreSlots.Add(gpuSlot);
                        gpuScale = new float[] { 1, 1, 1 };
                        break;
                    }
                    case 0x1B:
                    {
                        gpuScale = new float[] {
                            gpuScale[0] * Fix32((int)U32(b, position)),
                            gpuScale[1] * Fix32((int)U32(b, position + 4)),
                            gpuScale[2] * Fix32((int)U32(b, position + 8)) };
                        break;
                    }
                    case 0x40:
                        primitive = (int)(U32(b, position) & 3);
                        break;
                    case 0x41:
                        EmitRun(shape, run, primitive);
                        run.Clear();
                        primitive = -1;
                        break;
                    case 0x23:
                    {
                        vertex = new float[] { Fix(S16(b, position), 3, 12), Fix(S16(b, position + 2), 3, 12), Fix(S16(b, position + 4), 3, 12) };
                        break;
                    }
                    case 0x24:
                    {
                        uint p = U32(b, position);
                        vertex = new float[] { Fix10((int)(p & 1023)), Fix10((int)((p >> 10) & 1023)), Fix10((int)((p >> 20) & 1023)) };
                        break;
                    }
                    case 0x25: case 0x26: case 0x27:
                    {
                        float x = Fix(S16(b, position), 3, 12), y = Fix(S16(b, position + 2), 3, 12);
                        if (opcode == 0x25) vertex = new float[] { x, y, vertex[2] };
                        else if (opcode == 0x26) vertex = new float[] { x, vertex[1], y };
                        else vertex = new float[] { vertex[0], x, y };
                        break;
                    }
                    case 0x28:
                    {
                        uint p = U32(b, position);
                        vertex = new float[] {
                            vertex[0] + Fix((int)(p & 1023), 0, 9) / 8,
                            vertex[1] + Fix((int)((p >> 10) & 1023), 0, 9) / 8,
                            vertex[2] + Fix((int)((p >> 20) & 1023), 0, 9) / 8 };
                        break;
                    }
                    case 0x21:
                    {
                        uint p = U32(b, position);
                        normal = new float[] { Fix9((int)(p & 1023)), Fix9((int)((p >> 10) & 1023)), Fix9((int)((p >> 20) & 1023)) };
                        break;
                    }
                    case 0x22:
                    {
                        uint p = U32(b, position);
                        uv = new float[] { ((short)(p & 0xFFFF)) / 16.0f, ((short)((p >> 16) & 0xFFFF)) / 16.0f };
                        break;
                    }
                    case 0x20:
                    {
                        uint p = U32(b, position);
                        colour = new float[] { (p & 31) / 31.0f, ((p >> 5) & 31) / 31.0f, ((p >> 10) & 31) / 31.0f };
                        break;
                    }
                }
                if (opcode == 0x23 || opcode == 0x24 || opcode == 0x25 || opcode == 0x26 || opcode == 0x27 || opcode == 0x28)
                {
                    shape.Positions.Add(new float[] { vertex[0], vertex[1], vertex[2] });
                    shape.Normals.Add(normal == null ? new float[] { 0, 1, 0 } : normal);
                    shape.Texcoords.Add(uv == null ? new float[] { 0, 0 } : uv);
                    shape.TexcoordPresent.Add(uv != null);
                    shape.Colors.Add(colour == null ? new float[] { 1, 1, 1 } : colour);
                    shape.VertexSlots.Add(gpuSlot);
                    shape.VertexScales.Add(new float[] { gpuScale[0], gpuScale[1], gpuScale[2] });
                    run.Add(highest++);
                }
                position += count * 4;
            }
        }
        if (run.Count > 0) EmitRun(shape, run, primitive);
        Need(shape.Positions.Count == highest, "Shape vertex bookkeeping is inconsistent (" + shape.Positions.Count + " stored, " + highest + " emitted).");
    }

    static float Fix9(int value) { int v = value & 1023; if ((v & 512) != 0) v -= 1024; return Fix(v, 0, 9); }
    static float Fix10(int value) { int v = value & 1023; if ((v & 512) != 0) v -= 1024; return Fix(v, 3, 6); }

    // The four primitive types and their index patterns, as the GPU builds them. A strip swaps the
    // winding of every odd triangle, and a quad strip advances by two vertices per quad.
    static void EmitRun(DqixNsbmdShape shape, List<int> run, int primitive)
    {
        if (run.Count < 3 || primitive < 0) return;
        shape.PrimitiveCount++;
        if (primitive == 0)
        {
            for (int i = 0; i + 2 < run.Count; i += 3) { shape.Triangles.Add(run[i]); shape.Triangles.Add(run[i + 1]); shape.Triangles.Add(run[i + 2]); }
        }
        else if (primitive == 1)
        {
            for (int i = 0; i + 3 < run.Count; i += 4)
            {
                shape.Triangles.Add(run[i]); shape.Triangles.Add(run[i + 1]); shape.Triangles.Add(run[i + 2]);
                shape.Triangles.Add(run[i]); shape.Triangles.Add(run[i + 2]); shape.Triangles.Add(run[i + 3]);
            }
        }
        else if (primitive == 2)
        {
            for (int i = 0; i + 2 < run.Count; i++)
            {
                if ((i & 1) == 0) { shape.Triangles.Add(run[i]); shape.Triangles.Add(run[i + 1]); shape.Triangles.Add(run[i + 2]); }
                else { shape.Triangles.Add(run[i + 1]); shape.Triangles.Add(run[i]); shape.Triangles.Add(run[i + 2]); }
            }
        }
        else
        {
            for (int i = 0; i + 3 < run.Count; i += 2)
            {
                shape.Triangles.Add(run[i]); shape.Triangles.Add(run[i + 1]); shape.Triangles.Add(run[i + 3]);
                shape.Triangles.Add(run[i]); shape.Triangles.Add(run[i + 3]); shape.Triangles.Add(run[i + 2]);
            }
        }
    }

    static void ReadMaterials(byte[] b, int m, int materialListOffset, int materialCount, DqixNsbmdModel model)
    {
        if (materialCount == 0 || materialListOffset == 0) return;
        int list = m + materialListOffset;
        Dictionary materials = ReadDictionary(b, list + 4, "Material");
        Need(materials.Count == materialCount, "Material dictionary at " + (list + 4) + " holds " + materials.Count + " entries, model declares " + materialCount + ".");
        int start = list + 4;
        for (int i = 0; i < materials.Count; i++)
        {
            int at = list + (int)materials.Offsets[i];
            DqixNsbmdMaterial material = new DqixNsbmdMaterial();
            material.Index = i; material.Name = materials.Names[i];
            int recordSize = U16(b, at + 2);
            Need(recordSize >= 0x2C, "Material " + i + " at " + at + " declares " + recordSize + " bytes, below the 0x2C base.");
            Need(at + recordSize <= b.Length, "Material " + i + " at " + at + " runs past " + b.Length + " bytes.");
            material.DiffuseAmbient = U32(b, at + 0x04);
            material.SpecularEmission = U32(b, at + 0x08);
            material.PolygonAttr = U32(b, at + 0x0C);
            material.TextureParameters = U32(b, at + 0x14);
            material.TextureMask = U32(b, at + 0x18);
            material.PaletteBase = U16(b, at + 0x1C);
            model.Materials.Add(material);
        }
        // The pairing dictionaries are inverted: each texture or palette name lists the material
        // indices that use it. Names live here, not in the material record.
        int texturePairing = U16(b, list);
        int palettePairing = U16(b, list + 2);
        if (texturePairing != 0) Pair(b, list, texturePairing, model, true);
        if (palettePairing != 0) Pair(b, list, palettePairing, model, false);
    }

    static void Pair(byte[] b, int list, int dictionaryOffset, DqixNsbmdModel model, bool texture)
    {
        Need(dictionaryOffset >= 0 && list + dictionaryOffset <= b.Length - 8, "Pairing dictionary offset " + dictionaryOffset + " is outside the file.");
        int at = list + dictionaryOffset;
        int count = U8(b, at + 1);
        // A zero-entry pairing dictionary is a legal Nitro dictionary, not damage: it means the
        // materials take no texture (or palette) name. Four flat-coloured models here carry 16
        // bytes at this offset, and the next structure starts exactly 16 bytes later. The block
        // must still hold the fixed part, and a non-zero count that does not fit the block stays
        // suspect: a wrong pass there would be worse than a named refusal.
        if (count == 0)
        {
            Need(U16(b, at + 2) >= 16, "Pairing dictionary at " + at + " declares 0 entries and " + U16(b, at + 2) + " bytes.");
            return;
        }
        Need(count <= 256, "Pairing dictionary at " + at + " declares " + count + " entries.");
        Dictionary dictionary = ReadDictionary(b, at, "Pairing");
        Need(dictionary.Count == count, "Pairing dictionary at " + at + " disagrees with its own count.");
        int entriesAt = dictionary.EntriesAt;
        int namesAt = dictionary.NamesAt;
        for (int i = 0; i < count; i++)
        {
            int entry = entriesAt + i * dictionary.EntrySize;
            int listOffset = U16(b, entry);
            int indices = U8(b, entry + 2);
            string name = Ascii(b, namesAt + i * 16, 16);
            for (int k = 0; k < indices; k++)
            {
                int indexPosition = list + listOffset + k;
                Need(indexPosition < b.Length, "Pairing index at " + indexPosition + " is outside " + b.Length + " bytes.");
                int material = b[indexPosition];
                Need(material < model.Materials.Count, "Pairing lists material " + material + " but the model has " + model.Materials.Count + ".");
                if (texture) model.Materials[material].TextureName = name;
                else model.Materials[material].PaletteName = name;
            }
        }
    }

    // SBC (the render command list) is where the runtime draws: bind a material, draw a shape. The
    // pairing it establishes is the only place shape-to-material is recorded, so the export uses it.
    // The render script is what binds geometry to bones: 0x06 composes a bone's local-to-world
    // matrix and can load/store a matrix stack slot, 0x09 blends several of those with inverse bind
    // matrices (the NODEMIX case), and 0x05 draws a mesh with whatever matrix is current. Recording
    // the symbols instead of the file's rest numbers lets a posed frame rebuild the same matrix from
    // the clip. A command this reader does not know stops the walk and is counted, never guessed.
    static void ReadRenderCommands(byte[] b, int m, int at, int limit, DqixNsbmdModel model)
    {
        int cursor = at, material = -1, guard = 0;
        int currentNode = -1;
        bool currentNodeVisible = true;
        int up = (int)U32(b, m + 0x1C), down = (int)U32(b, m + 0x20);
        DqixNsbmdSkin current = null;
        DqixNsbmdSkin[] stack = new DqixNsbmdSkin[256];
        // The runtime hands the script a matrix stack already filled with every bone's matrix, so a
        // skin command can name a slot by bone index without the script ever storing one. Retail
        // blends do exactly that (slots 10 and 12 for inverse binds 10 and 12 in one model here).
        for (int i = 0; i < stack.Length && i < model.Nodes.Count; i++)
            stack[i] = new DqixNsbmdSkin { Expression = new DqixSkinBone { Bone = i } };
        while (cursor < limit && guard++ < 65536)
        {
            int opcode = U8(b, cursor++);
            int command = opcode & 31;
            if (command == 1) break;
            if (command == 0) continue;
            if (command == 4) { material = U8(b, cursor); cursor += 1; }
            else if (command == 5)
            {
                int shape = U8(b, cursor); cursor += 1;
                DqixNsbmdDraw draw = new DqixNsbmdDraw();
                draw.Ordinal = model.RenderDraws.Count; draw.ShapeIndex = shape; draw.MaterialIndex = material;
                draw.NodeIndex = currentNode; draw.Visible = currentNodeVisible;
                model.RenderDraws.Add(draw);
                if (shape < model.Shapes.Count && material >= 0 && material < model.Materials.Count) model.Shapes[shape].MaterialIndex = material;
                if (shape < model.Shapes.Count)
                {
                    DqixNsbmdShape drawn = model.Shapes[shape];
                    foreach (int slot in drawn.RestoreSlots)
                        drawn.Restored[slot] = slot >= 0 && slot < stack.Length && stack[slot] != null ? stack[slot].Expression : null;
                }
                if (current != null && shape < model.Shapes.Count)
                {
                    DqixNsbmdSkin skin = current.Copy(); skin.MeshIndex = shape; model.Skins.Add(skin);
                }
            }
            else if (command == 2)
            {
                // NODE command: lower bit 1 displays the node and its shapes; 0 suppresses drawing
                // the shapes on this node. Children stay independent; parent transforms are kept.
                Need(cursor + 2 <= limit, "Render script node command at " + (cursor - 1) + " leaves the script end " + limit + ".");
                int node = U8(b, cursor);
                int visibility = U8(b, cursor + 1);
                cursor += 2;
                currentNode = node;
                currentNodeVisible = (visibility & 1) != 0;
            }
            else if (command == 3)
            {
                int slot = U8(b, cursor); cursor += 1;
                Need(slot < stack.Length, "Render script loads matrix stack slot " + slot + " of " + stack.Length + ".");
                current = stack[slot];
            }
            else if (command == 6)
            {
                Need(cursor + 3 <= limit, "Render script bone command at " + (cursor - 1) + " leaves the script end " + limit + ".");
                int bone = U8(b, cursor), parent = U8(b, cursor + 1);
                cursor += 3;
                // The two optional slots are stored before they are loaded, which the retail scripts
                // prove: 0x66 on bone 12 names slot 14 first (its result) and slot 2 second (the
                // parent matrix to multiply), and a later skin command reads slot 14 expecting
                // bone 12's matrix there. Reading them in the other order left slot 14 empty.
                int storeSlot = -1;
                if ((opcode & 0x40) != 0 && (opcode & 0x20) != 0) { storeSlot = U8(b, cursor); cursor += 2; }
                else if ((opcode & 0x20) != 0) { storeSlot = U8(b, cursor); cursor += 1; }
                else if ((opcode & 0x40) != 0) cursor += 1;
                current = new DqixNsbmdSkin();
                current.Expression = new DqixSkinBone { Bone = bone };
                if (storeSlot >= 0)
                {
                    Need(storeSlot < stack.Length, "Render script stores matrix stack slot " + storeSlot + " of " + stack.Length + ".");
                    stack[storeSlot] = current;
                }
                if (bone < model.Nodes.Count && parent < model.Nodes.Count) model.Nodes[bone].Parent = parent;
            }
            else if (command == 7) cursor += (opcode & 0x40) != 0 ? 2 : 1;
            else if (command == 8) cursor += 1;
            else if (command == 9)
            {
                Need(cursor + 2 <= limit, "Render script skin command at " + (cursor - 1) + " leaves the script end " + limit + ".");
                int store = U8(b, cursor), terms = U8(b, cursor + 1);
                cursor += 2;
                Need(cursor + terms * 3 <= limit, "Render script skin command declares " + terms + " term(s) past the script end " + limit + ".");
                bool usable = terms >= 1 && terms <= 16;
                DqixSkinExpression[] parts = new DqixSkinExpression[terms];
                int[] binds = new int[terms];
                float[] weights = new float[terms];
                for (int i = 0; i < terms; i++)
                {
                    int slot = U8(b, cursor), bind = U8(b, cursor + 1), weight = U8(b, cursor + 2);
                    cursor += 3;
                    DqixNsbmdSkin term = slot < stack.Length ? stack[slot] : null;
                    if (term == null || term.Expression == null)
                    {
                        usable = false;
                        if (model.SkinFailure == null) model.SkinFailure = "skin at " + (cursor - 3) + ": matrix slot " + slot + " is empty (terms " + terms + ", bones " + model.Nodes.Count + ")";
                    }
                    else { parts[i] = term.Expression; binds[i] = bind; weights[i] = weight / 256f; }
                }
                if (!usable) { model.SkinUnsupported++; current = null; }
                else
                {
                    DqixSkinBlend blend = new DqixSkinBlend();
                    blend.Terms = parts; blend.Binds = binds; blend.Weights = weights;
                    model.MaxInfluences = Math.Max(model.MaxInfluences, terms);
                    current = new DqixNsbmdSkin();
                    current.Expression = blend;
                }
                if (store < stack.Length) stack[store] = current;
            }
            else if (command == 0x0B)
            {
                if (current != null && current.Expression != null)
                {
                    DqixNsbmdSkin scaled = current.Copy();
                    scaled.Expression = new DqixSkinScaled { Inner = current.Expression, Scale = (opcode == 0x2B ? down : up) / 4096f };
                    current = scaled;
                }
            }
            else if (command == 0x0C || command == 0x0D) cursor += 2;
            else { model.UnsupportedRenderCommands++; break; }
        }
        foreach (DqixNsbmdSkin skin in model.Skins) if (skin.Mixed) model.MixedSkinCount++; else model.SingleSkinCount++;
    }

    // An inverse bind matrix is 12 num(1.19.12) words in column-major order for a 3x4 block (the
    // fourth row of the 4x4 is (0 0 0 1) and is not stored). Only the indices a render script
    // actually references are read, so an unknown record count costs nothing.
    static void EnsureInverseBind(byte[] b, int m, DqixNsbmdModel model, int index)
    {
        Need(index >= 0 && index < 256, "Inverse bind index " + index + " is outside [0, 256].");
        while (model.InverseBinds.Count <= index) model.InverseBinds.Add(null);
        if (model.InverseBinds[index] != null) return;
        Need(model.InverseBindOffset > 0, "A render script references inverse bind matrix " + index + " but the model declares none.");
        int at = m + model.InverseBindOffset + index * 84;
        Need(at >= 0 && at + 48 <= b.Length, "Inverse bind matrix " + index + " at " + at + " leaves " + b.Length + " bytes.");
        float[] values = new float[12];
        for (int i = 0; i < 12; i++) values[i] = unchecked((int)U32(b, at + 4 * i)) / 4096f;
        model.InverseBinds[index] = values;
    }

    // TEX0: dictionaries of textures and palettes plus the texel block they index. This decodes
    // every format the DS hardware has, including the 4x4 compressed one, into RGBA so an export
    // carries the texels instead of a pointer into the ROM.
    public static void ReadTex0(byte[] b, int tex, DqixNsbmdModel model, string source)
    {
        ReadTex0(b, tex, model, source, true);
    }

    // decode false reads the dictionary and the palettes but leaves the texels undecoded, which is what a
    // bank cache wants: the same bank is decoded once per (name, palette) and not per model.
    public static void ReadTex0(byte[] b, int tex, DqixNsbmdModel model, string source, bool decode)
    {
        List<DqixNsbmdTexture> textures = model.Textures;
        int size = (int)U32(b, tex + 4);
        Need(size >= 0x3C && tex + size <= b.Length, "TEX0 at " + tex + " declares " + size + " bytes, past " + b.Length + ".");
        int dictionaryOffset = U16(b, tex + 0x0E);
        int texelBlock = (int)U32(b, tex + 0x14);
        int paletteBlock = (int)U32(b, tex + 0x38);
        int paletteDictionaryOffset = (int)U32(b, tex + 0x34);
        Need(dictionaryOffset > 0 && tex + dictionaryOffset <= b.Length - 8, "Texture dictionary offset " + dictionaryOffset + " at " + (tex + 0x0E) + " is outside the file.");
        Dictionary dictionary = ReadDictionary(b, tex + dictionaryOffset, "Texture");
        List<string> paletteNames = new List<string>();
        List<int[]> paletteEntries = ReadPalettes(b, tex, paletteBlock, paletteDictionaryOffset, paletteNames);
        model.Palettes.Clear();
        model.Palettes.AddRange(paletteEntries);
        model.PaletteNames.Clear();
        model.PaletteNames.AddRange(paletteNames);
        model.TexelBlock = tex + paletteBlock;
        Need(dictionary.EntrySize == 8, "Texture dictionary at " + (tex + dictionaryOffset) + " declares " + dictionary.EntrySize + "-byte entries, expected the 8-byte record.");
        for (int i = 0; i < dictionary.Count; i++)
        {
            int record = dictionary.EntriesAt + i * dictionary.EntrySize;
            uint parameters = U32(b, record);
            DqixNsbmdTexture texture = new DqixNsbmdTexture();
            texture.Index = i; texture.Name = dictionary.Names[i];
            texture.Parameters = parameters;
            uint originalSize = U32(b, record + 4);
            texture.OriginalWidth = (int)(originalSize & 2047);
            texture.OriginalHeight = (int)((originalSize >> 11) & 2047);
            texture.Format = (int)((parameters >> 26) & 7);
            texture.Width = 8 << (int)((parameters >> 20) & 7);
            texture.Height = 8 << (int)((parameters >> 23) & 7);
            int offset = (int)((parameters & 0xFFFF) << 3);
            texture.DataOffset = tex + texelBlock + offset;
            Need(texture.DataOffset >= 0 && texture.DataOffset <= b.Length, "Texture \"" + texture.Name + "\" data offset " + texture.DataOffset + " is outside the file.");
            // A texture names no palette of its own: the material that binds it does, through
            // PLTT_BASE. Decode with that palette so the export carries the colours the game
            // shows, and keep the index so a caller can repaint for a different material.
            texture.PaletteCount = paletteEntries.Count;
            texture.PaletteIndex = PaletteFor(model, texture);
            if (decode) texture.Rgba = DecodeTexels(b, texture, paletteEntries, tex + paletteBlock, texture.PaletteIndex);
            textures.Add(texture);
        }
    }

    // Which palette a texture is decoded with. The material pairing dictionary names both the
    // texture and the palette, and that name is the binding: one texel block plus several palettes
    // is how the game ships colour variants. PLTT_BASE is not the selector here - it is a VRAM
    // palette slot and is zero on all 15,362 retail materials measured - so it is reported, not used.
    // The palette a name refers to, or -1. Kept public so the rule can be held to a test without
    // rebuilding a whole TEX0 container.
    public static int PaletteIndexOf(DqixNsbmdModel model, string paletteName)
    {
        if (model == null || String.IsNullOrEmpty(paletteName)) return -1;
        for (int i = 0; i < model.PaletteNames.Count; i++)
            if (String.Equals(model.PaletteNames[i], paletteName, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    public static int PaletteFor(DqixNsbmdModel model, DqixNsbmdTexture texture)
    {
        int chosen = 0, chosenByName = -1;
        bool named = false;
        foreach (DqixNsbmdMaterial material in model.Materials)
        {
            if (!String.Equals(material.TextureName, texture.Name, StringComparison.OrdinalIgnoreCase)) continue;
            if (String.IsNullOrEmpty(material.PaletteName)) continue;
            int index = PaletteIndexOf(model, material.PaletteName);
            if (index < 0) { model.PaletteConflict++; continue; }
            named = true;
            if (chosenByName < 0) { chosen = index; chosenByName = index; }
            else if (index != chosen) model.PaletteConflict++;
        }
        if (named && chosen > 0) model.PaletteBound++;
        texture.PaletteIndex = chosen;
        return chosen;
    }

    // Repaint one texture with another palette from the same TEX0, without reparsing the model.
    public static byte[] DecodeTexture(byte[] bytes, DqixNsbmdModel model, int textureIndex, int paletteIndex)
    {
        Need(model != null && textureIndex >= 0 && textureIndex < model.Textures.Count, "Texture " + textureIndex + " is outside the model's " + (model == null ? 0 : model.Textures.Count) + ".");
        Need(paletteIndex >= 0, "Palette index " + paletteIndex + " is negative.");
        Need(paletteIndex < model.Palettes.Count, "Palette index " + paletteIndex + " is outside the " + model.Palettes.Count + " palettes.");
        return DecodeTexels(bytes, model.Textures[textureIndex], model.Palettes, model.TexelBlock, paletteIndex);
    }

    static List<int[]> ReadPalettes(byte[] b, int tex, int paletteBlock, int dictionaryOffset, List<string> names)
    {
        List<int[]> palettes = new List<int[]>();
        if (dictionaryOffset == 0) return palettes;
        Need(dictionaryOffset > 0 && tex + dictionaryOffset <= b.Length - 8, "Palette dictionary offset " + dictionaryOffset + " is outside the file.");
        Dictionary dictionary = ReadDictionary(b, tex + dictionaryOffset, "Palette");
        Need(dictionary.EntrySize == 4, "Palette dictionary at " + (tex + dictionaryOffset) + " declares " + dictionary.EntrySize + "-byte entries, expected the 4-byte record.");
        Need(paletteBlock >= 0, "Palette data offset " + paletteBlock + " is outside the file.");
        for (int i = 0; i < dictionary.Count; i++)
        {
            // Palette dictionary record offsets are in 8-byte units from the TEX0 palette data
            // block (TEX0+0x38), not from the TEX0 header; e.g. d_h030a.nsbtx has its first
            // palette record 0 with the palette block at TEX0+0x890.
            int record = dictionary.EntriesAt + i * dictionary.EntrySize;
            int offset = paletteBlock + (U16(b, record) << 3);
            int[] entries = new int[256];
            for (int k = 0; k < 256; k++)
            {
                int at = tex + offset + k * 2;
                if (at > b.Length - 2) break;
                int value = U16(b, at);
                entries[k] = ((value & 31) << 3) << 16 | ((value >> 5 & 31) << 3) << 8 | ((value >> 10 & 31) << 3) | (value == 0 ? 0 : unchecked((int)0xFF000000));
            }
            palettes.Add(entries);
            names.Add(dictionary.Names[i]);
        }
        return palettes;
    }

    public static byte[] DecodeTexels(byte[] b, DqixNsbmdTexture texture, List<int[]> palettes, int texelBlock, int paletteIndex)
    {
        int width = texture.Width, height = texture.Height;
        byte[] rgba = new byte[width * height * 4];
        int[] palette = palettes.Count == 0 ? null : palettes[Math.Max(0, Math.Min(paletteIndex, palettes.Count - 1))];
        int cursor = texture.DataOffset;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int index = 0, texelAlpha = -1;
                switch (texture.Format)
                {
                    case 2:
                    {
                        int at = cursor + (y * width + x) / 4;
                        Need(at < b.Length, "PLTT4 texel at " + at + " is outside " + b.Length + " bytes.");
                        index = (b[at] >> (2 * (x & 3))) & 3;
                        break;
                    }
                    case 3:
                    {
                        int at = cursor + (y * width + x) / 2;
                        Need(at < b.Length, "PLTT16 texel at " + at + " is outside " + b.Length + " bytes.");
                        index = (b[at] >> (4 * (x & 1))) & 15;
                        break;
                    }
                    case 4:
                    {
                        int at = cursor + y * width + x;
                        Need(at < b.Length, "PLTT256 texel at " + at + " is outside " + b.Length + " bytes.");
                        index = b[at];
                        break;
                    }
                    case 1:
                    {
                        // A3I5: five palette bits and a 3-bit alpha the hardware expands as a*4 + a/2.
                        int at = cursor + y * width + x;
                        Need(at < b.Length, "A3I5 texel at " + at + " is outside " + b.Length + " bytes.");
                        int value = b[at];
                        index = value & 31;
                        int a3 = (value >> 5) & 7;
                        texelAlpha = a3 * 4 + a3 / 2;
                        break;
                    }
                    case 6:
                    {
                        // A5I3: three palette bits and a 5-bit alpha.
                        int at = cursor + y * width + x;
                        Need(at < b.Length, "A5I3 texel at " + at + " is outside " + b.Length + " bytes.");
                        int value = b[at];
                        index = value & 7;
                        texelAlpha = ((value >> 3) & 31) * 255 / 31;
                        break;
                    }
                    case 7:
                    {
                        int at = cursor + (y * width + x) * 2;
                        Need(at <= b.Length - 2, "DIRECT texel at " + at + " is outside " + b.Length + " bytes.");
                        int value = U16(b, at);
                        index = -1;
                        rgba[(y * width + x) * 4 + 0] = (byte)((value & 31) << 3);
                        rgba[(y * width + x) * 4 + 1] = (byte)((value >> 5 & 31) << 3);
                        rgba[(y * width + x) * 4 + 2] = (byte)((value >> 10 & 31) << 3);
                        rgba[(y * width + x) * 4 + 3] = (byte)((value & 0x8000) != 0 ? 255 : 0);
                        continue;
                    }
                    case 5:
                    {
                        int block = (width / 4) * (y / 4) + (x / 4);
                        int texelWord = cursor + block * 4;
                        int indexWord = texelBlock + block * 2;
                        Need(texelWord <= b.Length - 4 && indexWord <= b.Length - 2, "Compressed texel block " + block + " at " + texelWord + "/" + indexWord + " is outside " + b.Length + " bytes.");
                        uint word = (uint)(b[texelWord] | b[texelWord + 1] << 8 | b[texelWord + 2] << 16 | b[texelWord + 3] << 24);
                        int bits = (int)((word >> (2 * (4 * (y & 3) + (x & 3)))) & 3);
                        int info = U16(b, indexWord);
                        int mode = (info >> 14) & 3;
                        int baseIndex = (info & 0x3FFF) * 2;
                        int c0 = Palette(palette, baseIndex), c1 = Palette(palette, baseIndex + 1);
                        if (mode == 0)
                        {
                            // Mode 0 texel 3 is the transparent slot the hardware blends away.
                            if (bits == 3) continue;
                            int only = bits == 0 ? c0 : bits == 1 ? c1 : Palette(palette, baseIndex + 2);
                            rgba[(y * width + x) * 4 + 0] = (byte)((only >> 16) & 255);
                            rgba[(y * width + x) * 4 + 1] = (byte)((only >> 8) & 255);
                            rgba[(y * width + x) * 4 + 2] = (byte)(only & 255);
                            rgba[(y * width + x) * 4 + 3] = (byte)((only >> 24) & 255);
                            continue;
                        }
                        int colour;
                        if (bits == 0) colour = c0;
                        else if (mode == 1) colour = bits == 1 ? c1 : Blend(c0, c1, 3, 5);
                        else if (mode == 2) colour = bits == 1 ? c1 : bits == 2 ? Palette(palette, baseIndex + 2) : Palette(palette, baseIndex + 3);
                        else colour = bits == 1 ? c1 : Blend(c0, c1, bits == 2 ? 5 : 3, bits == 2 ? 3 : 5);
                        rgba[(y * width + x) * 4 + 0] = (byte)((colour >> 16) & 255);
                        rgba[(y * width + x) * 4 + 1] = (byte)((colour >> 8) & 255);
                        rgba[(y * width + x) * 4 + 2] = (byte)(colour & 255);
                        rgba[(y * width + x) * 4 + 3] = (byte)((colour >> 24) & 255);
                        continue;
                    }
                    default:
                        throw new InvalidDataException("Texture \"" + texture.Name + "\" uses format " + texture.Format + ", which is not decoded (A3I5/A5I3 land with the material pass).");
                }
                int entry = palette != null && index < palette.Length ? palette[index] : 0;
                rgba[(y * width + x) * 4 + 0] = (byte)((entry >> 16) & 255);
                rgba[(y * width + x) * 4 + 1] = (byte)((entry >> 8) & 255);
                rgba[(y * width + x) * 4 + 2] = (byte)(entry & 255);
                rgba[(y * width + x) * 4 + 3] = (byte)(texelAlpha >= 0 ? texelAlpha : (index == 0 ? 0 : 255));
            }
        }
        return rgba;
    }

    static int Palette(int[] palette, int index)
    {
        Need(palette != null, "A compressed texel needs a palette but TEX0 declares none.");
        Need(index >= 0 && index < palette.Length, "Palette index " + index + " is outside the " + palette.Length + " decoded entries.");
        return palette[index];
    }
    static int Blend(int a, int b, int wa, int wb)
    {
        int r = (((a >> 16) & 255) * wa + ((b >> 16) & 255) * wb) / (wa + wb);
        int g = (((a >> 8) & 255) * wa + ((b >> 8) & 255) * wb) / (wa + wb);
        int bl = ((a & 255) * wa + (b & 255) * wb) / (wa + wb);
        return unchecked((int)0xFF000000) | r << 16 | g << 8 | bl;
    }
}
