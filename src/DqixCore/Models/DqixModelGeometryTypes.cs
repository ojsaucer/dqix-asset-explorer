using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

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
    public List<Vector3> Positions = new List<Vector3>();
    public List<Vector2> UV = new List<Vector2>();
    // Phase 3: rest UV snapshot used when applying per-frame material (BTA0) UV SRT. Populated lazily.
    public List<Vector2> SourceUV = new List<Vector2>();
    // Phase 3: pattern (BTP0) frame identity resolved for the current frame. Null/empty when no pattern
    // track matches this part or no frame texture could be resolved.
    public string PatternTexture;
    public string PatternPalette;
    public List<int> Indices = new List<int>();
    // Optional authored per-vertex normals, transformed to world space. Empty when the source has none;
    // the rasterizer falls back to the geometric face normal in that case.
    public List<Vector3> Normals = new List<Vector3>();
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
    public List<Vector3> SourceNormals = new List<Vector3>();
    public List<Vector3> SourceColors = new List<Vector3>();
    public int Vertices, Polygons, Joints, NonplanarQuads, ConcaveQuads, SelfIntersectingQuads;
    public double BindResidual;
    public DqixModelBounds3 Bounds = DqixModelBounds3.Empty;
    public int Triangles { get { return Parts.Sum(p => p.Indices.Count) / 3; } }
    public List<DqixModelClip> Clips = new List<DqixModelClip>();
    // Phase 3: material/UV SRT tracks (BTA0) and pattern (BTP0) clips, decoded natively.
    public List<DqixModelMaterialTrack> MaterialTracks = new List<DqixModelMaterialTrack>();
    public List<DqixModelPatternClip> PatternClips = new List<DqixModelPatternClip>();
    // Phase 3: native texture resources for pattern frame resolution. Stored as object to keep this helper
    // compilable without DqixTextureEvidence; cast where used.
    public List<object> NativeResources = new List<object>();
    public Matrix4x4 InstanceWorld;
    public Vector3[] BindPositions;
    // Native joint names in ordinal order (empty when the source has no skin).
    public List<string> JointNames = new List<string>();
    public int[] JointParent;
    // Native render-script shape count per joint. A joint with shapes is a mesh node; a joint
    // with none is a node only. Null when no native render script was mapped for this mesh.
    public bool[] JointHasMesh;
    public int[] JointShapeCount;
    public Matrix4x4[] JointRestLocal;
    public Matrix4x4[] JointStaticAbove;
    public Matrix4x4[] JointInverseBind;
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
    public Matrix4x4[] Frames;      // Frames.Length == Times.Length, the converter's source samples
}

public sealed class DqixModelClip
{
    public string Name;            // from <animation_clip name="...">
    public double Duration;        // max over tracks of Times[Times.Length - 1]
    public List<DqixModelJointTrack> Tracks = new List<DqixModelJointTrack>();
}

