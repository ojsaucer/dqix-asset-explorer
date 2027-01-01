using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

// Native NSBMD (BMD0) model reading: dictionaries, nodes, shapes, GXFIFO primitive streams,
// materials with their texture/palette pairing, and the embedded or sibling NSBTX (BTX0) texels.
//
// Layout follows GBATEK's 3D-file pages, scurest/apicula's readers and the DSHack wiki, as
// recorded in docs/workbench/nitro-model-format-notes.md. The parts the literature disagrees on
// are handled the way retail files require and every refusal names the offset it refused, so a
// real file that contradicts this reader is reportable against the image instead of a bare guess.
//
// What this deliberately does not do: emulate the GPU. Values are decoded into plain vertex
// data so a model can be exported (OBJ + MTL + PNG) and rendered by someone else; polygon modes,
// fog and the hardware's culling rules are recorded as material fields, not applied.
public sealed class DqixNsbmdShape
{
    public int Index;
    public string Name;
    public int MaterialIndex = -1;
    public readonly List<float[]> Positions = new List<float[]>();
    public readonly List<float[]> Normals = new List<float[]>();
    public readonly List<float[]> Texcoords = new List<float[]>();
    // Parallel to Texcoords: the decoder initializes absent coordinates to (0,0) for geometry
    // consumers, but an evidence/overlay consumer must distinguish those defaults from a native 0x22 UV command.
    public readonly List<bool> TexcoordPresent = new List<bool>();
    public readonly List<float[]> Colors = new List<float[]>();
    public readonly List<int> Triangles = new List<int>();
    public int PrimitiveCount;
    // GPU MTX_RESTORE/MTX_SCALE inside a shape can switch a primitive to another render
    // matrix-stack slot. The slot expression is snapshotted by the render script draw, and the
    // per-vertex scales are applied after the slot matrix to match the preview geometry.
    public readonly HashSet<int> RestoreSlots = new HashSet<int>();
    public readonly Dictionary<int, DqixSkinExpression> Restored = new Dictionary<int, DqixSkinExpression>();
    public readonly List<int> VertexSlots = new List<int>();
    public readonly List<float[]> VertexScales = new List<float[]>();
}

// The render script's matrix algebra, kept as an expression so the pose can rebuild it from the
// clip: a bone's world matrix, that matrix scaled by the script's up/down scale, or a weighted
// blend of terms with inverse bind matrices (the NODEMIX case). Blends nest in real files.
public abstract class DqixSkinExpression
{
    public abstract double[] Evaluate(DqixNsbmdModel model, double[][] world);
    public abstract void CollectBinds(List<int> into);
    public abstract int Influences { get; }
    public abstract void Describe(StringBuilder text);
}

public sealed class DqixSkinBone : DqixSkinExpression
{
    public int Bone;
    public override double[] Evaluate(DqixNsbmdModel model, double[][] world)
    {
        if (Bone < 0 || Bone >= world.Length) return null;
        return world[Bone];
    }
    public override void CollectBinds(List<int> into) { }
    public override int Influences { get { return 1; } }
    public override void Describe(StringBuilder text) { text.Append("bone ").Append(Bone); }
}

public sealed class DqixSkinScaled : DqixSkinExpression
{
    public DqixSkinExpression Inner;
    public float Scale = 1;
    public override double[] Evaluate(DqixNsbmdModel model, double[][] world)
    {
        double[] inner = Inner == null ? null : Inner.Evaluate(model, world);
        if (inner == null || Scale <= 0) return null;
        double[] scaled = new double[12];
        for (int k = 0; k < 12; k++) scaled[k] = inner[k] * Scale;
        return scaled;
    }
    public override void CollectBinds(List<int> into) { if (Inner != null) Inner.CollectBinds(into); }
    public override int Influences { get { return Inner == null ? 0 : Inner.Influences; } }
    public override void Describe(StringBuilder text)
    {
        text.Append('(');
        if (Inner != null) Inner.Describe(text); else text.Append("none");
        text.Append(" x").Append(Scale.ToString("0.###", CultureInfo.InvariantCulture)).Append(')');
    }
}

public sealed class DqixSkinBlend : DqixSkinExpression
{
    public DqixSkinExpression[] Terms;
    public int[] Binds;
    public float[] Weights;
    public override double[] Evaluate(DqixNsbmdModel model, double[][] world)
    {
        double[] result = new double[12];
        double total = 0;
        for (int i = 0; i < Terms.Length; i++)
        {
            double[] left = Terms[i] == null ? null : Terms[i].Evaluate(model, world);
            int bind = Binds[i];
            if (left == null || bind < 0 || bind >= model.InverseBinds.Count) return null;
            float[] inverse = model.InverseBinds[bind];
            if (inverse == null) return null;
            double[] term = DqixNsbmdSkin.Multiply(left, inverse);
            if (term == null) return null;
            for (int k = 0; k < 12; k++) result[k] += term[k] * Weights[i];
            total += Weights[i];
        }
        if (total <= 0) return null;
        if (Math.Abs(total - 1) > 1e-6) for (int k = 0; k < 12; k++) result[k] /= total;
        return result;
    }
    public override void CollectBinds(List<int> into) { for (int i = 0; i < Binds.Length; i++) into.Add(Binds[i]); for (int i = 0; i < Terms.Length; i++) if (Terms[i] != null) Terms[i].CollectBinds(into); }
    public override int Influences { get { return Terms.Length; } }
    public override void Describe(StringBuilder text)
    {
        text.Append("blend of ").Append(Terms.Length);
        for (int i = 0; i < Terms.Length; i++)
        {
            text.Append(" [");
            if (Terms[i] != null) Terms[i].Describe(text);
            text.Append("/inv ").Append(Binds[i]).Append('=')
                .Append(Weights[i].ToString("0.###", CultureInfo.InvariantCulture)).Append(']');
        }
    }
}

// One mesh draw's bone binding as the render script computed it.
public sealed class DqixNsbmdSkin
{
    public int MeshIndex;
    public DqixSkinExpression Expression;
    public bool Mixed { get { return Expression is DqixSkinBlend; } }
    public int Influences { get { return Expression == null ? 0 : Expression.Influences; } }
    public DqixNsbmdSkin Copy()
    {
        DqixNsbmdSkin copy = new DqixNsbmdSkin();
        copy.MeshIndex = MeshIndex; copy.Expression = Expression;
        return copy;
    }
    public string Describe()
    {
        if (Expression == null) return "unbound";
        StringBuilder text = new StringBuilder();
        Expression.Describe(text);
        return text.ToString();
    }
    public void CollectBinds(List<int> into) { if (Expression != null) Expression.CollectBinds(into); }
    // A 3x4 world matrix times a 3x4 inverse bind matrix; both use a row-major 3x3 followed by a
    // translation, while the stored inverse bind is column-major, hence the [c * 3 + k] indexing.
    public static double[] Multiply(double[] left, float[] inverse)
    {
        double[] result = new double[12];
        for (int r = 0; r < 3; r++)
        {
            for (int c = 0; c < 3; c++)
            {
                double sum = 0;
                for (int k = 0; k < 3; k++) sum += left[r * 3 + k] * inverse[c * 3 + k];
                result[r * 3 + c] = sum;
            }
            double offset = left[9 + r];
            for (int k = 0; k < 3; k++) offset += left[r * 3 + k] * inverse[9 + k];
            result[9 + r] = offset;
        }
        return result;
    }
}

public sealed class DqixNsbmdMaterial
{
    public int Index;
    public string Name;
    public string TextureName;
    public string PaletteName;
    public uint DiffuseAmbient, SpecularEmission, PolygonAttr;
    public uint TextureParameters, TextureMask;
    // Palette base in the material record; it shifts the palette the texture indexes.
    public int PaletteBase;
    public int TextureIndex = -1;
}

public sealed class DqixNsbmdNode
{
    public int Index;
    public string Name;
    public int Parent = -1;
    public int Flags;
    public float[] Translation = new float[] { 0, 0, 0 };
    public float[] Scale = new float[] { 1, 1, 1 };
    public float[] Rotation = new float[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
}

public sealed class DqixNsbmdTexture
{
    public int Index;
    public int BindingCandidateCount;
    public string Name;
    public int Format, Width, Height;
    public int DataOffset;
    public byte[] Rgba;
    // The palette the material asked for (PLTT_BASE) and how many the file offers. A texture with
    // several palettes is one image reused with different colours, so both are kept.
    public int PaletteIndex, PaletteCount;
    // Raw TEXIMAGE_PARAMS and original TEX0 dimensions of the dictionary entry, so a bank texture
    // resolved for the preview runs the same native transform rule as a canonical texture.
    public uint Parameters;
    public int OriginalWidth, OriginalHeight;
    // Provenance of the texels: the container that supplied this image, empty when the model's
    // own TEX0 carried it. Kept on the texture so a report can name the bank per name.
    public string Bank;
    public string ChosenBankIdentity;
    // The rule that chose those texels: "model TEX0", "sibling bank <file>", "area chain <BANK>"
    // or "unique-name fallback". The last one is a name search, not a proved binding, and the app
    // shows it as such.
    public string Provenance;
}

// One SBC shape draw in render-script order. MaterialIndex is the material bound by the last MAT
// command; NodeIndex and Visible come from the NODE command (0x02) that set the current node.
public sealed class DqixNsbmdDraw
{
    public int Ordinal, ShapeIndex, MaterialIndex = -1, NodeIndex = -1;
    public bool Visible = true;
}

public sealed class DqixNsbmdModel
{
    public string Source;
    public int Version;
    public string ModelName;
    public int VertexCount, PolygonCount, TriangleCount, QuadCount;
    public readonly List<DqixNsbmdNode> Nodes = new List<DqixNsbmdNode>();
    public readonly List<DqixNsbmdShape> Shapes = new List<DqixNsbmdShape>();
    public readonly List<DqixNsbmdDraw> RenderDraws = new List<DqixNsbmdDraw>();
    public readonly List<DqixNsbmdMaterial> Materials = new List<DqixNsbmdMaterial>();
    public readonly List<DqixNsbmdTexture> Textures = new List<DqixNsbmdTexture>();
    public readonly List<string> TextureResolutionNotes = new List<string>();
    public readonly List<int[]> Palettes = new List<int[]>();
    // Palette names in the same order as Palettes: a material names the palette it wants, which is
    // how one set of texels carries several colour variants.
    public readonly List<string> PaletteNames = new List<string>();
    public int TexelBlock;
    // Materials that named a non-zero PLTT_BASE (a palette bind) and materials whose palette
    // disagreed with an earlier one for the same texture (first wins, counted, never guessed).
    public int PaletteBound, PaletteConflict;
    public bool HasEmbeddedTextures;
    // Set when the texels came from a sibling NSBTX instead of this file's own TEX0.
    public string SiblingTexture;
    // Skinning: one entry per mesh draw that the render script binds to bones, the inverse bind
    // matrices those draws reference, and how many influences the widest blend has.
    public readonly List<DqixNsbmdSkin> Skins = new List<DqixNsbmdSkin>();
    public readonly List<float[]> InverseBinds = new List<float[]>();
    public int InverseBindOffset, MaxInfluences;
    // Declared bounding box (x/y/z minimum and size, already multiplied by the model scale). A posed
    // mesh should land inside it; it is also what the preview camera frames.
    public readonly float[] Bounds = new float[6];
    public float UpScale = 1;
    public int MixedSkinCount, SingleSkinCount, UnskinnedShapeCount, SkinUnsupported, UnsupportedRenderCommands;
    // First reason a render script could not be resolved; diagnostic only, never used to guess.
    public string SkinFailure;
    public bool FullySkinned { get { return Shapes.Count > 0 && UnskinnedShapeCount == 0 && SkinUnsupported == 0; } }

    public string Describe()
    {
        string text = "BMD0: model \"" + ModelName + "\", " + Nodes.Count + " node(s), " + Shapes.Count + " shape(s)";
        int triangles = 0;
        foreach (DqixNsbmdShape shape in Shapes) triangles += shape.Triangles.Count / 3;
        text += ", " + triangles + " triangle(s), " + Materials.Count + " material(s), " + Textures.Count + " texture(s)";
        if (Textures.Count == 0) text += " (no texture section; bind a sibling NSBTX)";
        else if (!String.IsNullOrEmpty(SiblingTexture)) text += " (texels from sibling " + SiblingTexture + ")";
        if (Palettes.Count > 1) text += ", " + Palettes.Count + " palette(s)";
        if (PaletteBound > 0) text += ", " + PaletteBound + " material palette bind(s)";
        if (Skins.Count > 0 || SkinUnsupported > 0 || UnsupportedRenderCommands > 0)
        {
            text += "; " + Skins.Count + " mesh skin(s), " + MixedSkinCount + " mixed";
            if (MaxInfluences > 1) text += " up to " + MaxInfluences + " influence(s)";
            if (UnskinnedShapeCount > 0) text += ", " + UnskinnedShapeCount + " shape(s) without a draw";
            if (SkinUnsupported > 0) text += ", " + SkinUnsupported + " skin(s) the script could not resolve";
        }
        return text + ".";
    }

    public DqixNsbmdTexture FindTexture(string name)
    {
        if (String.IsNullOrEmpty(name)) return null;
        foreach (DqixNsbmdTexture texture in Textures) if (String.Equals(texture.Name, name, StringComparison.OrdinalIgnoreCase)) return texture;
        return null;
    }
}

