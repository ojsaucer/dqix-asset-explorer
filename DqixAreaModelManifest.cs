using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

// Read-only area-model <-> map-file association analyzer for one AMBL/AMDJ archive pair.
// Mirrors the BMDJ/BMBL declaration scan in DqixAreaScenes.Load: the same opcodes, argument
// rules, bounds, stem handling and bank-mask resolution, against archives already read by
// DqixAreaScenes.ReadArchive. Content findings never throw: unsupported or malformed input
// is recorded as blockers or unavailable references so a whole-map survey can complete.
// Two deliberate, documented divergences from Load: malformed content becomes a recorded
// blocker instead of an exception, and an ambiguous bank selection (Load raises the raw
// InvalidOperationException from SingleOrDefault) is recorded as unavailable. Conversion,
// geometry assembly, texture decoding and placement transforms stay out of scope;
// DqixAreaScenes.Load remains the rendering authority.
// Source reference: dqix-decomp 0b28ea8118a11dec15116562829e2c09aa3bcc5f,
// Resource/Script.cpp, UnpackMapAMDJ.cpp, InitializeZoneResourceTree.cpp.
public static class DqixAreaModelManifest
{
    public const string Version = "dqix-area-model-manifest-1";
    public const string AssociationBasis =
        "Declarations only: a stored .nsbmd member is associated with its .amdj map file when a BMDJ script " +
        "matched by an AMBL BMBL group declares it through a 0x6c resource record (non-collision kind). " +
        "Stored-but-undeclared members are reported as unattached.";

    public sealed class MemberIdentity
    {
        public string Name, Signature, StoredHash, NativeHash;
        public int Index, Offset, StoredLength;
    }
    public sealed class Companion
    {
        public string Extension;
        public int Flag, Slot;
        public MemberIdentity Member;   // null when the declared companion member is not stored
    }
    public sealed class Declaration
    {
        public int Key, Flags, Mask;
        public string Group, Script, Name, Kind;   // kind: model | package | collision
        public MemberIdentity Model;               // null for collisions and for missing members
        public bool NativeModelValid;              // mirrored BMD0 header check for stored model/package members
        public string Unavailable;                 // mirrored record-level failure (bank mask resolution)
        public readonly List<Companion> Companions = new List<Companion>();
        public readonly List<int> PlacementKeys = new List<int>();
    }
    // Placement records keep the association facts (key/resource/parent/visibility/truncated
    // position and the resolved declared name). Scale/rotation arguments are validated with
    // the loader's exact rules but not retained: geometry stays the loader's authority.
    public sealed class PlacementRecord
    {
        public string Script, ResourceName;
        public int Key, Resource, Parent, Flags;
        public double X, Y, Z;
    }
    public sealed class GroupRecord
    {
        public string Name;
        public double X, Y, Z;
        public readonly List<string> Scripts = new List<string>();   // matched .bmdj members, archive order
    }
    public sealed class BankRecord
    {
        public string Name;
        public MemberIdentity Member;   // null when the AMBL does not store <name>.nsbtx
    }
    public sealed class ScriptRecord
    {
        public string Name, MemberSHA256;
        public readonly List<string> MatchedGroups = new List<string>();
        public readonly List<PlacementRecord> Placements = new List<PlacementRecord>();
        public readonly List<string> Names = new List<string>();     // 0x70 texture-bank names
        public readonly List<string> Blockers = new List<string>();  // mirrored fatal declaration-scan errors
        public bool Matched { get { return MatchedGroups.Count > 0; } }
    }
    public sealed class Result
    {
        public readonly List<GroupRecord> Groups = new List<GroupRecord>();
        public readonly List<BankRecord> Banks = new List<BankRecord>();
        public readonly List<ScriptRecord> Scripts = new List<ScriptRecord>();
        public readonly List<Declaration> Declarations = new List<Declaration>();
        public readonly List<MemberIdentity> Unattached = new List<MemberIdentity>();
        public readonly List<string> Blockers = new List<string>();
        // Two placement dialects exist. Dialect A is one 0x6F record in the .amdj scene script; dialect B
        // is a 0x73 record immediately followed by a 0x74 record in the .ambl BMBL script. Each is
        // counted apart from the other, and the total is their sum.
        public int Placements6F, PlacementPairs73;
        public int PlacementTotal { get { return Placements6F + PlacementPairs73; } }
        public bool Supported { get { return Blockers.Count == 0; } }
    }

    sealed class ScannedRecord { public int Key, Flags, Mask; public string Name; }
    sealed class ScannedPlacement { public int Key, Resource, Parent, Flags; public double X, Y, Z; }
    sealed class ScriptScan
    {
        public readonly List<ScannedRecord> Records = new List<ScannedRecord>();
        public readonly List<ScannedPlacement> Placements = new List<ScannedPlacement>();
        public readonly List<string> Names = new List<string>();
        public string Failure;   // non-null when the mirrored declaration scan hit a fatal loader error
    }

    public static Result Analyze(DqixAreaScenes.Archive ambl, DqixAreaScenes.Archive amdj, CancellationToken token)
    {
        if (ambl == null) throw new ArgumentNullException("ambl");
        if (amdj == null) throw new ArgumentNullException("amdj");
        var result = new Result();

        // Dialect B: count each 0x73 that is immediately followed by a 0x74 in the AMBL BMBL script.
        foreach (var member in Ordered(ambl))
        {
            token.ThrowIfCancellationRequested();
            if (!member.Name.EndsWith(".bmbl", StringComparison.Ordinal) || member.Data == null) continue;
            var instructions = DqixAreaScenes.ReadScript(member.Data);
            for (int i = 0; i + 1 < instructions.Count; i++)
                if (instructions[i].Opcode == 0x73 && instructions[i + 1].Opcode == 0x74) result.PlacementPairs73++;
        }

        // AMBL BMBL groups and shared texture-bank names, mirroring Load's member/opcode scan.
        var bankNames = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var member in Ordered(ambl))
        {
            token.ThrowIfCancellationRequested();
            if (!member.Name.EndsWith(".bmbl", StringComparison.Ordinal)) continue;
            List<DqixAreaScenes.Instruction> instructions;
            try { instructions = DqixAreaScenes.ReadScript(member.Data); }
            catch (InvalidDataException error) { result.Blockers.Add(member.Name + ": " + error.Message); continue; }
            foreach (var i in instructions)
                try
                {
                    if (i.Opcode == 0x65)
                    {
                        Need(i.Args.Length >= 5, "BMBL scene group arguments.");
                        double[] position = Vector(i, 1);
                        result.Groups.Add(new GroupRecord { Name = i.Text(4), X = position[0], Y = position[1], Z = position[2] });
                    }
                    if (i.Opcode == 0x6c)
                        foreach (var a in i.Args) if (a is string && ((string)a).Length > 0) bankNames.Add(Stem((string)a));
                }
                catch (InvalidDataException error) { result.Blockers.Add(member.Name + ": " + error.Message); }
        }
        if (result.Groups.Count == 0 || result.Groups.Count > 256) result.Blockers.Add("No supported BMBL scene groups.");
        foreach (string name in bankNames)
        {
            DqixAreaScenes.Member stored;
            if (!ambl.Members.TryGetValue(name + ".nsbtx", out stored))
            {
                result.Blockers.Add("Missing BMBL shared texture bank: " + name);
                continue;
            }
            result.Banks.Add(new BankRecord { Name = name, Member = Identity(stored) });
        }

        // BMDJ inventory and group matching, in the loader's group-major association order.
        var members = new Dictionary<string, DqixAreaScenes.Member>(StringComparer.Ordinal);
        foreach (var member in Ordered(amdj))
        {
            token.ThrowIfCancellationRequested();
            if (!member.Name.EndsWith(".bmdj", StringComparison.Ordinal)) continue;
            members.Add(member.Name, member);
            result.Scripts.Add(new ScriptRecord { Name = member.Name, MemberSHA256 = member.StoredHash });
        }
        foreach (var script in result.Scripts)
            foreach (var group in result.Groups)
                if (script.Name.Contains(group.Name))
                {
                    script.MatchedGroups.Add(group.Name);
                    group.Scripts.Add(script.Name);
                }

        // Declaration scan per matched script. Unmatched scripts are listed but never scanned:
        // the loader never reaches them either.
        var scans = new Dictionary<string, ScriptScan>(StringComparer.Ordinal);
        foreach (var script in result.Scripts)
        {
            token.ThrowIfCancellationRequested();
            var scan = new ScriptScan();
            if (script.Matched)
                try { ScanScript(members[script.Name].Data, scan); }
                catch (InvalidDataException error)
                {
                    scan.Failure = error.Message;
                    script.Blockers.Add(error.Message);
                    result.Blockers.Add(script.Name + ": " + error.Message);
                }
            scans.Add(script.Name, scan);
            script.Names.AddRange(scan.Names);
            foreach (var placement in scan.Placements)
            {
                var target = scan.Records.FirstOrDefault(r => r.Key == placement.Resource);
                script.Placements.Add(new PlacementRecord { Script = script.Name, Key = placement.Key, Resource = placement.Resource,
                    ResourceName = target == null ? null : target.Name, Parent = placement.Parent, Flags = placement.Flags,
                    X = placement.X, Y = placement.Y, Z = placement.Z });
            }
        }

        // Loader-ordered declarations: one entry per (group, matched script, record).
        foreach (var group in result.Groups)
            foreach (var script in result.Scripts)
            {
                if (!script.MatchedGroups.Contains(group.Name)) continue;
                var scan = scans[script.Name];
                if (scan.Failure != null) continue;
                token.ThrowIfCancellationRequested();
                foreach (var record in scan.Records)
                {
                    var declaration = new Declaration { Group = group.Name, Script = script.Name, Key = record.Key, Flags = record.Flags,
                        Mask = record.Mask, Name = record.Name };
                    declaration.Kind = IsCollision(record.Name) ? "collision" : (record.Flags & 16) != 0 ? "package" : "model";
                    if (declaration.Kind != "collision")
                    {
                        DqixAreaScenes.Member model;
                        if (amdj.Members.TryGetValue(record.Name + ".nsbmd", out model))
                        {
                            declaration.Model = Identity(model);
                            declaration.NativeModelValid = declaration.Model.Signature == "BMD0";
                        }
                        foreach (var entry in DqixModelResources.DqixZoneObjectResources.Entries())
                        {
                            if (entry.Mask == 0) break;
                            if ((entry.Mask & (uint)record.Flags) == 0) continue;
                            var companion = new Companion { Extension = entry.Extension, Flag = (int)entry.Mask, Slot = entry.Slot };
                            DqixAreaScenes.Member stored;
                            if (amdj.Members.TryGetValue(record.Name + "." + entry.Extension, out stored)) companion.Member = Identity(stored);
                            declaration.Companions.Add(companion);
                        }
                        if (record.Mask != 0)
                            for (int n = 0; n < 8; n++) if ((record.Mask & (1 << n)) != 0)
                            {
                                if (n >= scan.Names.Count) { declaration.Unavailable = "Texture bank mask references missing BMDJ name."; break; }
                                int matches = 0;
                                foreach (var bank in result.Banks) if (bank.Name.Contains(scan.Names[n])) matches++;
                                if (matches == 0) { declaration.Unavailable = "BMDJ texture bank is not loaded by AMBL."; break; }
                                if (matches > 1) { declaration.Unavailable = "Ambiguous BMDJ texture bank selection."; break; }
                            }
                    }
                    result.Declarations.Add(declaration);
                }
                foreach (var placement in scan.Placements)
                {
                    var target = result.Declarations.FirstOrDefault(d => d.Group == group.Name && d.Script == script.Name && d.Key == placement.Resource);
                    if (target != null) target.PlacementKeys.Add(placement.Key);
                }
            }

        // Stored models no declaration reaches, in archive order.
        var declared = new HashSet<string>(StringComparer.Ordinal);
        foreach (var script in result.Scripts) result.Placements6F += script.Placements.Count;
        foreach (var declaration in result.Declarations) if (declaration.Kind != "collision") declared.Add(declaration.Name);
        foreach (var member in Ordered(amdj))
        {
            if (!member.Name.EndsWith(".nsbmd", StringComparison.Ordinal)) continue;
            if (declared.Contains(member.Name.Substring(0, member.Name.Length - 6))) continue;
            result.Unattached.Add(Identity(member));
        }
        return result;
    }

    // Mirrors Load's per-instruction BMDJ rules. Every mirrored failure aborts the scan:
    // the loader never processes records from an instruction stream it could not parse.
    static void ScanScript(byte[] data, ScriptScan scan)
    {
        var keys = new HashSet<int>();
        var placementKeys = new HashSet<int>();
        foreach (var i in DqixAreaScenes.ReadScript(data))
        {
            if (i.Opcode == 0x6c)
            {
                Need(i.Args.Length >= 2 && !keys.Contains(i.Int(0)), "Duplicate/invalid BMDJ resource.");
                keys.Add(i.Int(0));
                scan.Records.Add(new ScannedRecord { Key = i.Int(0), Name = Stem(i.Text(1)),
                    Flags = i.Args.Length >= 3 ? i.Int(2) & 63 : 0, Mask = i.Args.Length >= 4 ? i.Int(3) : 0 });
            }
            else if (i.Opcode == 0x6f)
            {
                Need(i.Args.Length == 7 || i.Args.Length == 10 || i.Args.Length == 13 || i.Args.Length == 14, "Unsupported BMDJ placement dialect.");
                Need(!placementKeys.Contains(i.Int(0)), "Duplicate BMDJ placement key.");
                placementKeys.Add(i.Int(0));
                double[] position = Vector(i, 2);
                if (i.Args.Length > 10) Vector(i, 7);
                if (i.Args.Length > 7) Vector(i, i.Args.Length > 10 ? 10 : 7);
                scan.Placements.Add(new ScannedPlacement { Key = i.Int(0), Resource = i.Int(1), Parent = i.Int(5),
                    Flags = i.Args.Length > 13 ? (i.Int(13) & 255) ^ 0x30 : 15, X = position[0], Y = position[1], Z = position[2] });
            }
            else if (i.Opcode == 0x70) scan.Names.Add(Stem(i.Text(0)));
            else if (i.Opcode == 0x72) throw new InvalidDataException("Resource alternatives require a newer scene loader.");
            else Need(new[] { 0x6a, 0x6b, 0x6d, 0x6e, 0x71 }.Contains(i.Opcode), "Unknown BMDJ opcode: " + i.Opcode);
        }
        Need(scan.Records.Count <= 512 && scan.Placements.Count <= 2048 && scan.Names.Count <= 8, "Scene group bounds.");
    }

    // Mirrors Load: a record whose name carries 'A' at index 3 is a collision resource.
    static bool IsCollision(string name) { return name.Length >= 4 && name[3] == 'A'; }
    static List<DqixAreaScenes.Member> Ordered(DqixAreaScenes.Archive archive)
    {
        return archive.Members.Values.OrderBy(m => m.Index).ThenBy(m => m.Name, StringComparer.Ordinal).ToList();
    }
    static MemberIdentity Identity(DqixAreaScenes.Member member)
    {
        return new MemberIdentity { Name = member.Name, Signature = Signature(member.Data), Index = member.Index, Offset = member.Offset,
            StoredLength = member.StoredLength, StoredHash = member.StoredHash, NativeHash = member.NativeHash };
    }
    static string Signature(byte[] data)
    {
        if (data == null || data.Length < 4) return "";
        string text = Encoding.ASCII.GetString(data, 0, 4);
        return text.All(c => c >= 32 && c < 127) ? text : "";
    }
    static void Need(bool valid, string error) { if (!valid) throw new InvalidDataException(error); }
    static string Stem(string value)
    {
        Need(!String.IsNullOrEmpty(value) && value.IndexOfAny(new[] { '/', '\\', ':', '"' }) < 0 && !value.Contains(".."), "Invalid scene resource name.");
        return Path.GetFileNameWithoutExtension(value);
    }
    static double Fixed(double value) { return Math.Truncate(value * 4096) / 4096; }
    static double[] Vector(DqixAreaScenes.Instruction i, int n)
    {
        return new double[] { Fixed(i.Number(n)), Fixed(i.Number(n + 1)), Fixed(i.Number(n + 2)) };
    }
}
