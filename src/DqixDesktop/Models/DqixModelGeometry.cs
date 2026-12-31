using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Media.Media3D;

public sealed class DqixModelPart
{
    public int MaterialIndex;
    // True when the native SBC render script draws this primitive on an SBC NODE command whose
    // lower visibility bit was 0. The rasterizer and picker skip it; the parent transform is
    // still used for children, so only this node's shapes are hidden.
    // Assigned when several converter geometries/native models are merged into one scene. -1 means the part has
    // no proven native model ordinal (single-model geometries keep the loader's default of a stable ordinal).
    public int ModelIndex = -1;
    public string ModelName;
    public string MaterialName, MaterialTextureName, TexturePath, TextureSHA256, AssetId;
    // Native texture name declared by this material (exact pairing dictionary entry), kept
    // separate from the resolved derived PNG path so the report can state the association.
    // Phase 3: base (rest) texture identity captured at load so per-frame pattern swaps can be restored.
    public string BaseTexturePath, BaseTextureSHA256;
    public string Disposition = "missing-texture", Reason = "No verified source-specific texture binding.";
    public bool HasAlpha;
    public bool HiddenByNodeVisibility;
    // A textureless material resolved to its native diffuse colour (a flat base colour): FlatR/FlatG/FlatB are the
    // DS RGB555 diffuse channels already expanded to 8-bit. NativeAlpha and DoubleSided record the native polygon
    // attributes. Preview opacity and face culling use them as coarse display evidence only (31 = opaque; a part
    // with NativeAlpha below 31 blends; single-sided parts cull back faces); no full DS lighting/blend-mode
    // equivalence is claimed.
    public bool HasFlatColor;
    public int FlatR, FlatG, FlatB;
    public int NativeAlpha = 31;
    // Rest (loaded) native polygon alpha, kept so Rest pose and material-animation-off put back the
    // original value after a colour track has written an animated alpha into NativeAlpha. -1 = not captured.
    public int BaseNativeAlpha = -1;
    public bool DoubleSided;
    // Native texture addressing for parts sampled from the original native texture instead of an
    // expanded atlas. The preview rasterizer applies these flags directly through DqixModelTexture.
    public bool TextureRepeatS, TextureRepeatT, TextureMirrorS, TextureMirrorT;
    // Opt-in area material animation. Defaults preserve the existing model renderer.
    public bool ApplyMaterial;
    public bool ApplyAmbient = false;
    public int MaterialR = 255, MaterialG = 255, MaterialB = 255;
    public int EmissionR, EmissionG, EmissionB;
    // NSBMA ambient/specular (channels 1 and 2) expanded to 8-bit. Ambient tints the diffuse;
    // specular is added like emission (view-independent approximation).
    public int AmbientR = 255, AmbientG = 255, AmbientB = 255;
    public int SpecularR, SpecularG, SpecularB;
    // Phase 3: native material addressing (needed for BTA0 UV SRT). Stored as object to keep this
    // helper compilable without DqixModelResources; cast to DqixModelResources.Addressing where used.
    public object Address;
    public bool HasTextureCoordinates { get { return UV.Count > 0 && UV.Count == Positions.Count; } }
    public List<Point3D> Positions = new List<Point3D>();
    public List<Point> UV = new List<Point>();
    // Phase 3: rest UV snapshot used when applying per-frame material (BTA0) UV SRT. Populated lazily.
    public List<Point> SourceUV = new List<Point>();
    // Phase 3: pattern (BTP0) frame identity resolved for the current frame. Null/empty when no pattern
    // track matches this part or no frame texture could be resolved.
    public string PatternTexture;
    public string PatternPalette;
    public List<int> Indices = new List<int>();
    // Optional authored per-vertex normals, transformed to world space. Empty when the source has none;
    // the rasterizer falls back to the geometric face normal in that case.
    public List<Vector3D> Normals = new List<Vector3D>();
    // Slice 3 optional native identity/palette/provenance copied from the verified NSBMD decode.
    // Defaults mean "not provided"; contract export carries them unchanged.
    public int NativeMaterialIndex = -1;
    public uint NativeDiffuseAmbient, NativeSpecularEmission, NativePolygonAttr, NativeTextureParameters, NativeTextureMask;
    public string NativePaletteName = "";
    public int NativePaletteBase;
    public int NativeDrawOrdinal = -1;
    public int NativeShapeIndex = -1;
    public int NativeNodeIndex = -1;
    public int[] NativeDrawOrdinals = new int[0];
    public int[] NativeShapeIndices = new int[0];
    public int[] NativeNodeIndices = new int[0];
    public int NativeTextureFormat = -1;
    public uint NativeTextureRawParameters;
    public int NativeTextureOriginalWidth, NativeTextureOriginalHeight;
    public int NativeTexturePaletteIndex = -1, NativeTexturePaletteCount;
    public string NativeTextureBank = "";
    public string NativeTextureProvenance = "";
}

public sealed class DqixModelMesh
{
    public string ModelName;
    public List<string> MaterialNames = new List<string>();
    public List<DqixModelPart> Parts = new List<DqixModelPart>();
    // Validated source-space attributes; renderer support is a separate contract.
    public List<Vector3D> SourceNormals = new List<Vector3D>();
    public List<Point3D> SourceColors = new List<Point3D>();
    public int Vertices, Polygons, Joints, NonplanarQuads, ConcaveQuads, SelfIntersectingQuads;
    public double BindResidual;
    public Rect3D Bounds = Rect3D.Empty;
    public int Triangles { get { return Parts.Sum(p => p.Indices.Count) / 3; } }
    public List<DqixModelClip> Clips = new List<DqixModelClip>();
    // Phase 3: material/UV SRT tracks (BTA0) and pattern (BTP0) clips, decoded natively.
    public List<DqixModelMaterialTrack> MaterialTracks = new List<DqixModelMaterialTrack>();
    public List<DqixModelPatternClip> PatternClips = new List<DqixModelPatternClip>();
    // Phase 3: native texture resources for pattern frame resolution. Stored as object to keep this helper
    // compilable without DqixTextureEvidence; cast where used.
    public List<object> NativeResources = new List<object>();
    public Matrix3D InstanceWorld;
    public Point3D[] BindPositions;
    // Native joint names in ordinal order (empty when the source has no skin).
    public List<string> JointNames = new List<string>();
    public int[] JointParent;
    // Native render-script shape count per joint. A joint with shapes is a mesh node; a joint
    // with none is a node only. Null when no native render script was mapped for this mesh.
    public bool[] JointHasMesh;
    public int[] JointShapeCount;
    public Matrix3D[] JointRestLocal;
    public Matrix3D[] JointStaticAbove;
    public Matrix3D[] JointInverseBind;
    public int[] InfluenceCount;
    public int[] InfluenceJoint;
    public double[] InfluenceWeight;
    // Slice 3 optional native scene metadata (declared bounds, counts, palettes, provenance).
    public float[] NativeBounds = new float[0];
    public float NativeUpScale = 1f;
    public int NativeVersion;
    public int NativeVertexCount, NativePolygonCount, NativeQuadCount;
    public bool NativeHasEmbeddedTextures;
    public string NativeSiblingTexture = "";
    public string[] NativePaletteNames = new string[0];
    public int[][] NativePalettes = new int[0][];
    public int NativeTexelBlock, NativePaletteBound, NativePaletteConflict;
    public string NativeProvenance = "";
}

public sealed class DqixModelJointTrack
{
    public int Joint;              // joint ordinal, unique within its clip
    public double[] Times;         // strictly increasing, Times[0] == 0
    public Matrix3D[] Frames;      // Frames.Length == Times.Length, the converter's source samples
}

public sealed class DqixModelClip
{
    public string Name;            // from <animation_clip name="...">
    public double Duration;        // max over tracks of Times[Times.Length - 1]
    public List<DqixModelJointTrack> Tracks = new List<DqixModelJointTrack>();
}

// Phase 3: material/UV SRT animation (NSBTA/BTA0). Channels are the same 5-channel
// fixed-point layout as DqixAreaScenes.MaterialTrack (scaleX, scaleY, rotation, translateX,
// translateY); UV == true means a texture SRT track, false a colour track.
public sealed class DqixModelMaterialTrack
{
    public string ClipName;
    public string Material;
    public int Frames;
    public int[][] Channels;
    public bool UV;
}

// Phase 3: pattern (texture flipbook) animation (NSBTP/BTP0).
public sealed class DqixModelPatternKey
{
    public int Frame;
    public string Texture;   // native texture name for this frame
    public string Palette;   // native palette name for this frame
    // Phase 3: resolved converted-PNG path + hash + UV for this frame's texture (null until resolved).
    public string Path;
    public string TextureSHA256;
    public List<Point> UV;
}

public sealed class DqixModelPatternTrack
{
    public string Material;
    public readonly List<DqixModelPatternKey> Keys = new List<DqixModelPatternKey>();
    public DqixModelPatternKey Sample(int frame)
    {
        if (Keys.Count == 0) return null;
        var key = Keys[0];
        foreach (var next in Keys) { if (next.Frame > frame) break; key = next; }
        return key;
    }
}

public sealed class DqixModelPatternClip
{
    public string Name;
    public int Frames;
    public readonly List<DqixModelPatternTrack> Tracks = new List<DqixModelPatternTrack>();
}

// Restricted to the proven Apicula static dialect. This is not a general COLLADA importer.
public static class DqixModelGeometry
{
    public const string Version = "dqix-animated-dae-10-sbc-node-visibility";
    public static DqixModelMesh Read(string path, CancellationToken token)
    {
        return new Reader(token).Read(path, null, null, null, null);
    }
    // Optional native SBC visibility map: one entry per converter primitive in draw order. It is
    // applied only when the converter primitive count and material-index sequence match the SBC
    // draw list exactly; otherwise the map is ignored so no geometry is hidden on a guess.
    // primitiveShapes/primitiveNodes carry the native draw identity arrays for the same proof.
    public static DqixModelMesh Read(string path, CancellationToken token, bool[] hiddenPrimitives, int[] primitiveMaterials, int[] primitiveShapes = null, int[] primitiveNodes = null)
    {
        return new Reader(token).Read(path, hiddenPrimitives, primitiveMaterials, primitiveShapes, primitiveNodes);
    }
    private sealed class Reader
    {
        readonly CancellationToken token;
        bool extendedBindDialect;
        static readonly XNamespace N = "http://www.collada.org/2005/11/COLLADASchema";
        public Reader(CancellationToken token) { this.token = token; }
        static void Check(bool condition, string error) { if (!condition) throw new InvalidDataException(error); }
        static string A(XElement e, string name)
        {
            Check(e != null && e.Attribute(name) != null, "Missing COLLADA " + name + ".");
            return e.Attribute(name).Value;
        }
        static int I(string s)
        {
            int n;
            Check(Int32.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n >= 0 && n <= 1000000, "Invalid bounded COLLADA index/count.");
            return n;
        }
        double[] Numbers(string text, bool allowNonFinite = false, double bound = 1e8)
        {
            token.ThrowIfCancellationRequested();
            var words = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            Check(words.Length <= 500000, "COLLADA numeric array limit.");
            var numbers = new double[words.Length];
            for (int i = 0; i < words.Length; i++)
            {
                if ((i & 1023) == 0) token.ThrowIfCancellationRequested();
                double v;
                bool finite = Double.TryParse(words[i], NumberStyles.Float, CultureInfo.InvariantCulture, out v) &&
                    !Double.IsNaN(v) && !Double.IsInfinity(v) && Math.Abs(v) < bound;
                if (!finite && allowNonFinite) { numbers[i] = Double.NaN; continue; }
                Check(finite, "Invalid finite COLLADA number.");
                numbers[i] = v;
            }
            return numbers;
        }
        int[] Indices(string text)
        {
            token.ThrowIfCancellationRequested();
            var values = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            Check(values.Length <= 500000, "COLLADA index array limit.");
            return values.Select(I).ToArray();
        }
        static string Ref(string value)
        {
            Check(value.Length > 1 && value[0] == '#' && value.IndexOfAny(new[] { '/', '\\', ':', '%' }) < 0,
                "Only local COLLADA fragment references are allowed.");
            return value.Substring(1);
        }
        Matrix3D Matrix(double[] d, bool bindValidation = false)
        {
            Check(d.Length == 16, "Matrix requires sixteen numbers.");
            bool affine = Math.Abs(d[12]) + Math.Abs(d[13]) + Math.Abs(d[14]) + Math.Abs(d[15] - 1) < 1e-8;
            if (!affine)
            {
                Check(bindValidation, "Projective transforms are unsupported.");
                Check(d[12] == 0 && d[13] == 0 && d[14] == 0 && d[15] > 0,
                    "Only constant-homogeneous bind matrices are supported.");
                extendedBindDialect = true;
            }
            // Apicula prints rows; WPF uses row vectors.
            return new Matrix3D(d[0], d[4], d[8], d[12], d[1], d[5], d[9], d[13],
                d[2], d[6], d[10], d[14], d[3], d[7], d[11], d[15]);
        }
        Matrix3D Local(XElement node, bool bindValidation)
        {
            Matrix3D m = Matrix3D.Identity;
            foreach (var e in node.Elements())
            {
                if (e.Name == N + "matrix") m.Prepend(Matrix(Numbers(e.Value), bindValidation));
                else if (new[] { "translate", "scale", "rotate", "lookat", "skew" }.Contains(e.Name.LocalName))
                    throw new InvalidDataException("Unsupported COLLADA transform: " + e.Name.LocalName);
            }
            return m;
        }
        Matrix3D World(XElement node, bool bindValidation = false)
        {
            Matrix3D m = Matrix3D.Identity; int depth = 0;
            for (var n = node; n != null && n.Name == N + "node"; n = n.Parent)
            {
                Check(++depth <= 64, "COLLADA node depth limit.");
                m.Append(Local(n, bindValidation));
            }
            return m;
        }
        static double Residual(Matrix3D m)
        {
            return new[] { m.M11 - 1, m.M12, m.M13, m.M14, m.M21, m.M22 - 1, m.M23, m.M24,
                m.M31, m.M32, m.M33 - 1, m.M34, m.OffsetX, m.OffsetY, m.OffsetZ, m.M44 - 1 }.Max(v => Math.Abs(v));
        }
        double[] Source(XElement source, int stride, bool allowNonFinite = false, double bound = 1e8)
        {
            Check(source != null && source.Name == N + "source", "Missing numeric geometry source.");
            var array = source.Element(N + "float_array");
            Check(array != null, "Non-numeric geometry source.");
            var data = Numbers(array.Value, allowNonFinite, bound);
            Check(I(A(array, "count")) == data.Length, "Array count mismatch.");
            var common = source.Element(N + "technique_common");
            Check(common != null, "Missing source accessor.");
            var accessor = common.Element(N + "accessor");
            Check(Ref(A(accessor, "source")) == A(array, "id"), "Accessor source mismatch.");
            int actual = accessor.Attribute("stride") == null ? 1 : I(A(accessor, "stride"));
            Check(actual == stride && (long)I(A(accessor, "count")) * stride == data.Length, "Accessor count/stride mismatch.");
            Check(accessor.Attribute("offset") == null || I(A(accessor, "offset")) == 0, "Accessor offsets unsupported.");
            return data;
        }
        static double Turn(Point a, Point b, Point c)
        {
            return (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        }
        static bool OnSegment(Point a, Point b, Point p, double areaTolerance, double lengthTolerance)
        {
            return Math.Abs(Turn(a, b, p)) <= areaTolerance &&
                p.X >= Math.Min(a.X, b.X) - lengthTolerance && p.X <= Math.Max(a.X, b.X) + lengthTolerance &&
                p.Y >= Math.Min(a.Y, b.Y) - lengthTolerance && p.Y <= Math.Max(a.Y, b.Y) + lengthTolerance;
        }
        static bool Intersects(Point a, Point b, Point c, Point d, double areaTolerance, double lengthTolerance)
        {
            double u = Turn(a, b, c), v = Turn(a, b, d), w = Turn(c, d, a), z = Turn(c, d, b);
            return ((u > areaTolerance && v < -areaTolerance || u < -areaTolerance && v > areaTolerance) &&
                (w > areaTolerance && z < -areaTolerance || w < -areaTolerance && z > areaTolerance)) ||
                OnSegment(a, b, c, areaTolerance, lengthTolerance) || OnSegment(a, b, d, areaTolerance, lengthTolerance) ||
                OnSegment(c, d, a, areaTolerance, lengthTolerance) || OnSegment(c, d, b, areaTolerance, lengthTolerance);
        }
        static int[] ConcaveTriangles(Point3D[] p, out bool nonplanar, out bool selfIntersecting)
        {
            selfIntersecting = false;
            Vector3D normal = new Vector3D();
            for (int j = 0; j < 4; j++)
            {
                var candidate = Vector3D.CrossProduct(p[(j + 1) % 4] - p[j], p[(j + 2) % 4] - p[j]);
                if (candidate.LengthSquared > normal.LengthSquared) normal = candidate;
            }
            double extent = p.Max(v => (v - p[0]).Length);
            Check(normal.LengthSquared > 0 && extent > 0, "Degenerate concave quad is unsupported.");
            normal.Normalize();
            nonplanar = p.Any(v => Math.Abs(Vector3D.DotProduct(normal, v - p[0])) > Math.Max(1e-9, extent * 1e-7));
            // A warped quad has no unique planar interior. Use the same source-order fan as other
            // nonplanar quads, rather than inferring a diagonal from an arbitrary 2D projection.
            // This is explicitly a preview approximation, not DS quad rasterization equivalence.
            if (nonplanar) return new[] { 0, 1, 2, 0, 2, 3 };
            int axis = Math.Abs(normal.X) > Math.Abs(normal.Y) ? 0 : 1;
            if (Math.Abs(normal.Z) > (axis == 0 ? Math.Abs(normal.X) : Math.Abs(normal.Y))) axis = 2;
            // Translate before projection so tolerances depend on polygon size, not world origin.
            var q = p.Select(v => v - p[0]).Select(v => axis == 0 ? new Point(v.Y, v.Z) :
                axis == 1 ? new Point(v.X, v.Z) : new Point(v.X, v.Y)).ToArray();
            double areaTolerance = extent * extent * 1e-12, lengthTolerance = extent * 1e-12;
            // The DS quad primitive always splits a quad on its source 0-2 diagonal (DqixModelResources
            // EmitRun primitive 1). A planar self-crossing or edge-touching quad has no interior
            // diagonal; use that native source-order fan instead of guessing another triangulation.
            if (Intersects(q[0], q[1], q[2], q[3], areaTolerance, lengthTolerance) ||
                Intersects(q[1], q[2], q[3], q[0], areaTolerance, lengthTolerance))
            {
                selfIntersecting = true;
                return new[] { 0, 1, 2, 0, 2, 3 };
            }
            double area = Turn(q[0], q[1], q[2]) + Turn(q[0], q[2], q[3]);
            Check(Math.Abs(area) > areaTolerance, "Degenerate concave quad area.");
            double sign = Math.Sign(area);
            if (sign * Turn(q[0], q[1], q[2]) > areaTolerance && sign * Turn(q[0], q[2], q[3]) > areaTolerance)
                return new[] { 0, 1, 2, 0, 2, 3 };
            Check(sign * Turn(q[0], q[1], q[3]) > areaTolerance && sign * Turn(q[1], q[2], q[3]) > areaTolerance,
                "No unambiguous interior diagonal for concave quad.");
            return new[] { 0, 1, 3, 1, 2, 3 };
        }
        public DqixModelMesh Read(string path, bool[] hiddenPrimitives, int[] primitiveMaterials, int[] primitiveShapes, int[] primitiveNodes)
        {
            token.ThrowIfCancellationRequested();
            DqixViewerStartup.NoLinks(path);
            Check(new FileInfo(path).Length <= 8000000, "DAE exceeds eight MB.");
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = 8000000, MaxCharactersFromEntities = 0 };
            XDocument doc;
            using (var reader = XmlReader.Create(path, settings)) doc = XDocument.Load(reader);
            Check(doc.Root != null && doc.Root.Name == N + "COLLADA" && A(doc.Root, "version") == "1.4.1", "Unsupported COLLADA root/version.");
            var all = doc.Descendants().ToArray();
            Check(all.Length <= 30000, "COLLADA element limit.");
            foreach (var e in all)
            {
                token.ThrowIfCancellationRequested();
                Check(e.Ancestors().Count() <= 80 && e.Name.Namespace == N, "Unsupported namespace or XML nesting.");
                foreach (var a in e.Attributes().Where(a => a.Name.LocalName == "url" || a.Name.LocalName == "source" ||
                    (a.Name.LocalName == "target" && e.Name != N + "channel"))) Ref(a.Value);
                if (e.Name == N + "init_from")
                    Check(e.Value.Length <= 128 && e.Value != ".." && e.Value.IndexOfAny(new[] { '/', '\\', ':', '%' }) < 0,
                        "External image paths are unsupported. Converter images are never binding authority.");
            }
            foreach (string feature in new[] { "morph", "instance_node", "polygons", "tristrips", "trifans", "lines", "linestrips", "extra" })
                Check(!all.Any(e => e.Name.LocalName == feature), "Unsupported COLLADA feature: " + feature);
            var axis = doc.Descendants(N + "up_axis").FirstOrDefault();
            var unit = doc.Descendants(N + "unit").FirstOrDefault();
            Check(axis == null || axis.Value == "Y_UP", "Only Y_UP is supported.");
            Check(unit == null || A(unit, "meter") == "1", "Non-unit asset scale is unsupported.");
            var ids = new Dictionary<string, XElement>(StringComparer.Ordinal);
            foreach (var e in all.Where(e => e.Attribute("id") != null))
            {
                string id = A(e, "id"); Check(!ids.ContainsKey(id), "Duplicate COLLADA ID."); ids.Add(id, e);
            }
            Func<string, XElement> resolve = value => { string id = Ref(value); Check(ids.ContainsKey(id), "Unresolved fragment: " + id); return ids[id]; };
            var result = new DqixModelMesh();
            var materials = doc.Descendants(N + "material").ToArray();
            Check(materials.Length <= 128, "Material limit.");
            for (int i = 0; i < materials.Length; i++)
            {
                Check(A(materials[i], "id") == "material" + i, "Unsupported converter material-index mapping.");
                result.MaterialNames.Add(A(materials[i], "name"));
            }
            var geometries = doc.Descendants(N + "geometry").ToArray();
            Check(geometries.Length > 0, "Empty geometry: the converter exported no mesh. This resource has no standalone 3D surface to display.");
            Check(geometries.Length == 1, "Unsupported COLLADA layout: multiple geometries in one file. Expected one converter file per native model.");
            var mesh = geometries[0].Element(N + "mesh"); Check(mesh != null, "Only mesh geometry is supported.");
            Check(mesh.Elements().All(e => new[] { "source", "vertices", "polylist", "triangles" }.Contains(e.Name.LocalName)), "Unsupported mesh primitive.");
            var vertexElements = mesh.Elements(N + "vertices").ToArray();
            Check(vertexElements.Length == 1, "Expected one unambiguous vertices element.");
            var vertices = vertexElements[0];
            var inputs = vertices.Elements(N + "input").ToArray();
            Check(inputs.Length >= 1 && inputs.Length <= 4, "Unsupported shared vertex attribute count.");
            var attributes = new Dictionary<string, double[]>(StringComparer.Ordinal);
            var seenSemantics = new HashSet<string>(StringComparer.Ordinal);
            foreach (var input in inputs)
            {
                string semantic = A(input, "semantic");
                Check(new[] { "POSITION", "TEXCOORD", "NORMAL", "COLOR" }.Contains(semantic),
                    "Unsupported shared vertex attribute: " + semantic);
                Check(seenSemantics.Add(semantic), "Ambiguous duplicate shared vertex attribute: " + semantic);
                Check(input.Attribute("offset") == null && (input.Attribute("set") == null || A(input, "set") == "0"),
                    "Unsupported shared vertex attribute index/set.");
                var parsed = Source(resolve(A(input, "source")), semantic == "TEXCOORD" ? 2 : 3, semantic == "NORMAL");
                // Apicula emits NaN normals for degenerate faces. Normals are optional; drop the
                // whole optional normal set when any value is non-finite instead of rejecting valid
                // positions/UVs. Positions, UVs, colors and all other numeric arrays stay strict.
                if (semantic == "NORMAL" && parsed.Any(v => Double.IsNaN(v) || Double.IsInfinity(v))) continue;
                attributes.Add(semantic, parsed);
            }
            Check(attributes.ContainsKey("POSITION"), "Missing shared POSITION attribute.");
            var positions = attributes["POSITION"];
            var uv = attributes.ContainsKey("TEXCOORD") ? attributes["TEXCOORD"] : null;
            Check(positions.Length > 0 && positions.Length / 3 <= 30000, "Position count mismatch or limit.");
            result.Vertices = positions.Length / 3;
            foreach (var attribute in attributes)
            {
                int stride = attribute.Key == "TEXCOORD" ? 2 : 3;
                Check(attribute.Value.Length / stride == result.Vertices, "Shared " + attribute.Key + " count mismatch.");
            }
            if (attributes.ContainsKey("COLOR"))
            {
                var colors = attributes["COLOR"];
                Check(colors.All(v => v >= 0 && v <= 1), "Shared COLOR outside unit bounds.");
                for (int i = 0; i < result.Vertices; i++)
                    result.SourceColors.Add(new Point3D(colors[i * 3], colors[i * 3 + 1], colors[i * 3 + 2]));
            }
            if (attributes.ContainsKey("NORMAL"))
            {
                var normals = attributes["NORMAL"];
                Check(normals.All(v => v >= -1 && v <= 1), "Shared NORMAL outside signed unit bounds.");
                for (int i = 0; i < result.Vertices; i++)
                    result.SourceNormals.Add(new Vector3D(normals[i * 3], normals[i * 3 + 1], normals[i * 3 + 2]));
            }
            var selectedScene = doc.Root.Element(N + "scene"); Check(selectedScene != null, "Missing active scene.");
            var scene = resolve(A(selectedScene.Element(N + "instance_visual_scene"), "url"));
            Check(scene.Name == N + "visual_scene", "Invalid active scene.");
            result.ModelName = scene.Attribute("name") == null ? "" : A(scene, "name");
            var instances = scene.Descendants().Where(e => e.Name == N + "instance_geometry" || e.Name == N + "instance_controller").ToArray();
            Check(instances.Length == 1 && instances[0].Parent.Name == N + "node", "Only one static geometry instance is supported.");
            var instance = instances[0]; var world = World(instance.Parent); var target = resolve(A(instance, "url"));
            result.InstanceWorld = world;
            var bindPositions = new Point3D[result.Vertices];
            for (int i = 0; i < result.Vertices; i++)
                bindPositions[i] = new Point3D(positions[i * 3], positions[i * 3 + 1], positions[i * 3 + 2]);
            result.BindPositions = bindPositions;
            string[] jointNames = null;
            XElement[] jointNodes = null;
            if (instance.Name == N + "instance_controller")
            {
                Check(target.Name == N + "controller", "Invalid controller.");
                var skin = target.Element(N + "skin");
                Check(skin != null && resolve(A(skin, "source")) == geometries[0], "Unsupported skin target.");
                var shape = skin.Element(N + "bind_shape_matrix");
                Check(shape == null || Residual(Matrix(Numbers(shape.Value))) < 1e-8, "Nonidentity bind shape is unsupported.");
                var joints = skin.Element(N + "joints"); Check(joints != null, "Missing skin joints.");
                var jointInputs = joints.Elements(N + "input").ToArray(); Check(jointInputs.Length == 2, "Unexpected joint inputs.");
                var namesSource = resolve(A(jointInputs.Single(e => A(e, "semantic") == "JOINT"), "source"));
                var namesArray = namesSource.Element(N + "Name_array"); Check(namesArray != null, "Missing joint names.");
                var names = namesArray.Value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                Check(names.Length <= 512 && names.Length == I(A(namesArray, "count")), "Joint count mismatch.");
                // Apicula clamps a zero-scale node matrix to 1e-6, so a neutral inverse-bind
                // matrix can carry values around 1e8 (ev055000900, et1031, ev180001700). Allow a
                // bounded larger finite range only for INV_BIND_MATRIX; the neutral bind residual
                // check below still validates every joint. Geometry/animation keep the 1e8 bound.
                var inverse = Source(resolve(A(jointInputs.Single(e => A(e, "semantic") == "INV_BIND_MATRIX"), "source")), 16, false, 1e12);
                Check(inverse.Length == names.Length * 16, "Inverse-bind count mismatch.");
                jointNames = names;
                result.JointNames.Clear();
                result.JointNames.AddRange(names);
                jointNodes = new XElement[names.Length];
                result.JointParent = new int[names.Length];
                result.JointRestLocal = new Matrix3D[names.Length];
                result.JointStaticAbove = new Matrix3D[names.Length];
                result.JointInverseBind = new Matrix3D[names.Length];
                result.InfluenceCount = new int[result.Vertices];
                result.InfluenceJoint = new int[result.Vertices * 5];
                result.InfluenceWeight = new double[result.Vertices * 5];
                double reverseBindResidual = 0;
                var seenJoints = new HashSet<string>(StringComparer.Ordinal);
                for (int j = 0; j < names.Length; j++)
                {
                    token.ThrowIfCancellationRequested();
                    Check(ids.ContainsKey(names[j]) && ids[names[j]].Name == N + "node" && ids[names[j]].Ancestors().Contains(scene), "Joint outside active scene.");
                    Check(seenJoints.Add(names[j]), "Ambiguous duplicate skin joint.");
                    var jointNode = ids[names[j]];
                    jointNodes[j] = jointNode;
                    // Skeleton metadata can use reciprocal constant homogeneous factors.
                    // Multiply every coefficient; only a fully neutral pair is admitted.
                    result.JointInverseBind[j] = Matrix(inverse.Skip(j * 16).Take(16).ToArray(), true);
                    var jointWorld = World(jointNode, true);
                    var m = result.JointInverseBind[j]; m.Append(jointWorld);
                    var reverse = jointWorld; reverse.Append(result.JointInverseBind[j]);
                    reverseBindResidual = Math.Max(reverseBindResidual, Residual(reverse));
                    result.BindResidual = Math.Max(result.BindResidual, Residual(m));
                    result.JointRestLocal[j] = Local(jointNode, true);
                    // Parent transforms are already available in the scene tree. Recovering them by
                    // inverse(local) * world needlessly fails for tiny scales and singular locals.
                    // Keep the independent neutral-bind validation below; no inverse is fabricated.
                    result.JointStaticAbove[j] = jointNode.Parent != null && jointNode.Parent.Name == N + "node"
                        ? World(jointNode.Parent, true) : Matrix3D.Identity;
                }
                for (int j = 0; j < names.Length; j++)
                {
                    int parent = -1, depth = 0;
                    for (var n = jointNodes[j].Parent; n != null && n.Name == N + "node"; n = n.Parent)
                    {
                        Check(++depth <= 512, "COLLADA joint ancestry depth limit.");
                        int ordinal = parent < 0 && n.Attribute("id") != null ? Array.IndexOf(jointNames, n.Attribute("id").Value) : -1;
                        if (ordinal >= 0) parent = ordinal;
                    }
                    result.JointParent[j] = parent;
                }
                if (extendedBindDialect) result.BindResidual = Math.Max(result.BindResidual, reverseBindResidual);
                Check(result.BindResidual < 0.0002, "Unsupported: non-neutral static skin transform.");
                result.Joints = names.Length;
                var weightsElement = skin.Element(N + "vertex_weights");
                Check(I(A(weightsElement, "count")) == result.Vertices, "Skin vertex count mismatch.");
                var wi = weightsElement.Elements(N + "input").ToArray();
                Check(wi.Length == 2 && A(wi[0], "semantic") == "JOINT" && A(wi[0], "offset") == "0" &&
                    A(wi[1], "semantic") == "WEIGHT" && A(wi[1], "offset") == "1" && resolve(A(wi[0], "source")) == namesSource, "Unsupported skin index layout.");
                var weights = Source(resolve(A(wi[1], "source")), 1);
                Check(weights.All(x => x >= 0 && x <= 1), "Invalid skin weights.");
                var counts = Indices(weightsElement.Element(N + "vcount").Value);
                var indexes = Indices(weightsElement.Element(N + "v").Value);
                Check(counts.Length == result.Vertices, "Skin counts mismatch."); int cursor = 0;
                for (int v = 0; v < counts.Length; v++)
                {
                    int count = counts[v];
                    Check(count > 0 && count <= 5, "Skin influence limit."); double sum = 0;
                    for (int j = 0; j < count; j++)
                    {
                        Check(cursor + 1 < indexes.Length && indexes[cursor] < names.Length && indexes[cursor + 1] < weights.Length, "Skin index bounds.");
                        sum += weights[indexes[cursor + 1]];
                        result.InfluenceJoint[v * 5 + j] = indexes[cursor];
                        result.InfluenceWeight[v * 5 + j] = weights[indexes[cursor + 1]];
                        cursor += 2;
                    }
                    result.InfluenceCount[v] = count;
                    // Phase 4: nonunit skin weights are normalized per vertex instead of rejected. The DS allows
                    // up to 5 influences whose weights need not sum to exactly 1.0 (quantization); normalizing by
                    // the sum keeps the blend stable. A zero or non-finite sum is still rejected.
                    Check(sum > 0 && !double.IsNaN(sum) && !double.IsInfinity(sum), "Unsupported: degenerate skin weights (zero or non-finite sum).");
                    if (Math.Abs(sum - 1.0) > 1e-9)
                    {
                        for (int j = 0; j < count; j++)
                            result.InfluenceWeight[v * 5 + j] /= sum;
                    }
                }
                Check(cursor == indexes.Length, "Trailing skin indices.");
            }
            else Check(target == geometries[0], "Instance geometry mismatch.");
            var materialBindings = instance.Descendants(N + "instance_material").ToArray();
            var primitiveElements = mesh.Elements().Where(e => e.Name == N + "polylist" || e.Name == N + "triangles").ToArray();
            bool useHidden = hiddenPrimitives != null && primitiveMaterials != null &&
                hiddenPrimitives.Length == primitiveElements.Length && primitiveMaterials.Length == primitiveElements.Length;
            if (useHidden)
            {
                for (int p = 0; p < primitiveElements.Length && useHidden; p++)
                {
                    var b = materialBindings.Where(e => A(e, "symbol") == A(primitiveElements[p], "material")).ToArray();
                    if (b.Length != 1) { useHidden = false; break; }
                    int m = Array.IndexOf(materials, resolve(A(b[0], "target")));
                    if (m < 0 || m != primitiveMaterials[p]) useHidden = false;
                }
            }
            bool useDrawIdentity = useHidden && primitiveShapes != null && primitiveNodes != null &&
                primitiveShapes.Length == primitiveElements.Length && primitiveNodes.Length == primitiveElements.Length;
            int primitiveOrdinal = 0;
            foreach (var primitive in primitiveElements)
            {
                token.ThrowIfCancellationRequested();
                var bindings = materialBindings.Where(e => A(e, "symbol") == A(primitive, "material")).ToArray();
                Check(bindings.Length == 1, "Ambiguous geometry material symbol.");
                int material = Array.IndexOf(materials, resolve(A(bindings[0], "target"))); Check(material >= 0, "Invalid material target.");
                bool hiddenByNode = useHidden && hiddenPrimitives[primitiveOrdinal];
                primitiveOrdinal++;
                var pi = primitive.Elements(N + "input").ToArray();
                Check(pi.Length == 1 && A(pi[0], "semantic") == "VERTEX" && A(pi[0], "offset") == "0" &&
                    resolve(A(pi[0], "source")) == vertices, "Split geometry indices are unsupported.");
                var indexes = Indices(primitive.Element(N + "p").Value); int count = I(A(primitive, "count")); Check(count <= 30000, "Polygon limit.");
                var counts = primitive.Name == N + "triangles" ? Enumerable.Repeat(3, count).ToArray() : Indices(primitive.Element(N + "vcount").Value);
                Check(counts.Length == count && counts.Sum(x => (long)x) == indexes.Length, "Primitive index count mismatch.");
                var part = new DqixModelPart { MaterialIndex = material, MaterialName = result.MaterialNames[material], HiddenByNodeVisibility = hiddenByNode };
                if (useDrawIdentity)
                {
                    int draw = primitiveOrdinal - 1;
                    part.NativeMaterialIndex = primitiveMaterials[draw];
                    part.NativeDrawOrdinal = draw;
                    part.NativeShapeIndex = primitiveShapes[draw];
                    part.NativeNodeIndex = primitiveNodes[draw];
                }
                if (uv == null)
                {
                    part.Disposition = "explicit-untextured";
                    part.Reason = "Converted geometry has no TEXCOORD attribute; no UVs are invented.";
                }
                bool hasNormals = attributes.ContainsKey("NORMAL");
                double[] normalData = hasNormals ? attributes["NORMAL"] : null;
                for (int i = 0; i < result.Vertices; i++)
                {
                    var p = world.Transform(new Point3D(positions[i * 3], positions[i * 3 + 1], positions[i * 3 + 2]));
                    Check(new[] { p.X, p.Y, p.Z }.All(v => !Double.IsNaN(v) && !Double.IsInfinity(v) && Math.Abs(v) < 1e8),
                        "Transformed geometry exceeds finite coordinate bounds.");
                    part.Positions.Add(p); result.Bounds.Union(p);
                    if (uv != null) part.UV.Add(new Point(uv[i * 2], 1 - uv[i * 2 + 1]));
                    if (hasNormals)
                    {
                        var n = world.Transform(new Vector3D(normalData[i * 3], normalData[i * 3 + 1], normalData[i * 3 + 2]));
                        part.Normals.Add(n);
                    }
                }
                int cursor = 0;
                foreach (int n in counts)
                {
                    Check(n == 3 || n == 4, "Only triangles and quads are supported.");
                    for (int j = 0; j < n; j++) Check(indexes[cursor + j] >= 0 && indexes[cursor + j] < result.Vertices, "Geometry index out of bounds.");
                    int[] triangulation = null;
                    if (n == 4)
                    {
                        Vector3D normal = Vector3D.CrossProduct(part.Positions[indexes[cursor + 1]] - part.Positions[indexes[cursor]],
                            part.Positions[indexes[cursor + 2]] - part.Positions[indexes[cursor + 1]]);
                        bool concave = false;
                        for (int j = 1; j < 4; j++)
                        {
                            Vector3D a = part.Positions[indexes[cursor + (j + 1) % 4]] - part.Positions[indexes[cursor + j]];
                            Vector3D b = part.Positions[indexes[cursor + (j + 2) % 4]] - part.Positions[indexes[cursor + (j + 1) % 4]];
                            if (Vector3D.DotProduct(normal, Vector3D.CrossProduct(a, b)) < -1e-7) concave = true;
                        }
                        bool nonplanarConcave = false, selfIntersectingConcave = false;
                        if (concave)
                        {
                            triangulation = ConcaveTriangles(Enumerable.Range(0, 4).Select(j => part.Positions[indexes[cursor + j]]).ToArray(), out nonplanarConcave, out selfIntersectingConcave);
                            result.ConcaveQuads++;
                            if (selfIntersectingConcave) result.SelfIntersectingQuads++;
                        }
                        bool nonplanar = nonplanarConcave;
                        if (normal.Length > 1e-8)
                        {
                            normal.Normalize();
                            if (Math.Abs(Vector3D.DotProduct(normal, part.Positions[indexes[cursor + 3]] - part.Positions[indexes[cursor]])) > 0.02) nonplanar = true;
                        }
                        if (nonplanar) result.NonplanarQuads++;
                    }
                    if (triangulation != null)
                        part.Indices.AddRange(triangulation.Select(j => indexes[cursor + j]));
                    else
                        for (int j = 1; j < n - 1; j++) part.Indices.AddRange(new[] { indexes[cursor], indexes[cursor + j], indexes[cursor + j + 1] });
                    cursor += n;
                }
                result.Polygons += count; result.Parts.Add(part);
            }
            long triangleIndices = result.Parts.Sum(p => (long)p.Indices.Count);
            Check(result.Parts.Count > 0 && triangleIndices > 0 && triangleIndices <= 180000, "Empty geometry or triangle limit.");
            result.Parts = result.Parts.GroupBy(p => new { p.MaterialIndex, p.HiddenByNodeVisibility }).Select(group => {
                var p = group.First(); p.Indices = group.SelectMany(x => x.Indices).ToList();
                if (useDrawIdentity)
                {
                    var members = group.ToList();
                    p.NativeDrawOrdinals = members.Select(x => x.NativeDrawOrdinal).ToArray();
                    p.NativeShapeIndices = members.Select(x => x.NativeShapeIndex).ToArray();
                    p.NativeNodeIndices = members.Select(x => x.NativeNodeIndex).ToArray();
                    p.NativeDrawOrdinal = p.NativeDrawOrdinals[0];
                    p.NativeShapeIndex = p.NativeShapeIndices[0];
                    p.NativeNodeIndex = p.NativeNodeIndices[0];
                }
                return p;
            }).ToList();
            var animationLibraries = doc.Descendants(N + "library_animations").ToArray();
            var clipsLibraries = doc.Descendants(N + "library_animation_clips").ToArray();
            Check(animationLibraries.Length <= 1, "Unsupported COLLADA feature: duplicate animation libraries.");
            Check(clipsLibraries.Length <= 1, "Unsupported COLLADA feature: duplicate animation-clip libraries.");
            if (animationLibraries.Length == 0)
            {
                Check(clipsLibraries.Length == 0, "Unsupported COLLADA feature: animation clips without animations.");
            }
            else
            {
                Check(result.InfluenceCount != null, "Unsupported COLLADA feature: animations require a skinned model.");
                Check(clipsLibraries.Length == 1, "Unsupported COLLADA feature: animations without clips.");
                var animations = new Dictionary<string, DqixModelJointTrack>(StringComparer.Ordinal);
                long aggregate = 0;
                var animationElements = animationLibraries[0].Elements().ToArray();
                foreach (var element in animationElements)
                    Check(element.Name == N + "animation", "Unsupported animation library child: " + element.Name.LocalName);
                Check(animationElements.Length >= 1, "Unsupported COLLADA feature: empty animation library.");
                foreach (var animation in animationElements)
                {
                    token.ThrowIfCancellationRequested();
                    var children = animation.Elements().ToArray();
                    Check(children.Length == 5 && children[0].Name == N + "source" && children[1].Name == N + "source" &&
                        children[2].Name == N + "source" && children[3].Name == N + "sampler" && children[4].Name == N + "channel",
                        "Unsupported animation element shape.");
                    var sampler = children[3];
                    var samplerInputs = sampler.Elements(N + "input").ToArray();
                    Check(samplerInputs.Length == 3, "Unsupported animation sampler inputs.");
                    Check(A(samplerInputs[0], "semantic") == "INPUT" && A(samplerInputs[1], "semantic") == "OUTPUT" &&
                        A(samplerInputs[2], "semantic") == "INTERPOLATION", "Unsupported animation sampler semantics.");
                    foreach (var input in samplerInputs)
                    {
                        var interpolationAttribute = input.Attribute("interpolation");
                        Check(interpolationAttribute == null || interpolationAttribute.Value == "LINEAR", "Unsupported animation interpolation.");
                    }
                    var times = Source(resolve(A(samplerInputs[0], "source")), 1);
                    Check(times.Length >= 1 && times.Length <= 3600, "Unsupported animation sample count.");
                    Check(times[0] == 0, "Animation times must be strictly increasing from zero.");
                    for (int k = 1; k < times.Length; k++)
                        Check(times[k] > times[k - 1], "Animation times must be strictly increasing from zero.");
                    var numbers = Source(resolve(A(samplerInputs[1], "source")), 16);
                    Check((long)times.Length * 16 == numbers.Length, "Animation output count mismatch.");
                    var frames = new Matrix3D[times.Length];
                    for (int k = 0; k < times.Length; k++)
                        frames[k] = Matrix(numbers.Skip(k * 16).Take(16).ToArray(), true);
                    var interpolationSource = resolve(A(samplerInputs[2], "source"));
                    var interpolationArray = interpolationSource.Element(N + "Name_array");
                    Check(interpolationArray != null && I(A(interpolationArray, "count")) == times.Length,
                        "Unsupported animation interpolation markers.");
                    var markers = interpolationArray.Value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    Check(markers.Length == times.Length && markers.All(m => m == "LINEAR"), "Unsupported animation interpolation markers.");
                    var channelTarget = A(children[4], "target");
                    if (channelTarget.Length > 0 && channelTarget[0] == '#') channelTarget = channelTarget.Substring(1);
                    int slash = channelTarget.IndexOf('/');
                    Check(slash > 0 && slash == channelTarget.LastIndexOf('/') && channelTarget.Substring(slash) == "/transform",
                        "Unsupported animation channel target.");
                    int jointOrdinal = Array.IndexOf(jointNames, channelTarget.Substring(0, slash));
                    Check(jointOrdinal >= 0, "Animation channel target is not a skin joint in the active scene.");
                    Check(resolve(A(children[4], "source")) == sampler, "Animation channel does not reference its sampler.");
                    aggregate += 16L * times.Length;
                    Check(aggregate <= 4000000, "animation sample limit");
                    animations.Add(A(animation, "id"), new DqixModelJointTrack { Joint = jointOrdinal, Times = times, Frames = frames });
                }
                var clipElements = clipsLibraries[0].Elements().ToArray();
                foreach (var element in clipElements)
                    Check(element.Name == N + "animation_clip", "Unsupported animation-clip library child: " + element.Name.LocalName);
                var referenced = new HashSet<string>(StringComparer.Ordinal);
                foreach (var clipElement in clipElements)
                {
                    token.ThrowIfCancellationRequested();
                    string name = A(clipElement, "name");
                    Check(name.Length >= 1 && name.Length <= 256 && name.All(c => c >= ' ' && c != (char)127), "Invalid animation clip name.");
                    var instanceAnimations = clipElement.Elements().ToArray();
                    Check(instanceAnimations.Length >= 1 && instanceAnimations.All(e => e.Name == N + "instance_animation"),
                        "Unsupported animation clip shape.");
                    var tracks = new List<DqixModelJointTrack>();
                    var clipJoints = new HashSet<int>();
                    double duration = 0;
                    foreach (var instanceAnimation in instanceAnimations)
                    {
                        string animationId = Ref(A(instanceAnimation, "url"));
                        Check(animations.ContainsKey(animationId), "Unresolved animation reference.");
                        Check(referenced.Add(animationId), "Animation referenced by more than one clip.");
                        var track = animations[animationId];
                        Check(clipJoints.Add(track.Joint), "Duplicate joint track in one clip.");
                        tracks.Add(track);
                        if (track.Times[track.Times.Length - 1] > duration) duration = track.Times[track.Times.Length - 1];
                    }
                    var end = clipElement.Attribute("end");
                    if (end != null)
                    {
                        double endValue;
                        Check(Double.TryParse(end.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out endValue) &&
                            !Double.IsNaN(endValue) && !Double.IsInfinity(endValue) && endValue >= 0, "Invalid animation clip end.");
                        Check(Math.Abs(endValue - duration) <= 1e-3, "Animation clip end disagrees with its tracks.");
                    }
                    result.Clips.Add(new DqixModelClip { Name = name, Duration = duration, Tracks = tracks });
                }
                Check(referenced.Count == animations.Count, "Unsupported COLLADA feature: unreferenced animations.");
            }
            token.ThrowIfCancellationRequested(); return result;
        }
    }
}
