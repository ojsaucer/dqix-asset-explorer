using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Media.Media3D;
using System.Xml.Linq;

// Stage 1 and Stage 2 of the assembled player viewer. Stage 1 adds the real head parts
// traced to the game's cold-start chara_pd batch (face/head shell d_f004, hair d_h030c +
// d_h030a.nsbtx) on both rigs. Stage 2 adds real skeletal animation for both rigs:
// chara_pd plays its own md0201m.nsbca standing idle / 27 menu clips, and chara_pc plays the
// shared chara_mp.gp2 motion-pack clips (proven idle stand.nsbca from mp0201n.chr, plus
// field walk and battle attack1a), including the byte-identical nested copy inside
// chara_pc.gp2. The two rigs have different bone orders from index 4; clips are never
// applied across rigs and a clip whose track count does not match the rig is rejected.

public sealed class DqixPlayerStage1Part
{
    public string Role = "";        // Face | Hair | Hat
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
    public const string RoleHat = "Hat";
    public const string PdFace = "d_f004.nsbmd";
    public const string PcFace = "p_f004.nsbmd";
    public const string PdHair = "d_h030c.nsbmd";
    public const string PcHair = "p_h030c.nsbmd";
    public const string PdHat = "d_m304.nsbmd";
    public const string PcHat = "p_m304.nsbmd";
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
    // Stage 2: chara_pc animation source proven by the Stage 1 research report.
    public const string CharaMpArchiveName = "chara_mp.gp2";
    public const string CharaMpArchiveSHA256 = "ea1d09612b462d85e4b1cf3162aae7be1c42b74e642e1776fa391998ae956437";
    public const string PcIdlePackMember = "mp0201n.chr";
    public const string PcIdleClipMember = "stand.nsbca";
    public const string PcIdleClipName = "stand";
    public const string PcIdlePackSHA256 = "4c1889bdeb48aed7b5c7170477f51aa49210541b71c1067c3ba65c66b6059a1b";
    public const string PcIdleClipSHA256 = "ebc79fec2acdd3c9c29218fd205da5bc4e72736295040ee3adbbbe72438c31c7";
    public const int PcIdleFrames = 9;
    public const int PcIdleTracks = 14;
    public const int PcIdleClipTracks = PcIdleTracks;
    public const int PcDefaultIdleFrame = 0;
    public const int PcNestedPackCount = 26;
    public const int PcNestedClipCount = 131;
    public const string PcWalkPackMember = "mp0201ne.chr";
    public const string PcWalkPackSHA256 = "0f1b65dad4413b98500235f684b83646940ba434abc8cd4191641a6f1eaeaa3a";
    public const string PcWalkClipMember = "walk.nsbca";
    public const string PcWalkClipSHA256 = "9cd8fad874b7e686f85fa4f24c6aaa83a5bf3230f31c3bd9935db789a1bc8289";
    public const int PcWalkFrames = 9;
    public const string PcRunClipSHA256 = "169480a4340a277f69f9b48219379e93ed4f86b26c65c56d695f2d17ba998a65";
    public const string PcBattlePackMember = "mp0201be.chr";
    public const string PcBattlePackSHA256 = "7ea7564b5f8a82a38b7eda183c9899991fac275047bbd737e5d82ffccf07d99d";
    public const string PcAttack1aClipMember = "attack1a.nsbca";
    public const string PcAttack1aClipSHA256 = "e2b3bb0c9d5418c997eb68cd45becbfda79230c63a0ba201e0562b333be4451d";
    public const int PcAttack1aFrames = 19;
    public const string PcAttack1bClipSHA256 = "b236d1827040f26a71035e66cd9693fe6f924e7f4867e68b4993bcf1ccaaf396";
    public const string PcReactionPackMember = "mp0201b.chr";
    public const string PcReactionPackSHA256 = "1c370133d5990d502b5d70e1d098553b2d524e919ed5bdb21df1f96cdf936b71";
    public const int PdRigNodeCount = 21;
    public const int PcRigNodeCount = 14;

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

    static string HatEvidence(string rigId)
    {
        return "headgear family m (d_m304/p_m304; 142 exact d_/p_ pairs in the manifests); the chara_pd cold-start runtime batch (frame 1659) loaded d_m304 with the dressed figure. Tall hat mesh (pd bounds x -6.00..6.00, y -0.15..13.41, z -6.53..5.94, 290 verts both parts) with two NSBTX textures; it hides the hair when worn. Overlay 23 draw func_ov023_021e5628 resolves the figure slot 'head' (0x21fdcef) through the name lookup 0x207ea38 and calls 0x20b6c3c (head lookup at 0x21e5718-0x21e5744), and the hat sits on the head slot. Optional and off by default; missing dependency: no traced call site binds d_m304 or p_m304 to the head slot, so attachment to bone head is inferred.";
    }

    public static DqixPlayerStage1Part HatPart(string rigId)
    {
        string rig = Rig(rigId);
        bool pd = rig == DqixPlayerStage0Catalog.RigPd;
        return new DqixPlayerStage1Part
        {
            Role = RoleHat, Member = pd ? PdHat : PcHat, Bone = BoneHead,
            Evidence = HatEvidence(rig), AttachmentInferred = true
        };
    }

    public static string[] HatMembers(string rigId)
    {
        DqixPlayerStage1Part part = HatPart(rigId);
        return new string[] { part.Member };
    }

    public static string HairTextureMember(string rigId) { return Rig(rigId) == DqixPlayerStage0Catalog.RigPd ? PdHairTextureMember : PcHairTextureMember; }
    public static string HairTextureName(string rigId) { return Rig(rigId) == DqixPlayerStage0Catalog.RigPd ? PdHairTextureName : PcHairTextureName; }
    public static string HairTextureSHA256(string rigId) { return Rig(rigId) == DqixPlayerStage0Catalog.RigPd ? PdHairTextureSHA256 : PcHairTextureSHA256; }

    public static string PoseMode(string rigId) { return "Idle"; }

    public static string PoseNote(string rigId)
    {
        if (Rig(rigId) == DqixPlayerStage0Catalog.RigPd)
            return "chara_pd's own standing idle clip md0201m.nsbca (md0201m.bcfg names stand,stand_cm; 8 frames, 21 tracks); loop starts at frame " + DefaultIdleFrame + " because frame 0 is the rest/bind key and frame 7 repeats frame 1.";
        return "chara_pc's proven standing idle clip chara_mp.gp2!mp0201n.chr!stand.nsbca (9 frames, 14 tracks, BCFG record stand; byte-identical nested copy in chara_pc.gp2); chara_pc no longer opens in rest pose.";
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
    public string Mode = "";        // Idle | Clip
    public string ClipMember = "";
    public string ClipName = "";
    public int Frame;
    public int Frames;
    public double TimeSeconds;
    public bool SmoothMotion = true;
    public double PlaybackSpeed = 1.0;
    public bool Playing;
    public string ProofStatus = "";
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
            Matrix3D rest = DqixModelWindowsGeometry.ToMatrix3D(mesh.JointRestLocal[j]);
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
            track.Frames = new System.Numerics.Matrix4x4[] { DqixModelWindowsGeometry.ToMatrix4x4(locals[j]) };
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
                if (mesh.JointParent[j] < 0 && mesh.JointStaticAbove[j] != System.Numerics.Matrix4x4.Identity)
                    world[j].Append(DqixModelWindowsGeometry.ToMatrix3D(mesh.JointStaticAbove[j]));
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

    static Matrix3D NodeLocalAt(DqixNsbmdNode node, DqixNsbcaTrack track, DqixNsbcaAnimation clip, int at)
    {
        float[] rotation = node.Rotation;
        if (rotation == null || rotation.Length != 9) throw new InvalidDataException("Native rig node \"" + node.Name + "\" has no 3x3 rotation.");
        double sx = node.Scale[0], sy = node.Scale[1], sz = node.Scale[2];
        double tx = node.Translation[0], ty = node.Translation[1], tz = node.Translation[2];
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
        return MatrixFromTRS(rotation, sx, sy, sz, tx, ty, tz);
    }

    // Fractional-frame native rig locals for Stage 2 playback. Authored integer frames are
    // returned verbatim; smooth mode interpolates adjacent key matrices with DqixModelSkin's
    // row-scaled decomposition + shortest-arc slerp, while step mode holds the lower key.
    public static Matrix3D[] NativeLocalFramesAt(DqixNsbmdModel model, DqixNsbcaAnimation clip, double framePosition, bool smooth)
    {
        if (model == null) throw new ArgumentNullException("model");
        if (model.Nodes == null || model.Nodes.Count == 0) throw new InvalidDataException("A native rig with nodes is required to pose.");
        if (Double.IsNaN(framePosition) || Double.IsInfinity(framePosition)) throw new InvalidDataException("Animation frame position must be finite.");
        int count = model.Nodes.Count;
        int frames = clip == null ? 1 : clip.Frames;
        if (frames < 1) throw new InvalidDataException("BCA0 clip \"" + clip.Name + "\" has no frames.");
        double pos = framePosition;
        if (pos < 0) pos = 0;
        if (pos > frames - 1) pos = frames - 1;
        int at = (int)Math.Floor(pos + 1e-9);
        if (at < 0) at = 0;
        if (at >= frames) at = frames - 1;
        double amount = pos - at;
        if (amount < 0) amount = 0;
        if (amount > 1) amount = 1;
        DqixNsbcaTrack[] tracks = TracksByTarget(clip, count);
        Matrix3D[] local = new Matrix3D[count];
        for (int i = 0; i < count; i++)
        {
            DqixNsbmdNode node = model.Nodes[i];
            if (node == null) throw new InvalidDataException("Native rig node " + i + " is missing.");
            if (node.Index != i) throw new InvalidDataException("Native rig node " + i + " reports index " + node.Index + ".");
            Matrix3D lower = NodeLocalAt(node, tracks[i], clip, at);
            if (smooth && clip != null && amount > 1e-7 && at + 1 < frames)
            {
                Matrix3D upper = NodeLocalAt(node, tracks[i], clip, at + 1);
                local[i] = DqixModelWindowsGeometry.ToMatrix3D(DqixModelSkin.InterpolateSmooth(
                    DqixModelWindowsGeometry.ToMatrix4x4(lower), DqixModelWindowsGeometry.ToMatrix4x4(upper), amount));
            }
            else local[i] = lower;
        }
        return local;
    }

    public static Matrix3D[] NativeWorldsAt(DqixNsbmdModel model, DqixNsbcaAnimation clip, double framePosition, bool smooth)
    {
        Matrix3D[] locals = NativeLocalFramesAt(model, clip, framePosition, smooth);
        int[] parents = new int[model.Nodes.Count];
        for (int i = 0; i < parents.Length; i++) parents[i] = model.Nodes[i].Parent;
        return ComposeWorlds(parents, locals, "Native rig");
    }

    // Full multi-key DAE clip at 60 Hz for one base-part mesh. DqixModelSkin.Pose then samples it
    // with the model viewer's own smooth/step path, so fractional playback matches model playback.
    public static DqixModelClip DaeModelClip(DqixModelMesh mesh, IList<string> daeJointNames, DqixNsbmdModel rigModel, DqixNsbcaAnimation clip)
    {
        if (mesh == null) throw new ArgumentNullException("mesh");
        if (rigModel == null) throw new ArgumentNullException("rigModel");
        if (clip == null) throw new ArgumentNullException("clip");
        int frames = clip.Frames;
        if (frames < 1) throw new InvalidDataException("BCA0 clip \"" + clip.Name + "\" has no frames.");
        if (mesh.JointParent == null || mesh.JointRestLocal == null || mesh.JointRestLocal.Length != mesh.JointParent.Length)
            throw new InvalidDataException("DAE mesh has no complete joint skeleton.");
        Matrix3D[][] locals = new Matrix3D[frames][];
        for (int k = 0; k < frames; k++) locals[k] = DaeLocalFrames(mesh, daeJointNames, rigModel, clip, k);
        DqixModelClip built = new DqixModelClip();
        built.Name = "stage2-" + (clip.Name ?? "clip");
        built.Duration = (frames - 1) / FrameRate;
        int joints = mesh.JointParent.Length;
        for (int j = 0; j < joints; j++)
        {
            DqixModelJointTrack track = new DqixModelJointTrack();
            track.Joint = j;
            track.Times = new double[frames];
            track.Frames = new System.Numerics.Matrix4x4[frames];
            for (int k = 0; k < frames; k++)
            {
                track.Times[k] = k / FrameRate;
                track.Frames[k] = DqixModelWindowsGeometry.ToMatrix4x4(locals[k][j]);
            }
            built.Tracks.Add(track);
        }
        return built;
    }

    // Poses one DAE mesh at a fractional 60 Hz source frame through the model viewer's skinning
    // and smooth/step sampler. The clip is temporary; the mesh's own Clips list stays unchanged.
    public static void PoseDaeSampled(DqixModelMesh mesh, IList<string> daeJointNames, DqixNsbmdModel rigModel, DqixNsbcaAnimation clip, double framePosition, bool smooth)
    {
        if (!DqixModelSkin.Supported(mesh)) throw new InvalidDataException("DAE mesh is not skinnable; no posed geometry is produced.");
        if (clip == null) throw new ArgumentNullException("clip");
        if (Double.IsNaN(framePosition) || Double.IsInfinity(framePosition)) throw new InvalidDataException("Animation frame position must be finite.");
        double pos = framePosition;
        if (pos < 0) pos = 0;
        if (pos > clip.Frames - 1) pos = clip.Frames - 1;
        DqixModelClip built = DaeModelClip(mesh, daeJointNames, rigModel, clip);
        mesh.Clips.Add(built);
        try { DqixModelSkin.Pose(mesh, mesh.Clips.Count - 1, pos / FrameRate, smooth); }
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
    // Stage 2 counts and sources. PcClips/PcBcfgs include both top-level members and the
    // clips inside the nested .chr motion packs (the Stage 1 check counted top level only).
    public int PcTopClips, PcTopBcfgs, PcNestedPacks, PcNestedClips, PcNestedBcfgs;
    public string CharaMpArchivePath = "", CharaMpArchiveSHA256 = "";
    public bool CharaMpLoaded;
    public string CharaMpEvidence = "";
    public DqixNsbcaAnimation PcIdleClip;
    public string PcIdleSource = "", PcIdleEvidence = "";
    public readonly List<DqixPlayerStage2Clip> ClipCatalog = new List<DqixPlayerStage2Clip>();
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

    public List<DqixPlayerStage2Clip> ClipsFor(string rigId)
    {
        string rig = DqixPlayerStage0Catalog.NormalizeRig(rigId);
        List<DqixPlayerStage2Clip> clips = new List<DqixPlayerStage2Clip>();
        foreach (DqixPlayerStage2Clip clip in ClipCatalog)
            if (String.Equals(clip.RigId, rig, StringComparison.Ordinal)) clips.Add(clip);
        return clips;
    }

    public DqixPlayerStage2Clip FindClip(string rigId, string name)
    {
        string rig = DqixPlayerStage0Catalog.NormalizeRig(rigId);
        if (String.IsNullOrEmpty(name)) return null;
        string wanted = Path.GetFileName(name);
        foreach (DqixPlayerStage2Clip clip in ClipCatalog)
        {
            if (!String.Equals(clip.RigId, rig, StringComparison.Ordinal)) continue;
            if (String.Equals(clip.Name, name, StringComparison.OrdinalIgnoreCase) ||
                String.Equals(clip.ClipMember, name, StringComparison.OrdinalIgnoreCase) ||
                String.Equals(Path.GetFileNameWithoutExtension(clip.ClipMember), name, StringComparison.OrdinalIgnoreCase) ||
                String.Equals(clip.Name, Path.GetFileNameWithoutExtension(wanted), StringComparison.OrdinalIgnoreCase))
                return clip;
        }
        return null;
    }

    public DqixPlayerStage2Clip RequireClip(string rigId, string name)
    {
        DqixPlayerStage2Clip clip = FindClip(rigId, name);
        if (clip == null) throw new InvalidDataException("Clip \"" + (name ?? "") + "\" is not in the " + rigId + " clip catalog.");
        return clip;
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

    public static DqixPlayerStage1Assets Load(string pdArchivePath, string pcArchivePath, string expectedPdArchiveSHA256, string expectedPcArchiveSHA256, string charaMpArchivePath = null, string expectedCharaMpArchiveSHA256 = null)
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
        // Stage 2 check fix: count nested .chr motion packs inside chara_pc.gp2, not only
        // top-level members. The measured archive has 26 nested NARCs and 131 NSBCA clips.
        DqixPlayerStage2CharaPcScan pcScan = DqixPlayerStage2Archive.ScanCharaPc(pcBytes, "chara_pc.gp2");
        assets.PcTopClips = pcScan.TopClips; assets.PcTopBcfgs = pcScan.TopBcfgs;
        assets.PcNestedPacks = pcScan.NestedPacks; assets.PcNestedClips = pcScan.NestedClips; assets.PcNestedBcfgs = pcScan.NestedBcfgs;
        assets.PcClips = pcScan.TotalClips; assets.PcBcfgs = pcScan.TotalBcfgs;
        if (assets.PcNestedPacks == 0)
            throw new InvalidDataException("chara_pc.gp2 carries no nested .chr motion packs; expected the 26 nested mp02XXn/ne packs measured in the archive.");
        if (String.Equals(pcSha, "7e1e8d0a417dec5309f393be18188c90b61f921a3d9246cb32cb5ae671791df5", StringComparison.OrdinalIgnoreCase) &&
            (assets.PcNestedPacks != DqixPlayerStage1Catalog.PcNestedPackCount || assets.PcNestedClips != DqixPlayerStage1Catalog.PcNestedClipCount))
            throw new InvalidDataException("chara_pc.gp2 nested motion-pack check found " + assets.PcNestedPacks + " nested .chr pack(s) and " + assets.PcNestedClips + " NSBCA clip(s); expected 26 and 131.");
        assets.PcEvidence = String.Format(CultureInfo.InvariantCulture,
            "chara_pc.gp2 ({0} members, SHA-256 {1}) carries {2} top-level NSBCA and {3} BCFG members plus {4} nested .chr motion pack(s) holding {5} NSBCA and {6} BCFG members (total {7} NSBCA, {8} BCFG); nested mp0201n.chr / mp0201ne.chr copies are byte-identical to chara_mp.gp2.",
            assets.PcMembers, assets.PcArchiveSHA256, assets.PcTopClips, assets.PcTopBcfgs, assets.PcNestedPacks, assets.PcNestedClips, assets.PcNestedBcfgs, assets.PcClips, assets.PcBcfgs);

        DqixPlayerStage2Loader.Populate(assets, pdBytes, pcBytes, pcScan, charaMpArchivePath, pcArchivePath, expectedCharaMpArchiveSHA256);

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
    public string ShieldBoneName = "";
    public string ShieldEvidence = "";
    public Matrix3D ShieldWorld = Matrix3D.Identity;
    public Point3D ShieldOrigin;
    public DqixModelMesh Mesh;
    public int BasePartCount;
    public int HeadPartCount;
    public int WeaponPartCount;
    public int ShieldPartCount;
}

public static class DqixPlayerStage1Composer
{
    public static DqixPlayerStage1Composition Build(IList<DqixModelMesh> baseMeshes, IList<DqixModelMesh> headMeshes, DqixModelMesh weaponMesh, Matrix3D headWorld, DqixPlayerStage0Attachment attachment, Matrix3D attachmentBoneWorld, DqixPlayerStage1Pose pose, CancellationToken token)
    {
        return Build(baseMeshes, headMeshes, weaponMesh, headWorld, attachment, attachmentBoneWorld, pose, null, Matrix3D.Identity, token);
    }

    public static DqixPlayerStage1Composition Build(IList<DqixModelMesh> baseMeshes, IList<DqixModelMesh> headMeshes, DqixModelMesh weaponMesh, Matrix3D headWorld, DqixPlayerStage0Attachment attachment, Matrix3D attachmentBoneWorld, DqixPlayerStage1Pose pose, DqixModelMesh shieldMesh, Matrix3D shieldWorld, CancellationToken token)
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
                foreach (System.Numerics.Vector3 p in copy.Positions) { RequireFinite(p, "Base part"); bounds.Union(DqixModelWindowsGeometry.ToPoint3D(p)); }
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
                foreach (System.Numerics.Vector3 p in copy.Positions) { RequireFinite(p, "Head part"); bounds.Union(DqixModelWindowsGeometry.ToPoint3D(p)); }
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
            foreach (System.Numerics.Vector3 p in copy.Positions) { RequireFinite(p, "Weapon part"); bounds.Union(DqixModelWindowsGeometry.ToPoint3D(p)); }
            merged.Parts.Add(copy);
            result.WeaponPartCount++;
        }
        if (shieldMesh != null)
        {
            if (shieldMesh.Parts == null || shieldMesh.Parts.Count == 0) throw new InvalidDataException("Shield mesh has no geometry.");
            result.ShieldWorld = shieldWorld;
            result.ShieldOrigin = shieldWorld.Transform(new Point3D(0, 0, 0));
            foreach (string materialName in shieldMesh.MaterialNames) merged.MaterialNames.Add(materialName);
            foreach (DqixModelPart source in shieldMesh.Parts)
            {
                token.ThrowIfCancellationRequested();
                DqixModelPart copy = ClonePart(source, shieldWorld, true);
                if (copy.Positions.Count == 0) throw new InvalidDataException("Shield part has no positions.");
                foreach (System.Numerics.Vector3 p in copy.Positions) { RequireFinite(p, "Shield part"); bounds.Union(DqixModelWindowsGeometry.ToPoint3D(p)); }
                merged.Parts.Add(copy);
                result.ShieldPartCount++;
            }
        }
        if (merged.Parts.Count == 0 || bounds.IsEmpty) throw new InvalidDataException("Stage 1 composition contains no geometry.");
        merged.Bounds = bounds.IsEmpty ? DqixModelBounds3.Empty : new DqixModelBounds3(bounds.X, bounds.Y, bounds.Z, bounds.SizeX, bounds.SizeY, bounds.SizeZ);
        merged.Vertices = 0; merged.Polygons = 0;
        foreach (DqixModelPart part in merged.Parts) { merged.Vertices += part.Positions.Count; merged.Polygons += part.Indices.Count / 3; }
        result.Mesh = merged;
        return result;
    }

    static void RequireFinite(System.Numerics.Vector3 p, string what)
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
        foreach (System.Numerics.Vector3 p in source.Positions) copy.Positions.Add(applyTransform ? DqixModelWindowsGeometry.ToVector3(transform.Transform(DqixModelWindowsGeometry.ToPoint3D(p))) : p);
        copy.UV.AddRange(source.UV);
        copy.Indices.AddRange(source.Indices);
        if (applyTransform)
        {
            foreach (System.Numerics.Vector3 n in source.Normals) copy.Normals.Add(DqixModelWindowsGeometry.ToVector3(transform.Transform(DqixModelWindowsGeometry.ToVector3D(n))));
        }
        else copy.Normals.AddRange(source.Normals);
        copy.SourceUV.AddRange(source.SourceUV);
        return copy;
    }
}
// ---------------------------------------------------------------------------------------------
// Stage 2: real skeletal clip catalog, rig compatibility, and model-viewer-matched playback.
// ---------------------------------------------------------------------------------------------

public sealed class DqixPlayerStage2Clip
{
    public string RigId = "";
    public string Name = "";          // picker key: NSBCA clip name (md0201m for pd, stand for pc)
    public string BcfgClipName = "";  // BCFG record name (stand for the pd md clips)
    public string ArchiveName = "";   // chara_pd.gp2 / chara_mp.gp2 / chara_pc.gp2 (nested fallback)
    public string PackMember = "";    // md0201m.nsbca for pd, mp0201n.chr for pc
    public string ClipMember = "";    // md0201m.nsbca / stand.nsbca
    public string BcfgMember = "";
    public string MemberLabel = "";
    public int Frames, Tracks;
    public int LoopStartFrame;
    public double DurationSeconds;
    public string SHA256 = "", BcfgSHA256 = "";
    public bool Proved;
    public string ProofNote = "";
    public string Evidence = "";
    public string RefusalCause = "";
    public int RefusedRigNodeCount;
    public DqixNsbcaAnimation Clip;

    public string ProofStatus { get { return Proved ? "proved" : "inferred"; } }

    public string PickerLabel
    {
        get
        {
            string label = "[" + ProofStatus + "] " + Name;
            if (!String.Equals(BcfgClipName, Name, StringComparison.Ordinal))
                label += " (" + BcfgClipName + ")";
            label += String.Format(CultureInfo.InvariantCulture, "  {0}f/{1}t  {2}", Frames, Tracks, MemberLabel);
            if (!String.IsNullOrEmpty(RefusalCause))
                label += "  [refused: " + Tracks + " tracks vs " + RefusedRigNodeCount + " rig nodes]";
            return label;
        }
    }
}

public sealed class DqixPlayerStage2CharaPcScan
{
    public int Members, TopClips, TopBcfgs, NestedPacks, NestedClips, NestedBcfgs;
    public int TotalClips { get { return TopClips + NestedClips; } }
    public int TotalBcfgs { get { return TopBcfgs + NestedBcfgs; } }
    public readonly List<string> NestedPackNames = new List<string>();
    public readonly Dictionary<string, byte[]> NestedPackData = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
}

public static class DqixPlayerStage2Catalog
{
    public static string DefaultClipName(string rigId)
    {
        string rig = DqixPlayerStage0Catalog.NormalizeRig(rigId);
        return rig == DqixPlayerStage0Catalog.RigPd ? "md0201m" : DqixPlayerStage1Catalog.PcIdleClipName;
    }

    public static int DefaultIdleFrame(string rigId)
    {
        string rig = DqixPlayerStage0Catalog.NormalizeRig(rigId);
        return rig == DqixPlayerStage0Catalog.RigPd ? DqixPlayerStage1Catalog.DefaultIdleFrame : DqixPlayerStage1Catalog.PcDefaultIdleFrame;
    }

    public static string DescribeTrackCountRefusal(DqixNsbcaAnimation animation, string clipName, string rigId, int rigNodeCount)
    {
        if (animation == null || animation.Tracks == null) return "";
        int tracks = animation.Tracks.Count;
        if (tracks == rigNodeCount) return "";
        int min = Int32.MaxValue, max = -1;
        foreach (DqixNsbcaTrack track in animation.Tracks)
        {
            if (track == null) continue;
            if (track.Target < min) min = track.Target;
            if (track.Target > max) max = track.Target;
        }
        string targets = max < 0 ? "none" : (min == max ? min.ToString(CultureInfo.InvariantCulture) : min.ToString(CultureInfo.InvariantCulture) + ".." + max.ToString(CultureInfo.InvariantCulture));
        string shape = tracks < rigNodeCount ? "a partial sub-rig/accessory clip, not a full-body clip" : "more tracks than the full-body clip";
        return String.Format(CultureInfo.InvariantCulture,
            "Clip \"{0}\" has {1} track(s) targeting rig node(s) {2}, but the {3} body rig has {4} node(s) (0..{5}): it is {6}; refused fail-closed on track count mismatch; no strict rule was relaxed.",
            clipName ?? "", tracks, targets, DqixPlayerStage0Catalog.NormalizeRig(rigId), rigNodeCount, rigNodeCount - 1, shape);
    }

    public static void ValidateClipForRig(DqixPlayerStage2Clip clip, string rigId)
    {
        string rig = DqixPlayerStage0Catalog.NormalizeRig(rigId);
        ValidateClipForRig(clip, rig, rig == DqixPlayerStage0Catalog.RigPd ? DqixPlayerStage1Catalog.PdRigNodeCount : DqixPlayerStage1Catalog.PcRigNodeCount);
    }

    public static void ValidateClipForRig(DqixPlayerStage2Clip clip, string rigId, int rigNodeCount)
    {
        string rig = DqixPlayerStage0Catalog.NormalizeRig(rigId);
        if (clip == null) throw new InvalidDataException("No clip is selected; clip rejected.");
        if (clip.Clip == null) throw new InvalidDataException("Clip \"" + clip.Name + "\" has no parsed NSBCA data; clip rejected.");
        if (!String.Equals(clip.RigId, rig, StringComparison.Ordinal))
            throw new InvalidDataException("Clip \"" + clip.Name + "\" belongs to " + clip.RigId + " (" + clip.ArchiveName + "); never apply it to the " + rig + " rig: the bone order differs from index 4.");
        if (rigNodeCount < 1 || rigNodeCount > 256)
            throw new InvalidDataException("Rig \"" + rig + "\" reports " + rigNodeCount + " node(s); clip rejected.");
        int tracks = clip.Clip.Tracks.Count;
        if (tracks != rigNodeCount)
            throw new InvalidDataException("Clip \"" + clip.ClipMember + "\" has " + tracks + " track(s) but the " + rig + " rig has " + rigNodeCount + " node(s): track count mismatch; clip rejected." + (String.IsNullOrEmpty(clip.RefusalCause) ? "" : " Cause: " + clip.RefusalCause));
        bool[] targets = new bool[rigNodeCount];
        foreach (DqixNsbcaTrack track in clip.Clip.Tracks)
        {
            if (track == null) throw new InvalidDataException("Clip \"" + clip.ClipMember + "\" has a null track; clip rejected.");
            if (track.Target < 0 || track.Target >= rigNodeCount)
                throw new InvalidDataException("Clip \"" + clip.ClipMember + "\" track " + track.Index + " targets node " + track.Target + " outside the " + rig + " rig's " + rigNodeCount + " node(s): track target mismatch; clip rejected.");
            if (targets[track.Target])
                throw new InvalidDataException("Clip \"" + clip.ClipMember + "\" targets node " + track.Target + " more than once: track count mismatch; clip rejected.");
            targets[track.Target] = true;
        }
        for (int i = 0; i < targets.Length; i++)
            if (!targets[i]) throw new InvalidDataException("Clip \"" + clip.ClipMember + "\" leaves rig node " + i + " untracked: track count mismatch; clip rejected.");
        if (clip.Clip.Frames != clip.Frames || clip.Frames < 1)
            throw new InvalidDataException("Clip \"" + clip.ClipMember + "\" reports " + clip.Clip.Frames + " NSBCA frame(s) but the catalog entry reports " + clip.Frames + "; clip rejected.");
    }
}

public static class DqixPlayerStage2Archive
{
    public static DqixPlayerStage2CharaPcScan ScanCharaPc(byte[] archiveBytes, string archiveLabel)
    {
        if (archiveBytes == null) throw new ArgumentNullException("archiveBytes");
        DqixGpcVerifier.Archive archive = DqixGpcVerifier.Read(archiveBytes);
        DqixPlayerStage2CharaPcScan scan = new DqixPlayerStage2CharaPcScan();
        scan.Members = archive.Members.Count;
        foreach (DqixGpcVerifier.Member member in archive.Members)
        {
            string name = member.Name ?? "";
            string lower = name.ToLowerInvariant();
            if (lower.EndsWith(".nsbca", StringComparison.Ordinal)) { scan.TopClips++; continue; }
            if (lower.EndsWith(".bcfg", StringComparison.Ordinal)) { scan.TopBcfgs++; continue; }
            if (!lower.EndsWith(".chr", StringComparison.Ordinal)) continue;
            NarcFile narc = NarcReader.Read(member.Data);
            if (!String.IsNullOrEmpty(narc.Error))
                throw new InvalidDataException(archiveLabel + " nested motion pack " + name + " failed NARC validation: " + narc.Error);
            scan.NestedPacks++;
            scan.NestedPackNames.Add(name);
            scan.NestedPackData[name] = member.Data;
            foreach (NarcMember inner in narc.Members)
            {
                string innerName = inner.Name ?? "";
                string innerLower = innerName.ToLowerInvariant();
                if (innerLower.EndsWith(".nsbca", StringComparison.Ordinal)) scan.NestedClips++;
                else if (innerLower.EndsWith(".bcfg", StringComparison.Ordinal)) scan.NestedBcfgs++;
            }
        }
        return scan;
    }

    public static DqixPlayerStage2CharaPcScan ScanCharaPcFile(string archivePath)
    {
        if (String.IsNullOrEmpty(archivePath) || !File.Exists(archivePath)) throw new FileNotFoundException("chara_pc.gp2 not found.", archivePath ?? "");
        return ScanCharaPc(File.ReadAllBytes(archivePath), Path.GetFileName(archivePath));
    }
}

public static class DqixPlayerStage2Loader
{
    static string Sha(byte[] bytes) { return DqixWeaponPositionTable.Sha256Hex(bytes); }

    static bool SameBytes(byte[] left, byte[] right)
    {
        if (left == null || right == null || left.Length != right.Length) return false;
        for (int i = 0; i < left.Length; i++) if (left[i] != right[i]) return false;
        return true;
    }

    static DqixGpcVerifier.Member FindMember(DqixGpcVerifier.Archive archive, string name)
    {
        foreach (DqixGpcVerifier.Member member in archive.Members)
            if (String.Equals(member.Name, name, StringComparison.OrdinalIgnoreCase)) return member;
        return null;
    }

    static NarcMember FindNarcMember(NarcFile narc, string name)
    {
        foreach (NarcMember member in narc.Members)
            if (String.Equals(member.Name, name, StringComparison.OrdinalIgnoreCase)) return member;
        return null;
    }

    static byte[] FindNestedPack(DqixPlayerStage2CharaPcScan scan, string packName)
    {
        foreach (string key in scan.NestedPackData.Keys)
            if (String.Equals(key, packName, StringComparison.OrdinalIgnoreCase)) return scan.NestedPackData[key];
        return null;
    }

    static string ExpectedPackSha(string packName)
    {
        if (String.Equals(packName, DqixPlayerStage1Catalog.PcIdlePackMember, StringComparison.OrdinalIgnoreCase)) return DqixPlayerStage1Catalog.PcIdlePackSHA256;
        if (String.Equals(packName, DqixPlayerStage1Catalog.PcWalkPackMember, StringComparison.OrdinalIgnoreCase)) return DqixPlayerStage1Catalog.PcWalkPackSHA256;
        if (String.Equals(packName, DqixPlayerStage1Catalog.PcBattlePackMember, StringComparison.OrdinalIgnoreCase)) return DqixPlayerStage1Catalog.PcBattlePackSHA256;
        if (String.Equals(packName, DqixPlayerStage1Catalog.PcReactionPackMember, StringComparison.OrdinalIgnoreCase)) return DqixPlayerStage1Catalog.PcReactionPackSHA256;
        return "";
    }

    static string ExpectedClipSha(string packName, string clipName)
    {
        if (String.Equals(packName, DqixPlayerStage1Catalog.PcIdlePackMember, StringComparison.OrdinalIgnoreCase))
        {
            if (String.Equals(clipName, "stand", StringComparison.OrdinalIgnoreCase)) return DqixPlayerStage1Catalog.PcIdleClipSHA256;
            if (String.Equals(clipName, "run", StringComparison.OrdinalIgnoreCase)) return DqixPlayerStage1Catalog.PcRunClipSHA256;
        }
        if (String.Equals(packName, DqixPlayerStage1Catalog.PcWalkPackMember, StringComparison.OrdinalIgnoreCase) &&
            String.Equals(clipName, "walk", StringComparison.OrdinalIgnoreCase)) return DqixPlayerStage1Catalog.PcWalkClipSHA256;
        if (String.Equals(packName, DqixPlayerStage1Catalog.PcBattlePackMember, StringComparison.OrdinalIgnoreCase))
        {
            if (String.Equals(clipName, "attack1a", StringComparison.OrdinalIgnoreCase)) return DqixPlayerStage1Catalog.PcAttack1aClipSHA256;
            if (String.Equals(clipName, "attack1b", StringComparison.OrdinalIgnoreCase)) return DqixPlayerStage1Catalog.PcAttack1bClipSHA256;
        }
        return "";
    }

    static void ProofForPc(string packName, string clipName, out bool proved, out string note)
    {
        proved = false;
        if (String.Equals(packName, DqixPlayerStage1Catalog.PcIdlePackMember, StringComparison.OrdinalIgnoreCase) &&
            String.Equals(clipName, "stand", StringComparison.OrdinalIgnoreCase))
        {
            proved = true;
            note = "Proved: runtime trace selected \"stand\" repeatedly on chara_mp.gp2-loaded player packages; BCFG stand record and stand.nsbca match; clip SHA-256 pinned.";
            return;
        }
        if (String.Equals(packName, DqixPlayerStage1Catalog.PcIdlePackMember, StringComparison.OrdinalIgnoreCase) &&
            String.Equals(clipName, "run", StringComparison.OrdinalIgnoreCase))
        {
            proved = true;
            note = "Proved: runtime trace selected \"run\" twice after field map load; mp0201n.chr was queued; BCFG run record and run.nsbca match.";
            return;
        }
        if (String.Equals(packName, DqixPlayerStage1Catalog.PcWalkPackMember, StringComparison.OrdinalIgnoreCase) &&
            String.Equals(clipName, "walk", StringComparison.OrdinalIgnoreCase))
        {
            proved = true;
            note = "Proved field walk clip: mp0201ne.chr is queued with the chara_pc party batch; BCFG walk record and walk.nsbca match; selection by name is not in the trace.";
            return;
        }
        if (String.Equals(packName, DqixPlayerStage1Catalog.PcBattlePackMember, StringComparison.OrdinalIgnoreCase) &&
            String.Equals(clipName, "attack1a", StringComparison.OrdinalIgnoreCase))
        {
            proved = true;
            note = "Proved (static): mp0201.bact names chara/mp0201be.chr and attack1a; BCFG attack1a record and attack1a.nsbca match; runtime battle was not traced.";
            return;
        }
        if (String.Equals(packName, DqixPlayerStage1Catalog.PcIdlePackMember, StringComparison.OrdinalIgnoreCase))
            note = "Inferred: BCFG record and NSBCA in runtime-queued mp0201n.chr, but this clip is not named as proved in the research report and was not traced selected.";
        else if (String.Equals(packName, DqixPlayerStage1Catalog.PcWalkPackMember, StringComparison.OrdinalIgnoreCase))
            note = "Inferred: BCFG record and NSBCA in runtime-queued mp0201ne.chr; selection by name was not traced.";
        else if (String.Equals(packName, DqixPlayerStage1Catalog.PcBattlePackMember, StringComparison.OrdinalIgnoreCase))
            note = "Inferred: sibling BCFG attack1b record and NSBCA in mp0201be.chr; the report's proved battle clip selected here is attack1a.";
        else
            note = "Inferred: mp0201b.bcfg record and NSBCA in battle-script pack chara_mp.gp2!mp0201b.chr; runtime battle was not traced.";
    }

    static void BuildPdCatalog(DqixPlayerStage1Assets assets, byte[] pdBytes)
    {
        DqixGpcVerifier.Archive archive = DqixGpcVerifier.Read(pdBytes);
        List<string> clipNames = new List<string>();
        foreach (DqixGpcVerifier.Member member in archive.Members)
        {
            string name = member.Name ?? "";
            if (name.EndsWith(".nsbca", StringComparison.OrdinalIgnoreCase)) clipNames.Add(name);
        }
        clipNames.Sort(StringComparer.Ordinal);
        if (clipNames.Count != 27)
            throw new InvalidDataException("chara_pd.gp2 carries " + clipNames.Count + " NSBCA clip member(s); expected 27 (26 md clips + d_hane).");
        foreach (string memberName in clipNames)
        {
            DqixGpcVerifier.Member member = FindMember(archive, memberName);
            string stem = Path.GetFileNameWithoutExtension(memberName);
            string bcfgName = stem + ".bcfg";
            DqixGpcVerifier.Member bcfg = FindMember(archive, bcfgName);
            if (bcfg == null) throw new InvalidDataException("chara_pd.gp2 clip member " + memberName + " has no same-stem BCFG " + bcfgName + ".");
            string label = "chara_pd.gp2!" + memberName;
            List<DqixNsbcaAnimation> parsed = DqixNsbca.Read(member.Data, label);
            if (parsed.Count != 1) throw new InvalidDataException(label + " carries " + parsed.Count + " animation(s); expected 1.");
            DqixNsbcaAnimation animation = parsed[0];
            if (!String.Equals(animation.Name, stem, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(label + " animation name \"" + animation.Name + "\" does not match member stem \"" + stem + "\".");
            List<string> bcfgNames = DqixBcfgReader.ReadClipNames(bcfg.Data);
            bool hasStand = false;
            foreach (string n in bcfgNames) if (String.Equals(n, "stand", StringComparison.Ordinal)) { hasStand = true; break; }
            if (!hasStand) throw new InvalidDataException("chara_pd.gp2!" + bcfgName + " clip names [" + String.Join(", ", bcfgNames.ToArray()) + "] do not include \"stand\".");
            string sha = Sha(member.Data);
            if (String.Equals(stem, "md0201m", StringComparison.OrdinalIgnoreCase))
            {
                if (!String.Equals(sha, DqixPlayerStage1Catalog.PdIdleClipSHA256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("md0201m.nsbca SHA-256 " + sha + " does not match the pinned ROM value " + DqixPlayerStage1Catalog.PdIdleClipSHA256 + ".");
                if (animation.Frames != DqixPlayerStage1Catalog.PdIdleClipFrames || animation.Tracks.Count != DqixPlayerStage1Catalog.PdIdleClipTracks)
                    throw new InvalidDataException("md0201m.nsbca has " + animation.Frames + " frame(s) and " + animation.Tracks.Count + " track(s); expected " + DqixPlayerStage1Catalog.PdIdleClipFrames + " and " + DqixPlayerStage1Catalog.PdIdleClipTracks + ".");
            }
            int loopStart = stem.StartsWith("md", StringComparison.OrdinalIgnoreCase) && animation.Frames > 2 ? 1 : 0;
            DqixPlayerStage2Clip clip = new DqixPlayerStage2Clip();
            clip.RigId = DqixPlayerStage0Catalog.RigPd;
            clip.Name = stem;
            clip.BcfgClipName = "stand";
            clip.ArchiveName = "chara_pd.gp2";
            clip.PackMember = memberName;
            clip.ClipMember = memberName;
            clip.BcfgMember = bcfgName;
            clip.MemberLabel = "chara_pd.gp2!" + memberName;
            clip.Frames = animation.Frames;
            clip.Tracks = animation.Tracks.Count;
            clip.LoopStartFrame = loopStart;
            clip.DurationSeconds = animation.Frames > 1 + loopStart ? (animation.Frames - 1 - loopStart) / DqixPlayerStage1Animator.FrameRate : 0;
            clip.SHA256 = sha;
            clip.BcfgSHA256 = Sha(bcfg.Data);
            clip.Clip = animation;
            clip.RefusalCause = DqixPlayerStage2Catalog.DescribeTrackCountRefusal(animation, memberName, DqixPlayerStage0Catalog.RigPd, DqixPlayerStage1Catalog.PdRigNodeCount);
            if (!String.IsNullOrEmpty(clip.RefusalCause)) clip.RefusedRigNodeCount = DqixPlayerStage1Catalog.PdRigNodeCount;
            if (String.Equals(stem, "md0201m", StringComparison.OrdinalIgnoreCase))
            {
                clip.Proved = true;
                clip.ProofNote = "Proved: runtime trace loaded md0201m.nsbca + md0201m.bcfg with the chara_pd batch; Stage 1 used BCFG record stand; 8 frames, 21 tracks.";
            }
            else if (String.Equals(stem, "d_hane", StringComparison.OrdinalIgnoreCase))
            {
                clip.Proved = false;
                clip.ProofNote = "Inferred: d_hane.nsbca is an 8-track accessory clip (not a 21-node body clip) with same-stem BCFG stand/stand_cm; selecting it on the chara_pd rig fails closed on track count.";
            }
            else
            {
                clip.Proved = false;
                clip.ProofNote = "Inferred: chara_pd.gp2 menu/standing clip with same-stem BCFG (stand, stand_cm); this MD variant was not individually traced.";
            }
            clip.Evidence = String.Format(CultureInfo.InvariantCulture,
                "{0} sha256 {1} ({2} frames, {3} tracks, loop start frame {4}) + {5} sha256 {6} (BCFG names {7}; record \"stand\")",
                clip.MemberLabel, clip.SHA256, clip.Frames, clip.Tracks, clip.LoopStartFrame, clip.BcfgMember, clip.BcfgSHA256, String.Join(", ", bcfgNames.ToArray()));
            assets.ClipCatalog.Add(clip);
        }
        DqixPlayerStage2Clip idle = assets.FindClip(DqixPlayerStage0Catalog.RigPd, "md0201m");
        if (idle == null) throw new InvalidDataException("chara_pd.gp2 catalog has no md0201m idle clip.");
        DqixPlayerStage2Catalog.ValidateClipForRig(idle, DqixPlayerStage0Catalog.RigPd, DqixPlayerStage1Catalog.PdRigNodeCount);
        if (assets.IdleClip != null && assets.IdleFrames != idle.Frames)
            throw new InvalidDataException("chara_pd idle clip frames disagree between the Stage 1 loader and the Stage 2 catalog.");
    }

    static void AddPackClips(DqixPlayerStage1Assets assets, string archiveLabel, string packName, byte[] packBytes)
    {
        string expectedPack = ExpectedPackSha(packName);
        string packSha = Sha(packBytes);
        if (!String.IsNullOrEmpty(expectedPack) && !String.Equals(packSha, expectedPack, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(archiveLabel + "!" + packName + " SHA-256 " + packSha + " does not match the pinned ROM value " + expectedPack + ".");
        NarcFile narc = NarcReader.Read(packBytes);
        if (!String.IsNullOrEmpty(narc.Error)) throw new InvalidDataException(archiveLabel + "!" + packName + " is not a valid NARC: " + narc.Error);
        string stem = Path.GetFileNameWithoutExtension(packName);
        NarcMember bcfg = FindNarcMember(narc, stem + ".bcfg");
        if (bcfg == null)
        {
            foreach (NarcMember candidate in narc.Members)
                if ((candidate.Name ?? "").EndsWith(".bcfg", StringComparison.OrdinalIgnoreCase)) { if (bcfg != null) throw new InvalidDataException(archiveLabel + "!" + packName + " carries more than one BCFG member."); bcfg = candidate; }
        }
        if (bcfg == null) throw new InvalidDataException(archiveLabel + "!" + packName + " carries no BCFG member.");
        List<string> names = DqixBcfgReader.ReadClipNames(bcfg.Data);
        if (names.Count == 0) throw new InvalidDataException(archiveLabel + "!" + packName + "!" + bcfg.Name + " names no clips.");
        int nsbcaCount = 0;
        foreach (NarcMember m in narc.Members) if ((m.Name ?? "").EndsWith(".nsbca", StringComparison.OrdinalIgnoreCase)) nsbcaCount++;
        int added = 0;
        foreach (string clipName in names)
        {
            string clipMemberName = clipName + ".nsbca";
            NarcMember clipMember = FindNarcMember(narc, clipMemberName);
            if (clipMember == null) throw new InvalidDataException(archiveLabel + "!" + packName + " BCFG records \"" + clipName + "\" but carries no " + clipMemberName + " member.");
            string label = archiveLabel + "!" + packName + "!" + clipMemberName;
            List<DqixNsbcaAnimation> parsed = DqixNsbca.Read(clipMember.Data, label);
            if (parsed.Count != 1) throw new InvalidDataException(label + " carries " + parsed.Count + " animation(s); expected 1.");
            DqixNsbcaAnimation animation = parsed[0];
            if (!String.Equals(animation.Name, clipName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(label + " animation name \"" + animation.Name + "\" does not match BCFG record \"" + clipName + "\".");
            string sha = Sha(clipMember.Data);
            string expectedClip = ExpectedClipSha(packName, clipName);
            if (!String.IsNullOrEmpty(expectedClip) && !String.Equals(sha, expectedClip, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(label + " SHA-256 " + sha + " does not match the pinned ROM value " + expectedClip + ".");
            foreach (DqixPlayerStage2Clip existing in assets.ClipCatalog)
                if (String.Equals(existing.RigId, DqixPlayerStage0Catalog.RigPc, StringComparison.Ordinal) &&
                    String.Equals(existing.Name, animation.Name, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("chara_pc clip name \"" + animation.Name + "\" appears in both " + existing.MemberLabel + " and " + label + ".");
            bool proved; string proof;
            ProofForPc(packName, clipName, out proved, out proof);
            if (!String.Equals(archiveLabel, "chara_mp.gp2", StringComparison.Ordinal))
                proof += " Source is the byte-identical nested " + archiveLabel + " copy of the " + packName + " pack.";
            DqixPlayerStage2Clip clip = new DqixPlayerStage2Clip();
            clip.RigId = DqixPlayerStage0Catalog.RigPc;
            clip.Name = animation.Name;
            clip.BcfgClipName = clipName;
            clip.ArchiveName = archiveLabel;
            clip.PackMember = packName;
            clip.ClipMember = clipMemberName;
            clip.BcfgMember = bcfg.Name;
            clip.MemberLabel = label;
            clip.Frames = animation.Frames;
            clip.Tracks = animation.Tracks.Count;
            clip.LoopStartFrame = 0;
            clip.DurationSeconds = animation.Frames > 1 ? (animation.Frames - 1) / DqixPlayerStage1Animator.FrameRate : 0;
            clip.SHA256 = sha;
            clip.BcfgSHA256 = Sha(bcfg.Data);
            clip.Proved = proved;
            clip.ProofNote = proof;
            clip.Clip = animation;
            clip.Evidence = String.Format(CultureInfo.InvariantCulture,
                "{0} sha256 {1} ({2} frames, {3} tracks) + {4}!{5}!{6} sha256 {7} (BCFG names {8}; record \"{9}\"); pack sha256 {10}.",
                label, sha, animation.Frames, animation.Tracks.Count, archiveLabel, packName, bcfg.Name, clip.BcfgSHA256,
                String.Join(", ", names.ToArray()), clipName, packSha);
            assets.ClipCatalog.Add(clip);
            added++;
        }
        if (added != nsbcaCount)
            throw new InvalidDataException(archiveLabel + "!" + packName + " BCFG names " + added + " clip(s) but the NARC carries " + nsbcaCount + " NSBCA member(s); every clip must be named by the BCFG.");
    }

    static void RequirePcIdle(DqixPlayerStage1Assets assets, string source, string nestedNote)
    {
        DqixPlayerStage2Clip idle = assets.FindClip(DqixPlayerStage0Catalog.RigPc, DqixPlayerStage1Catalog.PcIdleClipName);
        if (idle == null) throw new InvalidDataException("chara_pc clip catalog has no \"" + DqixPlayerStage1Catalog.PcIdleClipName + "\" idle clip.");
        if (idle.Frames != DqixPlayerStage1Catalog.PcIdleFrames || idle.Tracks != DqixPlayerStage1Catalog.PcIdleClipTracks)
            throw new InvalidDataException("chara_pc idle clip has " + idle.Frames + " frame(s) and " + idle.Tracks + " track(s); expected " + DqixPlayerStage1Catalog.PcIdleFrames + " and " + DqixPlayerStage1Catalog.PcIdleClipTracks + ".");
        if (!String.Equals(idle.SHA256, DqixPlayerStage1Catalog.PcIdleClipSHA256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("chara_pc idle clip SHA-256 " + idle.SHA256 + " does not match the pinned ROM value " + DqixPlayerStage1Catalog.PcIdleClipSHA256 + ".");
        DqixPlayerStage2Catalog.ValidateClipForRig(idle, DqixPlayerStage0Catalog.RigPc, DqixPlayerStage1Catalog.PcRigNodeCount);
        assets.PcIdleClip = idle.Clip;
        assets.PcIdleSource = source;
        assets.PcIdleEvidence = String.Format(CultureInfo.InvariantCulture,
            "chara_pc idle {0} sha256 {1} ({2} frames, {3} tracks, targets 0..{4}); {5}.",
            source, idle.SHA256, idle.Frames, idle.Tracks, idle.Tracks - 1, nestedNote);
    }

    static void BuildPcCatalog(DqixPlayerStage1Assets assets, DqixPlayerStage2CharaPcScan pcScan, string charaMpArchivePath, string pcArchivePath, string expectedCharaMpSHA256)
    {
        byte[] nestedIdlePack = FindNestedPack(pcScan, DqixPlayerStage1Catalog.PcIdlePackMember);
        if (nestedIdlePack == null)
            throw new InvalidDataException("chara_pc.gp2 carries no nested " + DqixPlayerStage1Catalog.PcIdlePackMember + " motion pack; the byte-identical chara_pc idle copy is missing.");
        string nestedIdlePackSha = Sha(nestedIdlePack);
        if (!String.Equals(nestedIdlePackSha, DqixPlayerStage1Catalog.PcIdlePackSHA256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("chara_pc.gp2 nested " + DqixPlayerStage1Catalog.PcIdlePackMember + " SHA-256 " + nestedIdlePackSha + " does not match the pinned chara_mp.gp2 pack " + DqixPlayerStage1Catalog.PcIdlePackSHA256 + ".");
        NarcFile nestedIdleNarc = NarcReader.Read(nestedIdlePack);
        if (!String.IsNullOrEmpty(nestedIdleNarc.Error)) throw new InvalidDataException("chara_pc.gp2 nested " + DqixPlayerStage1Catalog.PcIdlePackMember + " is not a valid NARC: " + nestedIdleNarc.Error);
        NarcMember nestedStand = FindNarcMember(nestedIdleNarc, DqixPlayerStage1Catalog.PcIdleClipMember);
        if (nestedStand == null) throw new InvalidDataException("chara_pc.gp2 nested " + DqixPlayerStage1Catalog.PcIdlePackMember + " carries no " + DqixPlayerStage1Catalog.PcIdleClipMember + ".");
        string nestedStandSha = Sha(nestedStand.Data);
        if (!String.Equals(nestedStandSha, DqixPlayerStage1Catalog.PcIdleClipSHA256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("chara_pc.gp2 nested " + DqixPlayerStage1Catalog.PcIdleClipMember + " SHA-256 " + nestedStandSha + " does not match the pinned ROM value " + DqixPlayerStage1Catalog.PcIdleClipSHA256 + ".");

        string mpPath = charaMpArchivePath;
        if (!String.IsNullOrEmpty(mpPath))
        {
            if (!File.Exists(mpPath)) throw new FileNotFoundException("chara_mp.gp2 was supplied but not found.", mpPath);
        }
        else if (!String.IsNullOrEmpty(pcArchivePath))
        {
            try
            {
                string directory = Path.GetDirectoryName(Path.GetFullPath(pcArchivePath));
                string candidate = String.IsNullOrEmpty(directory) ? "" : Path.Combine(directory, DqixPlayerStage1Catalog.CharaMpArchiveName);
                if (candidate.Length > 0 && File.Exists(candidate)) mpPath = candidate;
            }
            catch (Exception) { }
        }

        if (!String.IsNullOrEmpty(mpPath) && File.Exists(mpPath))
        {
            byte[] mpBytes = File.ReadAllBytes(mpPath);
            string expected = String.IsNullOrEmpty(expectedCharaMpSHA256) ? DqixPlayerStage1Catalog.CharaMpArchiveSHA256 : expectedCharaMpSHA256;
            string mpSha = Sha(mpBytes);
            if (!String.Equals(mpSha, expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("chara_mp.gp2 SHA-256 " + mpSha + " does not match the pinned ROM value " + expected + ".");
            DqixGpcVerifier.Archive mpArchive = DqixGpcVerifier.Read(mpBytes);
            string[] packs = new string[] { DqixPlayerStage1Catalog.PcIdlePackMember, DqixPlayerStage1Catalog.PcWalkPackMember, DqixPlayerStage1Catalog.PcBattlePackMember, DqixPlayerStage1Catalog.PcReactionPackMember };
            foreach (string packName in packs)
            {
                DqixGpcVerifier.Member packMember = FindMember(mpArchive, packName);
                if (packMember == null) throw new InvalidDataException("chara_mp.gp2 carries no " + packName + " motion pack.");
                if (String.Equals(packName, DqixPlayerStage1Catalog.PcIdlePackMember, StringComparison.OrdinalIgnoreCase))
                {
                    if (!SameBytes(packMember.Data, nestedIdlePack) || !SameBytes(packMember.Data, FindNestedPack(pcScan, DqixPlayerStage1Catalog.PcIdlePackMember)))
                        throw new InvalidDataException("chara_pc.gp2 nested mp0201n.chr is not byte-identical to chara_mp.gp2!mp0201n.chr.");
                }
                AddPackClips(assets, "chara_mp.gp2", packName, packMember.Data);
            }
            assets.CharaMpArchivePath = mpPath; assets.CharaMpArchiveSHA256 = mpSha; assets.CharaMpLoaded = true;
            assets.CharaMpEvidence = String.Format(CultureInfo.InvariantCulture,
                "chara_mp.gp2 ({0} members, SHA-256 {1}) supplied the chara_pc clip catalog from packs mp0201n.chr, mp0201ne.chr, mp0201be.chr and mp0201b.chr; chara_pc.gp2 nested mp0201n.chr SHA-256 {2} and its stand.nsbca SHA-256 {3} are byte-identical.",
                mpArchive.Members.Count, mpSha, nestedIdlePackSha, nestedStandSha);
            RequirePcIdle(assets, "chara_mp.gp2!mp0201n.chr!stand.nsbca",
                "chara_pc.gp2 nested copy chara_pc.gp2!mp0201n.chr!stand.nsbca is byte-identical (pack SHA-256 " + nestedIdlePackSha + ", clip SHA-256 " + nestedStandSha + ")");
            return;
        }

        // No chara_mp.gp2: accept the byte-identical nested motion packs inside chara_pc.gp2
        // (mp0201n.chr + mp0201ne.chr) as the eligible chara_pc source. Battle attack1a is
        // only in chara_mp.gp2, so it is absent from the picker in this fallback.
        AddPackClips(assets, "chara_pc.gp2", DqixPlayerStage1Catalog.PcIdlePackMember, nestedIdlePack);
        byte[] nestedWalkPack = FindNestedPack(pcScan, DqixPlayerStage1Catalog.PcWalkPackMember);
        if (nestedWalkPack != null) AddPackClips(assets, "chara_pc.gp2", DqixPlayerStage1Catalog.PcWalkPackMember, nestedWalkPack);
        assets.CharaMpArchivePath = ""; assets.CharaMpArchiveSHA256 = ""; assets.CharaMpLoaded = false;
        assets.CharaMpEvidence = "chara_mp.gp2 was not supplied; chara_pc uses the byte-identical nested chara_pc.gp2 motion packs mp0201n.chr and mp0201ne.chr (battle attack1a is unavailable until chara_mp.gp2 is provided).";
        RequirePcIdle(assets, "chara_pc.gp2!mp0201n.chr!stand.nsbca",
            "accepted byte-identical nested copy inside chara_pc.gp2 (pack SHA-256 " + nestedIdlePackSha + ", clip SHA-256 " + nestedStandSha + "); chara_mp.gp2 was not supplied");
    }

    public static void Populate(DqixPlayerStage1Assets assets, byte[] pdBytes, byte[] pcBytes, DqixPlayerStage2CharaPcScan pcScan, string charaMpArchivePath, string pcArchivePath, string expectedCharaMpSHA256)
    {
        if (assets == null) throw new ArgumentNullException("assets");
        if (pdBytes == null || pcScan == null) throw new ArgumentNullException("pdBytes");
        BuildPdCatalog(assets, pdBytes);
        BuildPcCatalog(assets, pcScan, charaMpArchivePath, pcArchivePath, expectedCharaMpSHA256);
    }
}

public static class DqixPlayerStage2Playback
{
    public const double SourceRate = DqixPlayerStage1Animator.FrameRate;

    public static double AdvanceWallTime(double relativeSourceSeconds, double wallSeconds, double userMultiplier, double loopSpanSeconds)
    {
        if (Double.IsNaN(wallSeconds) || Double.IsInfinity(wallSeconds) || wallSeconds < 0) wallSeconds = 0;
        double next = DqixPreviewTiming.ModelSourceSeconds(relativeSourceSeconds, wallSeconds, userMultiplier);
        return DqixPreviewTiming.ModelWrapTime(next, loopSpanSeconds);
    }

    public static double AbsoluteFramePosition(DqixPlayerStage2Clip clip, double relativeSourceSeconds)
    {
        if (clip == null) throw new ArgumentNullException("clip");
        if (!(clip.DurationSeconds > 0)) return clip.LoopStartFrame;
        double wrapped = DqixPreviewTiming.ModelWrapTime(relativeSourceSeconds, clip.DurationSeconds);
        return clip.LoopStartFrame + wrapped * SourceRate;
    }

    public static int FrameIndex(DqixPlayerStage2Clip clip, double relativeSourceSeconds)
    {
        if (clip == null) throw new ArgumentNullException("clip");
        double absolute = AbsoluteFramePosition(clip, relativeSourceSeconds);
        return DqixPreviewTiming.ModelQuantizeFrame(absolute / SourceRate, SourceRate, clip.Frames);
    }

    public static double EffectiveRate(double userMultiplier)
    {
        return DqixPreviewTiming.ModelEffectiveRate(SourceRate, userMultiplier);
    }

    public static double PlaybackDuration(double clipDurationSeconds, double userMultiplier)
    {
        return DqixPreviewTiming.ModelPlaybackDuration(clipDurationSeconds, userMultiplier);
    }

    // A clip belongs only to the rig named in its own catalog entry; a switch never carries the old clip over.
    public static bool ClipBelongsToRig(DqixPlayerStage2Clip clip, string rigId)
    {
        return clip != null && !String.IsNullOrEmpty(rigId) && String.Equals(clip.RigId, rigId, StringComparison.Ordinal);
    }

    // The playback clock must be anchored again after a rig or clip switch, even when the timer is already on.
    public static bool NeedsClockReanchor(bool timerEnabled, bool clockRunning, bool playing, bool clipMatchesRig)
    {
        if (!playing || !clipMatchesRig) return false;
        return !timerEnabled || !clockRunning;
    }
}
