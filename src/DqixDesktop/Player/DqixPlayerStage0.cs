using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Media.Media3D;

// Stage 0 of the assembled player viewer: a traced base body on a native player rig,
// one Rusty Sword attached with real ROM evidence, hand/back weapon placement, and the
// proven chara_pd <-> chara_pc member pairing. Everything here is rest-pose geometry
// composition only; no decoder, animation sampler, or guessed bone name is added.

public sealed class DqixWeaponPositionPlacement
{
    public int Kind;
    public int Placement; // 0 = first placement, 1 = second placement
    public int BoneSlot;
    public string BoneName = "";
    public double OffsetX, OffsetY, OffsetZ;
    public double TurnX, TurnY, TurnZ; // radians
}

public sealed class DqixWeaponPositionTable
{
    public const int FileBytes = 832;
    public const int HeaderBytes = 16;
    public const int RecordBytes = 68;
    public const int RecordCount = 12;
    public const int KindSword = 0;
    // USA /data/bin/wpnpos.bin (832 bytes) measured in the USA ROM and workspace.
    public const string ExpectedSha256 = "7215342746f9915c12d27bb78bcf08a1ab57655a54867fcd54cf37ab948c183d";
    // The seven named bones a character looks up for weapon slots: USA FillNameBytes02053e10,
    // ARM9 strings 0x020f048a..0x020f04ad.
    public static readonly string[] BoneSlotNames = new string[] { "head", "waist", "chest", "arm1L", "arm1R", "leg1L", "leg1R" };
    static readonly byte[] RecordPrefix = new byte[] { 0x64, 0x00, 0x0f, 0xa5, 0xaa, 0xa9, 0x2a, 0xff };

    readonly List<DqixWeaponPositionPlacement> placements = new List<DqixWeaponPositionPlacement>();

    public IList<DqixWeaponPositionPlacement> Placements { get { return placements.AsReadOnly(); } }

    // One record per weapon kind 0..11. Record r starts at 16 + 68*r: an 8-byte script
    // prefix (tag 100), then 15 little-endian dwords: kind, bone1, offset1[3], turn1[3],
    // bone2, offset2[3], turn2[3]. Offsets are fx16 in file units; turns are radians.
    public static DqixWeaponPositionTable Parse(byte[] bytes)
    {
        if (bytes == null) throw new ArgumentNullException("bytes");
        if (bytes.Length != FileBytes) throw new InvalidDataException("wpnpos.bin must be " + FileBytes + " bytes; got " + bytes.Length + ".");
        if (!BitConverter.IsLittleEndian) throw new InvalidDataException("wpnpos.bin parsing requires a little-endian host.");
        int declaredRecords = BitConverter.ToInt32(bytes, 0);
        int declaredBytes = BitConverter.ToInt32(bytes, 4);
        int pad1 = BitConverter.ToInt32(bytes, 8), pad2 = BitConverter.ToInt32(bytes, 12);
        if (declaredRecords != RecordCount || declaredBytes != FileBytes || pad1 != 0 || pad2 != 0)
            throw new InvalidDataException("wpnpos.bin header is not the expected 12-record, 832-byte table.");
        DqixWeaponPositionTable table = new DqixWeaponPositionTable();
        for (int record = 0; record < RecordCount; record++)
        {
            int at = HeaderBytes + record * RecordBytes;
            for (int k = 0; k < RecordPrefix.Length; k++)
                if (bytes[at + k] != RecordPrefix[k])
                    throw new InvalidDataException("wpnpos.bin record " + record + " does not carry the tag-100 script prefix.");
            int kind = BitConverter.ToInt32(bytes, at + 8);
            if (kind != record) throw new InvalidDataException("wpnpos.bin record " + record + " declares kind " + kind + ".");
            table.placements.Add(ReadPlacement(bytes, at, record, 0, 12, 16, 28));
            table.placements.Add(ReadPlacement(bytes, at, record, 1, 40, 44, 56));
        }
        return table;
    }

    static DqixWeaponPositionPlacement ReadPlacement(byte[] bytes, int at, int kind, int placement, int boneField, int offsetField, int turnField)
    {
        int slot = BitConverter.ToInt32(bytes, at + boneField);
        if (slot < 0 || slot >= BoneSlotNames.Length)
            throw new InvalidDataException("wpnpos.bin kind " + kind + " placement " + (placement + 1) + " names bone slot " + slot + " outside 0..6.");
        DqixWeaponPositionPlacement p = new DqixWeaponPositionPlacement();
        p.Kind = kind; p.Placement = placement; p.BoneSlot = slot; p.BoneName = BoneSlotNames[slot];
        p.OffsetX = ReadFinite(bytes, at + offsetField, "offset x");
        p.OffsetY = ReadFinite(bytes, at + offsetField + 4, "offset y");
        p.OffsetZ = ReadFinite(bytes, at + offsetField + 8, "offset z");
        p.TurnX = ReadFinite(bytes, at + turnField, "turn x");
        p.TurnY = ReadFinite(bytes, at + turnField + 4, "turn y");
        p.TurnZ = ReadFinite(bytes, at + turnField + 8, "turn z");
        return p;
    }

    static double ReadFinite(byte[] bytes, int at, string what)
    {
        float value = BitConverter.ToSingle(bytes, at);
        if (Single.IsNaN(value) || Single.IsInfinity(value) || Math.Abs(value) > 1000f)
            throw new InvalidDataException("wpnpos.bin " + what + " is not a finite placement value.");
        return value;
    }

    public DqixWeaponPositionPlacement Get(int kind, int placement)
    {
        if (kind < 0 || kind >= RecordCount) throw new ArgumentOutOfRangeException("kind");
        if (placement < 0 || placement > 1) throw new ArgumentOutOfRangeException("placement");
        return placements[kind * 2 + placement];
    }

    public static DqixWeaponPositionTable LoadVerified(string path, string expectedSha256)
    {
        if (String.IsNullOrEmpty(path)) throw new ArgumentException("wpnpos.bin path is required.", "path");
        if (!File.Exists(path)) throw new FileNotFoundException("wpnpos.bin not found.", path);
        byte[] bytes = File.ReadAllBytes(path);
        if (!String.IsNullOrEmpty(expectedSha256))
        {
            string actual = Sha256Hex(bytes);
            if (!String.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("wpnpos.bin SHA-256 " + actual + " does not match the pinned USA value " + expectedSha256 + ".");
        }
        return Parse(bytes);
    }

    public static string Sha256Hex(byte[] bytes)
    {
        if (bytes == null) throw new ArgumentNullException("bytes");
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(bytes);
            StringBuilder text = new StringBuilder(hash.Length * 2);
            for (int i = 0; i < hash.Length; i++) text.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
            return text.ToString();
        }
    }
}

public sealed class DqixNativeBone
{
    public int Index;
    public string Name = "";
    public int Parent = -1;
    public Point3D Position;   // rest-pose world position
    public Matrix3D World;     // rest-pose world matrix, WPF row-vector convention
}

// Rest-pose bone table read from the native NSBMD member. The converted DAE keeps only
// skin-weighted joints and renames them joint0..N; the native node dictionary keeps every
// bone name (including weaponR/weaponL on chara_pd) and its exact rest transform.
public sealed class DqixNativeBoneRig
{
    public string ModelName = "";
    public string Source = "";
    public readonly List<DqixNativeBone> Bones = new List<DqixNativeBone>();

    public DqixNativeBone Find(string name)
    {
        if (String.IsNullOrEmpty(name)) return null;
        foreach (DqixNativeBone bone in Bones)
            if (String.Equals(bone.Name, name, StringComparison.Ordinal)) return bone;
        return null;
    }

    public DqixNativeBone Require(string name)
    {
        DqixNativeBone bone = Find(name);
        if (bone == null) throw new InvalidDataException("Native rig \"" + ModelName + "\" has no bone named \"" + (name ?? "") + "\".");
        return bone;
    }

    public static DqixNativeBoneRig FromFile(string path)
    {
        if (String.IsNullOrEmpty(path) || !File.Exists(path)) throw new FileNotFoundException("Native NSBMD member not found.", path);
        return FromBytes(File.ReadAllBytes(path), path);
    }

    public static DqixNativeBoneRig FromBytes(byte[] bytes, string source)
    {
        DqixNsbmdModel model = DqixNsbmd.Read(bytes, source ?? "");
        return FromModel(model);
    }

    // World composition matches DqixModelPose.Build: rotations are stored row-major for
    // column-vector multiplication, and the pose composes parent * local. The WPF matrix
    // stored on each bone is the row-vector equivalent (transpose of the 3x3 rotation, with
    // the world position in the translation column).
    public static DqixNativeBoneRig FromModel(DqixNsbmdModel model)
    {
        if (model == null) throw new ArgumentNullException("model");
        if (model.Nodes == null || model.Nodes.Count == 0) throw new InvalidDataException("Native model has no bones.");
        int count = model.Nodes.Count;
        double[][] worldRotation = new double[count][];
        double[][] worldScale = new double[count][];
        double[][] worldPosition = new double[count][];
        DqixNativeBoneRig rig = new DqixNativeBoneRig();
        rig.ModelName = model.ModelName ?? "";
        rig.Source = model.Source ?? "";
        for (int i = 0; i < count; i++)
        {
            DqixNsbmdNode node = model.Nodes[i];
            if (node == null) throw new InvalidDataException("Native model node " + i + " is missing.");
            if (node.Index != i) throw new InvalidDataException("Native model node " + i + " reports index " + node.Index + ".");
            double[] rotation = new double[9];
            for (int k = 0; k < 9; k++) rotation[k] = node.Rotation[k];
            double[] scale = new double[] { node.Scale[0], node.Scale[1], node.Scale[2] };
            double[] position = new double[] { node.Translation[0], node.Translation[1], node.Translation[2] };
            if (node.Parent >= 0 && node.Parent < count && node.Parent < i)
            {
                int parent = node.Parent;
                worldRotation[i] = Multiply(worldRotation[parent], rotation);
                worldScale[i] = new double[] { worldScale[parent][0] * scale[0], worldScale[parent][1] * scale[1], worldScale[parent][2] * scale[2] };
                double[] offset = Apply(worldRotation[parent], worldScale[parent], position);
                worldPosition[i] = new double[] { offset[0] + worldPosition[parent][0], offset[1] + worldPosition[parent][1], offset[2] + worldPosition[parent][2] };
            }
            else
            {
                worldRotation[i] = rotation;
                worldScale[i] = scale;
                worldPosition[i] = position;
            }
            double[] wr = worldRotation[i], ws = worldScale[i], wp = worldPosition[i];
            Matrix3D world = new Matrix3D(
                wr[0] * ws[0], wr[3] * ws[0], wr[6] * ws[0], 0,
                wr[1] * ws[1], wr[4] * ws[1], wr[7] * ws[1], 0,
                wr[2] * ws[2], wr[5] * ws[2], wr[8] * ws[2], 0,
                wp[0], wp[1], wp[2], 1);
            DqixNativeBone bone = new DqixNativeBone();
            bone.Index = i; bone.Name = node.Name ?? ""; bone.Parent = node.Parent;
            bone.Position = new Point3D(wp[0], wp[1], wp[2]);
            bone.World = world;
            rig.Bones.Add(bone);
        }
        return rig;
    }

    static double[] Multiply(double[] left, double[] right)
    {
        double[] product = new double[9];
        for (int r = 0; r < 3; r++)
            for (int c = 0; c < 3; c++)
                product[r * 3 + c] = left[r * 3] * right[c] + left[r * 3 + 1] * right[3 + c] + left[r * 3 + 2] * right[6 + c];
        return product;
    }

    static double[] Apply(double[] rotation, double[] scale, double[] vector)
    {
        double[] scaled = new double[] { scale[0] * vector[0], scale[1] * vector[1], scale[2] * vector[2] };
        return new double[] {
            rotation[0] * scaled[0] + rotation[1] * scaled[1] + rotation[2] * scaled[2],
            rotation[3] * scaled[0] + rotation[4] * scaled[1] + rotation[5] * scaled[2],
            rotation[6] * scaled[0] + rotation[7] * scaled[1] + rotation[8] * scaled[2]
        };
    }
}

public sealed class DqixPlayerStage0Set
{
    public string RigId = "";
    public string DisplayName = "";
    public string BodyMember = "";
    public string LegwearMember = "";
    public string ArmsMember = "";   // empty on chara_pc: arms are a texture on the body
    public string WeaponMember = "";
    public string ShieldMember = ""; // paired Rusty Shield model; empty when the set has no shield
    public string RigSourceMember = ""; // native NSBMD member that carries the rig bones

    public List<string> BaseMembers()
    {
        List<string> members = new List<string>();
        if (!String.IsNullOrEmpty(BodyMember)) members.Add(BodyMember);
        if (!String.IsNullOrEmpty(LegwearMember)) members.Add(LegwearMember);
        if (!String.IsNullOrEmpty(ArmsMember)) members.Add(ArmsMember);
        return members;
    }
}

public static class DqixPlayerStage0Catalog
{
    public const string RigPd = "chara_pd";
    public const string RigPc = "chara_pc";
    public const string PlacementHand = "Hand";
    public const string PlacementBack = "Back";
    public const string PdBody = "d_b090.nsbmd";
    public const string PdLegwear = "d_p090.nsbmd";
    public const string PdArms = "d_a090.nsbmd";
    public const string PdWeapon = "d_w024.nsbmd";
    public const string PdShield = "d_s009.nsbmd";
    public const string PcBody = "p_b090.nsbmd";
    public const string PcLegwear = "p_p090.nsbmd";
    public const string PcWeapon = "p_w024.nsbmd";
    public const string PcShield = "p_s009.nsbmd";
    public const string RustySwordDisplayName = "Rusty Sword";
    public const string RustyShieldDisplayName = "Rusty Shield";

    public static string NormalizeRig(string rigId)
    {
        if (String.Equals(rigId, RigPd, StringComparison.OrdinalIgnoreCase)) return RigPd;
        if (String.Equals(rigId, RigPc, StringComparison.OrdinalIgnoreCase)) return RigPc;
        throw new ArgumentException("Unknown rig \"" + (rigId ?? "") + "\"; expected chara_pd or chara_pc.", "rigId");
    }

    public static string NormalizePlacement(string placement)
    {
        if (String.Equals(placement, "hand", StringComparison.OrdinalIgnoreCase) || String.Equals(placement, "in hand", StringComparison.OrdinalIgnoreCase) || String.Equals(placement, "inhand", StringComparison.OrdinalIgnoreCase))
            return PlacementHand;
        if (String.Equals(placement, "back", StringComparison.OrdinalIgnoreCase) || String.Equals(placement, "on back", StringComparison.OrdinalIgnoreCase) || String.Equals(placement, "onback", StringComparison.OrdinalIgnoreCase))
            return PlacementBack;
        throw new ArgumentException("Unknown weapon placement \"" + (placement ?? "") + "\"; expected Hand or Back.", "placement");
    }

    // The traced base sets. Role notes record what the USA ROM evidence shows:
    //   b = body, p = legwear, a = bare arms, w = weapon. The task text's "face d_p090"
    //   and "hair d_a090" labels are not what the archive families or meshes are: faces are
    //   f and hair is h, and chara_pc carries arms as a texture instead of a p_a model.
    public static DqixPlayerStage0Set CreateSet(string rigId)
    {
        string rig = NormalizeRig(rigId);
        DqixPlayerStage0Set set = new DqixPlayerStage0Set();
        set.RigId = rig;
        if (rig == RigPd)
        {
            set.DisplayName = "chara_pd (standing / menu rig)";
            set.BodyMember = PdBody;
            set.LegwearMember = PdLegwear;
            set.ArmsMember = PdArms;
            set.WeaponMember = PdWeapon;
            set.ShieldMember = PdShield;
            set.RigSourceMember = PdBody;
        }
        else
        {
            set.DisplayName = "chara_pc (walking rig)";
            set.BodyMember = PcBody;
            set.LegwearMember = PcLegwear;
            set.ArmsMember = "";
            set.WeaponMember = PcWeapon;
            set.ShieldMember = PcShield;
            set.RigSourceMember = PcBody;
        }
        return set;
    }

    public static DqixPlayerStage0Set GetSet(string rigId) { return CreateSet(rigId); }
    public static string[] RigIds() { return new string[] { RigPd, RigPc }; }
    public static string[] Placements() { return new string[] { PlacementHand, PlacementBack }; }
}

public sealed class DqixPlayerStage0Attachment
{
    public string RigId = "";
    public string Placement = "";
    public string BoneName = "";
    public double OffsetX, OffsetY, OffsetZ;
    public double TurnX, TurnY, TurnZ; // radians
    public string Evidence = "";

    // Attached transform, row-vector convention: translate, then turn about z, y and x
    // (reference Weapon-Positions.md: Object3D::Draw COMPOSE_TRANSFORM, SendTransformToFifo).
    public Matrix3D Local
    {
        get
        {
            Matrix3D local = Matrix3D.Identity;
            local.Translate(new Vector3D(OffsetX, OffsetY, OffsetZ));
            if (TurnZ != 0) local.Rotate(new Quaternion(new Vector3D(0, 0, 1), RadiansToDegrees(TurnZ)));
            if (TurnY != 0) local.Rotate(new Quaternion(new Vector3D(0, 1, 0), RadiansToDegrees(TurnY)));
            if (TurnX != 0) local.Rotate(new Quaternion(new Vector3D(1, 0, 0), RadiansToDegrees(TurnX)));
            return local;
        }
    }

    static double RadiansToDegrees(double radians) { return radians * 180.0 / Math.PI; }
}

public static class DqixPlayerStage0Attachments
{
    // Real-evidence placement rules:
    //   Back, both rigs: wpnpos.bin record 0 (swords), first placement = bone slot chest
    //     with the ROM offset and turn. The seven wpnpos slots exist on both rigs.
    //   Hand, chara_pc: wpnpos.bin record 0, second placement = bone slot arm1R (the forearm
    //     on the 14-bone chara_pc rig) with the ROM offset and turn.
    //   Hand, chara_pd: the native 21-bone rig's weaponR bone. wpnpos.bin's second placement
    //     names arm1R, which on the 21-bone rig is the shoulder (x -2.75), not the hand
    //     (weaponR is at x -10.33), so applying arm1R's offset there would strap the sword
    //     to the upper arm. Overlay 23's chara_pd figure draw (func_ov023_021e5628) resolves
    //     the bone names weaponR and weaponL on the figure; Stage 0 mounts the sword on that
    //     native hand bone with zero local offset.
    public static DqixPlayerStage0Attachment Resolve(string rigId, string placement, DqixWeaponPositionTable table)
    {
        string rig = DqixPlayerStage0Catalog.NormalizeRig(rigId);
        string position = DqixPlayerStage0Catalog.NormalizePlacement(placement);
        if (table == null) throw new ArgumentNullException("table");
        DqixPlayerStage0Attachment attachment = new DqixPlayerStage0Attachment();
        attachment.RigId = rig; attachment.Placement = position;
        if (position == DqixPlayerStage0Catalog.PlacementBack)
        {
            DqixWeaponPositionPlacement p = table.Get(DqixWeaponPositionTable.KindSword, 0);
            attachment.BoneName = p.BoneName;
            attachment.OffsetX = p.OffsetX; attachment.OffsetY = p.OffsetY; attachment.OffsetZ = p.OffsetZ;
            attachment.TurnX = p.TurnX; attachment.TurnY = p.TurnY; attachment.TurnZ = p.TurnZ;
            attachment.Evidence = String.Format(CultureInfo.InvariantCulture,
                "wpnpos.bin record 0 (swords), placement 1 (Back, inferred from the chest slot): bone slot {0} ({1}), offset ({2:0.###}, {3:0.###}, {4:0.###}), turn ({5:0.###}, {6:0.###}, {7:0.###}) rad",
                p.BoneSlot, p.BoneName, p.OffsetX, p.OffsetY, p.OffsetZ, p.TurnX, p.TurnY, p.TurnZ);
            return attachment;
        }
        if (rig == DqixPlayerStage0Catalog.RigPc)
        {
            DqixWeaponPositionPlacement p = table.Get(DqixWeaponPositionTable.KindSword, 1);
            attachment.BoneName = p.BoneName;
            attachment.OffsetX = p.OffsetX; attachment.OffsetY = p.OffsetY; attachment.OffsetZ = p.OffsetZ;
            attachment.TurnX = p.TurnX; attachment.TurnY = p.TurnY; attachment.TurnZ = p.TurnZ;
            attachment.Evidence = String.Format(CultureInfo.InvariantCulture,
                "wpnpos.bin record 0 (swords), placement 2 (Hand, inferred from the forearm slot): bone slot {0} ({1}, forearm on the 14-bone chara_pc rig), offset ({2:0.###}, {3:0.###}, {4:0.###}), turn ({5:0.###}, {6:0.###}, {7:0.###}) rad",
                p.BoneSlot, p.BoneName, p.OffsetX, p.OffsetY, p.OffsetZ, p.TurnX, p.TurnY, p.TurnZ);
            return attachment;
        }
        attachment.BoneName = "weaponR";
        attachment.OffsetX = attachment.OffsetY = attachment.OffsetZ = 0;
        attachment.TurnX = attachment.TurnY = attachment.TurnZ = 0;
        attachment.Evidence = "native chara_pd rig node weaponR (hand weapon bone; overlay 23 resolves 'weaponR' on the chara_pd figure). wpnpos.bin placement 2 names arm1R, which is the shoulder on the 21-bone chara_pd rig, so its hand offset is not applied.";
        return attachment;
    }

    // Shield attachment. The shield is absent from wpnpos.bin, so no ROM offset or turn is
    // invented. Static trace of overlay 23 (decoded at base 0x21d8a40): the figure draw
    // func_ov023_021e5628 resolves the six figure slot names 'head' (0x21fdcef), 'arm2R',
    // 'arm2L', 'weaponR', 'weaponL' (0x21fdd08) and 'chest' (0x21fdd10) through the name lookup
    // at 0x207ea38 and calls the slot attach helper 0x20b6c3c; the weaponL lookup is at
    // 0x21e5870-0x21e58b4. chara_pd has the native left-hand bone weaponL (node 7), so the
    // shield mounts on weaponL with zero local offset. chara_pc has no weaponL node: its
    // 14-bone rig names arm1L, which is also a bone slot in wpnpos.bin and is the left-side
    // counterpart of the sword's arm1R placement, so the shield mounts on arm1L with zero local
    // offset. Missing dependency: no traced call site binds the shield model d_s009 / p_s009 or
    // object 29 to the weaponL or arm1L slot, and no overlay or runtime record lists a shield
    // slot; the bone choice is inferred from the rig names and the overlay lookup, not from a
    // shield-specific trace.
    public static DqixPlayerStage0Attachment ResolveShield(string rigId)
    {
        string rig = DqixPlayerStage0Catalog.NormalizeRig(rigId);
        DqixPlayerStage0Attachment attachment = new DqixPlayerStage0Attachment();
        attachment.RigId = rig; attachment.Placement = "Shield";
        attachment.OffsetX = attachment.OffsetY = attachment.OffsetZ = 0;
        attachment.TurnX = attachment.TurnY = attachment.TurnZ = 0;
        if (rig == DqixPlayerStage0Catalog.RigPd)
        {
            attachment.BoneName = "weaponL";
            attachment.Evidence = "shield bone weaponL (left-hand weapon bone, native chara_pd rig node 7; overlay 23 draw func_ov023_021e5628 resolves weaponL at 0x21e5870-0x21e58b4 through the name lookup 0x207ea38 and calls 0x20b6c3c; shield absent from wpnpos.bin so zero local offset; missing dependency: no traced call site binds d_s009 or object 29 to weaponL, so the bone is inferred from the rig and the overlay lookup, not from a shield-specific trace).";
        }
        else
        {
            attachment.BoneName = "arm1L";
            attachment.Evidence = "shield bone arm1L (left forearm node on the 14-bone chara_pc rig; named as a bone slot in wpnpos.bin and the left-side counterpart of the sword's arm1R placement; shield absent from wpnpos.bin so zero local offset; missing dependency: overlay 23 func_ov023_021e5628 resolves weaponL but not arm1L, and no traced call site binds p_s009 to arm1L, so the bone is inferred, not a shield-specific trace).";
        }
        return attachment;
    }
}

public sealed class DqixPlayerStage0Composition
{
    public string RigId = "";
    public string Placement = "";
    public string BoneName = "";
    public string Evidence = "";
    public Matrix3D WeaponWorld = Matrix3D.Identity;
    public Point3D WeaponOrigin;
    public DqixModelMesh Mesh;
    public int BasePartCount;
    public int WeaponPartCount;
}

public static class DqixPlayerStage0Composer
{
    public static DqixPlayerStage0Composition Build(IList<DqixModelMesh> baseMeshes, DqixModelMesh weaponMesh, DqixNativeBoneRig rig, DqixPlayerStage0Attachment attachment, CancellationToken token)
    {
        if (baseMeshes == null || baseMeshes.Count == 0) throw new ArgumentException("At least one base mesh is required.", "baseMeshes");
        if (weaponMesh == null || weaponMesh.Parts == null || weaponMesh.Parts.Count == 0) throw new InvalidDataException("Weapon mesh has no geometry.");
        if (rig == null) throw new ArgumentNullException("rig");
        if (attachment == null) throw new ArgumentNullException("attachment");
        DqixNativeBone bone = rig.Require(attachment.BoneName);
        Matrix3D weaponWorld = attachment.Local;
        weaponWorld.Append(bone.World);
        DqixPlayerStage0Composition result = new DqixPlayerStage0Composition();
        result.RigId = attachment.RigId; result.Placement = attachment.Placement; result.BoneName = attachment.BoneName;
        result.Evidence = attachment.Evidence;
        result.WeaponWorld = weaponWorld;
        result.WeaponOrigin = weaponWorld.Transform(new Point3D(0, 0, 0));
        DqixModelMesh merged = new DqixModelMesh();
        merged.ModelName = "stage0-" + attachment.RigId;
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
                foreach (System.Numerics.Vector3 p in copy.Positions) bounds.Union(DqixModelWindowsGeometry.ToPoint3D(p));
                merged.Parts.Add(copy);
                result.BasePartCount++;
            }
        }
        foreach (string materialName in weaponMesh.MaterialNames) merged.MaterialNames.Add(materialName);
        foreach (DqixModelPart source in weaponMesh.Parts)
        {
            token.ThrowIfCancellationRequested();
            DqixModelPart copy = ClonePart(source, weaponWorld, true);
            if (copy.Positions.Count == 0) throw new InvalidDataException("Weapon part has no positions.");
            foreach (System.Numerics.Vector3 p in copy.Positions)
            {
                if (Double.IsNaN(p.X) || Double.IsNaN(p.Y) || Double.IsNaN(p.Z) || Double.IsInfinity(p.X) || Double.IsInfinity(p.Y) || Double.IsInfinity(p.Z))
                    throw new InvalidDataException("Weapon transform produced a non-finite position.");
                bounds.Union(DqixModelWindowsGeometry.ToPoint3D(p));
            }
            merged.Parts.Add(copy);
            result.WeaponPartCount++;
        }
        if (merged.Parts.Count == 0 || bounds.IsEmpty) throw new InvalidDataException("Stage 0 composition contains no geometry.");
        merged.Bounds = bounds.IsEmpty ? DqixModelBounds3.Empty : new DqixModelBounds3(bounds.X, bounds.Y, bounds.Z, bounds.SizeX, bounds.SizeY, bounds.SizeZ);
        merged.Vertices = 0; merged.Polygons = 0;
        foreach (DqixModelPart part in merged.Parts) { merged.Vertices += part.Positions.Count; merged.Polygons += part.Indices.Count / 3; }
        result.Mesh = merged;
        return result;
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

// Exact member-name pairing measured from the two converted-model manifests: a chara_pd
// member d_<rest> matches chara_pc member p_<rest> only when both names exist. No cross-family,
// renumbered, or fuzzy match is made.
public static class DqixPlayerStage0Pairs
{
    // Measured from USA chara_pd.gp2 (1,117 BMD0) and chara_pc.gp2 (796 BMD0):
    // b 192, w 175, m 142, h 121, p 79, s 35, f 24 = 768 exact pairs.
    public const int MeasuredExactBmdPairs = 768;

    public static List<KeyValuePair<string, string>> MapExactPairs(IEnumerable<string> pdMembers, IEnumerable<string> pcMembers)
    {
        List<KeyValuePair<string, string>> pairs = new List<KeyValuePair<string, string>>();
        if (pdMembers == null || pcMembers == null) return pairs;
        HashSet<string> pc = new HashSet<string>(StringComparer.Ordinal);
        foreach (string member in pcMembers) if (!String.IsNullOrEmpty(member)) pc.Add(member);
        foreach (string member in pdMembers)
        {
            if (String.IsNullOrEmpty(member) || !member.StartsWith("d_", StringComparison.Ordinal)) continue;
            string candidate = "p_" + member.Substring(2);
            if (pc.Contains(candidate)) pairs.Add(new KeyValuePair<string, string>(member, candidate));
        }
        pairs.Sort(delegate(KeyValuePair<string, string> a, KeyValuePair<string, string> b) { return String.CompareOrdinal(a.Key, b.Key); });
        return pairs;
    }

    public static string PartnerOf(string pdMember, IEnumerable<string> pdMembers, IEnumerable<string> pcMembers)
    {
        foreach (KeyValuePair<string, string> pair in MapExactPairs(pdMembers, pcMembers))
            if (String.Equals(pair.Key, pdMember, StringComparison.OrdinalIgnoreCase)) return pair.Value;
        return null;
    }
}
