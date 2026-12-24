using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Media.Media3D;
using System.Xml.Linq;

// Stage 1 of the assembled player viewer. It adds the real head parts traced to the
// game's cold-start chara_pd batch (face/head shell d_f004, hair d_h030c + d_h030a.nsbtx)
// on both rigs, poses the chara_pd base with its own standing idle clip (md0201m.nsbca,
// BCFG clip name "stand") and keeps the chara_pc rig in rest pose because chara_pc.gp2
// carries no NSBCA/BCFG members. The cold-start batch also loaded headgear d_m304/p_m304
// (family m, a hat); it is not a head/face/hair part and is left out of the default
// assembly. Head-part identity comes from the archive family rules and the runtime batch;
// attaching the one-bone parts to the rig's head bone is inferred from their bounds being
// modelled around the head origin (the wiki marks head attachment INFERRED).

public sealed class DqixPlayerStage1Part
{
    public string Role = "";        // Face | Hair
    public string Member = "";      // converter-manifest member name
    public string Bone = "head";
    public string Evidence = "";
    public bool AttachmentInferred = true;
    public string TextureMember = "";
    public string TextureName = "";
}

public static class DqixPlayerStage1Catalog
{
    public const string BoneHead = "head";
    public const string RoleFace = "Face";
    public const string RoleHair = "Hair";
    public const string PdFace = "d_f004.nsbmd";
    public const string PcFace = "p_f004.nsbmd";
    public const string PdHair = "d_h030c.nsbmd";
    public const string PcHair = "p_h030c.nsbmd";
    public const string PdHairTextureMember = "d_h030a.nsbtx";
    public const string PcHairTextureMember = "p_h030a.nsbtx";
    public const string PdHairTextureName = "d_h030a_00";
    public const string PcHairTextureName = "p_h030a_00";
    // USA chara_pd.gp2 / chara_pc.gp2 members, measured in the prepared workspace.
    public const string PdHairTextureSHA256 = "f4efd9bee9ade13402096602886b9bbc0d506d524571b0e1a8684163dc5860bb";
    public const string PcHairTextureSHA256 = "a840289651427ad25209938e72dc4d149e29b7fb730a369dea1330b8a2de8f65";
    public const string PdIdleClipMember = "md0201m.nsbca";
    public const string PdIdleConfigMember = "md0201m.bcfg";
    public const string PdIdleClipSHA256 = "e289faba90c994e4b02050749f4e8b8634e46736097043295081e2248e2a013a";
    public const string PdIdleConfigSHA256 = "10a7b72fd70025f9f221aff3886ab5f958855773d553cb5b59cc47f078540e4c";
    public const int PdIdleClipFrames = 8;
    public const int PdIdleClipTracks = 21;
    // Frame 0 of md0201m is the bind/rest key (all rotation entries are the identity pivot);
    // frames 1..6 sway and frame 7 repeats frame 1, so the standing idle pose is frame 1.
    public const int DefaultIdleFrame = 1;
    public const string IdleClipName = "stand";
    public static readonly string[] IdleConfigNames = new string[] { "stand", "stand_cm" };

    static string Rig(string rigId) { return DqixPlayerStage0Catalog.NormalizeRig(rigId); }

    static string FaceEvidence(string rigId)
    {
        return "face family f (d_f004/p_f004; 24 exact d_/p_ pairs in the manifests); one-bone mesh modelled around the head origin (pd bounds x -3.16..3.16, y -0.93..3.69, z -2.98..2.60; the body d_b090 ends at the neck y 17.03 while the head bone is at y 17.12). The chara_pd cold-start runtime batch (frame 1659) loaded d_f004.nsbmd with the dressed figure. Identity: face = the head shell. Attachment to bone head is inferred.";
    }
    static string HairEvidence(string rigId)
    {
        return "hair family h (d_h030c/p_h030c; 121 exact d_/p_ pairs); material d_h030a_00/p_h030a_00, one-bone mesh; pd bounds x -3.46..3.46, y -0.72..4.19, mine 120 verts vs pc 44 verts. The chara_pd cold-start runtime batch loaded d_h030c.nsbmd with d_h030a.nsbtx (texture d_h030a_00 64x64, 1 palette; p_h030a.nsbtx texture p_h030a_00 32x32). Attachment to bone head is inferred.";
    }

    public static List<DqixPlayerStage1Part> HeadParts(string rigId)
    {
        string rig = Rig(rigId);
        bool pd = rig == DqixPlayerStage0Catalog.RigPd;
        List<DqixPlayerStage1Part> parts = new List<DqixPlayerStage1Part>();
        parts.Add(new DqixPlayerStage1Part
        {
            Role = RoleFace, Member = pd ? PdFace : PcFace, Bone = BoneHead,
            Evidence = FaceEvidence(rig), AttachmentInferred = true
        });
        parts.Add(new DqixPlayerStage1Part
        {
            Role = RoleHair, Member = pd ? PdHair : PcHair, Bone = BoneHead,
            Evidence = HairEvidence(rig), AttachmentInferred = true,
            TextureMember = pd ? PdHairTextureMember : PcHairTextureMember,
            TextureName = pd ? PdHairTextureName : PcHairTextureName
        });
        return parts;
    }

    public static string[] HeadMembers(string rigId)
    {
        List<DqixPlayerStage1Part> parts = HeadParts(rigId);
        string[] names = new string[parts.Count];
        for (int i = 0; i < parts.Count; i++) names[i] = parts[i].Member;
        return names;
    }

    public static string HairTextureMember(string rigId) { return Rig(rigId) == DqixPlayerStage0Catalog.RigPd ? PdHairTextureMember : PcHairTextureMember; }
    public static string HairTextureName(string rigId) { return Rig(rigId) == DqixPlayerStage0Catalog.RigPd ? PdHairTextureName : PcHairTextureName; }
    public static string HairTextureSHA256(string rigId) { return Rig(rigId) == DqixPlayerStage0Catalog.RigPd ? PdHairTextureSHA256 : PcHairTextureSHA256; }

    public static string PoseMode(string rigId) { return Rig(rigId) == DqixPlayerStage0Catalog.RigPd ? "Idle" : "Rest"; }

    public static string PoseNote(string rigId)
    {
        if (Rig(rigId) == DqixPlayerStage0Catalog.RigPd)
            return "chara_pd's own standing idle clip md0201m.nsbca (md0201m.bcfg names stand,stand_cm; 8 frames, 21 tracks), sampled at frame " + DefaultIdleFrame + " (frame 0 is the rest/bind key).";
        return "chara_pc stays in rest pose: chara_pc.gp2 carries 0 NSBCA and 0 BCFG members, so no proven chara_pc idle clip exists.";
    }
}

// Reads the native joint names the converter preserved on DAE joint nodes. The importer
// renames joints joint0..N; the DAE node id carries the ordinal and the name attribute
// carries the native rig bone name (root, waist, chest, arm1L, head, ...).
public static class DqixPlayerStage1Dae
{
    public static string[] JointNativeNames(string daePath, int expectedJoints)
    {
        if (String.IsNullOrEmpty(daePath) || !File.Exists(daePath)) throw new FileNotFoundException("Stage 1 DAE file not found.", daePath ?? "");
        if (expectedJoints < 1 || expectedJoints > 256) throw new InvalidDataException("Stage 1 DAE joint count " + expectedJoints + " is outside 1..256.");
        XDocument doc = XDocument.Load(daePath);
        XNamespace ns = "http://www.collada.org/2005/11/COLLADASchema";
        XElement visual = doc.Root == null ? null : doc.Root.Element(ns + "library_visual_scenes");
        if (visual == null) throw new InvalidDataException("DAE " + Path.GetFileName(daePath) + " has no visual scene.");
        string[] names = new string[expectedJoints];
        int seen = 0;
        foreach (XElement node in visual.Descendants(ns + "node"))
        {
            string type = node.Attribute("type") == null ? "" : node.Attribute("type").Value;
            if (!String.Equals(type, "JOINT", StringComparison.Ordinal)) continue;
            string id = node.Attribute("id") == null ? "" : node.Attribute("id").Value;
            string name = node.Attribute("name") == null ? "" : node.Attribute("name").Value;
            if (!id.StartsWith("joint", StringComparison.Ordinal)) throw new InvalidDataException("DAE joint id \"" + id + "\" is not joint<N>.");
            int index;
            if (!Int32.TryParse(id.Substring(5), NumberStyles.None, CultureInfo.InvariantCulture, out index) || index < 0 || index >= expectedJoints)
                throw new InvalidDataException("DAE joint id \"" + id + "\" is outside 0.." + (expectedJoints - 1) + ".");
            if (names[index] != null) throw new InvalidDataException("DAE joint id \"" + id + "\" appears twice.");
            if (String.IsNullOrEmpty(name)) throw new InvalidDataException("DAE joint id \"" + id + "\" has no native name.");
            names[index] = name;
            seen++;
        }
        if (seen != expectedJoints) throw new InvalidDataException("DAE " + Path.GetFileName(daePath) + " carries " + seen + " JOINT node(s); expected " + expectedJoints + ".");
        for (int i = 0; i < names.Length; i++) if (names[i] == null) throw new InvalidDataException("DAE joint " + i + " is missing.");
        return names;
    }
}

public sealed class DqixPlayerStage1Pose
{
    public string RigId = "";
    public string Mode = "";        // Idle | Rest
    public string ClipMember = "";
    public string ClipName = "";
    public int Frame;
    public int Frames;
    public string Note = "";
    public string Evidence = "";
}

// Pose math shared by the skinned base meshes and the rigid attachments. The NSBCA
// rotation matrices from DqixNsbcaAnimation are row-major (DqixModelPoseBuilder layout);
// MatrixFromTRS converts them to the WPF row-vector matrix the DAE/mesh code uses, the
// same layout DqixNativeBoneRig.FromModel builds for native NSBMD nodes.
public static class DqixPlayerStage1Animator
{
    public const double FrameRate = 60.0;
    static readonly float[] Identity = new float[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 };

    public static int ClampFrame(DqixNsbcaAnimation clip, int frame)
    {
        if (clip == null) throw new ArgumentNullException("clip");
        if (clip.Frames < 1) throw new InvalidDataException("BCA0 clip \"" + clip.Name + "\" has no frames.");
        int at = frame;
        if (at < 0) at = 0;
        if (at >= clip.Frames) at = clip.Frames - 1;
        return at;
    }

    public static Matrix3D MatrixFromTRS(float[] rotation, double sx, double sy, double sz, double tx, double ty, double tz)
    {
        if (rotation == null || rotation.Length != 9) throw new InvalidDataException("A 3x3 rotation matrix requires nine values.");
        return new Matrix3D(
            rotation[0] * sx, rotation[3] * sx, rotation[6] * sx, 0,
            rotation[1] * sy, rotation[4] * sy, rotation[7] * sy, 0,
            rotation[2] * sz, rotation[5] * sz, rotation[8] * sz, 0,
            tx, ty, tz, 1);
    }

    static double Channel(double[] values, int at, string what, int trackIndex)
    {
        if (values == null || at < 0 || at >= values.Length)
            throw new InvalidDataException("BCA0 track " + trackIndex + " has no " + what + " sample at frame " + at + ".");
        return values[at];
    }

    static DqixNsbcaTrack[] TracksByTarget(DqixNsbcaAnimation clip, int nodeCount)
    {
        DqixNsbcaTrack[] tracks = new DqixNsbcaTrack[nodeCount];
        if (clip == null) return tracks;
        foreach (DqixNsbcaTrack track in clip.Tracks)
        {
            if (track == null) continue;
            if (track.Target < 0 || track.Target >= nodeCount)
                throw new InvalidDataException("BCA0 track " + track.Index + " targets node " + track.Target + " outside the rig's " + nodeCount + " node(s).");
            if (tracks[track.Target] == null) tracks[track.Target] = track;
        }
        return tracks;
    }

    static int NodeIndex(DqixNsbmdModel rigModel, string jointName)
    {
        int found = -1;
        for (int i = 0; i < rigModel.Nodes.Count; i++)
        {
            if (rigModel.Nodes[i] != null && String.Equals(rigModel.Nodes[i].Name, jointName, StringComparison.Ordinal))
            {
                if (found >= 0) throw new InvalidDataException("Native rig \"" + rigModel.ModelName + "\" has more than one node named \"" + jointName + "\".");
                found = i;
            }
        }
        if (found < 0) throw new InvalidDataException("Native rig \"" + rigModel.ModelName + "\" has no node named \"" + jointName + "\" for the DAE joint.");
        return found;
    }

    public static Matrix3D[] NativeLocalFrames(DqixNsbmdModel model, DqixNsbcaAnimation clip, int frame)
    {
        if (model == null) throw new ArgumentNullException("model");
        if (model.Nodes == null || model.Nodes.Count == 0) throw new InvalidDataException("A native rig with nodes is required to pose.");
        int count = model.Nodes.Count;
        int at = clip == null ? 0 : ClampFrame(clip, frame);
        DqixNsbcaTrack[] tracks = TracksByTarget(clip, count);
        Matrix3D[] local = new Matrix3D[count];
        for (int i = 0; i < count; i++)
        {
            DqixNsbmdNode node = model.Nodes[i];
            if (node == null) throw new InvalidDataException("Native rig node " + i + " is missing.");
            if (node.Index != i) throw new InvalidDataException("Native rig node " + i + " reports index " + node.Index + ".");
            float[] rotation = node.Rotation;
            if (rotation == null || rotation.Length != 9) throw new InvalidDataException("Native rig node \"" + node.Name + "\" has no 3x3 rotation.");
            double sx = node.Scale[0], sy = node.Scale[1], sz = node.Scale[2];
            double tx = node.Translation[0], ty = node.Translation[1], tz = node.Translation[2];
            DqixNsbcaTrack track = tracks[i];
            if (track != null)
            {
                if (track.HasTranslation)
                {
                    tx = Channel(track.TranslationX, at, "translationX", track.Index);
                    ty = Channel(track.TranslationY, at, "translationY", track.Index);
                    tz = Channel(track.TranslationZ, at, "translationZ", track.Index);
                }
                if (track.HasRotation)
                {
                    float[] matrix = clip.RotationAt(at, track.Index);
                    if (matrix == null || matrix.Length != 9)
                        throw new InvalidDataException("BCA0 track " + track.Index + " rotation index at frame " + at + " is outside the clip's matrix table.");
                    rotation = matrix;
                }
                if (track.HasScale)
                {
                    sx = Channel(track.ScaleX, at, "scaleX", track.Index);
                    sy = Channel(track.ScaleY, at, "scaleY", track.Index);
                    sz = Channel(track.ScaleZ, at, "scaleZ", track.Index);
                }
            }
            local[i] = MatrixFromTRS(rotation, sx, sy, sz, tx, ty, tz);
        }
        return local;
    }

    static Matrix3D[] ComposeWorlds(int[] parents, Matrix3D[] locals, string what)
    {
        Matrix3D[] world = new Matrix3D[locals.Length];
        for (int i = 0; i < locals.Length; i++)
        {
            int parent = parents[i];
            // Native NSBMD roots carry parent 0 (themselves); DAE roots carry -1.
            if (parent < 0 || parent == i) { world[i] = locals[i]; continue; }
            if (parent > i) throw new InvalidDataException(what + " node " + i + " has parent " + parent + " after it; the skeleton cannot be composed.");
            Matrix3D w = locals[i];
            w.Append(world[parent]);
            world[i] = w;
        }
        return world;
    }

    public static Matrix3D[] NativeWorlds(DqixNsbmdModel model, DqixNsbcaAnimation clip, int frame)
    {
        Matrix3D[] locals = NativeLocalFrames(model, clip, frame);
        int[] parents = new int[model.Nodes.Count];
        for (int i = 0; i < parents.Length; i++) parents[i] = model.Nodes[i].Parent;
        return ComposeWorlds(parents, locals, "Native rig");
    }

    // Local frame for every DAE joint at one clip frame. Rest transform comes from the
    // DAE's own JointRestLocal (near-translation for the converted joints, with quantized
    // tiny leg rotations); channels the clip carries for the joint's native bone override
    // translation, rotation and scale.
    public static Matrix3D[] DaeLocalFrames(DqixModelMesh mesh, IList<string> daeJointNames, DqixNsbmdModel rigModel, DqixNsbcaAnimation clip, int frame)
    {
        if (mesh == null) throw new ArgumentNullException("mesh");
        if (rigModel == null) throw new ArgumentNullException("rigModel");
        if (clip == null) throw new ArgumentNullException("clip");
        if (mesh.JointParent == null || mesh.JointRestLocal == null || mesh.JointRestLocal.Length != mesh.JointParent.Length)
            throw new InvalidDataException("DAE mesh has no complete joint skeleton.");
        int joints = mesh.JointParent.Length;
        if (daeJointNames == null || daeJointNames.Count != joints)
            throw new InvalidDataException("DAE joint native-name list has " + (daeJointNames == null ? 0 : daeJointNames.Count) + " entry/entries; the mesh carries " + joints + " joint(s).");
        int at = ClampFrame(clip, frame);
        DqixNsbcaTrack[] tracks = TracksByTarget(clip, rigModel.Nodes.Count);
        Matrix3D[] local = new Matrix3D[joints];
        for (int j = 0; j < joints; j++)
        {
            Matrix3D rest = mesh.JointRestLocal[j];
            float[] rotation;
            double sx, sy, sz;
            DecomposeRest(rest, j, daeJointNames[j], out rotation, out sx, out sy, out sz);
            double tx = rest.OffsetX, ty = rest.OffsetY, tz = rest.OffsetZ;
            int rigIndex = NodeIndex(rigModel, daeJointNames[j]);
            DqixNsbcaTrack track = tracks[rigIndex];
            if (track != null)
            {
                if (track.HasTranslation)
                {
                    tx = Channel(track.TranslationX, at, "translationX", track.Index);
                    ty = Channel(track.TranslationY, at, "translationY", track.Index);
                    tz = Channel(track.TranslationZ, at, "translationZ", track.Index);
                }
                if (track.HasRotation)
                {
                    float[] matrix = clip.RotationAt(at, track.Index);
                    if (matrix == null || matrix.Length != 9)
                        throw new InvalidDataException("BCA0 track " + track.Index + " rotation index at frame " + at + " is outside the clip's matrix table.");
                    rotation = matrix;
                }
                if (track.HasScale)
                {
                    sx = Channel(track.ScaleX, at, "scaleX", track.Index);
                    sy = Channel(track.ScaleY, at, "scaleY", track.Index);
                    sz = Channel(track.ScaleZ, at, "scaleZ", track.Index);
                }
            }
            local[j] = MatrixFromTRS(rotation, sx, sy, sz, tx, ty, tz);
        }
        return local;
    }

    // Splits a DAE joint rest matrix into the column-vector rotation, per-axis scale and
    // translation that MatrixFromTRS consumes. Rejects a perspective or mirrored joint.
    static void DecomposeRest(Matrix3D rest, int joint, string jointName, out float[] rotation, out double sx, out double sy, out double sz)
    {
        if (Math.Abs(rest.M14) > 1e-6 || Math.Abs(rest.M24) > 1e-6 || Math.Abs(rest.M34) > 1e-6 || Math.Abs(rest.M44 - 1) > 1e-6)
            throw new InvalidDataException("DAE joint " + joint + " (" + jointName + ") has a perspective rest transform; Stage 1 supports affine rest joints.");
        sx = Math.Sqrt(rest.M11 * rest.M11 + rest.M12 * rest.M12 + rest.M13 * rest.M13);
        sy = Math.Sqrt(rest.M21 * rest.M21 + rest.M22 * rest.M22 + rest.M23 * rest.M23);
        sz = Math.Sqrt(rest.M31 * rest.M31 + rest.M32 * rest.M32 + rest.M33 * rest.M33);
        if (sx <= 1e-6 || sy <= 1e-6 || sz <= 1e-6)
            throw new InvalidDataException("DAE joint " + joint + " (" + jointName + ") has a collapsed rest axis; Stage 1 supports non-degenerate rest joints.");
        rotation = new float[9];
        rotation[0] = (float)(rest.M11 / sx); rotation[3] = (float)(rest.M12 / sx); rotation[6] = (float)(rest.M13 / sx);
        rotation[1] = (float)(rest.M21 / sy); rotation[4] = (float)(rest.M22 / sy); rotation[7] = (float)(rest.M23 / sy);
        rotation[2] = (float)(rest.M31 / sz); rotation[5] = (float)(rest.M32 / sz); rotation[8] = (float)(rest.M33 / sz);
        double[] r = new double[9];
        for (int k = 0; k < 9; k++) r[k] = rotation[k];
        double dot01 = r[0] * r[3] + r[1] * r[4] + r[2] * r[5];
        double dot02 = r[0] * r[6] + r[1] * r[7] + r[2] * r[8];
        double dot12 = r[3] * r[6] + r[4] * r[7] + r[5] * r[8];
        double det = r[0] * (r[4] * r[8] - r[5] * r[7]) - r[3] * (r[1] * r[8] - r[2] * r[7]) + r[6] * (r[1] * r[5] - r[2] * r[4]);
        if (Math.Abs(dot01) > 1e-4 || Math.Abs(dot02) > 1e-4 || Math.Abs(dot12) > 1e-4 || Math.Abs(det - 1) > 1e-4)
            throw new InvalidDataException("DAE joint " + joint + " (" + jointName + ") has a rest rotation that is not a proper orthonormal basis; Stage 1 supports rotation, scale and translation rest joints.");
    }

    public static DqixModelClip DaeClip(DqixModelMesh mesh, IList<string> daeJointNames, DqixNsbmdModel rigModel, DqixNsbcaAnimation clip, int frame)
    {
        Matrix3D[] locals = DaeLocalFrames(mesh, daeJointNames, rigModel, clip, frame);
        DqixModelClip built = new DqixModelClip();
        built.Name = "stage1-" + clip.Name + "-f" + ClampFrame(clip, frame).ToString(CultureInfo.InvariantCulture);
        built.Duration = 0;
        for (int j = 0; j < locals.Length; j++)
        {
            DqixModelJointTrack track = new DqixModelJointTrack();
            track.Joint = j;
            track.Times = new double[] { 0 };
            track.Frames = new Matrix3D[] { locals[j] };
            built.Tracks.Add(track);
        }
        return built;
    }

    public static Matrix3D[] DaeWorlds(DqixModelMesh mesh, IList<string> daeJointNames, DqixNsbmdModel rigModel, DqixNsbcaAnimation clip, int frame)
    {
        Matrix3D[] locals = DaeLocalFrames(mesh, daeJointNames, rigModel, clip, frame);
        Matrix3D[] world = ComposeWorlds(mesh.JointParent, locals, "DAE joint");
        // The DAE root may carry a static transform above the skeleton (the stage-of-origin placement).
        if (mesh.JointStaticAbove != null && mesh.JointStaticAbove.Length == mesh.JointParent.Length)
        {
            for (int j = 0; j < world.Length; j++)
            {
                if (mesh.JointParent[j] < 0 && !mesh.JointStaticAbove[j].IsIdentity) world[j].Append(mesh.JointStaticAbove[j]);
            }
        }
        return world;
    }

    // Poses one DAE mesh at one clip frame through the existing tested skinning path.
    public static void PoseDae(DqixModelMesh mesh, IList<string> daeJointNames, DqixNsbmdModel rigModel, DqixNsbcaAnimation clip, int frame)
    {
        if (!DqixModelSkin.Supported(mesh)) throw new InvalidDataException("DAE mesh is not skinnable; no posed geometry is produced.");
        DqixModelClip built = DaeClip(mesh, daeJointNames, rigModel, clip, frame);
        mesh.Clips.Add(built);
        try { DqixModelSkin.Pose(mesh, mesh.Clips.Count - 1, 0.0, false); }
        finally { mesh.Clips.RemoveAt(mesh.Clips.Count - 1); }
    }
}

public sealed class DqixPlayerStage1HairTexture
{
    public string RigId = "";
    public string Member = "";
    public string MemberSHA256 = "";
    public string TextureName = "";
    public string PngPath = "";
    public string PngSHA256 = "";
    public int Width, Height, Palettes;
    public string Evidence = "";
}

public static class DqixPlayerStage1HairTextureLoader
{
    public static DqixPlayerStage1HairTexture Load(string rigId, byte[] nsbtxBytes, string memberName, string expectedMemberSHA256, string expectedTextureName)
    {
        if (nsbtxBytes == null || nsbtxBytes.Length == 0) throw new InvalidDataException("Hair NSBTX member " + memberName + " is empty.");
        if (String.IsNullOrEmpty(expectedTextureName)) throw new ArgumentException("A hair texture name is required.", "expectedTextureName");
        string memberSha = DqixWeaponPositionTable.Sha256Hex(nsbtxBytes);
        if (!String.IsNullOrEmpty(expectedMemberSHA256) && !String.Equals(memberSha, expectedMemberSHA256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Hair NSBTX member " + memberName + " SHA-256 " + memberSha + " does not match the pinned ROM value " + expectedMemberSHA256 + ".");
        long stamp = Stamp(memberSha);
        DqixNsbtxBankCache.Parsed parsed = DqixNsbtxBankCache.ParsedFor(nsbtxBytes, memberName, stamp);
        DqixNsbmdTexture template = parsed.Find(expectedTextureName);
        if (template == null) throw new InvalidDataException("Hair NSBTX member " + memberName + " carries no texture named " + expectedTextureName + ".");
        if (parsed.Palettes == null || parsed.Palettes.Count == 0) throw new InvalidDataException("Hair NSBTX member " + memberName + " carries no palette for " + expectedTextureName + ".");
        byte[] rgba = DqixNsbtxBankCache.Decode(parsed, template, 0);
        if (rgba == null || rgba.Length != template.Width * template.Height * 4)
            throw new InvalidDataException("Hair texture " + expectedTextureName + " did not decode to " + template.Width + "x" + template.Height + " RGBA.");
        byte[] png = DqixNsbmdExport.PngBytes(rgba, template.Width, template.Height);
        string directory = Path.Combine(Path.Combine(Path.GetTempPath(), "dqix-player-stage1"), memberSha.Substring(0, 16));
        Directory.CreateDirectory(directory);
        string pngPath = Path.Combine(directory, expectedTextureName + ".png");
        bool write = true;
        if (File.Exists(pngPath))
        {
            try { write = !SameBytes(File.ReadAllBytes(pngPath), png); }
            catch (IOException) { write = true; }
        }
        if (write) File.WriteAllBytes(pngPath, png);
        DqixPlayerStage1HairTexture texture = new DqixPlayerStage1HairTexture();
        texture.RigId = rigId; texture.Member = memberName; texture.MemberSHA256 = memberSha;
        texture.TextureName = template.Name ?? expectedTextureName;
        texture.PngPath = pngPath; texture.PngSHA256 = DqixWeaponPositionTable.Sha256Hex(png);
        texture.Width = template.Width; texture.Height = template.Height; texture.Palettes = parsed.Palettes.Count;
        texture.Evidence = String.Format(CultureInfo.InvariantCulture,
            "hair texture {0} ({1}x{2}, palette 0 of {3}, NSBTX format {4}) decoded from native member {5} (SHA-256 {6}); DAE material {0} declares no image file, so the NSBTX texels are the texture source.",
            texture.TextureName, texture.Width, texture.Height, texture.Palettes, template.Format, memberName, memberSha);
        return texture;
    }

    static long Stamp(string memberSha)
    {
        // A nonzero numeric identity for the bank-cache key, derived from the member hash.
        long value = 0;
        for (int i = 0; i < 16; i++)
        {
            int digit = memberSha[i] <= '9' ? memberSha[i] - '0' : (memberSha[i] | 32) - 'a' + 10;
            value = (value << 4) | (uint)digit;
        }
        return value == 0 ? 1 : value;
    }

    static bool SameBytes(byte[] left, byte[] right)
    {
        if (left == null || right == null || left.Length != right.Length) return false;
        for (int i = 0; i < left.Length; i++) if (left[i] != right[i]) return false;
        return true;
    }

    public static void Bind(DqixModelMesh mesh, DqixPlayerStage1HairTexture texture)
    {
        if (mesh == null) throw new ArgumentNullException("mesh");
        if (texture == null) throw new ArgumentNullException("texture");
        if (mesh.Parts == null || mesh.Parts.Count == 0) throw new InvalidDataException("Hair mesh has no parts.");
        int bound = 0;
        foreach (DqixModelPart part in mesh.Parts)
        {
            if (part == null) continue;
            if (!String.Equals(part.MaterialName ?? "", texture.TextureName, StringComparison.OrdinalIgnoreCase)) continue;
            part.TexturePath = texture.PngPath;
            part.BaseTexturePath = texture.PngPath;
            part.TextureSHA256 = texture.PngSHA256;
            part.BaseTextureSHA256 = texture.PngSHA256;
            part.Disposition = "stage1-nsbtx-texture";
            part.Reason = texture.Evidence;
            bound++;
        }
        if (bound == 0) throw new InvalidDataException("Hair mesh has no material named " + texture.TextureName + "; the decoded NSBTX texture could not be bound.");
    }
}

public sealed class DqixPlayerStage1Assets
{
    public string PdArchivePath = "", PcArchivePath = "";
    public string PdArchiveSHA256 = "", PcArchiveSHA256 = "";
    public int PdMembers, PcMembers, PdClips, PdBcfgs, PcClips, PcBcfgs;
    public DqixNsbcaAnimation IdleClip;
    public string IdleClipSHA256 = "", IdleConfigSHA256 = "";
    public int IdleFrames, IdleTracks;
    public string[] IdleConfigNames = new string[0];
    public string IdleEvidence = "", PcEvidence = "";
    public DqixPlayerStage1HairTexture PdHair, PcHair;

    public DqixPlayerStage1HairTexture HairFor(string rigId)
    {
        string rig = DqixPlayerStage0Catalog.NormalizeRig(rigId);
        DqixPlayerStage1HairTexture texture = rig == DqixPlayerStage0Catalog.RigPd ? PdHair : PcHair;
        if (texture == null) throw new InvalidDataException("No hair NSBTX texture is loaded for " + rig + ".");
        return texture;
    }

    static string Sha256(byte[] bytes) { return DqixWeaponPositionTable.Sha256Hex(bytes); }

    static bool HasName(IList<string> names, string wanted)
    {
        foreach (string name in names) if (String.Equals(name, wanted, StringComparison.Ordinal)) return true;
        return false;
    }

    static int CountSuffix(IList<string> names, string suffix)
    {
        int count = 0;
        foreach (string name in names) if (!String.IsNullOrEmpty(name) && name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) count++;
        return count;
    }

    static byte[] Extract(byte[] archiveBytes, string memberName, string archiveLabel)
    {
        int size;
        byte[] data = DqixGp2Extractor.ExtractFileFromGp2(archiveBytes, memberName, out size);
        if (data == null || data.Length == 0 || data.Length != size)
            throw new InvalidDataException("GP2 archive " + archiveLabel + " did not extract member " + memberName + ".");
        return data;
    }

    static void VerifyMember(string archiveLabel, string memberName, byte[] data, string expectedSHA256)
    {
        string actual = Sha256(data);
        if (!String.Equals(actual, expectedSHA256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Member " + archiveLabel + "/" + memberName + " SHA-256 " + actual + " does not match the pinned ROM value " + expectedSHA256 + ".");
    }

    public static DqixPlayerStage1Assets Load(string pdArchivePath, string pcArchivePath, string expectedPdArchiveSHA256, string expectedPcArchiveSHA256)
    {
        if (String.IsNullOrEmpty(pdArchivePath) || !File.Exists(pdArchivePath)) throw new FileNotFoundException("Stage 1 archive chara_pd.gp2 not found.", pdArchivePath ?? "");
        if (String.IsNullOrEmpty(pcArchivePath) || !File.Exists(pcArchivePath)) throw new FileNotFoundException("Stage 1 archive chara_pc.gp2 not found.", pcArchivePath ?? "");
        DqixPlayerStage1Assets assets = new DqixPlayerStage1Assets();
        assets.PdArchivePath = pdArchivePath; assets.PcArchivePath = pcArchivePath;

        byte[] pdBytes = File.ReadAllBytes(pdArchivePath);
        string pdSha = Sha256(pdBytes);
        if (!String.IsNullOrEmpty(expectedPdArchiveSHA256) && !String.Equals(pdSha, expectedPdArchiveSHA256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("chara_pd.gp2 SHA-256 " + pdSha + " does not match the manifest archiveSHA256 " + expectedPdArchiveSHA256 + ".");
        assets.PdArchiveSHA256 = pdSha;
        DqixGpcVerifier.Archive pdArchive = DqixGpcVerifier.Read(pdBytes);
        List<string> pdNames = new List<string>();
        foreach (DqixGpcVerifier.Member member in pdArchive.Members) pdNames.Add(member.Name ?? "");
        assets.PdMembers = pdNames.Count;
        assets.PdClips = CountSuffix(pdNames, ".nsbca");
        assets.PdBcfgs = CountSuffix(pdNames, ".bcfg");
        if (!HasName(pdNames, DqixPlayerStage1Catalog.PdIdleClipMember) || !HasName(pdNames, DqixPlayerStage1Catalog.PdIdleConfigMember))
            throw new InvalidDataException("chara_pd.gp2 carries no " + DqixPlayerStage1Catalog.PdIdleClipMember + " / " + DqixPlayerStage1Catalog.PdIdleConfigMember + " pair.");

        byte[] clipBytes = Extract(pdBytes, DqixPlayerStage1Catalog.PdIdleClipMember, "chara_pd.gp2");
        VerifyMember("chara_pd.gp2", DqixPlayerStage1Catalog.PdIdleClipMember, clipBytes, DqixPlayerStage1Catalog.PdIdleClipSHA256);
        assets.IdleClipSHA256 = DqixPlayerStage1Catalog.PdIdleClipSHA256;
        List<DqixNsbcaAnimation> clips = DqixNsbca.Read(clipBytes, "chara_pd.gp2/" + DqixPlayerStage1Catalog.PdIdleClipMember);
        if (clips.Count != 1) throw new InvalidDataException("chara_pd.gp2/" + DqixPlayerStage1Catalog.PdIdleClipMember + " carries " + clips.Count + " animation(s); expected 1.");
        DqixNsbcaAnimation clip = clips[0];
        if (clip.Frames != DqixPlayerStage1Catalog.PdIdleClipFrames || clip.Tracks.Count != DqixPlayerStage1Catalog.PdIdleClipTracks)
            throw new InvalidDataException("Idle clip md0201m has " + clip.Frames + " frame(s) and " + clip.Tracks.Count + " track(s); expected " + DqixPlayerStage1Catalog.PdIdleClipFrames + " and " + DqixPlayerStage1Catalog.PdIdleClipTracks + ".");
        bool[] targets = new bool[DqixPlayerStage1Catalog.PdIdleClipTracks];
        foreach (DqixNsbcaTrack track in clip.Tracks)
        {
            if (track.Target < 0 || track.Target >= targets.Length || targets[track.Target])
                throw new InvalidDataException("Idle clip md0201m track " + track.Index + " has repeated or out-of-range target " + track.Target + ".");
            targets[track.Target] = true;
        }
        assets.IdleClip = clip;
        assets.IdleFrames = clip.Frames; assets.IdleTracks = clip.Tracks.Count;

        byte[] bcfgBytes = Extract(pdBytes, DqixPlayerStage1Catalog.PdIdleConfigMember, "chara_pd.gp2");
        VerifyMember("chara_pd.gp2", DqixPlayerStage1Catalog.PdIdleConfigMember, bcfgBytes, DqixPlayerStage1Catalog.PdIdleConfigSHA256);
        assets.IdleConfigSHA256 = DqixPlayerStage1Catalog.PdIdleConfigSHA256;
        List<string> bcfgNames = DqixBcfgReader.ReadClipNames(bcfgBytes);
        assets.IdleConfigNames = bcfgNames.ToArray();
        foreach (string required in DqixPlayerStage1Catalog.IdleConfigNames)
            if (!HasName(bcfgNames, required))
                throw new InvalidDataException("md0201m.bcfg clip names [" + String.Join(", ", assets.IdleConfigNames) + "] do not include \"" + required + "\".");
        assets.IdleEvidence = String.Format(CultureInfo.InvariantCulture,
            "chara_pd.gp2/md0201m.nsbca sha256 {0} ({1} frames, {2} tracks) + md0201m.bcfg sha256 {3} (clips {4}; \"{5}\" selected); the runtime cold-start batch loaded the same members with the dressed figure.",
            assets.IdleClipSHA256, clip.Frames, clip.Tracks.Count, assets.IdleConfigSHA256, String.Join(", ", assets.IdleConfigNames), DqixPlayerStage1Catalog.IdleClipName);

        byte[] pcBytes = File.ReadAllBytes(pcArchivePath);
        string pcSha = Sha256(pcBytes);
        if (!String.IsNullOrEmpty(expectedPcArchiveSHA256) && !String.Equals(pcSha, expectedPcArchiveSHA256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("chara_pc.gp2 SHA-256 " + pcSha + " does not match the manifest archiveSHA256 " + expectedPcArchiveSHA256 + ".");
        assets.PcArchiveSHA256 = pcSha;
        DqixGpcVerifier.Archive pcArchive = DqixGpcVerifier.Read(pcBytes);
        List<string> pcNames = new List<string>();
        foreach (DqixGpcVerifier.Member member in pcArchive.Members) pcNames.Add(member.Name ?? "");
        assets.PcMembers = pcNames.Count;
        assets.PcClips = CountSuffix(pcNames, ".nsbca");
        assets.PcBcfgs = CountSuffix(pcNames, ".bcfg");
        if (assets.PcClips != 0 || assets.PcBcfgs != 0)
            throw new InvalidDataException("chara_pc.gp2 carries " + assets.PcClips + " NSBCA and " + assets.PcBcfgs + " BCFG member(s); Stage 1 has no proven chara_pc idle clip, so the rest-pose contract is broken.");
        assets.PcEvidence = String.Format(CultureInfo.InvariantCulture,
            "chara_pc.gp2 ({0} members, SHA-256 {1}) carries 0 NSBCA and 0 BCFG members, so no chara_pc skeletal clip exists in the archive; the viewer keeps the rest pose.",
            assets.PcMembers, assets.PcArchiveSHA256);

        if (!HasName(pdNames, DqixPlayerStage1Catalog.PdHairTextureMember))
            throw new InvalidDataException("chara_pd.gp2 carries no hair texture member " + DqixPlayerStage1Catalog.PdHairTextureMember + ".");
        byte[] pdHairBytes = Extract(pdBytes, DqixPlayerStage1Catalog.PdHairTextureMember, "chara_pd.gp2");
        assets.PdHair = DqixPlayerStage1HairTextureLoader.Load(DqixPlayerStage0Catalog.RigPd, pdHairBytes, DqixPlayerStage1Catalog.PdHairTextureMember, DqixPlayerStage1Catalog.PdHairTextureSHA256, DqixPlayerStage1Catalog.PdHairTextureName);

        if (!HasName(pcNames, DqixPlayerStage1Catalog.PcHairTextureMember))
            throw new InvalidDataException("chara_pc.gp2 carries no hair texture member " + DqixPlayerStage1Catalog.PcHairTextureMember + ".");
        byte[] pcHairBytes = Extract(pcBytes, DqixPlayerStage1Catalog.PcHairTextureMember, "chara_pc.gp2");
        assets.PcHair = DqixPlayerStage1HairTextureLoader.Load(DqixPlayerStage0Catalog.RigPc, pcHairBytes, DqixPlayerStage1Catalog.PcHairTextureMember, DqixPlayerStage1Catalog.PcHairTextureSHA256, DqixPlayerStage1Catalog.PcHairTextureName);
        return assets;
    }
}

public sealed class DqixPlayerStage1Composition
{
    public string RigId = "";
    public string Placement = "";
    public string BoneName = "";
    public string Evidence = "";
    public DqixPlayerStage1Pose Pose;
    public Matrix3D HeadWorld = Matrix3D.Identity;
    public Matrix3D WeaponWorld = Matrix3D.Identity;
    public Point3D WeaponOrigin;
    public DqixModelMesh Mesh;
    public int BasePartCount;
    public int HeadPartCount;
    public int WeaponPartCount;
}

public static class DqixPlayerStage1Composer
{
    public static DqixPlayerStage1Composition Build(IList<DqixModelMesh> baseMeshes, IList<DqixModelMesh> headMeshes, DqixModelMesh weaponMesh, Matrix3D headWorld, DqixPlayerStage0Attachment attachment, Matrix3D attachmentBoneWorld, DqixPlayerStage1Pose pose, CancellationToken token)
    {
        if (baseMeshes == null || baseMeshes.Count == 0) throw new ArgumentException("At least one base mesh is required.", "baseMeshes");
        if (headMeshes == null || headMeshes.Count == 0) throw new ArgumentException("At least one head mesh is required.", "headMeshes");
        if (weaponMesh == null || weaponMesh.Parts == null || weaponMesh.Parts.Count == 0) throw new InvalidDataException("Weapon mesh has no geometry.");
        if (attachment == null) throw new ArgumentNullException("attachment");
        if (pose == null) throw new ArgumentNullException("pose");
        Matrix3D weaponWorld = attachment.Local;
        weaponWorld.Append(attachmentBoneWorld);
        DqixPlayerStage1Composition result = new DqixPlayerStage1Composition();
        result.RigId = attachment.RigId; result.Placement = attachment.Placement; result.BoneName = attachment.BoneName;
        result.Evidence = attachment.Evidence; result.Pose = pose;
        result.HeadWorld = headWorld; result.WeaponWorld = weaponWorld;
        result.WeaponOrigin = weaponWorld.Transform(new Point3D(0, 0, 0));
        DqixModelMesh merged = new DqixModelMesh();
        merged.ModelName = "stage1-" + attachment.RigId;
        Rect3D bounds = Rect3D.Empty;
        foreach (DqixModelMesh mesh in baseMeshes)
        {
            token.ThrowIfCancellationRequested();
            if (mesh == null) throw new InvalidDataException("Base mesh is missing.");
            foreach (string materialName in mesh.MaterialNames) merged.MaterialNames.Add(materialName);
            foreach (DqixModelPart source in mesh.Parts)
            {
                token.ThrowIfCancellationRequested();
                DqixModelPart copy = ClonePart(source, Matrix3D.Identity, false);
                foreach (Point3D p in copy.Positions) { RequireFinite(p, "Base part"); bounds.Union(p); }
                merged.Parts.Add(copy);
                result.BasePartCount++;
            }
        }
        foreach (DqixModelMesh mesh in headMeshes)
        {
            token.ThrowIfCancellationRequested();
            if (mesh == null) throw new InvalidDataException("Head part mesh is missing.");
            foreach (string materialName in mesh.MaterialNames) merged.MaterialNames.Add(materialName);
            foreach (DqixModelPart source in mesh.Parts)
            {
                token.ThrowIfCancellationRequested();
                DqixModelPart copy = ClonePart(source, headWorld, true);
                foreach (Point3D p in copy.Positions) { RequireFinite(p, "Head part"); bounds.Union(p); }
                merged.Parts.Add(copy);
                result.HeadPartCount++;
            }
        }
        foreach (string materialName in weaponMesh.MaterialNames) merged.MaterialNames.Add(materialName);
        foreach (DqixModelPart source in weaponMesh.Parts)
        {
            token.ThrowIfCancellationRequested();
            DqixModelPart copy = ClonePart(source, weaponWorld, true);
            if (copy.Positions.Count == 0) throw new InvalidDataException("Weapon part has no positions.");
            foreach (Point3D p in copy.Positions) { RequireFinite(p, "Weapon part"); bounds.Union(p); }
            merged.Parts.Add(copy);
            result.WeaponPartCount++;
        }
        if (merged.Parts.Count == 0 || bounds.IsEmpty) throw new InvalidDataException("Stage 1 composition contains no geometry.");
        merged.Bounds = bounds;
        merged.Vertices = 0; merged.Polygons = 0;
        foreach (DqixModelPart part in merged.Parts) { merged.Vertices += part.Positions.Count; merged.Polygons += part.Indices.Count / 3; }
        result.Mesh = merged;
        return result;
    }

    static void RequireFinite(Point3D p, string what)
    {
        if (Double.IsNaN(p.X) || Double.IsNaN(p.Y) || Double.IsNaN(p.Z) || Double.IsInfinity(p.X) || Double.IsInfinity(p.Y) || Double.IsInfinity(p.Z))
            throw new InvalidDataException(what + " transform produced a non-finite position.");
    }

    static DqixModelPart ClonePart(DqixModelPart source, Matrix3D transform, bool applyTransform)
    {
        if (source == null) throw new InvalidDataException("Part is missing.");
        DqixModelPart copy = new DqixModelPart
        {
            MaterialIndex = source.MaterialIndex,
            ModelIndex = source.ModelIndex,
            ModelName = source.ModelName,
            MaterialName = source.MaterialName,
            TexturePath = source.TexturePath,
            TextureSHA256 = source.TextureSHA256,
            AssetId = source.AssetId,
            Disposition = source.Disposition,
            Reason = source.Reason,
            HasAlpha = source.HasAlpha,
            HasFlatColor = source.HasFlatColor,
            FlatR = source.FlatR,
            FlatG = source.FlatG,
            FlatB = source.FlatB,
            DoubleSided = source.DoubleSided,
            NativeAlpha = source.NativeAlpha,
            TextureRepeatS = source.TextureRepeatS,
            TextureRepeatT = source.TextureRepeatT,
            TextureMirrorS = source.TextureMirrorS,
            TextureMirrorT = source.TextureMirrorT,
            BaseTexturePath = source.BaseTexturePath,
            BaseTextureSHA256 = source.BaseTextureSHA256
        };
        foreach (Point3D p in source.Positions) copy.Positions.Add(applyTransform ? transform.Transform(p) : p);
        copy.UV.AddRange(source.UV);
        copy.Indices.AddRange(source.Indices);
        if (applyTransform)
        {
            foreach (Vector3D n in source.Normals) copy.Normals.Add(transform.Transform(n));
        }
        else copy.Normals.AddRange(source.Normals);
        copy.SourceUV.AddRange(source.SourceUV);
        return copy;
    }
}
